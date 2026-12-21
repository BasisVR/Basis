using Basis.Scripts.Avatar;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
public static class BasisLocalHeightCalculator
{
    public static void CalculatePlayerHipHeight()
    {
        if (SMModuleSitStand.IsSteatedMode)
        {
            BasisHeightDriver.PlayerEyeToHipDrop = 0f;
            BasisHeightDriver.PlayerHipHeight = 0f;
            BasisHeightDriver.HasGenuinePlayerHipHeight = false;
            return;
        }

        if (!BasisDeviceManagement.Instance.FindDevice(out BasisInput hips, BasisBoneTrackedRole.Hips))
        {
            return;
        }

        var headInput = BasisLocalCameraDriver.Instance?.BasisLockToInput?.BasisInput;
        if (headInput == null)
        {
            return;
        }

        headInput.PollCalibrationPose();
        hips.PollCalibrationPose();
        if (!headInput.HasUsableCalibrationPose || !hips.HasUsableCalibrationPose) return;

        float drop = headInput.UnscaledDeviceCoord.position.y - hips.UnscaledDeviceCoord.position.y;
        if (drop <= 0f || float.IsNaN(drop) || float.IsInfinity(drop))
        {
            return;
        }

        BasisHeightDriver.PlayerEyeToHipDrop = drop;
        BasisHeightDriver.PlayerHipHeight = BasisHeightDriver.PlayerEyeHeight - drop;
        BasisHeightDriver.HasGenuinePlayerHipHeight = true;

        BasisDebug.Log($"Player hip height {BasisHeightDriver.PlayerHipHeight:F4} (eye {BasisHeightDriver.PlayerEyeHeight:F4} - drop {drop:F4})", BasisDebug.LogTag.Avatar);
    }
    public static void CalculateAvatarBodySegments()
    {
        BasisHeightDriver.AvatarHipHeight = 0f;
        BasisHeightDriver.AvatarLegSpan = 0f;
        BasisHeightDriver.AvatarSpineSpan = 0f;
        BasisHeightDriver.AvatarShoulderWidth = 0f;
        BasisHeightDriver.AvatarHipJointHeight = 0f;
        BasisHeightDriver.AvatarTorsoSpan = 0f;

        if (!BasisLocalAvatarDriver.HasTposeBoneSnapshot)
        {
            return;
        }

        var snapshot = BasisLocalAvatarDriver.TposeBoneSnapshot;

        bool hasHips = snapshot.TryGetValue(BasisBoneTrackedRole.Hips, out var hipsBind);
        if (hasHips)
        {
            BasisHeightDriver.AvatarHipHeight = hipsBind.position.y;
        }

        if (hasHips && snapshot.TryGetValue(BasisBoneTrackedRole.Head, out var headBind))
        {
            BasisHeightDriver.AvatarSpineSpan = headBind.position.y - hipsBind.position.y;
        }

        if (hasHips && BasisLocalAvatarDriver.HasTposeTorsoTop)
        {
            BasisHeightDriver.AvatarTorsoSpan = Mathf.Max(0f, BasisLocalAvatarDriver.TposeTorsoTop.y - hipsBind.position.y);
        }

        if (snapshot.TryGetValue(BasisBoneTrackedRole.LeftUpperLeg, out var upperLegBind) && snapshot.TryGetValue(BasisBoneTrackedRole.LeftFoot, out var footBind))
        {
            BasisHeightDriver.AvatarLegSpan = upperLegBind.position.y - footBind.position.y;
            BasisHeightDriver.AvatarHipJointHeight = upperLegBind.position.y;
            if (snapshot.TryGetValue(BasisBoneTrackedRole.RightUpperLeg, out var rightUpperLegBind))
            {
                BasisHeightDriver.AvatarHipJointHeight = (upperLegBind.position.y + rightUpperLegBind.position.y) * 0.5f;
            }
        }

        if (snapshot.TryGetValue(BasisBoneTrackedRole.LeftUpperArm, out var leftArmBind) && snapshot.TryGetValue(BasisBoneTrackedRole.RightUpperArm, out var rightArmBind))
        {
            Vector3 la = leftArmBind.position;
            Vector3 ra = rightArmBind.position;
            BasisHeightDriver.AvatarShoulderWidth = Vector3.Distance( new Vector3(la.x, 0f, la.z), new Vector3(ra.x, 0f, ra.z));
        }

        BasisDebug.Log($"Avatar segments hip {BasisHeightDriver.AvatarHipHeight:F3} hipJoint {BasisHeightDriver.AvatarHipJointHeight:F3} legSpan {BasisHeightDriver.AvatarLegSpan:F3} spineSpan {BasisHeightDriver.AvatarSpineSpan:F3} torsoSpan {BasisHeightDriver.AvatarTorsoSpan:F3} shoulderWidth {BasisHeightDriver.AvatarShoulderWidth:F3}", BasisDebug.LogTag.Avatar);
    }
    public static void CalculatePlayerEyeHeight()
    {
        var headInput = BasisLocalCameraDriver.Instance?.BasisLockToInput?.BasisInput;
        BasisHeightDriver.PlayerCenterEyeVerticalOffset = headInput != null ? headInput.CenterEyeVerticalOffset : 0f;

        bool genuine = true;

        if (SMModuleSitStand.IsSteatedMode)
        {
            BasisHeightDriver.PlayerCenterEyeVerticalOffset = 0f;

            BasisHeightDriver.PlayerEyeHeight = BasisStatedHeight.IsSet ? BasisStatedHeight.ImpliedEyeHeight : BasisHeightDriver.FallbackHeightInMeters;

            genuine = false;
            BasisDebug.Log($"Seated mode; using {(BasisStatedHeight.IsSet ? "your stated" : "standard")} eye height {BasisHeightDriver.PlayerEyeHeight}", BasisDebug.LogTag.Avatar);
        }
        else if (TryReadEyeHeight(headInput, out float eyeHeight))
        {
            BasisHeightDriver.PlayerEyeHeight = eyeHeight;
        }
        else
        {
            BasisHeightDriver.PlayerEyeHeight = BasisHeightDriver.AvatarEyeHeight > 0f ? BasisHeightDriver.AvatarEyeHeight : BasisHeightDriver.FallbackHeightInMeters;
            genuine = false;
            BasisDebug.LogWarning("No usable head pose for BasisLockToInput. Using fallback player eye height.", BasisDebug.LogTag.Avatar);
        }
        if (BasisHeightDriver.PlayerEyeHeight <= 0f || !float.IsFinite(BasisHeightDriver.PlayerEyeHeight))
        {
            BasisHeightDriver.PlayerEyeHeight = BasisHeightDriver.FallbackHeightInMeters;
            genuine = false;
            BasisDebug.LogWarning($"Player eye height was invalid. Set to default: {BasisHeightDriver.FallbackHeightInMeters}", BasisDebug.LogTag.Avatar);
        }

        BasisHeightDriver.HasGenuinePlayerEyeHeight = genuine;
    }
    public static bool TryMeasureLiveEyeHeight(out float eyeHeight)
    {
        var headInput = BasisLocalCameraDriver.Instance?.BasisLockToInput?.BasisInput;
        return TryReadEyeHeight(headInput, out eyeHeight) && eyeHeight > 0f && float.IsFinite(eyeHeight);
    }

