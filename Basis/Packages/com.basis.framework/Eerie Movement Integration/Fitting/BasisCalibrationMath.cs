using Basis.Scripts.Avatar;
using Basis.Scripts.TransformBinders.BoneControl;
using System.Collections.Generic;
using UnityEngine;
public static class BasisCalibrationMath
{
    public static void ComputeInverseOffset(Vector3 trackerPos, Quaternion trackerRot, Vector3 bonePos, Quaternion boneRot, out Vector3 inverseOffsetPosition, out Quaternion inverseOffsetRotation)
    {
        Quaternion invTrack = Quaternion.Inverse(trackerRot);
        inverseOffsetPosition = invTrack * (bonePos - trackerPos);
        inverseOffsetRotation = invTrack * boneRot;
    }
    public static void ApplyInverseOffset(Vector3 trackerPos, Quaternion trackerRot, Vector3 inverseOffsetPosition, Quaternion inverseOffsetRotation, out Vector3 bonePos, out Quaternion boneRot)
    {
        bonePos = trackerPos + trackerRot * inverseOffsetPosition;
        boneRot = trackerRot * inverseOffsetRotation;
    }
    public static void ScaleDeviceCoord(Vector3 unscaledPos, Quaternion unscaledRot, float deviceScale, Vector3 offsetPos, Quaternion offsetRot, out Vector3 scaledPos, out Quaternion scaledRot)
    {
        scaledPos = offsetPos + offsetRot * (unscaledPos * deviceScale);
        scaledRot = offsetRot * unscaledRot;
    }
    public static void UnscaleDeviceCoord(Vector3 scaledPos, Quaternion scaledRot, float deviceScale, Vector3 offsetPos, Quaternion offsetRot, out Vector3 unscaledPos, out Quaternion unscaledRot)
    {
        Quaternion invOffset = Quaternion.Inverse(offsetRot);
        float safeScale = (float.IsNaN(deviceScale) || float.IsInfinity(deviceScale) || deviceScale <= 1e-6f) ? 1f : deviceScale;
        unscaledPos = (invOffset * (scaledPos - offsetPos)) / safeScale;
        unscaledRot = invOffset * scaledRot;
    }
    public static void ReprojectInverseOffsetPosition( Vector3 calibUnscaledTrackerPos, Quaternion calibUnscaledTrackerRot, Vector3 calibUnscaledHeadPos, Quaternion calibUnscaledHeadRot, float deviceScale, Vector3 offsetPos, Quaternion offsetRot, Vector3 headTposeLocalScaled, Vector3 boneTposeLocalScaled, out Vector3 inverseOffsetPosition)
    {
        ScaleDeviceCoord(calibUnscaledTrackerPos, calibUnscaledTrackerRot, deviceScale, offsetPos, offsetRot, out Vector3 trackerPos, out Quaternion trackerRot);
        ScaleDeviceCoord(calibUnscaledHeadPos, calibUnscaledHeadRot, deviceScale, offsetPos, offsetRot, out Vector3 headPos, out Quaternion headRot);

        ComputeTposeAnchor(headPos, headRot, headTposeLocalScaled, out Vector3 rootPos, out Quaternion rootRot);

        Vector3 reference = rootPos + rootRot * boneTposeLocalScaled;
        ComputeInverseOffset(trackerPos, trackerRot, reference, Quaternion.identity, out inverseOffsetPosition, out _);
    }
    public static void ComputeTposeAnchor(Vector3 headPos, Quaternion headRot, Vector3 headTposeLocalScaled, out Vector3 anchorPos, out Quaternion anchorRot)
    {
        Vector3 flatFwd = headRot * Vector3.forward;
        flatFwd.y = 0f;
        anchorRot = flatFwd.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(flatFwd.normalized, Vector3.up);
        anchorPos = headPos - anchorRot * headTposeLocalScaled;
    }
    public static float StandingEyeDenominator(float playerMeasuredHeight, float eyeReference, float additionalPlayerHeight)
    {
        return additionalPlayerHeight + eyeReference + playerMeasuredHeight;
    }
    public static float ComputeDeviceScale(float avatarUnscaledMetric, float appliedUpScale, float playerMeasuredHeight, float eyeReference, float additionalPlayerHeight)
    {
        float avatarScaledMetric = avatarUnscaledMetric * appliedUpScale;
        float denominator = StandingEyeDenominator(playerMeasuredHeight, eyeReference, additionalPlayerHeight);
        if (denominator > -1e-5f && denominator < 1e-5f)
        {
            return 1f;
        }
        return avatarScaledMetric / denominator;
    }
    public static float ScaleAuthoredMetricByRootRatio(float authoredMetric, float currentRootScale, float authoredRootScale)
    {
        if (float.IsNaN(authoredMetric) || float.IsInfinity(authoredMetric) || authoredMetric <= 0f)
        {
            return 0f;
        }
        bool currentValid = !float.IsNaN(currentRootScale) && !float.IsInfinity(currentRootScale) && currentRootScale > 1e-6f;
        bool authoredValid = !float.IsNaN(authoredRootScale) && !float.IsInfinity(authoredRootScale) && authoredRootScale > 1e-6f;
        float runtimeScale = currentValid && authoredValid ? currentRootScale / authoredRootScale : 1f;
        float rendered = authoredMetric * runtimeScale;
        return !float.IsNaN(rendered) && !float.IsInfinity(rendered) && rendered > 0f ? rendered : authoredMetric;
    }
    public static float HeightModeGroundingOffset(float avatarUnscaledEye, float appliedUpScale, float deviceScale, float playerTrueEye)
    {
        if (!(deviceScale > 1e-5f) || float.IsInfinity(deviceScale) || !(playerTrueEye > 0f) || float.IsInfinity(playerTrueEye))
        {
            return 0f;
        }
        float offset = (avatarUnscaledEye * appliedUpScale) / deviceScale - playerTrueEye;
        return float.IsNaN(offset) || float.IsInfinity(offset) || Mathf.Abs(offset) < 1e-5f ? 0f : offset;
    }
    // Arm ratio: half the hand-to-hand span / eye height. 0.45 = 45% on the slider.
    public const float DefaultArmRatio = 0.45f;
    public const float ArmRatioMin = 0.35f;
    public const float ArmRatioMax = 0.55f;
    public static float SpanFromArmRatio(float eyeHeight, float armRatio)
    {
        float ratio = float.IsNaN(armRatio) || float.IsInfinity(armRatio) ? DefaultArmRatio : Mathf.Clamp(armRatio, ArmRatioMin, ArmRatioMax);
        return eyeHeight * 2f * ratio;
    }
    public const float EyeToHeightRatio = 0.93f;
    // Hand-target-to-hand-target span as a fraction of standing height. Higher than anatomical
    // wrist-to-wrist (~0.78) because the tracked hand point sits a few cm past the wrist toward the
    // palm, and real reach adds shoulder movement. Confirmed in-headset: estimating span from height
    // with this value (eye height x ~0.92) puts the avatar's reach just short of the player's.
    public const float SpanToHeightRatio = 0.86f;
    public static float ImpliedHeightFromEye(float playerEye) => playerEye / EyeToHeightRatio;
    public static float ImpliedHeightFromSpan(float playerSpan) => playerSpan / SpanToHeightRatio;
    public static bool ShouldRecaptureEyeHeight(bool recapture, bool hasGenuine)
    {
        return recapture || !hasGenuine;
    }
    // A missing poll is near the raw tracking origin, which moves with the applied lift.
    public static bool IsUsableTrackerPosition(Vector3 position, float verticalLift = 0f)
    {
        position.y -= verticalLift;
        float distanceSq = position.sqrMagnitude;
        return distanceSq >= 1e-4f && float.IsFinite(distanceSq);
    }

