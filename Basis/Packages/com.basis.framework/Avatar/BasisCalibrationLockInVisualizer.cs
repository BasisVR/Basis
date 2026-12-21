using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;
namespace Basis.Scripts.Avatar
{
    [AutoStaticsCleanup]
    public static partial class BasisCalibrationLockInVisualizer
    {
        public static bool Enabled = true;
        // One slot after the bone-driver gizmos (250) so the bone transforms have settled.
        private const int RenderPriority = 251;
        // Tuning as fractions of world eye height so the aid scales with avatar size.
        private const float CaptureFrac = 0.06f;      // tracker within this of the bone -> locked (min size, green)
        private const float FalloffFrac = 0.30f;      // maximum size for a distant predicted assignment
        private const float MinDiameterFrac = 0.04f, MaxDiameterFrac = 0.08f, LineWidthFrac = 0.006f;
        private static readonly Color FarColor = new Color(1f, 0.45f, 0.12f, 1f);
        private static readonly Color LockedColor = new Color(0.15f, 1f, 0.35f, 1f);
        private static bool active, registered;
        private static readonly Dictionary<BasisBoneTrackedRole, (int Ball, int Line)> markers = new(16);
        private static readonly Dictionary<BasisBoneTrackedRole, BasisInput> assignments = new(16);
        private static readonly BasisAvatarIKStageCalibration.TrackerPrediction preview = new();
        private static BasisObservableList<BasisInput> trackedDevices;
        private static float nextPrediction;
        private const float PredictionInterval = 1f / 15f;
        public static void Begin()
        {
            active = true;
            nextPrediction = 0f;
            if (!registered)
            {
                BasisTrackerRoleOverride.EnsureLoaded();
                trackedDevices = BasisDeviceManagement.Instance?.AllInputDevices;
                if (trackedDevices != null)
                {
                    ReservePrediction();
                    trackedDevices.OnListChanged += ReservePrediction;
                }
                foreach (var role in BasisAvatarIKStageCalibration.desiredOrder)
                {
                    if (BasisBoneTrackedRoleCommonCheck.CheckItsFBTracker(role)) CreateMarker(role);
                }
                BasisLocalPlayer.AfterSimulateOnRender.AddAction(RenderPriority, OnRender);
                registered = true;
            }
        }
        private static void ReservePrediction() => preview.EnsureCapacity(trackedDevices.Count);

        public static void End()
        {
            active = false;
            if (registered)
            {
                BasisLocalPlayer.AfterSimulateOnRender.RemoveAction(RenderPriority, OnRender);
                if (trackedDevices != null) trackedDevices.OnListChanged -= ReservePrediction;
                trackedDevices = null;
                registered = false;
            }
            foreach (var marker in markers.Values)
            {
                SafeDestroy(marker.Ball);
                SafeDestroy(marker.Line);
            }
            markers.Clear();
            assignments.Clear();
            preview.Clear();
        }
        private static void OnRender()
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            if (!active || !Enabled || player == null || player.LocalBoneDriver == null || !player.LocalBoneDriver.HasControls)
            {
                foreach (var entry in markers) SetVisible(entry.Value, false);
                assignments.Clear();
                nextPrediction = 0f;
                return;
            }

            var boneDriver = player.LocalBoneDriver;

            float playerEye = Mathf.Max(BasisHeightDriver.PlayerEyeHeight, 1.0f);
            float deviceScale = BasisHeightDriver.DeviceScale;
            if (deviceScale <= 0f) deviceScale = 1f;
            float eyeHeight = playerEye * deviceScale, capture = CaptureFrac * eyeHeight;
            float falloff = FalloffFrac * eyeHeight, minDiam = MinDiameterFrac * eyeHeight;
            float maxDiam = MaxDiameterFrac * eyeHeight, lineWidth = LineWidthFrac * eyeHeight;

            // Body-forward reference for the foot aim color: the head's flattened facing, which is the
            // frame calibration binds against. The hips control would carry the virtual spine's torso yaw
            // lag, so a foot aimed where the bind expects could read as mis-aimed (and vice versa).
            Vector3 bodyForward = Vector3.forward;
            BasisLocalBoneControl headControl = BasisLocalBoneDriver.HeadControl;
            if (headControl != null)
            {
                Vector3 fwd = headControl.OutgoingWorldData.rotation * Vector3.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 1e-4f) bodyForward = fwd.normalized;
            }
            Matrix4x4 playerToWorld = BasisLocalPlayer.localToWorldMatrix;

            // Refresh the discrete assignment at 15 Hz. Draw its live endpoints every
            // render, without interpolating between different trackers or roles.
            if (Time.unscaledTime >= nextPrediction)
            {
                var manager = BasisDeviceManagement.Instance;
                PredictAssignments(manager != null ? manager.AllInputDevices : null, BasisHeightDriver.PlayerEyeHeight, assignments);
                nextPrediction = Time.unscaledTime + PredictionInterval;
            }

