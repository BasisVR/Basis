using System.Collections.Generic;
using UnityEngine;

public static class BasisFarLodChartUnwrapper
{
    public const float ChartAngleCos = 0.5f;

    private sealed class Chart
    {
        public Vector3 Tangent;
        public Vector3 Bitangent;
        public Vector2 Min = new Vector2(float.MaxValue, float.MaxValue);
        public Vector2 Max = new Vector2(float.MinValue, float.MinValue);
        public Vector2 Origin;
        public readonly List<int> Vertices = new List<int>(64);
    }

    public static void Unwrap(Mesh mesh, float margin)
    {
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        int triangleCount = triangles.Length / 3;
        if (vertices.Length == 0 || triangleCount == 0)
        {
            return;
        }
        Vector3[] faceNormals = new Vector3[triangleCount];
        float[] areas = new float[triangleCount];
        int[] neighbors = new int[triangleCount * 3];
        Dictionary<long, int> edgeOwner = new Dictionary<long, int>(triangleCount * 2);
        long vertexCount = vertices.Length;
        for (int t = 0; t < triangleCount; t++)
        {
            Vector3 a = vertices[triangles[t * 3]];
            Vector3 cross = Vector3.Cross(vertices[triangles[t * 3 + 1]] - a, vertices[triangles[t * 3 + 2]] - a);
            float magnitude = cross.magnitude;
            areas[t] = magnitude * 0.5f;
            faceNormals[t] = magnitude > 1e-12f ? cross / magnitude : Vector3.up;
            for (int k = 0; k < 3; k++)
            {
                neighbors[t * 3 + k] = -1;
                int v0 = triangles[t * 3 + k];
                int v1 = triangles[t * 3 + (k + 1) % 3];
                long key = v0 < v1 ? v0 * vertexCount + v1 : v1 * vertexCount + v0;
                if (edgeOwner.TryGetValue(key, out int packed))
                {
                    if (packed >= 0)
                    {
                        int other = packed / 3;
                        neighbors[t * 3 + k] = other;
                        neighbors[packed] = t;
                        edgeOwner[key] = -1;
                    }
                }
                else
                {
                    edgeOwner[key] = t * 3 + k;
                }
            }
        }

        int[] order = new int[triangleCount];
        for (int t = 0; t < triangleCount; t++)
        {
            order[t] = t;
        }
        System.Array.Sort(order, (x, y) => areas[y].CompareTo(areas[x]));

        int[] chartOf = new int[triangleCount];
        for (int t = 0; t < triangleCount; t++)
        {
            chartOf[t] = -1;
        }
        List<Chart> charts = new List<Chart>(128);
        Queue<int> queue = new Queue<int>(256);
        for (int o = 0; o < triangleCount; o++)
        {
            int seed = order[o];
            if (chartOf[seed] >= 0)
            {
                continue;
            }
            Vector3 axis = faceNormals[seed];
            int chartIndex = charts.Count;
            Vector3 tangent = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.99f ? Vector3.up : Vector3.right).normalized;
            charts.Add(new Chart { Tangent = tangent, Bitangent = Vector3.Cross(axis, tangent) });
            chartOf[seed] = chartIndex;
            queue.Enqueue(seed);
            while (queue.Count > 0)
            {
                int t = queue.Dequeue();
                for (int k = 0; k < 3; k++)
                {
                    int n = neighbors[t * 3 + k];
                    if (n >= 0 && chartOf[n] < 0 && Vector3.Dot(faceNormals[n], axis) > ChartAngleCos)
                    {
                        chartOf[n] = chartIndex;
                        queue.Enqueue(n);
                    }
                }
            }
        }

        List<Vector3> outPositions = new List<Vector3>(vertices.Length * 2);
        List<Vector2> outUv = new List<Vector2>(vertices.Length * 2);
        int[] outTriangles = new int[triangles.Length];
        Dictionary<long, int> remap = new Dictionary<long, int>(vertices.Length * 2);
        for (int t = 0; t < triangleCount; t++)
        {
            int chartIndex = chartOf[t];
            Chart chart = charts[chartIndex];
            for (int k = 0; k < 3; k++)
            {
                int source = triangles[t * 3 + k];
                long key = chartIndex * vertexCount + source;
                if (!remap.TryGetValue(key, out int index))
                {
                    index = outPositions.Count;
                    remap[key] = index;
                    Vector3 position = vertices[source];
                    Vector2 projected = new Vector2(Vector3.Dot(position, chart.Tangent), Vector3.Dot(position, chart.Bitangent));
                    outPositions.Add(position);
                    outUv.Add(projected);
                    chart.Min = Vector2.Min(chart.Min, projected);
                    chart.Max = Vector2.Max(chart.Max, projected);
                    chart.Vertices.Add(index);
                }
                outTriangles[t * 3 + k] = index;
            }
        }

        float scaledArea = 0f;
        for (int c = 0; c < charts.Count; c++)
        {
            Vector2 size = charts[c].Max - charts[c].Min;
            scaledArea += size.x * size.y;
        }
        List<Chart> sorted = new List<Chart>(charts);
        sorted.Sort((x, y) => (y.Max.y - y.Min.y).CompareTo(x.Max.y - x.Min.y));
        float scale = Mathf.Sqrt(0.8f / Mathf.Max(scaledArea, 1e-12f));
        for (int attempt = 0; attempt < 96 && !TryShelfPack(sorted, scale, margin); attempt++)
        {
            scale *= 0.93f;
        }
        for (int c = 0; c < charts.Count; c++)
        {
            Chart chart = charts[c];
            for (int v = 0; v < chart.Vertices.Count; v++)
            {
                int index = chart.Vertices[v];
                outUv[index] = chart.Origin + (outUv[index] - chart.Min) * scale;
            }
        }

        mesh.Clear();
        mesh.indexFormat = outPositions.Count > 65534 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(outPositions);
        mesh.SetTriangles(outTriangles, 0);
        mesh.SetUVs(1, outUv);
        mesh.RecalculateBounds();
    }

    private static bool TryShelfPack(List<Chart> charts, float scale, float margin)
    {
        float cursorX = 0f;
        float cursorY = 0f;
        float shelfHeight = 0f;
        for (int i = 0; i < charts.Count; i++)
        {
            Chart chart = charts[i];
            float width = (chart.Max.x - chart.Min.x) * scale + margin * 2f;
            float height = (chart.Max.y - chart.Min.y) * scale + margin * 2f;
            if (width > 1f || height > 1f)
            {
                return false;
            }
            if (cursorX + width > 1f)
            {
                cursorY += shelfHeight;
                cursorX = 0f;
                shelfHeight = 0f;
            }
            if (cursorY + height > 1f)
            {
                return false;
            }
            chart.Origin = new Vector2(cursorX + margin, cursorY + margin);
            cursorX += width;
            shelfHeight = Mathf.Max(shelfHeight, height);
        }
        return true;
    }
}
