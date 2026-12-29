using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using TMPro;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>Which hand a device is, and which parts of it are left unused. One part of a row of <see cref="SettingsProviderDeviceList"/>.</summary>
    public static class SettingsProviderDeviceOverrides
    {
        private const string AutoEntry = "auto";
        private static readonly BasisDeviceIgnore[] Parts = { BasisDeviceIgnore.Pose, BasisDeviceIgnore.Buttons, BasisDeviceIgnore.Sticks, BasisDeviceIgnore.Fingers, BasisDeviceIgnore.Pointer };
        private static readonly string[] PartKeys = { "trackerLinking.deviceOverrides.parts.pose", "trackerLinking.deviceOverrides.parts.buttons", "trackerLinking.deviceOverrides.parts.sticks", "trackerLinking.deviceOverrides.parts.fingers", "trackerLinking.deviceOverrides.parts.pointer" };
        private static readonly string[] PartTooltipKeys = { "trackerLinking.deviceOverrides.parts.pose.tooltip", "trackerLinking.deviceOverrides.parts.buttons.tooltip", "trackerLinking.deviceOverrides.parts.sticks.tooltip", "trackerLinking.deviceOverrides.parts.fingers.tooltip", "trackerLinking.deviceOverrides.parts.pointer.tooltip" };

        internal sealed class Controls
        {
            private readonly string _key;
            private readonly PanelDropdown _hand;
            private readonly PanelSectionToggle _ignoreHeader;
            private readonly TextMeshProUGUI _ignoreState;
            private readonly PanelElementDescriptor _ignoreBody;
            // Made when the section is first opened.
            private PanelToggle _ignore;
            private PanelToggle[] _parts;
            private PanelToggle _calibration;
            /// <summary>The body part the device drives, whose calibration is switched here too. Null hides the switch.</summary>
            public BasisBoneTrackedRole? Part;
            private bool _syncing;

            /// <param name="named">Whether to say which device this is about, for a row that holds two.</param>
            public Controls(RectTransform parent, RectTransform page, BasisInput input, bool named)
            {
                string key = input.OverrideKey;
                _key = key;
                string name = named ? SettingsProviderTrackerSettings.TintedName(input) : null;

                if (input.IsHandDevice)
                {
                    _hand = PanelDropdown.CreateNewEntry(parent);
                    _hand.Descriptor.SetTitle(Get(".hand"));
                    _hand.Descriptor.SetTooltip(Get(".hand.tooltip"));
                    _hand.ShareHooks = new PanelShareHooks { LocationOnly = true };
                    _hand.AssignEntries(
                        new List<string> { AutoEntry, BasisBoneTrackedRole.LeftHand.ToString(), BasisBoneTrackedRole.RightHand.ToString() },
                        new List<string> { Get(".hand.auto"), Get(".hand.left"), Get(".hand.right") },
                        new List<string> { Get(".hand.auto.tooltip"), Get(".hand.left.tooltip"), Get(".hand.right.tooltip") });
                    _hand.OnValueChanged += value =>
                    {
                        if (_syncing)
                        {
                            return;
                        }
                        if (string.IsNullOrEmpty(value) || value == AutoEntry)
                        {
                            BasisDeviceOverrides.ClearHand(key);
                        }
                        else if (Enum.TryParse(value, out BasisBoneTrackedRole role))
                        {
                            BasisDeviceOverrides.SetHand(key, role);
                        }
                    };
                }

                _ignoreHeader = PanelSectionToggle.CreateNewEntry(parent);
                _ignoreHeader.SetTitle(Get(".ignore"));
                _ignoreHeader.Descriptor.SetTooltip(Get(".ignore.tooltip"));
                if (name != null)
                {
                    _ignoreHeader.Descriptor.SetRichDescription(name);
                }
                _ignoreState = SettingsProviderDeviceList.CreateState(_ignoreHeader.Descriptor);
                _ignoreBody = SettingsProviderDeviceList.CreateBody(_ignoreHeader, parent, false, content => BuildIgnore(content, key),
                    expanded => PanelElementDescriptor.RebuildLayoutChain(expanded ? _ignoreBody.ContentParent : parent, page));
            }

            public void Settle(RectTransform row)
            {
                if (_ignoreHeader.Expanded)
                {
                    PanelElementDescriptor.RebuildLayoutChain(_ignoreBody.ContentParent, row);
                }
            }

            private void BuildIgnore(RectTransform parent, string key)
            {
                _ignore = PanelToggle.CreateNewEntry(parent);
                _ignore.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.devices.ignoreWhole"));
                _ignore.Descriptor.SetTooltip(Get(".ignore.tooltip"));
                _ignore.Descriptor.SetDescription(BasisLocalization.Get("trackerLinking.devices.ignore.description"));
                _ignore.ShareHooks = new PanelShareHooks { LocationOnly = true };
                _ignore.OnValueChanged += value =>
                {
                    if (!_syncing)
                    {
                        BasisDeviceOverrides.SetIgnorePart(key, BasisDeviceIgnore.Device, value);
                    }
                };

                PanelElementDescriptor uses = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
                uses.SetBackgroundVisible(false);
                uses.SetTitle(BasisLocalization.Get("trackerLinking.devices.use"));
                _parts = new PanelToggle[Parts.Length];
                for (int index = 0; index < Parts.Length; index++)
                {
                    BasisDeviceIgnore part = Parts[index];
                    PanelToggle use = PanelToggle.CreateNewEntry(uses.ContentParent);
                    use.Descriptor.SetTitle(BasisLocalization.Get(PartKeys[index]));
                    use.Descriptor.SetTooltip(BasisLocalization.Get(PartTooltipKeys[index]));
                    use.Descriptor.AddSearchWords("trackerLinking.deviceOverrides.parts");
                    use.ShareHooks = new PanelShareHooks { LocationOnly = true };
                    use.OnValueChanged += value =>
                    {
                        if (!_syncing)
                        {
                            BasisDeviceOverrides.SetIgnorePart(key, part, !value);
                        }
                    };
                    _parts[index] = use;
                }
                _calibration = PanelToggle.CreateNewEntry(uses.ContentParent);
                _calibration.Descriptor.SetTitle(BasisLocalization.Get("settings.ik.title.useForCalibration"));
                Apply();
            }

            public void Apply()
            {
                _syncing = true;
                if (_hand != null && !_hand.IsReleased)
                {
                    _hand.SetValueWithoutNotify(BasisDeviceOverrides.TryGetHand(_key, out BasisBoneTrackedRole hand) ? hand.ToString() : AutoEntry);
                }
                BasisDeviceIgnore ignore = BasisDeviceOverrides.GetIgnore(_key);
                bool wholeDevice = (ignore & BasisDeviceIgnore.Device) != 0;
                SettingsProviderDeviceList.SetLabel(_ignoreState, IgnoredText(ignore, wholeDevice));
                if (_ignore != null && !_ignore.IsReleased)
                {
                    _ignore.SetValueWithoutNotify(wholeDevice);
                }
                for (int index = 0; _parts != null && index < _parts.Length; index++)
                {
                    PanelToggle use = _parts[index];
                    if (use != null && !use.IsReleased)
                    {
                        use.SetValueWithoutNotify((ignore & Parts[index]) == 0);
                        use.SetInteractable(!wholeDevice);
                    }
                }
                if (_calibration != null && !_calibration.IsReleased)
                {
                    _calibration.Descriptor.SetActive(Part.HasValue);
                    if (Part.HasValue)
                    {
                        _calibration.AssignBinding(SettingsProviderBodyParts.Find(Part.Value).Calibration);
                        _calibration.Descriptor.SetTooltip(BasisLocalization.Get(SettingsProviderBodyParts.IsHand(Part.Value) ? "trackerLinking.parts.calibration.hand" : "trackerLinking.parts.calibration.tooltip"));
                    }
                }
                _syncing = false;
            }
        }

        private static string IgnoredText(BasisDeviceIgnore ignore, bool wholeDevice)
        {
            if (wholeDevice)
            {
                return Get(".status.ignored");
            }
            string text = null;
            for (int index = 0; index < Parts.Length; index++)
            {
                if ((ignore & Parts[index]) != 0)
                {
                    text = text == null ? BasisLocalization.Get(PartKeys[index]) : text + ", " + BasisLocalization.Get(PartKeys[index]);
                }
            }
            return text ?? BasisLocalization.Get("trackerLinking.devices.offset.none");
        }

        private static string Get(string suffix)
        {
            return BasisLocalization.Get("trackerLinking.deviceOverrides" + suffix);
        }
    }
}