    private static bool TryReadEyeHeight(BasisInput headInput, out float eyeHeight)
    {
        eyeHeight = 0f;
        if (headInput == null) return false;
        headInput.PollCalibrationPose();
        if (!headInput.HasUsableCalibrationPose) return false;

        Vector3 head = headInput.UnscaledDeviceCoord.position;
        if (TryGetTrackedFloor(head, out float floorY, poll: true))
        {
            eyeHeight = head.y - floorY;
            BasisDebug.Log($"Player eye height from tracked floor: {eyeHeight} (floor {floorY:F3})", BasisDebug.LogTag.Avatar);
        }
        else
        {
            eyeHeight = head.y - BasisLocalPlayspaceMover.VerticalOffset - BasisHeightDriver.HeightModeGroundingOffset;
            BasisDebug.Log($"Player raw eye height from device: {eyeHeight}", BasisDebug.LogTag.Avatar);
        }
        return true;
    }

    // Keep the feet in the same tracking space as the head. Body evidence uses the
    // last frame poll for both, while an explicit measurement refreshes both.
    internal static bool TryGetTrackedFloor(Vector3 head, out float floorY, bool poll = false)
    {
        floorY = 0f;
        var manager = BasisDeviceManagement.Instance;
        if (manager == null) return false;

        BasisCalibrationMath.FloorPair pair = default;
        var devices = manager.AllInputDevices;
        int count = devices.Count;
        for (int i = 0; i < count; i++)
        {
            BasisInput input = devices[i];
            if (input == null || input.IsLinked || input is BasisTouchInputDevice || !input.TryGetRole(out var role)) continue;
            if (role != BasisBoneTrackedRole.LeftFoot && role != BasisBoneTrackedRole.RightFoot) continue;
            if (BasisIgnoredCalibrationTrackers.ShouldIgnore(input)) continue;
            if (poll) input.PollCalibrationPose();
            if (input.HasUsableCalibrationPose) pair.AddValidPose(role, input.UnscaledDeviceCoord.position);
        }
        return pair.TryEstimateFloor(head, out floorY);
    }
    public static void CalculateAvatarEyeHeight()
    {
        BasisLocalPlayer Local = BasisLocalPlayer.Instance;
        if (Local == null)
        {
            BasisDebug.LogError("Missing BasisLocalPlayer");
            return;
        }
        BasisHeightDriver.AvatarEyeHeight = Local.LocalAvatarDriver.ActiveAvatarEyeHeight() - BasisLocalAvatarDriver.TposeSoleHeight;
        BasisHeightDriver.AvatarEyeHeight = BasisHeightDriver.AvatarEyeHeight > 0f ? BasisHeightDriver.AvatarEyeHeight : BasisHeightDriver.FallbackHeightInMeters;
        if (BasisHeightDriver.AvatarEyeHeight <= 0f)
        {
            BasisHeightDriver.AvatarEyeHeight = BasisHeightDriver.FallbackHeightInMeters;
            BasisDebug.LogWarning($"Avatar eye height was invalid. Set to default: {BasisHeightDriver.FallbackHeightInMeters}", BasisDebug.LogTag.Avatar);
        }
    }
    public static void CalculateAvatarArmSpan()
    {
        BasisLocalPlayer Local = BasisLocalPlayer.Instance;
        if (Local == null)
        {
            BasisDebug.LogError("Missing BasisLocalPlayer");
            return;
        }

        if (BasisLocalAvatarDriver.HasTposeBoneSnapshot && BasisLocalAvatarDriver.TposeBoneSnapshot.TryGetValue(BasisBoneTrackedRole.LeftHand, out var leftBind) && BasisLocalAvatarDriver.TposeBoneSnapshot.TryGetValue(BasisBoneTrackedRole.RightHand, out var rightBind))
        {
            Vector3 lb = leftBind.position;
            Vector3 rb = rightBind.position;
            float flatSpan = Vector3.Distance(new Vector3(lb.x, 0f, lb.z), new Vector3(rb.x, 0f, rb.z));
            BasisHeightDriver.AvatarArmSpan = TryGetSegmentArmSpan(BasisLocalAvatarDriver.TposeBoneSnapshot, out float segmentSpan) ? Mathf.Max(flatSpan, segmentSpan) : flatSpan;
            BasisDebug.Log($"Current Avatar Arm Span (from T-pose snapshot): {BasisHeightDriver.AvatarArmSpan} (flat {flatSpan})", BasisDebug.LogTag.Avatar);
            return;
        }

        Animator animator = Local.BasisAvatar != null ? Local.BasisAvatar.Animator : null;
        Transform leftHand = animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
        Transform rightHand = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;

        if (leftHand == null || rightHand == null)
        {
            BasisHeightDriver.AvatarArmSpan = BasisHeightDriver.AvatarEyeHeight;
            BasisDebug.LogWarning($"Avatar hand bones unavailable; arm span set to avatar eye height: {BasisHeightDriver.AvatarArmSpan}", BasisDebug.LogTag.Avatar);
            return;
        }

        Vector3 l = leftHand.position;
        Vector3 r = rightHand.position;

        Vector3 leftFlat = new Vector3(l.x, 0f, l.z);
        Vector3 rightFlat = new Vector3(r.x, 0f, r.z);

        float ArmLength = Vector3.Distance(leftFlat, rightFlat);
        BasisHeightDriver.AvatarArmSpan = ArmLength;
        BasisDebug.Log($"Current Avatar Arm Span: {BasisHeightDriver.AvatarArmSpan}", BasisDebug.LogTag.Avatar);
    }
    public static bool TryGetSegmentArmSpan(System.Collections.Generic.IReadOnlyDictionary<BasisBoneTrackedRole, Basis.Scripts.Common.BasisCalibratedCoords> snapshot, out float span)
    {
        span = 0f;
        if (snapshot == null || !snapshot.TryGetValue(BasisBoneTrackedRole.LeftUpperArm, out var lu) || !snapshot.TryGetValue(BasisBoneTrackedRole.LeftLowerArm, out var ll) || !snapshot.TryGetValue(BasisBoneTrackedRole.LeftHand, out var lh) || !snapshot.TryGetValue(BasisBoneTrackedRole.RightUpperArm, out var ru) || !snapshot.TryGetValue(BasisBoneTrackedRole.RightLowerArm, out var rl) || !snapshot.TryGetValue(BasisBoneTrackedRole.RightHand, out var rh))
        {
            return false;
        }
        Vector3 l = lu.position, r = ru.position;
        span = Vector3.Distance(new Vector3(l.x, 0f, l.z), new Vector3(r.x, 0f, r.z)) + Vector3.Distance(lu.position, ll.position) + Vector3.Distance(ll.position, lh.position) + Vector3.Distance(ru.position, rl.position) + Vector3.Distance(rl.position, rh.position);
        return span > 0f && !float.IsNaN(span) && !float.IsInfinity(span);
    }
    public static void ValidateEyeToArmSizesAvatar()
    {
        if (!(BasisHeightDriver.AvatarEyeHeight > 0f) || float.IsInfinity(BasisHeightDriver.AvatarEyeHeight))
        {
            BasisHeightDriver.AvatarEyeHeight = BasisHeightDriver.FallbackHeightInMeters;
            BasisDebug.LogWarning($"Avatar eye height invalid; using fallback {BasisHeightDriver.FallbackHeightInMeters}.", BasisDebug.LogTag.Avatar);
        }
        if (!(BasisHeightDriver.AvatarArmSpan > 0f) || float.IsInfinity(BasisHeightDriver.AvatarArmSpan))
        {
            BasisHeightDriver.AvatarArmSpan = BasisHeightDriver.AvatarEyeHeight;
            BasisDebug.LogWarning($"Avatar arm span was invalid. Set to avatar eye height: {BasisHeightDriver.AvatarArmSpan}", BasisDebug.LogTag.Avatar);
        }
    }
}
