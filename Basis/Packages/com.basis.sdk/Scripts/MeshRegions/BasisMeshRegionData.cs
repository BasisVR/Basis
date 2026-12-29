using System;
using UnityEngine;

namespace Basis.Scripts.BasisSdk.MeshRegions
{
    /// The baked part of <see cref="BasisMeshRegionSelector"/>: the names of the regions of one mesh, and every triangle that belongs to at least one
    /// region, in every Mesh LOD level. It is an asset (not arrays on the component) so that the avatars that are instantiated from the same
    /// prefab share it, instead of each getting a copy of the arrays.
    /// A triangle is identified by its number in the mesh's whole index buffer (all LODs and submeshes, triangle lists), with its original indices.
    ///
    /// Any number of regions: the regions of a triangle are a bit set of <see cref="MaskWords"/> 32-bit words. The first word (regions 0 to 31)
    /// is <see cref="Triangle.mask"/>; the other words are in <see cref="extraMasks"/>. With 32 regions or fewer, extraMasks is empty and the data
    /// is exactly what it was before extraMasks existed.
    public class BasisMeshRegionData : ScriptableObject
    {
        /// Limited by the number of thread groups of one dispatch (65535 groups of 64).
        public const int MaxTriangles = 4_000_000;

        [Serializable]
        public struct Triangle
        {
            /// Number of the triangle in the index buffer: its indices are at 3 * number, 3 * number + 1 and 3 * number + 2.
            public uint number;
            public uint index0;
            public uint index1;
            public uint index2;
            /// Regions 0 to 31: bit n is set if the triangle belongs to region n. The triangle is hidden while any of its regions is hidden.
            public uint mask;
        }

        public string[] regionNames = Array.Empty<string>();
        public Triangle[] triangles = Array.Empty<Triangle>();
        /// Regions 32 and up. Triangle t, word w (w >= 1, regions 32 * w to 32 * w + 31) is at extraMasks[t * (MaskWords - 1) + w - 1].
        public uint[] extraMasks = Array.Empty<uint>();

        /// The number of 32-bit words of a triangle's region set (at least 1).
        public int MaskWords => WordsFor(regionNames != null ? regionNames.Length : 0);

        public static int WordsFor(int regionCount) => Math.Max(1, (regionCount + 31) / 32);

        /// Word w of the region set of triangle t.
        public uint MaskWord(int t, int w) => w == 0 ? triangles[t].mask : extraMasks[t * (MaskWords - 1) + w - 1];

        /// Whether triangle t belongs to the region.
        public bool InRegion(int t, int region) => (MaskWord(t, region >> 5) & (1u << (region & 31))) != 0;

        public int IndexOfRegion(string regionName)
        {
            if (regionNames == null) return -1;
            for (var i = 0; i < regionNames.Length; i++)
            {
                if (regionNames[i] == regionName) return i;
            }
            return -1;
        }

        /// Checks the data against the mesh it will be written into. The data comes from the avatar, so nothing in it is trusted:
        /// a triangle that points outside of the index buffer would write outside of it.
        public bool Validate(int indexCount, int vertexCount, out string problem)
        {
            problem = null;
            if (regionNames == null || triangles == null) { problem = "missing data"; return false; }
            if (triangles.Length > MaxTriangles) { problem = $"{triangles.Length} triangles, the maximum is {MaxTriangles}"; return false; }

            var words = MaskWords;
            var extraLength = extraMasks != null ? extraMasks.Length : 0;
            if ((long)triangles.Length * (words - 1) != extraLength) { problem = $"{extraLength} extra mask words, {(long)triangles.Length * (words - 1)} expected for {regionNames.Length} regions"; return false; }

            // The last word may only use the bits of regions that exist.
            var bitsInLastWord = regionNames.Length - 32 * (words - 1);
            var allowedInLastWord = bitsInLastWord >= 32 ? uint.MaxValue : (1u << bitsInLastWord) - 1;
            for (var i = 0; i < triangles.Length; i++)
            {
                var triangle = triangles[i];
                if ((long)triangle.number * 3 + 2 >= indexCount) { problem = $"triangle {i} is outside of the index buffer ({triangle.number} of {indexCount / 3})"; return false; }
                if (triangle.index0 >= vertexCount || triangle.index1 >= vertexCount || triangle.index2 >= vertexCount) { problem = $"triangle {i} has an index outside of the vertices"; return false; }

                uint any = 0;
                for (var w = 0; w < words; w++)
                {
                    var word = MaskWord(i, w);
                    if (w == words - 1 && (word & ~allowedInLastWord) != 0) { problem = $"triangle {i} has an invalid region mask"; return false; }
                    any |= word;
                }
                if (any == 0) { problem = $"triangle {i} has an invalid region mask"; return false; }
            }
            return true;
        }
    }
}
