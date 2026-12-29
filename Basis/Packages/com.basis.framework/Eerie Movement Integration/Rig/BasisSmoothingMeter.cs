using System.Collections.Generic;
using Basis.Scripts.Device_Management.Devices;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
namespace Basis.Scripts.Drivers
{
    /// <summary>
    /// How much shaking a layer leaves in a device and how late it makes it, for the menu to show. Only one that is on
    /// screen is in <see cref="Active"/>, and with none there the rig driver measures nothing.
    /// </summary>
    public sealed class BasisSmoothingMeter
    {
        private const int Samples = 128, VelocitySpan = 4, FewestSamples = 20;
        private const float Window = 0.6f, ShortestWindow = 0.35f, StillSpeed = 0.05f, StillSpread = 0.01f, MovingSpeed = 0.2f, DelayMemory = 2f, ShortestMove = 0.1f;
        [NoAutoStaticsCleanup] public static readonly List<BasisSmoothingMeter> Active = new List<BasisSmoothingMeter>();
        private readonly Vector3[] raw = new Vector3[Samples], shown = new Vector3[Samples];
        private readonly float[] times = new float[Samples];
        private int written;
        private float clock, moved, lag, speedSquared, lastShaking = -1f;
        public BasisInput Device { get; private set; }
        /// <summary>The body part the device drives, instead of the device itself.</summary>
        public bool Body { get; private set; }
        public void Follow(BasisInput device, bool body)
        {
            if (ReferenceEquals(Device, device) && Body == body)
            {
                return;
            }
            Device = device;
            Body = body;
            Clear();
        }
        public void Clear()
        {
            written = 0;
            clock = moved = lag = speedSquared = 0f;
            lastShaking = -1f;
        }
        /// <summary>Metres of the player's own room.</summary>
        public void Add(Vector3 rawPosition, Vector3 shownPosition, float deltaTime)
        {
            clock += deltaTime;
            int slot = written % Samples;
            raw[slot] = rawPosition;
            shown[slot] = shownPosition;
            times[slot] = clock;
            written++;
            if (written <= VelocitySpan)
            {
                return;
            }
            int before = (written - 1 - VelocitySpan) % Samples;
            Vector3 velocity = (rawPosition - raw[before]) / Mathf.Max(1e-5f, clock - times[before]);
            float squared = velocity.sqrMagnitude;
            if (squared < MovingSpeed * MovingSpeed)
            {
                return;
            }
            float keep = Mathf.Exp(-deltaTime / DelayMemory);
            lag = lag * keep + Vector3.Dot(rawPosition - shownPosition, velocity) * deltaTime;
            speedSquared = speedSquared * keep + squared * deltaTime;
            moved += deltaTime;
        }
        /// <summary>What is left along one axis while the device is held still, in millimetres. Keeps the last answer while it moves.</summary>
        public bool TryGetShaking(out float millimetres)
        {
            int count = 0, newest = written - 1;
            while (count < Mathf.Min(written, Samples) && clock - times[(newest - count) % Samples] <= Window)
            {
                count++;
            }
            if (count >= FewestSamples && clock - times[(newest - count + 1) % Samples] >= ShortestWindow)
            {
                Spread(raw, newest, count, out float rawSpeed, out float rawSpread);
                if (rawSpeed < StillSpeed && rawSpread < StillSpread)
                {
                    Spread(shown, newest, count, out _, out float shownSpread);
                    lastShaking = shownSpread * 1000f;
                }
            }
            millimetres = lastShaking;
            return lastShaking >= 0f;
        }
        /// <summary>How far the shown pose is behind in steady movement, in milliseconds.</summary>
        public bool TryGetDelay(out float milliseconds)
        {
            milliseconds = speedSquared > 0f ? Mathf.Max(0f, lag / speedSquared) * 1000f : 0f;
            return moved >= ShortestMove;
        }
        // Slow drift is a movement and not shaking, so a straight line is taken out first.
        private void Spread(Vector3[] points, int newest, int count, out float speed, out float spread)
        {
            Vector3 mean = Vector3.zero;
            float meanTime = 0f;
            for (int Index = 0; Index < count; Index++)
            {
                mean += points[(newest - Index) % Samples];
                meanTime += times[(newest - Index) % Samples];
            }
            mean /= count;
            meanTime /= count;
            Vector3 slope = Vector3.zero;
            float weight = 0f;
            for (int Index = 0; Index < count; Index++)
            {
                float time = times[(newest - Index) % Samples] - meanTime;
                slope += (points[(newest - Index) % Samples] - mean) * time;
                weight += time * time;
            }
            slope /= Mathf.Max(1e-6f, weight);
            float sum = 0f;
            for (int Index = 0; Index < count; Index++)
            {
                sum += (points[(newest - Index) % Samples] - mean - slope * (times[(newest - Index) % Samples] - meanTime)).sqrMagnitude;
            }
            speed = slope.magnitude;
            spread = Mathf.Sqrt(sum / (3f * count));
        }
    }
}
