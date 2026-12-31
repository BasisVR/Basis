using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Basis.BasisUI.Styling;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Drivers;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>
    /// Draws every remote nameplate as one panel mesh plus one text mesh per font atlas, so the whole
    /// lobby's name labels cost ~2 draw calls instead of ~2 per player.
    ///
    /// A plate keeps one slot from <see cref="Acquire"/> to <see cref="Release"/>, and everything about it
    /// is found by that slot: its <see cref="BasisNamePlateState"/>, written when something changes, and the
    /// look and matrix a pair of Burst jobs make of it each frame. The meshes hold no positions in the world
    /// and no colours. The panel mesh is one quad for every plate, drawn back to front in the
    /// order the job leaves in the matrix buffer; the text meshes hold plate-local glyphs and their slot, and
    /// are merged again only when a name was baked or a plate went away.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisGlobalNamePlateRenderer
    {
        private const float NoCullExtent = 100000f;
        private const int FirstCapacity = 32;

        // Below this vertex count the text-merge job runs inline (still Burst-compiled via .Run) —
        // scheduling overhead would dominate the trivial work for tiny rebuilds.
        private const int ParallelVertexThreshold = 2048;

        private static readonly int PlateMatricesId = Shader.PropertyToID("_PlateMatrices");
        private static readonly int PlateLooksId = Shader.PropertyToID("_PlateLooks");
        private static Shader textShader;

        private static GameObject root;
        private static int layer = 5;
        private static Material panelMaterial;
        private static bool initialized;
        private static bool dirty;

        // ---- Per-frame visibility culling ----
        /// <summary>Cull plates behind the viewer (and far off to the sides).</summary>
        public static bool CullBehind = true;
        /// <summary>dot(camForward, dirToPlate) below this is culled (-0.25 ≈ 105° off-forward).</summary>
        public static float BehindDotThreshold = -0.25f;
        /// <summary>Cull plates the viewer can't see through walls (linecast on <see cref="OcclusionMask"/>).</summary>
        public static bool CullOccluded = true;
        /// <summary>Environment layers for through-wall occlusion. Empty (0) disables it — set to your world/scenery layers.</summary>
        public static LayerMask OcclusionMask;

        // Topology rebuilds are coalesced during join storms so they run at most once per this many frames
        // while plates are streaming in. A lone join after an idle gap still rebuilds immediately.
        public static int RebuildMinFrameGap = 4;
        private static int lastRebuildFrame = -1000;

        // ---- Slots ----
        private static BasisRemoteNamePlate[] slots = Array.Empty<BasisRemoteNamePlate>();
        private static readonly Stack<int> freeSlots = new(FirstCapacity);
        // The text meshes can still hold a released slot's name, so it is not given out before they are merged again.
        private static readonly List<int> releasedSlots = new(FirstCapacity);
        private static int slotCount;

        [NoAutoStaticsCleanup] private static NativeArray<BasisNamePlateState> states;
        [NoAutoStaticsCleanup] private static NativeArray<byte> gates;
        [NoAutoStaticsCleanup] private static NativeArray<int> playerIds;

        // What the frame's jobs work on. States are copied, so a plate can change while they run.
        [NoAutoStaticsCleanup] private static NativeArray<BasisNamePlateState> frameStates;
        [NoAutoStaticsCleanup] private static NativeArray<BasisNamePlateMotion> motions;
        [NoAutoStaticsCleanup] private static NativeArray<BasisNamePlateLook> looks;
        [NoAutoStaticsCleanup] private static NativeArray<byte> present;
        [NoAutoStaticsCleanup] private static NativeArray<float3> bottoms;
        [NoAutoStaticsCleanup] private static NativeArray<float4x4> matrices;
        [NoAutoStaticsCleanup] private static NativeArray<PlateDepth> order;
        // The same plates turned to another camera, filled only while that camera asks for them.
        [NoAutoStaticsCleanup] private static NativeArray<float4x4> viewMatrices;
        [NoAutoStaticsCleanup] private static NativeArray<RaycastCommand> occlusionCommands;
        [NoAutoStaticsCleanup] private static NativeArray<RaycastHit> occlusionHits;
        private static int[] occlusionSlots;

        [NoAutoStaticsCleanup] private static GraphicsBuffer matrixBuffer;
        [NoAutoStaticsCleanup] private static GraphicsBuffer lookBuffer;
        [NoAutoStaticsCleanup] private static GraphicsBuffer viewMatrixBuffer;
        private static bool viewBound;

        private static Layer panel;
        private static readonly Dictionary<Material, Layer> textLayers = new();
        private static readonly List<Layer> textLayerList = new();
        // Font atlas -> our material for it (forked shader, same props/keywords). By atlas, because TMP destroys
        // a fallback font's material as soon as the baker has moved on to a name without that font.
        private static readonly Dictionary<Texture, Material> textMaterials = new();

        // Text merge scratch: per-source-mesh write offsets + slot, filled on the main thread and read by MergeTextJob.
        private static readonly List<Mesh> srcMeshList = new(64);
        [NoAutoStaticsCleanup] private static NativeArray<TextVertex> textScratch;
        [NoAutoStaticsCleanup] private static NativeArray<uint> indexScratch;
        [NoAutoStaticsCleanup] private static NativeArray<int> textVOff;
        [NoAutoStaticsCleanup] private static NativeArray<int> textIOff;
        [NoAutoStaticsCleanup] private static NativeArray<int> textPlateId;
        [NoAutoStaticsCleanup] private static readonly VertexAttributeDescriptor[] TextLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 2),
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct TextVertex
        {
            public float3 Pos;
            public float3 Normal;
            public float4 Color;
            public float4 Uv0;
            public float2 Uv2;
        }

        private struct PlateDepth : IComparable<PlateDepth>
        {
            public float Distance;
            public int Slot;
            /// <summary>Farthest first.</summary>
            public readonly int CompareTo(PlateDepth other) => other.Distance.CompareTo(Distance);
        }

        private sealed class Layer
        {
            public MeshRenderer Renderer;
            public Mesh Mesh;
            public int VertexCount;
            public readonly List<Mesh> Sources = new(64);
            public readonly List<int> Slots = new(64);
        }

        private const MeshUpdateFlags FastUpdate = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public static bool IsInitialized => initialized;

        // The frame's jobs, completed and published by FinishFrame at before-render — or joined early by
        // JoinJobs when something needs the arrays they work on first.
        private static JobHandle pendingJobs;
        private static bool jobsPending;
        private static bool publishPending;

        public static bool EnsureInitialized(Material panelMat, int plateLayer)
        {
            panelMaterial = panelMat;
            layer = plateLayer;
            if (initialized)
            {
                panel.Renderer.sharedMaterial = panelMaterial;
                BindMatrices(matrixBuffer);
                return true;
            }

            textShader = Shader.Find(BasisNamePlateDepthMaterials.TextShaderName);
            if (textShader == null)
            {
                return false;
            }

            // Standalone world-identity root: the plate matrices are world poses, so root needs no transform.
            root = new GameObject("BasisGlobalNamePlates");
            Object.DontDestroyOnLoad(root);
            root.layer = layer;

            panel = NewLayer("Panels", panelMaterial);
            initialized = true;
            EnsureCapacity(FirstCapacity);
            return true;
        }

        /// <summary>Gives a plate its place in the shared meshes. Its name joins them at the next merge.</summary>
        internal static void Acquire(BasisRemoteNamePlate plate)
        {
            if (!initialized || plate.Slot >= 0)
            {
                return;
            }
            if (!freeSlots.TryPop(out int slot))
            {
                slot = slotCount;
                EnsureCapacity(slot + 1);
                slotCount++;
                panel.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, slotCount * BasisNamePlateQuads.IndicesPerPlate), FastUpdate);
            }
            slots[slot] = plate;
            plate.Slot = slot;
            playerIds[slot] = -1;
            Push(plate);
        }

        internal static void Release(BasisRemoteNamePlate plate)
        {
            int slot = plate.Slot;
            plate.Slot = -1;
            plate.InSharedText = false;
            if ((uint)slot >= (uint)slotCount || !ReferenceEquals(slots[slot], plate))
            {
                return;
            }
            slots[slot] = null;
            gates[slot] = 0;
            releasedSlots.Add(slot);
            dirty = true;
        }

        /// <summary>Takes over what a plate is to show. Call whenever any of it changes.</summary>
        internal static void Push(BasisRemoteNamePlate plate)
        {
            int slot = plate.Slot;
            if ((uint)slot >= (uint)slotCount || !ReferenceEquals(slots[slot], plate))
            {
                return;
            }
            gates[slot] = plate.InSharedText && plate.RenderActive && !plate.NameHidden ? (byte)1 : (byte)0;
            states[slot] = plate.State;
        }

        /// <summary>Flags the merged text for a rebuild next frame (a name was baked).</summary>
        public static void MarkDirty() => dirty = true;

        private static void JoinJobs()
        {
            if (!jobsPending)
            {
                return;
            }
            jobsPending = false;
            pendingJobs.Complete();
            pendingJobs = default;
        }

        /// <summary>
        /// Completes the frame's jobs and uploads what they made. Called from before-render, so the jobs
        /// overlap the tail of LateUpdate and Unity's internal post-late work — and the buffer uploads land
        /// here instead of inside the NamePlate.Complete marker.
        /// </summary>
        public static void FinishFrame()
        {
            BasisNamePlateViews.End();
            if (!publishPending) return;
            using var _scope = BasisNamePlateMarkers.Finish.Auto();
            publishPending = false;
            JoinJobs();
            matrixBuffer.SetData(matrices.Reinterpret<float4>(UnsafeUtility.SizeOf<float4x4>()), 0, 0, slotCount * 4);
            lookBuffer.SetData(looks.Reinterpret<float4>(UnsafeUtility.SizeOf<BasisNamePlateLook>()), 0, 0, slotCount * 3);
            SetLayerEnabled(panel, true);
            for (int i = 0; i < textLayerList.Count; i++)
            {
                SetLayerEnabled(textLayerList[i], textLayerList[i].VertexCount > 0);
            }
        }

        /// <summary>
        /// Merges the text again if the plate set changed, then starts the frame's jobs. Call once per frame
        /// after the bone system is done and the plates' states are final.
        /// </summary>
        public static void Rebuild(double now, float deltaTime)
        {
            if (!initialized || panelMaterial == null) return;
            using var _scope = BasisNamePlateMarkers.Rebuild.Auto();

            // Normally a no-op (FinishFrame ran at before-render); catches a frame where before-render never fired.
            JoinJobs();
            publishPending = false;

            if (dirty && Time.frameCount - lastRebuildFrame >= RebuildMinFrameGap)
            {
                RebuildText();
                dirty = false;
                lastRebuildFrame = Time.frameCount;
            }

            if (slotCount == releasedSlots.Count + freeSlots.Count)
            {
                SetLayerEnabled(panel, false);
                for (int i = 0; i < textLayerList.Count; i++) SetLayerEnabled(textLayerList[i], false);
                return;
            }
            ScheduleFrame(now, deltaTime);
        }

        private static void RebuildText()
        {
            using var _scope = BasisNamePlateMarkers.Topology.Auto();
            for (int i = 0; i < textLayerList.Count; i++)
            {
                textLayerList[i].Sources.Clear();
                textLayerList[i].Slots.Clear();
            }
            for (int slot = 0; slot < slotCount; slot++)
            {
                BasisRemoteNamePlate plate = slots[slot];
                if (plate == null || plate.TextMeshes == null)
                {
                    continue;
                }
                for (int k = 0; k < plate.TextMeshes.Length; k++)
                {
                    if (plate.TextMeshes[k] == null || plate.TextMaterials[k] == null) continue;
                    Layer textLayer = GetTextLayer(plate.TextMaterials[k]);
                    textLayer.Sources.Add(plate.TextMeshes[k]);
                    textLayer.Slots.Add(slot);
                }
                BasisRemotePlayer player = plate.BasisRemotePlayer;
                playerIds[slot] = player != null && player.NetworkReceiver != null ? player.NetworkReceiver.playerId : -1;
                plate.InSharedText = true;
                Push(plate);
            }
            for (int i = 0; i < textLayerList.Count; i++)
            {
                MergeText(textLayerList[i]);
            }
            for (int i = 0; i < releasedSlots.Count; i++)
            {
                freeSlots.Push(releasedSlots[i]);
            }
            releasedSlots.Clear();
        }

        /// <summary>
        /// Merges a text layer's meshes by hand into reused buffers: the TMP SDF channels (position + normal +
        /// color + 4-component UV0) plus the plate's slot in UV2. The forked TMP shader ignores TEXCOORD1, so
        /// it's omitted. Reads via MeshData typed getters so channel formats convert safely.
        /// </summary>
        private static void MergeText(Layer l)
        {
            int n = l.Sources.Count;
            l.VertexCount = 0;
            if (n == 0)
            {
                SetLayerEnabled(l, false);
                return;
            }
            srcMeshList.Clear();
            for (int i = 0; i < n; i++) srcMeshList.Add(l.Sources[i]);

            using Mesh.MeshDataArray mda = Mesh.AcquireReadOnlyMeshData(srcMeshList);

            EnsureScratch(ref textVOff, n);
            EnsureScratch(ref textIOff, n);
            EnsureScratch(ref textPlateId, n);

            int totalV = 0, totalI = 0;
            for (int i = 0; i < n; i++)
            {
                textVOff[i] = totalV;
                textIOff[i] = totalI;
                textPlateId[i] = l.Slots[i];
                totalV += mda[i].vertexCount;
                totalI += mda[i].GetSubMesh(0).indexCount;
            }

            l.VertexCount = totalV;
            if (totalV == 0)
            {
                SetLayerEnabled(l, false);
                return;
            }

            EnsureScratch(ref textScratch, totalV);
            EnsureScratch(ref indexScratch, totalI);

            // Each plate's channel reads (the per-mesh MeshData getters) + interleave run in Burst on a
            // worker, writing into the plate's own disjoint slice of the merged buffers (offsets above).
            var job = new MergeTextJob
            {
                Src = mda,
                VOff = textVOff,
                IOff = textIOff,
                PlateId = textPlateId,
                OutVerts = textScratch,
                OutIdx = indexScratch
            };
            if (totalV >= ParallelVertexThreshold) job.Schedule(n, 16).Complete();
            else job.Run(n);

            l.Mesh.Clear();
            l.Mesh.SetVertexBufferParams(totalV, TextLayout);
            l.Mesh.SetVertexBufferData(textScratch, 0, 0, totalV);
            l.Mesh.SetIndexBufferParams(totalI, IndexFormat.UInt32);
            l.Mesh.SetIndexBufferData(indexScratch, 0, 0, totalI);
            l.Mesh.subMeshCount = 1;
            l.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, totalI), MeshUpdateFlags.DontRecalculateBounds);
            l.Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * NoCullExtent);
        }

        private static void EnsureScratch<T>(ref NativeArray<T> a, int n) where T : struct
        {
            if (a.IsCreated && a.Length >= n) return;
            if (a.IsCreated) a.Dispose();
            a = new NativeArray<T>(Mathf.Max(64, Mathf.NextPowerOfTwo(n)), Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        private static void ScheduleFrame(double now, float deltaTime)
        {
            BasisNamePlateDistance distance = BasisNamePlateDistance.Current();
            bool hasCamera = BasisLocalCameraDriver.CameraInstance != null;
            Vector3 position = hasCamera ? BasisLocalCameraDriver.Position : Vector3.zero;
            Vector3 forward = hasCamera ? BasisLocalCameraDriver.Forward().normalized : Vector3.forward;

            if (!GatherFromBoneSystem())
            {
                GatherFromTransforms();
            }
            if (hasCamera && CullOccluded && OcclusionMask.value != 0)
            {
                HideOccluded(position, forward);
            }

            NativeArray<BasisNamePlateState>.Copy(states, frameStates, slotCount);
            JobHandle animated = new AnimateJob
            {
                States = frameStates,
                Present = present,
                Motions = motions,
                Looks = looks,
                Now = now,
                DeltaTime = deltaTime,
                ReducedMotion = UiLook.ReducedMotion,
            }.Schedule(slotCount, 64);
            pendingJobs = PlaceFor(matrices, distance, position, forward, hasCamera && CullBehind).Schedule(animated);
            jobsPending = true;
            publishPending = true;
            JobHandle.ScheduleBatchedJobs();
        }

        private static PlaceJob PlaceFor(NativeArray<float4x4> output, BasisNamePlateDistance distance, Vector3 position, Vector3 forward, bool cullBehind)
        {
            return new PlaceJob
            {
                Count = slotCount,
                Present = present,
                Bottoms = bottoms,
                States = frameStates,
                Looks = looks,
                Order = order,
                Matrices = output,
                Distance = distance,
                Viewer = position,
                Forward = forward,
                BehindDot = BehindDotThreshold,
                CullBehind = cullBehind,
            };
        }

        /// <summary>
        /// Takes every plate's place from RemoteBoneJobSystem's already-computed pose, without touching a
        /// plate object or transform. Copied out, so the scheduled jobs never read the bone system's own
        /// array while they stay in flight until before-render. False when the bone system isn't ready.
        /// </summary>
        private static unsafe bool GatherFromBoneSystem()
        {
            NativeArray<RemoteFrameOutput> frames = RemoteBoneJobSystem.GetRemoteFrameArray();
            int[] indexMap = RemoteBoneJobSystem.GetSOutIndexMap();
            if (!frames.IsCreated || indexMap == null) return false;

            fixed (int* mapPtr = indexMap)
            {
                GatherKernel.Gather(slotCount, (byte*)gates.GetUnsafeReadOnlyPtr(), (int*)playerIds.GetUnsafeReadOnlyPtr(), mapPtr, indexMap.Length,
                    (RemoteFrameOutput*)frames.GetUnsafeReadOnlyPtr(), frames.Length, (byte*)present.GetUnsafePtr(), (float3*)bottoms.GetUnsafePtr());
            }
            return true;
        }

        private static void GatherFromTransforms()
        {
            for (int slot = 0; slot < slotCount; slot++)
            {
                BasisRemoteNamePlate plate = slots[slot];
                bool shown = gates[slot] != 0 && plate != null && plate.Self != null;
                present[slot] = shown ? (byte)1 : (byte)0;
                if (shown)
                {
                    bottoms[slot] = plate.Self.position - new Vector3(0f, BasisNamePlateAnchorMath.PanelHalfHeightUnits * plate.Self.localScale.y, 0f);
                }
            }
        }

        private static void HideOccluded(Vector3 position, Vector3 forward)
        {
            QueryParameters query = new QueryParameters(OcclusionMask, false, QueryTriggerInteraction.Ignore, Physics.queriesHitBackfaces);
            int count = 0;
            for (int slot = 0; slot < slotCount; slot++)
            {
                if (present[slot] == 0) continue;
                Vector3 toPlate = (Vector3)bottoms[slot] - position;
                float distance = toPlate.magnitude;
                // The place job drops these anyway, so they are not worth a query.
                if (distance <= 0f || (CullBehind && Vector3.Dot(forward, toPlate) < BehindDotThreshold * distance)) continue;
                occlusionCommands[count] = new RaycastCommand(position, toPlate / distance, query, distance);
                occlusionSlots[count++] = slot;
            }
            if (count == 0) return;
            RaycastCommand.ScheduleBatch(occlusionCommands.GetSubArray(0, count), occlusionHits.GetSubArray(0, count), 4).Complete();
            for (int i = 0; i < count; i++)
            {
                if (occlusionHits[i].colliderEntityId.IsValid()) present[occlusionSlots[i]] = 0;
            }
        }

        private static void EnsureCapacity(int needed)
        {
            if (slots.Length >= needed) return;
            JoinJobs();
            publishPending = false;

            int capacity = Mathf.NextPowerOfTwo(Mathf.Max(FirstCapacity, needed));
            Array.Resize(ref slots, capacity);
            occlusionSlots = new int[capacity];
            Grow(ref states, capacity);
            Grow(ref gates, capacity);
            Grow(ref playerIds, capacity);
            Grow(ref frameStates, capacity);
            Grow(ref motions, capacity);
            Grow(ref looks, capacity);
            Grow(ref present, capacity);
            Grow(ref bottoms, capacity);
            Grow(ref matrices, capacity);
            Grow(ref viewMatrices, capacity);
            Grow(ref order, capacity);
            Grow(ref occlusionCommands, capacity);
            Grow(ref occlusionHits, capacity);

            BasisNamePlateQuads.Fill(panel.Mesh, capacity);
            panel.Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * NoCullExtent);
            panel.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, slotCount * BasisNamePlateQuads.IndicesPerPlate), FastUpdate);

            matrixBuffer?.Dispose();
            lookBuffer?.Dispose();
            viewMatrixBuffer?.Dispose();
            viewMatrixBuffer = null;
            int stride = UnsafeUtility.SizeOf<float4>();
            matrixBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity * 4, stride);
            lookBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity * 3, stride);
            // The renderers can stay on until the next upload, and nothing may be drawn from an empty buffer.
            SetLayerEnabled(panel, false);
            for (int i = 0; i < textLayerList.Count; i++) SetLayerEnabled(textLayerList[i], false);
            BindMatrices(matrixBuffer);
        }

        private static void Grow<T>(ref NativeArray<T> array, int capacity) where T : struct
        {
            NativeArray<T> grown = new NativeArray<T>(capacity, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            if (array.IsCreated)
            {
                NativeArray<T>.Copy(array, grown, array.Length);
                array.Dispose();
            }
            array = grown;
        }

        /// <summary>
        /// Turns the plates to another camera until <see cref="EndView"/>, at the size and order they
        /// have from there. Reuses the frame's looks and places, so it is one small job and one upload.
        /// </summary>
        internal static void BeginView(Vector3 position, Vector3 forward)
        {
            if (!initialized || slotCount == 0)
            {
                return;
            }
            JoinJobs();
            viewMatrixBuffer ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, matrixBuffer.count, UnsafeUtility.SizeOf<float4>());
            PlaceFor(viewMatrices, BasisNamePlateDistance.Current(), position, forward, CullBehind).Run();
            viewMatrixBuffer.SetData(viewMatrices.Reinterpret<float4>(UnsafeUtility.SizeOf<float4x4>()), 0, 0, slotCount * 4);
            BindMatrices(viewMatrixBuffer);
            viewBound = true;
        }

        internal static void EndView()
        {
            if (!viewBound) return;
            viewBound = false;
            BindMatrices(matrixBuffer);
        }

        private static void BindMatrices(GraphicsBuffer buffer)
        {
            if (panelMaterial != null)
            {
                panelMaterial.SetBuffer(PlateMatricesId, buffer);
                panelMaterial.SetBuffer(PlateLooksId, lookBuffer);
            }
            foreach (Material material in textMaterials.Values)
            {
                if (material != null) material.SetBuffer(PlateMatricesId, buffer);
            }
        }

        /// <summary>The material that draws a baked name's glyphs here, to be kept in place of TMP's own.</summary>
        internal static Material TextMaterial(Material tmpMat)
        {
            Texture atlas = tmpMat.mainTexture;
            if (textMaterials.TryGetValue(atlas, out Material existing) && existing != null) return existing;

            Material material = new Material(tmpMat) { name = tmpMat.name + " (NamePlate)" };
            material.shader = textShader;
            material.SetBuffer(PlateMatricesId, matrixBuffer);
            textMaterials[atlas] = material;
            return material;
        }

        private static Layer GetTextLayer(Material material)
        {
            if (textLayers.TryGetValue(material, out Layer existing)) return existing;

            // Keep the panel just below the text so text paints on top within the transparent queue.
            if (panelMaterial.renderQueue >= material.renderQueue)
                panelMaterial.renderQueue = material.renderQueue - 1;

            Layer l = NewLayer("Text", material);
            textLayers.Add(material, l);
            textLayerList.Add(l);
            return l;
        }

        private static Layer NewLayer(string name, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.layer = layer;

            var mesh = new Mesh { name = "Global" + name + "Mesh", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            mr.enabled = false;
            BasisNamePlateViews.Register(mr, null, false);

            return new Layer { Renderer = mr, Mesh = mesh };
        }

        private static void SetLayerEnabled(Layer l, bool on)
        {
            if (l.Renderer != null && l.Renderer.enabled != on) l.Renderer.enabled = on;
        }

        public static void Dispose()
        {
            if (!initialized) return;

            // The buffers below are freed while the frame's jobs may still read them.
            JoinJobs();
            publishPending = false;

            if (panel.Mesh != null) Object.Destroy(panel.Mesh);
            foreach (Layer l in textLayerList)
            {
                if (l.Mesh != null) Object.Destroy(l.Mesh);
            }
            if (root != null) Object.Destroy(root);

            if (states.IsCreated) states.Dispose();
            if (gates.IsCreated) gates.Dispose();
            if (playerIds.IsCreated) playerIds.Dispose();
            if (frameStates.IsCreated) frameStates.Dispose();
            if (motions.IsCreated) motions.Dispose();
            if (looks.IsCreated) looks.Dispose();
            if (present.IsCreated) present.Dispose();
            if (bottoms.IsCreated) bottoms.Dispose();
            if (matrices.IsCreated) matrices.Dispose();
            if (viewMatrices.IsCreated) viewMatrices.Dispose();
            if (order.IsCreated) order.Dispose();
            if (occlusionCommands.IsCreated) occlusionCommands.Dispose();
            if (occlusionHits.IsCreated) occlusionHits.Dispose();
            if (textScratch.IsCreated) textScratch.Dispose();
            if (indexScratch.IsCreated) indexScratch.Dispose();
            if (textVOff.IsCreated) textVOff.Dispose();
            if (textIOff.IsCreated) textIOff.Dispose();
            if (textPlateId.IsCreated) textPlateId.Dispose();
            srcMeshList.Clear();

            for (int slot = 0; slot < slotCount; slot++)
            {
                if (slots[slot] == null) continue;
                slots[slot].Slot = -1;
                slots[slot].InSharedText = false;
            }
            slots = Array.Empty<BasisRemoteNamePlate>();
            slotCount = 0;
            freeSlots.Clear();
            releasedSlots.Clear();

            matrixBuffer?.Dispose();
            matrixBuffer = null;
            lookBuffer?.Dispose();
            lookBuffer = null;
            viewMatrixBuffer?.Dispose();
            viewMatrixBuffer = null;
            viewBound = false;

            foreach (Material m in textMaterials.Values)
                if (m != null) Object.Destroy(m);
            textMaterials.Clear();

            panel = null;
            textLayers.Clear();
            textLayerList.Clear();
            panelMaterial = null;
            initialized = false;
            dirty = false;
        }

        /// <summary>
        /// Resolves each plate's place in the bone system's output, as a synchronous Burst call over the native
        /// arrays instead of a managed walk of every plate object.
        /// </summary>
        [BurstCompile]
        private static unsafe class GatherKernel
        {
            [BurstCompile]
            public static void Gather(int count, byte* gates, int* playerIds, int* indexMap, int mapLength,
                RemoteFrameOutput* frames, int frameCount, byte* present, float3* bottoms)
            {
                for (int slot = 0; slot < count; slot++)
                {
                    int player = playerIds[slot];
                    int frame = gates[slot] != 0 && (uint)player < (uint)mapLength ? indexMap[player] : -1;
                    bool shown = (uint)frame < (uint)frameCount;
                    present[slot] = shown ? (byte)1 : (byte)0;
                    if (!shown) continue;
                    RemoteFrameOutput* f = frames + frame;
                    bottoms[slot] = new float3(f->pos_Hips.x, f->pos_Hips.y + f->NamePlateHeightAboveHips, f->pos_Hips.z);
                }
            }
        }

        [BurstCompile]
        private struct AnimateJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<BasisNamePlateState> States;
            [ReadOnly] public NativeArray<byte> Present;
            public NativeArray<BasisNamePlateMotion> Motions;
            public NativeArray<BasisNamePlateLook> Looks;
            public double Now;
            public float DeltaTime;
            public bool ReducedMotion;

            public void Execute(int slot)
            {
                if (Present[slot] == 0) return;
                BasisNamePlateMotion motion = Motions[slot];
                BasisNamePlateLook look = default;
                motion.Advance(States[slot], Now, DeltaTime, ReducedMotion, ref look);
                Motions[slot] = motion;
                Looks[slot] = look;
            }
        }

        /// <summary>
        /// Places every plate for one viewer: turned to them (yaw only, as <c>MappedNameplateApplyJob</c> does),
        /// sized by distance, and sorted farthest first. The matrices' last row is free, and carries what the
        /// shaders need besides: opacity, and the slot to draw at this turn.
        /// </summary>
        [BurstCompile]
        private struct PlaceJob : IJob
        {
            public int Count;
            [ReadOnly] public NativeArray<byte> Present;
            [ReadOnly] public NativeArray<float3> Bottoms;
            [ReadOnly] public NativeArray<BasisNamePlateState> States;
            [ReadOnly] public NativeArray<BasisNamePlateLook> Looks;
            public NativeArray<PlateDepth> Order;
            public NativeArray<float4x4> Matrices;
            public BasisNamePlateDistance Distance;
            public float3 Viewer;
            public float3 Forward;
            public float BehindDot;
            public bool CullBehind;

            public void Execute()
            {
                int shown = 0;
                for (int slot = 0; slot < Count; slot++)
                {
                    float4x4 matrix = default;
                    if (Present[slot] != 0)
                    {
                        float3 position = Distance.Place(Bottoms[slot], Viewer, out float scale, out float distance);
                        BasisNamePlateLook look = Looks[slot];
                        float opacity = Distance.OpacityAt(distance, math.max(look.Name.w, States[slot].Chatting));
                        bool behind = CullBehind && math.dot(Forward, position - Viewer) < BehindDot * distance;
                        if (opacity > 0.004f && !behind)
                        {
                            matrix = float4x4.TRS(position, quaternion.RotateY(BasisNamePlateDistance.Yaw(position, Viewer)), scale);
                            matrix.c0.w = opacity;
                            Order[shown++] = new PlateDepth { Distance = distance, Slot = slot };
                        }
                    }
                    matrix.c2.w = -1f;
                    Matrices[slot] = matrix;
                }

                NativeArray<PlateDepth> drawn = Order.GetSubArray(0, shown);
                drawn.Sort();
                for (int turn = 0; turn < shown; turn++)
                {
                    float4x4 matrix = Matrices[turn];
                    matrix.c2.w = drawn[turn].Slot;
                    Matrices[turn] = matrix;
                }
            }
        }

        /// <summary>
        /// Reads each source text mesh's channels (position/normal/color/UV0) via the MeshData typed
        /// getters and writes the interleaved <see cref="TextVertex"/> plus offset indices into the
        /// merged buffers at the plate's precomputed slice. Burst across worker threads replaces the
        /// single-threaded per-mesh read + interleave that dominated the topology rebuild.
        /// </summary>
        [BurstCompile]
        private struct MergeTextJob : IJobParallelFor
        {
            [ReadOnly] public Mesh.MeshDataArray Src;
            [ReadOnly] public NativeArray<int> VOff;
            [ReadOnly] public NativeArray<int> IOff;
            [ReadOnly] public NativeArray<int> PlateId;
            [NativeDisableParallelForRestriction] public NativeArray<TextVertex> OutVerts;
            [NativeDisableParallelForRestriction] public NativeArray<uint> OutIdx;

            public void Execute(int i)
            {
                Mesh.MeshData md = Src[i];
                int vc = md.vertexCount;
                int vo = VOff[i];

                var pos = new NativeArray<Vector3>(vc, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                var uv0 = new NativeArray<Vector4>(vc, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                md.GetVertices(pos);
                md.GetUVs(0, uv0);

                var nrm = new NativeArray<Vector3>(vc, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                if (md.HasVertexAttribute(VertexAttribute.Normal)) md.GetNormals(nrm);
                else for (int j = 0; j < vc; j++) nrm[j] = new Vector3(0f, 0f, -1f);

                var col = new NativeArray<Color>(vc, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                if (md.HasVertexAttribute(VertexAttribute.Color)) md.GetColors(col);
                else for (int j = 0; j < vc; j++) col[j] = new Color(1f, 1f, 1f, 1f);

                NativeArray<float3> pp = pos.Reinterpret<float3>();
                NativeArray<float3> np = nrm.Reinterpret<float3>();
                NativeArray<float4> cp = col.Reinterpret<float4>();   // Color is r,g,b,a floats == float4
                NativeArray<float4> u0 = uv0.Reinterpret<float4>();

                float2 uv2 = new float2(PlateId[i], 0f);
                for (int j = 0; j < vc; j++)
                {
                    OutVerts[vo + j] = new TextVertex
                    {
                        Pos = pp[j],
                        Normal = np[j],
                        Color = cp[j],
                        Uv0 = u0[j],
                        Uv2 = uv2
                    };
                }

                int ic = md.GetSubMesh(0).indexCount;
                int io = IOff[i];
                var idx = new NativeArray<int>(ic, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                md.GetIndices(idx, 0);
                for (int k = 0; k < ic; k++) OutIdx[io + k] = (uint)(idx[k] + vo);

                pos.Dispose();
                uv0.Dispose();
                nrm.Dispose();
                col.Dispose();
                idx.Dispose();
            }
        }
    }
}
