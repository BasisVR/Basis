using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using Unity.Mathematics;
using UnityEngine;
namespace Basis.Scripts.Drivers
{
    public partial class BasisLocalRigDriver
    {
        /// <summary>Whether the layer in front of the body can reach a device: one that is in use, not the headset and not a pointer the software aims.</summary>
        public static bool HasTrackerLayer(BasisInput device)
        {
            return device != null && !device.IgnoresPose && !device.HasRayCastOverrideSupport && !device.IsLinked && !(device.TryGetRole(out BasisBoneTrackedRole role) && SlotForRole(role) == sHead);
        }
        public static bool DrivesHand(BasisInput device) => device != null && device.TryGetRole(out BasisBoneTrackedRole role) && IsHandSlot(SlotForRole(role));
        /// <summary>The body part a device drives, false for the head, the hands and a device without a part.</summary>
        public static bool TryGetBodyPart(BasisInput device, out BasisBoneTrackedRole role)
        {
            role = default;
            if (device == null || device.IgnoresPose || !device.TryGetRole(out role))
            {
                return false;
            }
            int slot = SlotForRole(role);
            return slot >= 0 && slot != sHead && !IsHandSlot(slot);
        }
        /// <summary>The kind of device that drives a body part now, false while none does.</summary>
        public static bool TryGetHardware(BasisBoneTrackedRole role, out BasisTrackingHardware hardware)
        {
            FindSlotDevices();
            int slot = SlotForRole(role);
            hardware = slot >= 0 ? slotHardware[slot] : BasisTrackingHardware.Unknown;
            return slot >= 0 && slotHasDevice[slot];
        }
        /// <summary>Whether a body part is set to the plain filter, the only one that uses the two Hz values.</summary>
        public static bool UsesPlainFilter(BasisBoneTrackedRole role)
        {
            int slot = SlotForRole(role);
            bool turnOnly = slot == sLeftShoulder || slot == sRightShoulder || slot == sLeftToe || slot == sRightToe;
            return slot >= 0 && ((SmoothPos[slot] && !EuroPos[slot] && !turnOnly) || (SmoothRot[slot] && !EuroRot[slot]));
        }
        private void FeedMeters(float deltaTime)
        {
            for (int Index = 0; Index < BasisSmoothingMeter.Active.Count; Index++)
            {
                BasisSmoothingMeter meter = BasisSmoothingMeter.Active[Index];
                BasisInput device = meter.Device;
                if (device == null || BasisLocalAvatarDriver.CurrentlyTposing)
                {
                    continue;
                }
                Vector3 raw, shown;
                if (meter.Body)
                {
                    int slot = device.TryGetRole(out BasisBoneTrackedRole role) ? SlotForRole(role) : -1;
                    if (slot < 0)
                    {
                        continue;
                    }
                    raw = posInputs[slot];
                    GetFilteredSlot(slot, out shown, out _);
                }
                else
                {
                    device.GetFinalScaledPose(out raw, out _);
                    device.GetSmoothedScaledPose(out shown, out _);
                }
                float toRoom = 1f / Mathf.Max(1e-4f, BasisHeightDriver.DeviceScale);
                meter.Add(raw * toRoom, shown * toRoom, deltaTime);
            }
        }
        private static bool IsHandSlot(int slot) => slot == sLeftHand || slot == sRightHand;
        private bool SlotFilters(int slot) => posModeNative[slot] != (byte)BasisFilterMode.Passthrough || rotModeNative[slot] != (byte)BasisFilterMode.Passthrough;
        private static int SlotForRole(BasisBoneTrackedRole role)
        {
            switch (role)
            {
                case BasisBoneTrackedRole.CenterEye: case BasisBoneTrackedRole.Head: return sHead;
                case BasisBoneTrackedRole.LeftHand: return sLeftHand;
                case BasisBoneTrackedRole.RightHand: return sRightHand;
                case BasisBoneTrackedRole.LeftLowerArm: return sLeftLowerArm;
                case BasisBoneTrackedRole.RightLowerArm: return sRightLowerArm;
                case BasisBoneTrackedRole.LeftShoulder: return sLeftShoulder;
                case BasisBoneTrackedRole.RightShoulder: return sRightShoulder;
                case BasisBoneTrackedRole.Chest: return sChest;
                case BasisBoneTrackedRole.Hips: return sHips;
                case BasisBoneTrackedRole.LeftLowerLeg: return sLeftLowerLeg;
                case BasisBoneTrackedRole.RightLowerLeg: return sRightLowerLeg;
                case BasisBoneTrackedRole.LeftFoot: return sLeftFoot;
                case BasisBoneTrackedRole.RightFoot: return sRightFoot;
                case BasisBoneTrackedRole.LeftToes: return sLeftToe;
                case BasisBoneTrackedRole.RightToes: return sRightToe;
                default: return -1;
            }
        }
        // The filters keep their result in the player's space, so nothing is lost by a way through the world and back.
        private void GetFilteredSlot(int slot, out Vector3 position, out Quaternion rotation)
        {
            float3 rawPosition = posInputs[slot];
            quaternion rawRotation = rotInputs[slot];
            switch ((BasisFilterMode)posModeNative[slot])
            {
                case BasisFilterMode.Euro: position = BasisFilterMath.LimitTrail(euroPosStates[slot].hatX, rawPosition, posTrail[slot]);
                    break;
                case BasisFilterMode.Fallback: position = fallbackPosStates[slot];
                    break;
                default: position = rawPosition;
                    break;
            }
            switch ((BasisFilterMode)rotModeNative[slot])
            {
                case BasisFilterMode.Euro: rotation = BasisFilterMath.LimitTrail(euroRotStates[slot].prev, rawRotation, rotTrail[slot]);
                    break;
                case BasisFilterMode.Fallback: rotation = fallbackRotStates[slot];
                    break;
                default: rotation = rawRotation;
                    break;
            }
        }
        private void CarrySlot(BasisInput device, int slot)
        {
            GetFilteredSlot(slot, out Vector3 filteredPosition, out Quaternion filteredRotation);
            device.GetFinalScaledPose(out Vector3 position, out Quaternion rotation);
            BasisTrackerSmoothing.Carry(posInputs[slot], rotInputs[slot], filteredPosition, filteredRotation, ref position, ref rotation);
            device.SetSmoothedPose(position, rotation);
        }
        /// <summary>
        /// Gives every device its place in the tracker layer. A hand's comes out of the filter the avatar's hand already ran,
        /// so the controller, the pointer and the hand stay together; another tracker runs a filter of its own only when its
        /// layer is on and differs from its body part's. Calibration and the headset see the raw pose.
        /// </summary>
        private void PublishTrackerLayer(float deltaTime)
        {
            if (BasisLocalAvatarDriver.CurrentlyTposing)
            {
                return;
            }
            bool trackers = BasisDeviceOverrides.AnySmoothing;
            BasisDeviceManagement manager = BasisDeviceManagement.Instance;
            if (manager == null || (!trackers && !SlotFilters(sLeftHand) && !SlotFilters(sRightHand)))
            {
                return;
            }
            var devices = manager.AllInputDevices;
            int count = devices.Count, frame = Time.frameCount;
            for (int Index = 0; Index < count; Index++)
            {
                BasisInput device = devices[Index];
                if (device == null || device.IgnoresPose || device.HasRayCastOverrideSupport)
                {
                    continue;
                }
                int slot = device.TryGetRole(out BasisBoneTrackedRole role) ? SlotForRole(role) : -1;
                if (slot == sHead)
                {
                    continue;
                }
                if (IsHandSlot(slot))
                {
                    if (SlotFilters(slot) && device.IsPoseDriving)
                    {
                        CarrySlot(device, slot);
                        device.Control.SetInteractionWorld(posOutputs[slot], rotOutputs[slot]);
                    }
                    continue;
                }
                // Auto leaves a tracker as it is, so its model never shows late.
                BasisDeviceSmoothing own = device.TrackerSmoothing;
                if (!trackers || own == null || BasisSmoothingProfiles.IsAuto(own.Preset) || !BasisTrackerSmoothing.TryGetTuning(own.Preset, device.TrackingHardware, in own.Values, deltaTime, out float4 positionTuning, out float4 rotationTuning, out _))
                {
                    continue;
                }
                if (slot >= 0 && SlotFiltersLike(slot, positionTuning, rotationTuning) && device.IsPoseDriving)
                {
                    CarrySlot(device, slot);
                    continue;
                }
                device.GetFinalScaledPose(out Vector3 position, out Quaternion rotation);
                BasisTrackerSmoothing.Filter(ref device.TrackerFilter, frame, deltaTime, positionTuning, rotationTuning, ref position, ref rotation);
                device.SetSmoothedPose(position, rotation);
            }
        }
        private bool SlotFiltersLike(int slot, float4 positionTuning, float4 rotationTuning)
        {
            return posModeNative[slot] == (byte)BasisFilterMode.Euro && rotModeNative[slot] == (byte)BasisFilterMode.Euro && math.all(posTuning[slot] == positionTuning) && math.all(rotTuning[slot] == rotationTuning);
        }
    }
}
