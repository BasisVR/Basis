using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using Unity.Mathematics;
using UnityEngine;
namespace Basis.Scripts.Drivers
{
    public partial class BasisLocalRigDriver
    {
        /// <summary>The amount of the layer in front of the body, for the hands and the trackers.</summary>
        private static float TrackerStrength => Mathf.Max(0f, Basis.BasisUI.BasisSettingsDefaults.TrackerSmoothingAmount.RawValue);
        /// <summary>Whether the layer in front of the body can reach a device: one that is in use, not the headset and not a pointer the software aims.</summary>
        public static bool HasTrackerLayer(BasisInput device)
        {
            return device != null && !device.IgnoresPose && !device.HasRayCastOverrideSupport && !device.IsLinked && !(device.TryGetRole(out BasisBoneTrackedRole role) && SlotForRole(role) == sHead);
        }
        public static bool DrivesHand(BasisInput device) => device != null && device.TryGetRole(out BasisBoneTrackedRole role) && IsHandSlot(SlotForRole(role));
        /// <summary>The body part a device drives, false for the head, the hands and a device without a part.</summary>
        public static bool TryGetBodyGroup(BasisInput device, out int group)
        {
            group = -1;
            return device != null && !device.IgnoresPose && device.TryGetRole(out BasisBoneTrackedRole role) && BasisSmoothingProfiles.TryGetGroupForRole(role, out group) && group > (int)BasisSmoothingGroup.Hands;
        }
        /// <summary>What a body part's choice comes to with the devices there are now, false while no device drives it.</summary>
        public static bool TryGetGroupPreset(int group, out string preset)
        {
            ResolveGroupHardware();
            preset = BasisSmoothingProfiles.Resolve(group, Basis.BasisUI.BasisSettingsDefaults.FBIKSmoothingGroups[group].Preset.RawValue, Basis.BasisUI.BasisSettingsDefaults.BodySmoothingProfile.RawValue, groupHardware[group]);
            return groupHasDevice[group];
        }
        /// <summary>Whether a bone of this group is set to the plain filter, the only one that uses the two Hz values.</summary>
        public static bool UsesPlainFilter(int group)
        {
            for (int slot = 0; slot < SlotCount; slot++)
            {
                if (BasisSmoothingProfiles.SlotGroup[slot] == group && ((SmoothPos[slot] && !EuroPos[slot] && slot != sLeftShoulder && slot != sRightShoulder) || (SmoothRot[slot] && !EuroRot[slot])))
                {
                    return true;
                }
            }
            return false;
        }
        // A device's own choice takes the place of what its body part would get.
        private static void ApplyDeviceSmoothing(float deltaTime)
        {
            BasisDeviceManagement manager = BasisDeviceManagement.Instance;
            if (manager == null)
            {
                return;
            }
            var devices = manager.AllInputDevices;
            int count = devices.Count;
            for (int Index = 0; Index < count; Index++)
            {
                BasisInput device = devices[Index];
                if (device == null || device.IgnoresPose || (device.TrackerSmoothing == null && device.BodySmoothing == null) || !device.TryGetRole(out BasisBoneTrackedRole role))
                {
                    continue;
                }
                int slot = SlotForRole(role);
                bool hand = IsHandSlot(slot);
                string preset = hand ? device.TrackerSmoothing : device.BodySmoothing;
                if (preset == null || slot < 0 || slot == sHead || !device.IsPoseDriving)
                {
                    continue;
                }
                slotOff[slot] = !TryGetPresetTuning(preset, device.TrackingHardware, hand ? TrackerStrength : SmoothingStrength, deltaTime, out slotPosTuning[slot], out slotRotTuning[slot], out BasisSmoothingProfile profile);
                if (hand)
                {
                    slotPosTrail[slot] = profile.HandPositionTrail * BasisHeightDriver.DeviceScale;
                    slotRotTrail[slot] = profile.HandRotationTrail;
                }
            }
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
            string layerPreset = Basis.BasisUI.BasisSettingsDefaults.TrackerSmoothingPreset.RawValue;
            bool trackers = BasisDeviceOverrides.AnySmoothing || !BasisSmoothingProfiles.IsOff(layerPreset);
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
                if (!trackers || !TryGetPresetTuning(device.TrackerSmoothing ?? layerPreset, device.TrackingHardware, TrackerStrength, deltaTime, out float4 positionTuning, out float4 rotationTuning, out _))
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
        private static bool TryGetPresetTuning(string preset, BasisTrackingHardware hardware, float strength, float deltaTime, out float4 positionTuning, out float4 rotationTuning, out BasisSmoothingProfile profile)
        {
            if (BasisSmoothingProfiles.IsAuto(preset))
            {
                preset = BasisSmoothingProfiles.PresetForHardware(hardware);
            }
            positionTuning = rotationTuning = default;
            profile = default;
            if (BasisSmoothingProfiles.IsOff(preset))
            {
                return false;
            }
            if (!BasisSmoothingProfiles.TryGetPreset(preset, out profile))
            {
                profile = new BasisSmoothingProfile(MinCutoff, Beta, DerivativeCutoff, PositionSmoothingHz, RotationSmoothingHz);
            }
            return BasisTrackerSmoothing.TryGetTuning(in profile, Mathf.Max(0f, strength), deltaTime, out positionTuning, out rotationTuning);
        }
    }
}
