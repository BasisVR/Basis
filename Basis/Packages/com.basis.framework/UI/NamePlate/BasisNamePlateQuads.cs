using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>
    /// The quads BasisNamePlatePanel.shader makes plates and boxes of. They only say which plate a corner
    /// belongs to, so one mesh does for any name and any state.
    /// </summary>
    internal static class BasisNamePlateQuads
    {
        private const int PlatePart = 0, BoxPart = 1;
        public const int IndicesPerPlate = 6;

        /// <summary>Wider than any plate or bubble, for renderers that are culled by what they hold.</summary>
        public static readonly Bounds SingleBounds = new Bounds(Vector3.zero, new Vector3(150f, 60f, 4f));

        public static Mesh NewPlate()
        {
            Mesh mesh = new Mesh { name = "NamePlate Quads" };
            Fill(mesh, 1);
            return mesh;
        }

        public static Mesh NewBox()
        {
            Mesh mesh = new Mesh { name = "NamePlate Box" };
            Write(mesh, 1, BoxPart);
            mesh.bounds = SingleBounds;
            return mesh;
        }

        public static void Fill(Mesh mesh, int plates) => Write(mesh, plates, PlatePart);

        private static void Write(Mesh mesh, int quads, int part)
        {
            List<Vector3> corners = new List<Vector3>(quads * 4);
            List<Vector2> owners = new List<Vector2>(quads * 4);
            List<int> indices = new List<int>(quads * 6);
            for (int quad = 0; quad < quads; quad++)
            {
                int first = corners.Count;
                corners.Add(new Vector3(-1f, -1f, 0f));
                corners.Add(new Vector3(-1f, 1f, 0f));
                corners.Add(new Vector3(1f, 1f, 0f));
                corners.Add(new Vector3(1f, -1f, 0f));
                Vector2 owner = new Vector2(quad, part);
                for (int corner = 0; corner < 4; corner++) owners.Add(owner);
                indices.Add(first);
                indices.Add(first + 1);
                indices.Add(first + 2);
                indices.Add(first);
                indices.Add(first + 2);
                indices.Add(first + 3);
            }
            mesh.Clear();
            mesh.indexFormat = quads * 4 > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(corners);
            mesh.SetUVs(1, owners);
            mesh.SetTriangles(indices, 0);
        }
    }
}
