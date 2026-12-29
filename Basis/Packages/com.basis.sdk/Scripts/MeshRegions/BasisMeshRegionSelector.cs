using System;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.MeshRegions
{
    /// Named regions of a renderer's mesh that can be hidden at run time, in every Mesh LOD level. Put it on the GameObject of the SkinnedMeshRenderer
    /// or MeshFilter, with the baked <see cref="BasisMeshRegionData"/> of that mesh.
    ///
    /// This component only holds data: which regions are visible (<see cref="regionVisible"/>). Whatever drives it (for example a Vixxy property
    /// of the MeshRegion variant, through BasisLayeredControl) writes that array. The mesh regions system (com.basis.framework, MeshRegions,
    /// BasisMeshRegionSystem) does the work: once per frame, it rewrites the mesh's own GPU index buffer with a compute shader, so that the
    /// triangles of a hidden region get the indices (0,0,0), and get their original indices back when shown. Vertices, bones and blend shapes are
    /// never touched, and nothing is done until the first region is hidden.
    ///
    /// Allowed on avatars through the Content Police (AvatarContentPoliceSelector.asset).
    [DisallowMultipleComponent]
    public class BasisMeshRegionSelector : MonoBehaviour
    {
        /// Raised when a component is enabled (true) or disabled (false), so that the mesh regions system can track it: this assembly cannot
        /// reference that system. The system subscribes before any scene loads.
        public static event Action<BasisMeshRegionSelector, bool> EnabledStateChanged;

        public BasisMeshRegionData data;

        /// One entry per region of <see cref="data"/>, true when the region is shown. Do not resize it: it is written by BasisLayeredControl,
        /// as the field "regionVisible" followed by an index. <see cref="EnsureState"/> makes it match the data.
        public bool[] regionVisible = Array.Empty<bool>();

        public int IndexOfRegion(string regionName) => data != null ? data.IndexOfRegion(regionName) : -1;

        /// Makes regionVisible match the regions of the data (new regions are shown). Safe to call at any time.
        public void EnsureState()
        {
            var count = data != null && data.regionNames != null ? data.regionNames.Length : 0;
            if (regionVisible != null && regionVisible.Length == count) return;

            var previous = regionVisible;
            regionVisible = new bool[count];
            for (var i = 0; i < count; i++) regionVisible[i] = previous == null || i >= previous.Length || previous[i];
        }

        /// The mask of the hidden regions, as many 32-bit words as needed: bit n of word w is set when region 32 * w + n is not visible.
        public static uint[] HiddenMaskOf(bool[] visible)
        {
            var words = new uint[BasisMeshRegionData.WordsFor(visible != null ? visible.Length : 0)];
            HiddenMaskOf(visible, words);
            return words;
        }

        /// Fills the given words (no allocation); regions past the end of the words are ignored.
        public static void HiddenMaskOf(bool[] visible, uint[] words)
        {
            Array.Clear(words, 0, words.Length);
            if (visible == null) return;
            var count = Mathf.Min(visible.Length, words.Length * 32);
            for (var i = 0; i < count; i++)
            {
                if (!visible[i]) words[i >> 5] |= 1u << (i & 31);
            }
        }

        private void Awake() => EnsureState();

        private void OnEnable()
        {
            EnsureState();
            EnabledStateChanged?.Invoke(this, true);
        }

        private void OnDisable() => EnabledStateChanged?.Invoke(this, false);
    }
}
