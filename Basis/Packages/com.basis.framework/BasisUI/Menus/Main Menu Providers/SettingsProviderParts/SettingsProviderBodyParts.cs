using System;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using TMPro;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// What is set for a body part itself, and stays with it whichever tracker drives it. Shown with the device that drives the
    /// part, or among the parts without a tracker. Both are part of <see cref="SettingsProviderDeviceList"/>.
    /// </summary>
    internal static class SettingsProviderBodyParts
    {
        /// <summary>The settings of one part. A filter that nothing asks about for this part is null.</summary>
        internal struct Bindings
        {
            public BasisSettingsBinding<bool> Calibration, SmoothPosition, AdaptivePosition, SmoothRotation, AdaptiveRotation;
            public BasisSettingsBinding<float> RegionScale, ElbowSettle;

            public bool FiltersChanged => IsOff(SmoothPosition) || IsOff(AdaptivePosition) || IsOff(SmoothRotation) || IsOff(AdaptiveRotation);
            private static bool IsOff(BasisSettingsBinding<bool> filter) => filter != null && !filter.RawValue;
        }

        /// <summary>From the top down. The head is not among them, the headset drives it and nothing here reaches it.</summary>
        internal static readonly BasisBoneTrackedRole[] All =
        {
            BasisBoneTrackedRole.LeftShoulder,
            BasisBoneTrackedRole.RightShoulder,
            BasisBoneTrackedRole.Chest,
            BasisBoneTrackedRole.LeftLowerArm,
            BasisBoneTrackedRole.RightLowerArm,
            BasisBoneTrackedRole.LeftHand,
            BasisBoneTrackedRole.RightHand,
            BasisBoneTrackedRole.Hips,
            BasisBoneTrackedRole.LeftLowerLeg,
            BasisBoneTrackedRole.RightLowerLeg,
            BasisBoneTrackedRole.LeftFoot,
            BasisBoneTrackedRole.RightFoot,
            BasisBoneTrackedRole.LeftToes,
            BasisBoneTrackedRole.RightToes,
        };

        internal static bool IsPart(BasisBoneTrackedRole role) => Array.IndexOf(All, role) >= 0;
        internal static bool IsHand(BasisBoneTrackedRole role) => role == BasisBoneTrackedRole.LeftHand || role == BasisBoneTrackedRole.RightHand;

        internal static Bindings Find(BasisBoneTrackedRole role)
        {
            Bindings part = role switch
            {
                BasisBoneTrackedRole.Hips => Of(BasisSettingsDefaults.FBIKHipsSmoothPos, BasisSettingsDefaults.FBIKHipsEuroPos, BasisSettingsDefaults.FBIKHipsSmoothRot, BasisSettingsDefaults.FBIKHipsEuroRot, BasisSettingsDefaults.CalibSphereScaleHips),
                BasisBoneTrackedRole.Chest => Of(BasisSettingsDefaults.FBIKChestSmoothPos, BasisSettingsDefaults.FBIKChestEuroPos, BasisSettingsDefaults.FBIKChestSmoothRot, BasisSettingsDefaults.FBIKChestEuroRot, BasisSettingsDefaults.CalibSphereScaleChest),
                BasisBoneTrackedRole.LeftHand => Of(BasisSettingsDefaults.FBIKLeftHandSmoothPos, BasisSettingsDefaults.FBIKLeftHandEuroPos, BasisSettingsDefaults.FBIKLeftHandSmoothRot, BasisSettingsDefaults.FBIKLeftHandEuroRot, BasisSettingsDefaults.CalibSphereScaleLeftHand),
                BasisBoneTrackedRole.RightHand => Of(BasisSettingsDefaults.FBIKRightHandSmoothPos, BasisSettingsDefaults.FBIKRightHandEuroPos, BasisSettingsDefaults.FBIKRightHandSmoothRot, BasisSettingsDefaults.FBIKRightHandEuroRot, BasisSettingsDefaults.CalibSphereScaleRightHand),
                BasisBoneTrackedRole.LeftLowerArm => Of(BasisSettingsDefaults.FBIKLeftLowerArmSmoothPos, BasisSettingsDefaults.FBIKLeftLowerArmEuroPos, BasisSettingsDefaults.FBIKLeftLowerArmSmoothRot, BasisSettingsDefaults.FBIKLeftLowerArmEuroRot, BasisSettingsDefaults.CalibSphereScaleLeftLowerArm),
                BasisBoneTrackedRole.RightLowerArm => Of(BasisSettingsDefaults.FBIKRightLowerArmSmoothPos, BasisSettingsDefaults.FBIKRightLowerArmEuroPos, BasisSettingsDefaults.FBIKRightLowerArmSmoothRot, BasisSettingsDefaults.FBIKRightLowerArmEuroRot, BasisSettingsDefaults.CalibSphereScaleRightLowerArm),
                BasisBoneTrackedRole.LeftLowerLeg => Of(BasisSettingsDefaults.FBIKLeftLowerLegSmoothPos, BasisSettingsDefaults.FBIKLeftLowerLegEuroPos, BasisSettingsDefaults.FBIKLeftLowerLegSmoothRot, BasisSettingsDefaults.FBIKLeftLowerLegEuroRot, BasisSettingsDefaults.CalibSphereScaleLeftLowerLeg),
                BasisBoneTrackedRole.RightLowerLeg => Of(BasisSettingsDefaults.FBIKRightLowerLegSmoothPos, BasisSettingsDefaults.FBIKRightLowerLegEuroPos, BasisSettingsDefaults.FBIKRightLowerLegSmoothRot, BasisSettingsDefaults.FBIKRightLowerLegEuroRot, BasisSettingsDefaults.CalibSphereScaleRightLowerLeg),
                BasisBoneTrackedRole.LeftFoot => Of(BasisSettingsDefaults.FBIKLeftFootSmoothPos, BasisSettingsDefaults.FBIKLeftFootEuroPos, BasisSettingsDefaults.FBIKLeftFootSmoothRot, BasisSettingsDefaults.FBIKLeftFootEuroRot, BasisSettingsDefaults.CalibSphereScaleLeftFoot),
                BasisBoneTrackedRole.RightFoot => Of(BasisSettingsDefaults.FBIKRightFootSmoothPos, BasisSettingsDefaults.FBIKRightFootEuroPos, BasisSettingsDefaults.FBIKRightFootSmoothRot, BasisSettingsDefaults.FBIKRightFootEuroRot, BasisSettingsDefaults.CalibSphereScaleRightFoot),
                // Only the turn of a shoulder or a toe is used.
                BasisBoneTrackedRole.LeftShoulder => Of(null, null, BasisSettingsDefaults.FBIKLeftShoulderSmoothRot, BasisSettingsDefaults.FBIKLeftShoulderEuroRot, BasisSettingsDefaults.CalibSphereScaleLeftShoulder),
                BasisBoneTrackedRole.RightShoulder => Of(null, null, BasisSettingsDefaults.FBIKRightShoulderSmoothRot, BasisSettingsDefaults.FBIKRightShoulderEuroRot, BasisSettingsDefaults.CalibSphereScaleRightShoulder),
                BasisBoneTrackedRole.LeftToes => Of(null, null, BasisSettingsDefaults.FBIKLeftToeSmoothRot, BasisSettingsDefaults.FBIKLeftToeEuroRot, BasisSettingsDefaults.CalibSphereScaleLeftToes),
                BasisBoneTrackedRole.RightToes => Of(null, null, BasisSettingsDefaults.FBIKRightToeSmoothRot, BasisSettingsDefaults.FBIKRightToeEuroRot, BasisSettingsDefaults.CalibSphereScaleRightToes),
                _ => default,
            };
            part.Calibration = BasisSettingsDefaults.GetCalibrationBinding(role);
            part.ElbowSettle = role == BasisBoneTrackedRole.LeftLowerArm ? BasisSettingsDefaults.FBIKLeftArmSwivelSmoothTime : role == BasisBoneTrackedRole.RightLowerArm ? BasisSettingsDefaults.FBIKRightArmSwivelSmoothTime : null;
            return part;
        }

        private static Bindings Of(BasisSettingsBinding<bool> smoothPosition, BasisSettingsBinding<bool> adaptivePosition, BasisSettingsBinding<bool> smoothRotation, BasisSettingsBinding<bool> adaptiveRotation, BasisSettingsBinding<float> regionScale)
        {
            return new Bindings { SmoothPosition = smoothPosition, AdaptivePosition = adaptivePosition, SmoothRotation = smoothRotation, AdaptiveRotation = adaptiveRotation, RegionScale = regionScale };
        }

        /// <summary>A part picked for a tracker would be turned down by the next calibration while the part is kept out of it.</summary>
        internal static void AllowAtCalibration(BasisBoneTrackedRole role)
        {
            BasisSettingsBinding<bool> allowed = BasisSettingsDefaults.GetCalibrationBinding(role);
            if (allowed != null && !allowed.RawValue)
            {
                allowed.SetValue(true);
            }
        }

        internal static void ResetToDefaults()
        {
            for (int Index = 0; Index < All.Length; Index++)
            {
                Bindings part = Find(All[Index]);
                part.Calibration.ResetToDefault();
                part.SmoothPosition?.ResetToDefault();
                part.AdaptivePosition?.ResetToDefault();
                part.SmoothRotation.ResetToDefault();
                part.AdaptiveRotation.ResetToDefault();
                part.RegionScale.ResetToDefault();
                part.ElbowSettle?.ResetToDefault();
            }
        }

        /// <summary>The rows of one part. With a device they follow it to whatever part it drives.</summary>
        internal sealed class Controls
        {
            private readonly PanelElementDescriptor _group;
            private readonly RectTransform _page;
            private readonly Action _onChanged;
            private readonly PanelToggle _calibration;
            private readonly SettingsProviderSmoothing.PartControls _smoothing;
            private readonly PanelSectionToggle _fine;
            private readonly PanelElementDescriptor _fineBody;
            private readonly TextMeshProUGUI _fineState;
            private PanelToggle _smoothPosition, _adaptivePosition, _smoothRotation, _adaptiveRotation;
            private PanelSlider _regionScale;
            private RectTransform _filters;
            private BasisBoneTrackedRole _role;
            private bool _showing;

            /// <param name="driver">The device whose row this is, which then says which part it is about. Null for a part without one.</param>
            public Controls(RectTransform parent, RectTransform page, BasisBoneTrackedRole role, Func<BasisInput> driver, Action onChanged)
            {
                bool named = driver != null;
                _page = page;
                _role = role;
                _onChanged = onChanged;
                _group = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
                _group.SetBackgroundVisible(false);
                if (!named)
                {
                    SettingsProviderDeviceList.HideHeader(_group);
                }
                _calibration = PanelToggle.CreateNewEntry(_group.ContentParent);
                _calibration.Descriptor.SetTitle(BasisLocalization.Get("settings.ik.title.useForCalibration"));
                _calibration.OnValueChanged += _ => Changed();
                _smoothing = new SettingsProviderSmoothing.PartControls(_group.ContentParent, page, role, driver, onChanged);
                if (!named)
                {
                    BasisSettingsBinding<float> settle = Find(role).ElbowSettle;
                    if (settle != null)
                    {
                        PanelSlider elbow = PanelSlider.CreateAndBind(_group.ContentParent, PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.smoothing.elbow"), 0f, 0.3f, false, 3, ValueDisplayMode.Raw), settle);
                        elbow.Descriptor.SetTooltip(BasisLocalization.Get("settings.smoothing.elbow.tooltip"));
                        elbow.Descriptor.AddSearchWords("settings.bodyTracking.armSwivelSmoothTime.title");
                        elbow.OnValueChanged += _ => _onChanged?.Invoke();
                    }
                    BuildFilters(_group.ContentParent);
                    return;
                }
                _group.SetDescription(BasisLocalization.Get("trackerLinking.parts.stays"));
                _fine = PanelSectionToggle.CreateNewEntry(_group.ContentParent);
                _fine.SetTitle(BasisLocalization.Get("settings.smoothing.fine"));
                _fine.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.parts.fine.tooltip"));
                _fineState = SettingsProviderDeviceList.CreateState(_fine.Descriptor);
                _fineBody = SettingsProviderDeviceList.CreateBody(_fine, _group.ContentParent, false, BuildFilters,
                    expanded => PanelElementDescriptor.RebuildLayoutChain(expanded ? _fineBody.ContentParent : _group.ContentParent, _page));
            }

            public void Show(BasisBoneTrackedRole? role)
            {
                _group.SetActive(role.HasValue);
                if (!role.HasValue)
                {
                    return;
                }
                _role = role.Value;
                Bindings part = Find(_role);
                if (_fine != null)
                {
                    _group.SetTitle(SettingsProviderTrackerSettings.FormatRole(_role));
                }
                _showing = true;
                _calibration.AssignBinding(part.Calibration);
                _calibration.Descriptor.SetTooltip(BasisLocalization.Get(IsHand(_role) ? "trackerLinking.parts.calibration.hand" : "trackerLinking.parts.calibration.tooltip"));
                _smoothing.Show(_role);
                ShowFilters();
                _showing = false;
            }

            private void BuildFilters(RectTransform content)
            {
                _filters = content;
                _smoothing.BuildFine(content);
                _smoothPosition = AddFilter(content, "settings.ik.title.smoothPosition", "settings.ik.title.smoothPosition.tooltip", null);
                _adaptivePosition = AddFilter(content, "trackerLinking.parts.adaptivePosition", "trackerLinking.parts.adaptive.tooltip", "settings.ik.title.euroFilteringPosition");
                _smoothRotation = AddFilter(content, "settings.ik.title.smoothRotation", "settings.ik.title.smoothRotation.tooltip", null);
                _adaptiveRotation = AddFilter(content, "trackerLinking.parts.adaptiveRotation", "trackerLinking.parts.adaptive.tooltip", "settings.ik.title.euroFilteringRotation");
                if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
                {
                    _regionScale = PanelSlider.CreateAndBind(content, PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.bodyTracking.calibSphereScale"), 0.1f, 5f, false, 2, ValueDisplayMode.Raw), Find(_role).RegionScale);
                    _regionScale.Descriptor.SetTooltip(BasisLocalization.Get("settings.bodyTracking.calibSphereScale.tooltip"));
                }
                _adaptivePosition.Descriptor.SearchStandIn = _smoothPosition.Descriptor;
                _adaptiveRotation.Descriptor.SearchStandIn = _smoothRotation.Descriptor;
                bool wasShowing = _showing;
                _showing = true;
                ShowFilters();
                _showing = wasShowing;
            }

            private PanelToggle AddFilter(RectTransform parent, string titleKey, string tooltipKey, string oldNameKey)
            {
                PanelToggle filter = PanelToggle.CreateNewEntry(parent);
                filter.Descriptor.SetTitle(BasisLocalization.Get(titleKey));
                filter.Descriptor.SetTooltip(BasisLocalization.Get(tooltipKey));
                if (oldNameKey != null)
                {
                    filter.Descriptor.AddSearchWords(oldNameKey);
                }
                filter.OnValueChanged += _ => Changed();
                return filter;
            }

            private void Changed()
            {
                if (_showing)
                {
                    return;
                }
                ShowRows();
                _onChanged?.Invoke();
                PanelElementDescriptor.RebuildLayoutChain(_filters != null && _filters.gameObject.activeInHierarchy ? _filters : _group.ContentParent, _page);
            }

            private void ShowFilters()
            {
                if (_filters != null)
                {
                    Bindings part = Find(_role);
                    if (part.SmoothPosition != null)
                    {
                        _smoothPosition.AssignBinding(part.SmoothPosition);
                        _adaptivePosition.AssignBinding(part.AdaptivePosition);
                    }
                    _smoothRotation.AssignBinding(part.SmoothRotation);
                    _adaptiveRotation.AssignBinding(part.AdaptiveRotation);
                    _regionScale?.AssignBinding(part.RegionScale);
                }
                ShowRows();
            }

            // Which kind of filter it is only counts while it is on.
            private void ShowRows()
            {
                Bindings part = Find(_role);
                if (_fineState != null)
                {
                    SettingsProviderDeviceList.SetLabel(_fineState, part.FiltersChanged ? BasisLocalization.Get("trackerLinking.devices.offset.changed") : string.Empty);
                }
                if (_filters == null)
                {
                    return;
                }
                bool position = part.SmoothPosition != null;
                _smoothPosition.Descriptor.SetActive(position);
                _adaptivePosition.Descriptor.SetActive(position && part.SmoothPosition.RawValue);
                _adaptiveRotation.Descriptor.SetActive(part.SmoothRotation.RawValue);
            }
        }
    }
}
