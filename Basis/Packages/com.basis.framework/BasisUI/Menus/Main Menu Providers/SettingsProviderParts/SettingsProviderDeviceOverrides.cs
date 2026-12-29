using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>Which hand a device is, and which parts of it are left unused. One part of a row of <see cref="SettingsProviderDeviceList"/>.</summary>
    public static class SettingsProviderDeviceOverrides
    {
        private const string AutoEntry = "auto";
        private const string StandardPartStyle = "Button Standard";
        private const string IgnoredPartStyle = "Button Danger";
        private const float PartsRowHeight = 80f;
        private static readonly BasisDeviceIgnore[] Parts = { BasisDeviceIgnore.Pose, BasisDeviceIgnore.Buttons, BasisDeviceIgnore.Sticks, BasisDeviceIgnore.Fingers, BasisDeviceIgnore.Pointer };
        private static readonly string[] PartKeys = { "trackerLinking.deviceOverrides.parts.pose", "trackerLinking.deviceOverrides.parts.buttons", "trackerLinking.deviceOverrides.parts.sticks", "trackerLinking.deviceOverrides.parts.fingers", "trackerLinking.deviceOverrides.parts.pointer" };
        private static readonly string[] PartTooltipKeys = { "trackerLinking.deviceOverrides.parts.pose.tooltip", "trackerLinking.deviceOverrides.parts.buttons.tooltip", "trackerLinking.deviceOverrides.parts.sticks.tooltip", "trackerLinking.deviceOverrides.parts.fingers.tooltip", "trackerLinking.deviceOverrides.parts.pointer.tooltip" };

        internal sealed class Controls
        {
            private readonly string _key;
            private readonly PanelDropdown _hand;
            private readonly PanelToggle _ignore;
            private readonly PanelButton[] _partButtons;
            private bool _syncing;

            /// <param name="named">Whether to say which device this is about, for a row that holds two.</param>
            public Controls(RectTransform parent, BasisInput input, bool named)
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

                _ignore = PanelToggle.CreateNewEntry(parent);
                _ignore.Descriptor.SetTitle(Get(".ignore"));
                _ignore.Descriptor.SetTooltip(Get(".ignore.tooltip"));
                _ignore.Descriptor.SetRichDescription(name ?? BasisLocalization.Get("trackerLinking.devices.ignore.description"));
                _ignore.ShareHooks = new PanelShareHooks { LocationOnly = true };
                _ignore.OnValueChanged += value =>
                {
                    if (!_syncing)
                    {
                        BasisDeviceOverrides.SetIgnorePart(key, BasisDeviceIgnore.Device, value);
                    }
                };

                PanelElementDescriptor partsGroup = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
                partsGroup.SetBackgroundVisible(false);
                partsGroup.SetTitle(BasisLocalization.Get("trackerLinking.devices.ignoreOnly"));
                partsGroup.SetRichDescription(name ?? Get(".parts.description"));
                partsGroup.SetTooltip(SettingsProviderDeviceList.WithOldName("trackerLinking.deviceOverrides.parts.tooltip", "trackerLinking.deviceOverrides.parts"));
                PanelTabGroup partsRow = PanelTabGroup.CreateNew(partsGroup.ContentParent, LayoutDirection.HorizontalNoBackground);
                partsRow.Descriptor.SetHeight(PartsRowHeight);
                _partButtons = new PanelButton[Parts.Length];
                for (int index = 0; index < Parts.Length; index++)
                {
                    BasisDeviceIgnore part = Parts[index];
                    PanelButton button = PanelButton.CreateNew(PanelButton.ButtonStyles.StandardButton, partsRow.TabButtonParent);
                    button.Descriptor.SetTitle(BasisLocalization.Get(PartKeys[index]));
                    button.Descriptor.SetTooltip(BasisLocalization.Get(PartTooltipKeys[index]));
                    button.OnClicked += () => BasisDeviceOverrides.SetIgnorePart(key, part, (BasisDeviceOverrides.GetIgnore(key) & part) == 0);
                    _partButtons[index] = button;
                }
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
                if (!_ignore.IsReleased)
                {
                    _ignore.SetValueWithoutNotify(wholeDevice);
                }
                for (int index = 0; index < _partButtons.Length; index++)
                {
                    PanelButton button = _partButtons[index];
                    if (button == null || button.IsReleased)
                    {
                        continue;
                    }
                    if (button.ButtonStyling != null)
                    {
                        string style = (ignore & Parts[index]) != 0 ? IgnoredPartStyle : StandardPartStyle;
                        if (button.ButtonStyling.ColorStyle != style)
                        {
                            button.ButtonStyling.SetStyle(style);
                        }
                    }
                    button.SetInteractable(!wholeDevice);
                }
                _syncing = false;
            }
        }

        private static string Get(string suffix)
        {
            return BasisLocalization.Get("trackerLinking.deviceOverrides" + suffix);
        }
    }
}
