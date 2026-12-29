using Basis.Scripts.Device_Management;
using Unity.Mathematics;
using UnityEngine;
namespace Basis.Scripts.Drivers
{
    /// <summary>One device's own filter, for a tracker whose layer differs from what its body part gets.</summary>
    public struct BasisDeviceFilterState
    {
        public BasisEuroVec3State Position;
        public BasisEuroQuatState Rotation;
        public int Frame;
    }
    /// <summary>
    /// The layer in front of the body: what a hand holds, points with and shows as its device. Both layers start from
    /// the raw pose of the device, so they never add up.
    /// </summary>
    public static class BasisTrackerSmoothing
    {
        public const float MinStrength = 0.001f;
        /// <summary>What a choice comes to on this kind of device. False when it means no filter.</summary>
        public static bool TryGetTuning(string preset, BasisTrackingHardware hardware, in BasisSmoothingValues values, float deltaTime, out float4 positionTuning, out float4 rotationTuning, out BasisSmoothingProfile profile)
        {
            preset = BasisSmoothingProfiles.Resolve(preset, hardware);
            positionTuning = rotationTuning = default;
            profile = default;
            if (BasisSmoothingProfiles.IsOff(preset))
            {
                return false;
            }
            if (!BasisSmoothingProfiles.TryGetPreset(preset, out profile))
            {
                profile = BasisSmoothingProfiles.IsCustom(preset) ? values.Profile : BasisSmoothingValues.Default.Profile;
            }
            return TryGetTuning(in profile, Mathf.Max(0f, values.Amount), deltaTime, out positionTuning, out rotationTuning);
        }
        /// <summary>Strength 0 turns smoothing off; between 0 and 1 the cutoffs rise and it fades toward pass-through.</summary>
        public static bool TryGetTuning(in BasisSmoothingProfile profile, float strength, float deltaTime, out float4 positionTuning, out float4 rotationTuning)
        {
            bool on = strength > MinStrength;
            if (!on)
            {
                strength = 1f;
            }
            float minCutoff = profile.MinCutoff / strength, dCutoff = profile.DerivativeCutoff / strength;
            positionTuning = new float4(minCutoff, profile.Beta, dCutoff, ExpAlpha(profile.PositionHz / strength, deltaTime));
            rotationTuning = new float4(minCutoff, profile.Beta, dCutoff, ExpAlpha(profile.RotationHz / strength, deltaTime));
            return on;
        }
        private static float ExpAlpha(float hz, float dt)
        {
            return 1f - Mathf.Exp(-2f * Mathf.PI * Mathf.Max(0.0001f, hz) * Mathf.Max(0.000001f, dt));
        }
        /// <summary>Moves a pose that sits firmly on a raw one onto the filtered one.</summary>
        public static void Carry(Vector3 rawPosition, Quaternion rawRotation, Vector3 filteredPosition, Quaternion filteredRotation, ref Vector3 position, ref Quaternion rotation)
        {
            BasisDeviceOffsetMath.Relative(rawPosition, rawRotation, position, rotation, out Vector3 localPosition, out Quaternion localRotation);
            BasisDeviceOffsetMath.Compose(filteredPosition, filteredRotation, localPosition, localRotation, out position, out rotation);
        }
        /// <summary>Filters a pose in place. A frame without a call starts the filter afresh on the raw pose.</summary>
        public static void Filter(ref BasisDeviceFilterState state, int frame, float deltaTime, float4 positionTuning, float4 rotationTuning, ref Vector3 position, ref Quaternion rotation)
        {
            if (state.Frame != frame && state.Frame != frame - 1)
            {
                state = default;
            }
            state.Frame = frame;
            position = BasisFilterMath.EuroVec3(ref state.Position, position, deltaTime, positionTuning.x, positionTuning.y, positionTuning.z);
            rotation = BasisFilterMath.EuroQuat(ref state.Rotation, rotation, deltaTime, rotationTuning.x, rotationTuning.y, rotationTuning.z);
        }
    }
}