            int count = boneDriver.ControlsLength;
            for (int i = 0; i < count; i++)
            {
                BasisBoneTrackedRole role = boneDriver.trackedRoles[i];

                // Only the bones the user can drive with a full-body tracker (skips hands / head /
                // upper limbs, which keep their roles and are never lock-in targets).
                if (!markers.TryGetValue(role, out var marker)) continue;

                var control = boneDriver.Controls[i];
                // No assignment means no marker or link, even if a different puck
                // is close to this bone. Drop a lost pose immediately between predictions.
                if (control == null || !assignments.TryGetValue(role, out BasisInput tracker)
                    || tracker == null || !tracker.HasUsableCalibrationPose)
                {
                    SetVisible(marker, false);
                    continue;
                }

                // Target = where the bind will attach this bone (head-aligned T-pose reference), not the
                // live bone-sim pose, which swings with the virtual spine's torso yaw.
                Vector3 bonePos = BasisAvatarIKStageCalibration.TryGetCalibrationReference(role, out Vector3 referenceLocal, out _)
                    ? playerToWorld.MultiplyPoint3x4(referenceLocal)
                    : control.OutgoingWorldData.position;

                tracker.transform.GetPositionAndRotation(out Vector3 trackerPos, out Quaternion trackerRot);
                float dist = Vector3.Distance(trackerPos, bonePos);
                float weight = BasisCalibrationLockInCore.ProximityWeight(dist, capture, falloff);

                // Feet fold rotation into the color: positionally close but mis-aimed should not green.
                float colorWeight = weight;
                if (role == BasisBoneTrackedRole.LeftFoot || role == BasisBoneTrackedRole.RightFoot)
                {
                    Vector3 footForward = trackerRot * Vector3.forward;
                    float yaw = BasisCalibrationLockInCore.FootYawDegrees(bodyForward, footForward, Vector3.up);
                    float tilt = BasisCalibrationLockInCore.FootTiltDegrees(trackerRot * Vector3.up, Vector3.up);
                    float align = BasisCalibrationLockInCore.FootAlignmentScore(yaw, tilt, BasisCalibrationLockInCore.DefaultMaxYawDeg, BasisCalibrationLockInCore.DefaultMaxTiltDeg);
                    colorWeight = Mathf.Min(weight, align);
                }

                float diameter = BasisCalibrationLockInCore.ProximityRadius(weight, minDiam, maxDiam);
                Color color = Color.Lerp(FarColor, LockedColor, colorWeight);

                // A global gizmo reset invalidates all handles. Normal tracking loss just hides them.
                if (!BasisGizmoManager.Exists(marker.Ball) || !BasisGizmoManager.Exists(marker.Line))
                    marker = CreateMarker(role);
                BasisGizmoManager.UpdateSphereGizmo(marker.Ball, bonePos, diameter, color);
                BasisGizmoManager.UpdateLineGizmo(marker.Line, trackerPos, bonePos, lineWidth, color);
                SetVisible(marker, true);
            }
        }

        /// <summary>Read the current poses without polling, resetting roles or applying the prediction.</summary>
        public static void PredictAssignments(IList<BasisInput> devices, float eyeHeight, Dictionary<BasisBoneTrackedRole, BasisInput> output)
        {
            output.Clear();
            if (!Basis.BasisUI.BasisSettingsDefaults.EnableFBT.RawValue
                || !BasisAvatarIKStageCalibration.TryPredictTrackers(devices, eyeHeight, preview, poll: false)) return;
            int count = preview.Inputs.Count;
            for (int i = 0; i < count; i++)
            {
                if (preview.Result.TryGetRole(i, out var role)) output[role] = preview.Inputs[i];
            }
            preview.Clear();
        }

        private static (int Ball, int Line) CreateMarker(BasisBoneTrackedRole role)
        {
            if (markers.TryGetValue(role, out var old))
            {
                SafeDestroy(old.Ball);
                SafeDestroy(old.Line);
            }
            BasisGizmoManager.CreateSphereGizmo("LockIn", out int ball, Vector3.zero, 0f, FarColor);
            BasisGizmoManager.CreateLineGizmo("LockInLink", out int line, Vector3.zero, Vector3.zero, 0f, FarColor);
            var marker = (ball, line);
            SetVisible(marker, false);
            markers[role] = marker;
            return marker;
        }

        private static void SetVisible((int Ball, int Line) marker, bool visible)
        {
            BasisGizmoManager.SetGizmoActive(marker.Ball, visible);
            BasisGizmoManager.SetGizmoActive(marker.Line, visible);
        }
        // The debug ShowGizmos teardown wipes the manager's pools out from under our cached IDs;
        // only call DestroyGizmo when the ID is still live so we don't log spurious warnings.
        private static void SafeDestroy(int id)
        {
            if (BasisGizmoManager.Exists(id))
            {
                BasisGizmoManager.DestroyGizmo(id);
            }
        }
    }
}