    public static bool IsUsableRotation(Quaternion rotation)
    {
        float lengthSq = Quaternion.Dot(rotation, rotation);
        return lengthSq > 0.5f && lengthSq < 2f;
    }

    // Retain the existing mount approximation and maximum height spread. Neither is
    // evidence of a foot pair: require independent left/right identification first.
    public const float FootMountAllowanceMeters = 0.07f;
    public const float FootBandMeters = 0.22f;

    public readonly struct FloorTracker
    {
        public readonly BasisBoneTrackedRole Role;
        public readonly Vector3 Position;
        public readonly bool PoseValid;

        public FloorTracker(BasisBoneTrackedRole role, Vector3 position, bool poseValid, float verticalLift = 0f)
        {
            Role = role;
            Position = position;
            PoseValid = poseValid && IsUsableTrackerPosition(position, verticalLift);
        }
    }

    public static bool TryEstimateFloorFromTrackers(IReadOnlyList<FloorTracker> trackers, Vector3 head, out float floorHeight)
    {
        FloorPair pair = default;
        int count = trackers?.Count ?? 0;
        for (int i = 0; i < count; i++)
        {
            var tracker = trackers[i];
            if (tracker.PoseValid) pair.AddValidPose(tracker.Role, tracker.Position);
        }
        return pair.TryEstimateFloor(head, out floorHeight);
    }

