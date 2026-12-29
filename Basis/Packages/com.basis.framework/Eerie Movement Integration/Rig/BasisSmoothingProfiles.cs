using Basis.Scripts.Device_Management;
using Basis.Scripts.TransformBinders.BoneControl;
using Unity.Mathematics;
namespace Basis.Scripts.Drivers
{
    public struct BasisSmoothingProfile
    {
        public float MinCutoff, Beta, DerivativeCutoff, PositionHz, RotationHz;
        /// <summary>How far a hand may trail its device: x is the distance left as filtered, y the range beyond it that the trail bends into. Metres of the real hand, radians. Zero is no limit.</summary>
        public float2 HandPositionTrail, HandRotationTrail;
        public BasisSmoothingProfile(float minCutoff, float beta, float derivativeCutoff, float positionHz, float rotationHz)
        {
            MinCutoff = minCutoff;
            Beta = beta;
            DerivativeCutoff = derivativeCutoff;
            PositionHz = positionHz;
            RotationHz = rotationHz;
            HandPositionTrail = HandRotationTrail = float2.zero;
        }
    }
    /// <summary>The values behind Custom. The amount also counts with the other profiles.</summary>
    [System.Serializable]
    public struct BasisSmoothingValues
    {
        public float Amount, MinCutoff, Beta, DerivativeCutoff, PositionHz, RotationHz;
        public static readonly BasisSmoothingValues Default = new() { Amount = 2.5f, MinCutoff = 5.5f, Beta = 3.25f, DerivativeCutoff = 3f, PositionHz = 20f, RotationHz = 25f };
        public readonly BasisSmoothingProfile Profile => new(MinCutoff, Beta, DerivativeCutoff, PositionHz, RotationHz);
        public readonly bool IsDefault => Amount == Default.Amount && MinCutoff == Default.MinCutoff && Beta == Default.Beta && DerivativeCutoff == Default.DerivativeCutoff && PositionHz == Default.PositionHz && RotationHz == Default.RotationHz;
    }
    public static class BasisSmoothingProfiles
    {
        private const float SmoothingReferenceFps = 90f;
        public static float FramerateIndependentAlpha(float speed, float dt)
        {
            float alphaAtRef = math.saturate(math.max(0f, speed) / SmoothingReferenceFps);

            if (alphaAtRef >= 0.999f) return 1f;
            if (alphaAtRef <= 0f) return 0f;
            float rate = -SmoothingReferenceFps * math.log(1f - alphaAtRef);
            return 1f - math.exp(-rate * math.max(0f, dt));
        }
        public const string PresetOff = "Off";
        public const string PresetLight = "Light";
        /// <summary>What Auto gives a kind of device nothing is known about. It used to be a choice as well.</summary>
        public const string PresetStandard = "Standard";
        public const string PresetHeavy = "Heavy";
        public const string PresetOptical = "Optical";
        public const string PresetInertial = "Inertial";
        public const string PresetCustom = "Custom";
        public const string PresetAuto = "Auto";
        public static readonly string[] PresetOrder =
        {
            PresetAuto,
            PresetOff,
            PresetLight,
            PresetHeavy,
            PresetOptical,
            PresetInertial,
            PresetCustom,
        };
        // Up to about 0.1 m/s and 25 degrees a second the trail stays inside x, so a still or aiming hand is filtered exactly as without the limit.
        private static readonly BasisSmoothingProfile Light = new(8f, 2f, 3f, 30f, 35f)
        {
            HandPositionTrail = new float2(0.006f, 0.004f),
            HandRotationTrail = new float2(math.radians(1f), math.radians(0.5f)),
        };
        private static readonly BasisSmoothingProfile Heavy = new(2f, 5f, 2f, 10f, 12f);
        private static readonly BasisSmoothingProfile Optical = new(1f, 9f, 1.5f, 8f, 10f);
        // Motion sensors tremble at rest but do not jump, so the filter may open fast and wide once something moves.
        private static readonly BasisSmoothingProfile Inertial = new(2f, 30f, 20f, 10f, 12f);
        public static bool IsOff(string preset) => preset == PresetOff;
        public static bool IsCustom(string preset) => preset == PresetCustom;
        public static bool IsAuto(string preset) => preset == PresetAuto;
        public static string PresetForHardware(BasisTrackingHardware hardware)
        {
            switch (hardware)
            {
                case BasisTrackingHardware.Simulated: return PresetOff;
                case BasisTrackingHardware.Lighthouse: case BasisTrackingHardware.InsideOut: return PresetLight;
                case BasisTrackingHardware.Optical: return PresetOptical;
                case BasisTrackingHardware.Inertial: return PresetInertial;
                case BasisTrackingHardware.Estimated: return PresetHeavy;
                default: return PresetStandard;
            }
        }
        public static string Resolve(string preset, BasisTrackingHardware hardware) => IsAuto(preset) ? PresetForHardware(hardware) : preset;
        public static bool TryGetPreset(string preset, out BasisSmoothingProfile profile)
        {
            switch (preset)
            {
                case PresetLight: profile = Light;
                    return true;
                case PresetHeavy: profile = Heavy;
                    return true;
                case PresetOptical: profile = Optical;
                    return true;
                case PresetInertial: profile = Inertial;
                    return true;
                default: profile = default;
                    return false;
            }
        }
    }
}
