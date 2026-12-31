namespace Basis.Scripts.Device_Management.EyeTracking
{
    /// <summary>The parts of the face that a program may update at different rates.</summary>
    public enum BasisFaceTrackingPart
    {
        /// <summary>Where the eyes look, and the pupils.</summary>
        Gaze,
        /// <summary>The lids, and what is made from them (wide, squint).</summary>
        Eyelids,
        Brows,
        /// <summary>Mouth, jaw, cheeks, nose, tongue.</summary>
        Mouth,
    }

    /// <summary>The choices of <c>BasisSettingsDefaults.FaceTrackingSmoothing</c>.</summary>
    public static class BasisFaceTrackingSmoothing
    {
        public const string Always = "always", BelowNinetyPercentOfFramerate = "below90percent", Below85 = "below85", Never = "never";
    }

    /// <summary>What one program that sends face tracking delivers.</summary>
    public sealed class BasisFaceTrackingSender
    {
        public const int PartCount = 4;

        /// <summary>Packets, whether something changed in them or not. 0: not measured yet.</summary>
        public float UpdatesPerSecond;
        /// <summary>Nothing arrives at the moment.</summary>
        public bool Quiet;
        /// <summary>By <see cref="BasisFaceTrackingPart"/>: how often its values changed during the last second.</summary>
        public readonly float[] ChangesPerSecond = new float[PartCount];
        public readonly bool[] Smoothed = new bool[PartCount];
    }
}