    // Accumulate directly while walking devices. A duplicate live binding makes
    // the pair ambiguous, even when the two reported positions agree.
    internal struct FloorPair
    {
        private Vector3? left, right;
        private bool duplicate;

        public void AddValidPose(BasisBoneTrackedRole role, Vector3 position)
        {
            if (role == BasisBoneTrackedRole.LeftFoot)
            {
                duplicate |= left.HasValue;
                left = position;
            }
            else if (role == BasisBoneTrackedRole.RightFoot)
            {
                duplicate |= right.HasValue;
                right = position;
            }
        }

        public bool TryEstimateFloor(Vector3 head, out float floorHeight)
        {
            floorHeight = 0f;
            return !duplicate && left.HasValue && right.HasValue && float.IsFinite(head.sqrMagnitude)
                && TryEstimateFloorFromPair(left.Value, right.Value, head, out floorHeight);
        }
    }

    private static bool TryEstimateFloorFromPair(Vector3 a, Vector3 b, Vector3 head, out float floorHeight)
    {
        floorHeight = 0f;
        if (Mathf.Abs(a.y - b.y) > FootBandMeters) return false;

        float floor = Mathf.Min(a.y, b.y) - FootMountAllowanceMeters;
        float eye = head.y - floor;
        if (!(eye >= BasisHeightDriver.MinPlausibleBodyMeasure && eye <= BasisHeightDriver.MaxPlausibleBodyMeasure)) return false;

        // Use horizontal distances only, so a common play-space lift cancels and
        // looking sideways after calibration cannot invalidate a real pair.
        if (BasisConstellationClassifier.IsOutOfReach((a.x - head.x) / eye, (a.z - head.z) / eye)
            || BasisConstellationClassifier.IsOutOfReach((b.x - head.x) / eye, (b.z - head.z) / eye)) return false;
        float separation = new Vector2(a.x - b.x, a.z - b.z).magnitude / eye;
        if (separation < 2f * BasisConstellationClassifier.StanceLateralFloor
            || separation > 2f * BasisConstellationClassifier.MaxLegLateralRatio) return false;

        floorHeight = floor;
        return true;
    }

    public const float EyeOverSpanPersistBand = 1.15f;
    public const float MaxPlausibleStandingEyeMeters = 1.90f;
    public static bool EyeHeightLooksLiftPoisoned(float playerEye) => playerEye > MaxPlausibleStandingEyeMeters;
    public static bool ArmSpanLooksUnderMeasured(float playerEye, float playerSpan)
    {
        if (playerEye <= 0f || playerSpan <= 0f)
        {
            return false;
        }
        return ImpliedHeightFromEye(playerEye) > ImpliedHeightFromSpan(playerSpan) * EyeOverSpanPersistBand;
    }

    public static float SizingEyeHeight(float measuredEye, float span, bool spanGenuine, float statedEye)
    {
        if (statedEye > 0f)
        {
            return statedEye;
        }
        if (!EyeHeightLooksLiftPoisoned(measuredEye))
        {
            return measuredEye;
        }
        return spanGenuine && ArmSpanLooksUnderMeasured(measuredEye, span) ? Mathf.Max(ImpliedHeightFromSpan(span) * EyeToHeightRatio, BasisHeightDriver.MinPlausibleBodyMeasure) : measuredEye;
    }
}
