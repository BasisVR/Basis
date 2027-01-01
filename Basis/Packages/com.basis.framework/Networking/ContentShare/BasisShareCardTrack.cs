using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

/// <summary>The path of a shared camera track, for the drawing on its card.</summary>
public sealed class BasisShareTrack
{
    public Vector3[] Points;
    public bool Loops;

    private const int Wide = 192, Low = 4, MostPieces = 512;
    private const float Tilt = -38f;

    /// <summary>
    /// Draws the track from above into a picture that holds the distance to it and to its points, and how
    /// far along it a place is, as a direction. The lowest rows hold the places along the track.
    /// </summary>
    public Texture2D Draw(Vector2 window, Vector2 room)
    {
        int count = Points.Length, pieces = Loops ? count : count - 1, steps = math.clamp(MostPieces / math.max(pieces, 1), 1, 16);
        NativeArray<float2> points = new NativeArray<float2>(count, Allocator.TempJob), path = new NativeArray<float2>(pieces * steps + 1, Allocator.TempJob);
        NativeArray<float> before = new NativeArray<float>(path.Length, Allocator.TempJob);
        NativeArray<half4> shown = new NativeArray<half4>(Wide * (Wide + Low), Allocator.TempJob);
        try
        {
            quaternion tilt = quaternion.RotateX(math.radians(Tilt));
            for (int i = 0; i < count; i++) points[i] = math.mul(tilt, (float3)Points[i]).xy;
            float2 At(int i) => points[Loops ? (i % count + count) % count : math.clamp(i, 0, count - 1)];
            float2 least = float.MaxValue, most = float.MinValue;
            for (int k = 0; k < path.Length; k++)
            {
                int i = k / steps;
                float t = k % steps / (float)steps;
                float2 a = At(i - 1), b = At(i), d = At(i + 1), e = At(i + 2);
                float2 p = 0.5f * (2f * b + (d - a) * t + (2f * a - 5f * b + 4f * d - e) * t * t + (3f * b - a - 3f * d + e) * t * t * t);
                path[k] = p;
                least = math.min(least, p);
                most = math.max(most, p);
            }
            float2 size = math.max(most - least, 1e-4f), middle = (most + least) * 0.5f;
            float scale = math.cmin((float2)room / size);
            for (int k = 0; k < path.Length; k++)
            {
                path[k] = (path[k] - middle) * scale;
                before[k] = k == 0 ? 0f : before[k - 1] + math.distance(path[k], path[k - 1]);
            }
            for (int i = 0; i < count; i++) points[i] = (points[i] - middle) * scale;
            float length = math.max(before[path.Length - 1], 1e-5f);
            new DrawJob { Points = points, Path = path, Before = before, Shown = shown, Window = window, Length = length }.Schedule(shown.Length, Wide).Complete();
            for (int x = 0, k = 0; x < Wide; x++)
            {
                float along = length * x / (Wide - 1);
                while (k < path.Length - 2 && before[k + 1] < along) k++;
                float2 place = math.lerp(path[k], path[k + 1], math.saturate((along - before[k]) / math.max(before[k + 1] - before[k], 1e-6f)));
                for (int y = 0; y < Low; y++) shown[y * Wide + x] = new half4(new float4(place, 0f, 0f));
            }
            Texture2D drawn = new Texture2D(Wide, Wide + Low, TextureFormat.RGBAHalf, false, true) { name = "Share Track", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            drawn.SetPixelData(shown, 0);
            drawn.Apply(false, true);
            return drawn;
        }
        finally
        {
            points.Dispose();
            path.Dispose();
            before.Dispose();
            shown.Dispose();
        }
    }

    [BurstCompile]
    private struct DrawJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float2> Points, Path;
        [ReadOnly] public NativeArray<float> Before;
        [WriteOnly] public NativeArray<half4> Shown;
        public float2 Window;
        public float Length;

        public void Execute(int index)
        {
            int x = index % Wide, y = index / Wide - Low;
            if (y < 0) return;
            float2 q = (new float2(x + 0.5f, y + 0.5f) / Wide - 0.5f) * Window;
            float near = float.MaxValue, along = 0f, dot = float.MaxValue;
            for (int k = 0; k < Path.Length - 1; k++)
            {
                float2 a = Path[k], b = Path[k + 1] - a;
                float t = math.saturate(math.dot(q - a, b) / math.max(math.lengthsq(b), 1e-12f)), d = math.lengthsq(q - a - b * t);
                if (d < near) { near = d; along = math.lerp(Before[k], Before[k + 1], t); }
            }
            for (int i = 0; i < Points.Length; i++) dot = math.min(dot, math.lengthsq(Points[i] - q));
            math.sincos(along * 2f * math.PI / Length, out float s, out float c);
            Shown[index] = new half4(new float4(math.sqrt(near), math.sqrt(dot), c, s));
        }
    }
}
