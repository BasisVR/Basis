using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.MeshRegions;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Basis.Scripts.MeshRegions
{
    /// Applies the SDK's <see cref="BasisMeshRegionSelector"/> components: rewrites each renderer's own GPU index buffer with a compute shader,
    /// so that the triangles of a hidden region get the indices (0,0,0), and get their original indices back when shown.
    ///
    /// Components announce themselves through the SDK-side static event <see cref="BasisMeshRegionSelector.EnabledStateChanged"/>, because the
    /// SDK assembly cannot reference this one. The subscription is installed at SubsystemRegistration, before any scene loads (and on editor load,
    /// for edit mode tools and checks).
    ///
    /// <see cref="SimulateAll"/> must be called once per frame, after whatever writes regionVisible has run (for Vixxy: after
    /// BasisLayeredControl.SimulateAll, from the HVR comms update driver). A component costs nothing until its hidden mask changes.
    ///
    /// Memory: the index buffer belongs to the Mesh, and the Mesh belongs to the avatar's asset, which every wearer of the same avatar shares.
    /// While only one component uses a mesh, it is changed in place (no copy). As soon as a second component uses the same mesh, each of them
    /// works on its own copy of the mesh instead, and the shared mesh is put back as it was.
    [NoAutoStaticsCleanup]
    public static class BasisMeshRegionSystem
    {
        private static readonly Dictionary<BasisMeshRegionSelector, BasisMeshRegionState> States = new();
        private static readonly List<BasisMeshRegionState> Active = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        private static void Install()
        {
            foreach (var state in Active) state.TearDown();
            States.Clear();
            Active.Clear();
            BasisMeshRegionShared.Reset();
            BasisMeshRegionSelector.EnabledStateChanged -= OnEnabledStateChanged;
            BasisMeshRegionSelector.EnabledStateChanged += OnEnabledStateChanged;
        }

        private static void OnEnabledStateChanged(BasisMeshRegionSelector selector, bool enabled)
        {
            if (selector == null) return;
            if (enabled)
            {
                if (!States.TryGetValue(selector, out var state))
                {
                    state = new BasisMeshRegionState(selector);
                    States[selector] = state;
                    Active.Add(state);
                }
                state.Enable();
            }
            else if (States.TryGetValue(selector, out var state))
            {
                state.Disable();
                States.Remove(selector);
                Active.Remove(state);
            }
        }

        /// Applies the regions of every enabled component whose hidden mask changed since the last call.
        public static void SimulateAll()
        {
            for (var i = Active.Count - 1; i >= 0; i--)
            {
                var state = Active[i];
                try
                {
                    if (state.Selector == null)
                    {
                        // Destroyed without OnDisable (e.g. its scene was unloaded in a way that skips it): forget it.
                        Active.RemoveAt(i);
                        state.TearDown();
                        continue;
                    }
                    state.Flush();
                }
                catch (Exception ex) { LogFailureOnce(state, ex); }
            }
            try { CleanUpDestroyedKeys(); }
            catch (Exception ex)
            {
                if (_cleanUpFailureLogged) return;
                _cleanUpFailureLogged = true;
                BasisDebug.LogError($"BasisMeshRegionSystem clean up failed: {ex}", BasisDebug.LogTag.Avatar);
            }
        }

        private static bool _cleanUpFailureLogged;

        private static void LogFailureOnce(BasisMeshRegionState state, Exception ex)
        {
            if (state.FailureLogged) return;
            state.FailureLogged = true;
            var name = state.Selector != null ? state.Selector.name : "a destroyed component";
            BasisDebug.LogError($"BasisMeshRegionSelector update failed on {name}: {ex}", BasisDebug.LogTag.Avatar);
        }

        private static readonly List<BasisMeshRegionSelector> Destroyed = new();

        private static void CleanUpDestroyedKeys()
        {
            if (States.Count == Active.Count) return;
            Destroyed.Clear();
            foreach (var key in States.Keys) if (key == null) Destroyed.Add(key);
            foreach (var key in Destroyed) States.Remove(key);
        }

        /// The number of components the system currently tracks.
        public static int Count => Active.Count;
    }

    /// The work for one <see cref="BasisMeshRegionSelector"/>: the hidden mask last applied, and the mesh and GPU buffers it writes with.
    public class BasisMeshRegionState
    {
        private enum Mode { Off, InPlace, OwnCopy }

        public readonly BasisMeshRegionSelector Selector;
        /// A failing component is logged once, not on every frame.
        public bool FailureLogged;

        private Mode _mode;
        private bool _unsupported;
        private uint[] _appliedMask = { 0 };   // one bit per hidden region, as data.MaskWords words, last applied to the GPU
        private uint[] _hiddenMask = { 0 };    // the same, for this frame
        private Mesh _sharedMesh;      // the mesh of the renderer when we registered; what the renderer gets back
        private Mesh _mesh;            // the mesh we write into (the shared one, or our copy)
        private int _indexCount;
        private bool _is16Bit;
        private BasisMeshRegionData _data; // the data the buffers were acquired for
        private GraphicsBuffer _triangles;
        private GraphicsBuffer _extraMasks;
        private GraphicsBuffer _hiddenExtra;   // words 1 and up of the applied mask
        private bool _registered;

        public BasisMeshRegionState(BasisMeshRegionSelector selector) => Selector = selector;

        public void Enable()
        {
            _sharedMesh = CurrentMesh();
            if (_sharedMesh != null && !_registered)
            {
                _registered = true;
                BasisMeshRegionShared.AddUser(_sharedMesh, this);
            }
        }

        public void Disable()
        {
            TearDown();
            if (_registered && _sharedMesh != null) BasisMeshRegionShared.RemoveUser(_sharedMesh, this);
            _registered = false;
        }

        private static bool IsZero(uint[] words)
        {
            var count = words.Length;
            for (var i = 0; i < count; i++) if (words[i] != 0) return false;
            return true;
        }

        private static bool SameWords(uint[] a, uint[] b)
        {
            var count = a.Length;
            if (count != b.Length) return false;
            for (var i = 0; i < count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// Called once per frame, after the regions were written.
        public void Flush()
        {
            var data = Selector.data;
            var words = data != null ? data.MaskWords : 1;
            if (_hiddenMask.Length != words) _hiddenMask = new uint[words];
            BasisMeshRegionSelector.HiddenMaskOf(Selector.regionVisible, _hiddenMask);
            if (SameWords(_hiddenMask, _appliedMask)) return;

            if (_mode == Mode.Off && !_unsupported)
            {
                if (IsZero(_hiddenMask))
                {
                    _appliedMask = (uint[])_hiddenMask.Clone();
                    return;
                }
                if (!SetUp()) _unsupported = true;
            }
            if (_appliedMask.Length != words) _appliedMask = new uint[words];
            Array.Copy(_hiddenMask, _appliedMask, words);
            if (_mode != Mode.Off) Dispatch(_mesh, false);
        }

        private Mesh CurrentMesh()
        {
            if (Selector.TryGetComponent<SkinnedMeshRenderer>(out var skinned)) return skinned.sharedMesh;
            return Selector.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
        }

        private void AssignMesh(Mesh mesh)
        {
            if (Selector.TryGetComponent<SkinnedMeshRenderer>(out var skinned)) { skinned.sharedMesh = mesh; return; }
            if (Selector.TryGetComponent<MeshFilter>(out var filter)) filter.sharedMesh = mesh;
        }

        private bool SetUp()
        {
            var compute = BasisMeshRegionShared.Compute();
            if (compute == null)
            {
                BasisDebug.LogWarning("Mesh regions are not applied: compute shaders are not available here.", BasisDebug.LogTag.Avatar);
                return false;
            }
            var data = Selector.data;
            if (data == null || data.triangles == null || data.triangles.Length == 0) return false;

            var shared = _sharedMesh != null ? _sharedMesh : CurrentMesh();
            if (shared == null)
            {
                BasisDebug.LogWarning("Mesh regions are not applied: the renderer has no mesh.", BasisDebug.LogTag.Avatar);
                return false;
            }
            if (!_registered)
            {
                // The renderer got its mesh after the component was enabled.
                _sharedMesh = shared;
                _registered = true;
                BasisMeshRegionShared.AddUser(shared, this);
            }

            var alone = BasisMeshRegionShared.UserCount(shared) <= 1;
            Mesh mesh = shared;
            var copy = false;
            if (!alone)
            {
                if (!shared.isReadable)
                {
                    BasisDebug.LogWarning("Mesh regions are not applied: the mesh is shared with another avatar and cannot be copied (it is not readable).", BasisDebug.LogTag.Avatar);
                    return false;
                }
                mesh = Object.Instantiate(shared);
                mesh.name = shared.name + " (regions)";
                copy = true;
            }

            mesh.indexBufferTarget |= GraphicsBuffer.Target.Raw;
            var is16Bit = mesh.indexFormat == IndexFormat.UInt16;
            int indexCount;
            using (var indices = mesh.GetIndexBuffer())
            {
                indexCount = indices.count * indices.stride / (is16Bit ? 2 : 4);
            }
            if (!data.Validate(indexCount, mesh.vertexCount, out var problem))
            {
                BasisDebug.LogError("Mesh regions are not applied: the data does not match the mesh: " + problem, BasisDebug.LogTag.Avatar);
                if (copy) DestroyMesh(mesh);
                return false;
            }

            _mesh = mesh;
            _is16Bit = is16Bit;
            _indexCount = indexCount;
            _data = data;
            (_triangles, _extraMasks) = BasisMeshRegionShared.AcquireTriangles(data);
            if (copy)
            {
                AssignMesh(mesh);
                _mode = Mode.OwnCopy;
            }
            else
            {
                BasisMeshRegionShared.SetInPlaceOwner(shared, this);
                _mode = Mode.InPlace;
            }
            return true;
        }

        /// Another component started using the mesh we change in place: move to our own copy, and put the shared mesh back as it was.
        public void EvictFromSharedMesh()
        {
            if (_mode != Mode.InPlace) return;

            var shared = _mesh;
            Dispatch(shared, true);
            BasisMeshRegionShared.SetInPlaceOwner(shared, null);

            if (!shared.isReadable)
            {
                BasisDebug.LogWarning("Mesh regions stopped: the mesh is now shared with another avatar and cannot be copied (it is not readable).", BasisDebug.LogTag.Avatar);
                ReleaseTriangles();
                _mode = Mode.Off;
                _unsupported = true;
                _mesh = null;
                return;
            }

            var copy = Object.Instantiate(shared);
            copy.name = shared.name + " (regions)";
            copy.indexBufferTarget |= GraphicsBuffer.Target.Raw;
            AssignMesh(copy);
            _mesh = copy;
            _mode = Mode.OwnCopy;
            if (!IsZero(_appliedMask)) Dispatch(copy, false);
        }

        /// Puts everything back: the shared mesh as it was, the renderer on the shared mesh, and the copy and the buffers released.
        public void TearDown()
        {
            if (_mode == Mode.InPlace)
            {
                if (_mesh != null) Dispatch(_mesh, true);
                BasisMeshRegionShared.SetInPlaceOwner(_mesh, null);
            }
            else if (_mode == Mode.OwnCopy)
            {
                if (Selector != null && _sharedMesh != null && CurrentMesh() == _mesh) AssignMesh(_sharedMesh);
                if (_mesh != null) DestroyMesh(_mesh);
            }
            ReleaseTriangles();
            _mode = Mode.Off;
            _mesh = null;
            _appliedMask = new uint[] { 0 };
            _unsupported = false;
        }

        private static void DestroyMesh(Mesh mesh)
        {
            if (Application.isPlaying) Object.Destroy(mesh);
            else Object.DestroyImmediate(mesh);
        }

        private void ReleaseTriangles()
        {
            _hiddenExtra?.Dispose();
            _hiddenExtra = null;
            if (_triangles == null) return;
            BasisMeshRegionShared.ReleaseTriangles(_data);
            _triangles = null;
            _extraMasks = null;
            _data = null;
        }

        /// Writes the applied mask into the mesh, or shows every triangle (showAll).
        private void Dispatch(Mesh mesh, bool showAll)
        {
            if (mesh == null || _triangles == null) return;
            var compute = BasisMeshRegionShared.Compute();
            var kernel = compute.FindKernel("Apply");

            // Words 1 and up of the mask go through a small buffer of our own (a buffer must be bound even when there are none).
            var extraWords = _data.MaskWords - 1;
            var hiddenExtraSize = Mathf.Max(1, extraWords);
            if (_hiddenExtra == null || _hiddenExtra.count != hiddenExtraSize)
            {
                _hiddenExtra?.Dispose();
                _hiddenExtra = new GraphicsBuffer(GraphicsBuffer.Target.Structured, hiddenExtraSize, sizeof(uint));
            }
            if (!showAll && extraWords > 0 && _appliedMask.Length == extraWords + 1) _hiddenExtra.SetData(_appliedMask, 1, 0, extraWords);

            using var indices = mesh.GetIndexBuffer();
            compute.SetBuffer(kernel, "Triangles", _triangles);
            compute.SetBuffer(kernel, "ExtraMasks", _extraMasks);
            compute.SetBuffer(kernel, "HiddenExtra", _hiddenExtra);
            compute.SetBuffer(kernel, "Indices", indices);
            compute.SetInt("TriangleCount", _data.triangles.Length);
            compute.SetInt("IndexCount", _indexCount);
            compute.SetInt("Is16Bit", _is16Bit ? 1 : 0);
            // showAll: word 0 is zero and the other words are not looked at, so nothing is hidden.
            compute.SetInt("HiddenMask", showAll ? 0 : unchecked((int)_appliedMask[0]));
            compute.SetInt("ExtraWords", showAll ? 0 : extraWords);
            compute.Dispatch(kernel, (_data.triangles.Length + 63) / 64, 1, 1);
        }
    }

    /// What all the components share: who uses which mesh, and the GPU copy of each data asset.
    public static class BasisMeshRegionShared
    {
        private class MeshUse
        {
            public readonly List<BasisMeshRegionState> users = new();
            public BasisMeshRegionState inPlaceOwner;
        }

        private class SharedTriangles
        {
            public GraphicsBuffer buffer;
            public GraphicsBuffer extraMasks;   // at least one element: a buffer must be bound even when the data has 32 regions or fewer
            public int references;
        }

        private static readonly Dictionary<Mesh, MeshUse> Uses = new();
        private static readonly Dictionary<BasisMeshRegionData, SharedTriangles> Triangles = new();
        /// The Addressables address of the compute shader (Basis Foundation Assets group).
        public const string ComputeAddress = "Packages/com.basis.framework/MeshRegions/Runtime/Shaders/BasisMeshRegions.compute";

        private static ComputeShader _compute;
        private static bool _computeSearched;

        public static void Reset()
        {
            foreach (var shared in Triangles.Values)
            {
                shared.buffer?.Dispose();
                shared.extraMasks?.Dispose();
            }
            Uses.Clear();
            Triangles.Clear();
            _compute = null;
            _computeSearched = false;
        }

        public static ComputeShader Compute()
        {
            if (!_computeSearched)
            {
                _computeSearched = true;
                if (SystemInfo.supportsComputeShaders) _compute = LoadCompute();
            }
            return _compute;
        }

        // Loaded once, on the first component that hides something. Synchronous: the regions apply in that same frame.
        private static ComputeShader LoadCompute()
        {
#if UNITY_EDITOR
            // Outside play mode, Addressables reads the last built content, which may be missing or old. The address is the asset path.
            if (!Application.isPlaying) return UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(ComputeAddress);
#endif
            return Addressables.LoadAssetAsync<ComputeShader>(ComputeAddress).WaitForCompletion();
        }

        public static void AddUser(Mesh mesh, BasisMeshRegionState user)
        {
            if (!Uses.TryGetValue(mesh, out var use)) Uses[mesh] = use = new MeshUse();
            if (use.users.Contains(user)) return;
            use.users.Add(user);

            // A second user: the one that changes the shared mesh in place cannot keep doing so, the others would see its cuts.
            if (use.users.Count > 1 && use.inPlaceOwner != null) use.inPlaceOwner.EvictFromSharedMesh();
        }

        public static void RemoveUser(Mesh mesh, BasisMeshRegionState user)
        {
            if (!Uses.TryGetValue(mesh, out var use)) return;
            use.users.Remove(user);
            if (use.users.Count == 0 && use.inPlaceOwner == null) Uses.Remove(mesh);
        }

        public static int UserCount(Mesh mesh) => Uses.TryGetValue(mesh, out var use) ? use.users.Count : 0;

        public static void SetInPlaceOwner(Mesh mesh, BasisMeshRegionState owner)
        {
            if (mesh == null) return;
            if (!Uses.TryGetValue(mesh, out var use))
            {
                if (owner == null) return;
                Uses[mesh] = use = new MeshUse();
            }
            use.inPlaceOwner = owner;
        }

        public static (GraphicsBuffer triangles, GraphicsBuffer extraMasks) AcquireTriangles(BasisMeshRegionData data)
        {
            if (!Triangles.TryGetValue(data, out var shared))
            {
                var extra = data.extraMasks ?? Array.Empty<uint>();
                shared = new SharedTriangles
                {
                    buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(1, data.triangles.Length), 5 * sizeof(uint)),
                    extraMasks = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(1, extra.Length), sizeof(uint)),
                };
                shared.buffer.SetData(data.triangles);
                if (extra.Length > 0) shared.extraMasks.SetData(extra);
                Triangles[data] = shared;
            }
            shared.references++;
            return (shared.buffer, shared.extraMasks);
        }

        public static void ReleaseTriangles(BasisMeshRegionData data)
        {
            if (data == null || !Triangles.TryGetValue(data, out var shared)) return;
            if (--shared.references > 0) return;
            shared.buffer.Dispose();
            shared.extraMasks.Dispose();
            Triangles.Remove(data);
        }
    }
}
