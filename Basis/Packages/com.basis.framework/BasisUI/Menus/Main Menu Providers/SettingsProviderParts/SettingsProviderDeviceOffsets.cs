using System;
using Basis.Scripts.Device_Management;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>Where a device sits compared to the real one, or the avatar's hand or the laser compared to its controller. One part of a row of <see cref="SettingsProviderDeviceList"/>.</summary>
    public static class SettingsProviderDeviceOffsets
    {
        private const string PositionTooltip = "trackerLinking.deviceOffsets.position.tooltip";
        private const string RotationTooltip = "trackerLinking.deviceOffsets.rotation.tooltip";
        private const float AxisRowHeight = 80f;
        private static readonly string[] AxisNames = { "X", "Y", "Z" };
        private static readonly BasisDeviceOffsetAxes[] PositionAxes = { BasisDeviceOffsetAxes.PositionX, BasisDeviceOffsetAxes.PositionY, BasisDeviceOffsetAxes.PositionZ };
        private static readonly BasisDeviceOffsetAxes[] RotationAxes = { BasisDeviceOffsetAxes.RotationX, BasisDeviceOffsetAxes.RotationY, BasisDeviceOffsetAxes.RotationZ };

        internal enum Kind
        {
            Device,
            Hand,
            Pointer
        }

        internal static string TitleKey(Kind kind)
        {
            return kind == Kind.Hand ? "trackerLinking.devices.handOffset" : kind == Kind.Pointer ? "trackerLinking.devices.pointerOffset" : "trackerLinking.devices.offset";
        }

        internal static bool HasOffset(string key)
        {
            return key != null && BasisDeviceOffsets.TryGet(key, out Vector3 position, out Quaternion rotation) && !BasisDeviceOffsetMath.IsIdentity(position, rotation);
        }

        internal sealed class Controls
        {
            private readonly Func<string> _currentKey;
            // Only the device itself is something to grab in the world.
            private readonly bool _grabs;
            private readonly PanelSlider[] _position;
            private readonly PanelSlider[] _rotation;
            private readonly PanelButton[] _positionGrab;
            private readonly PanelButton[] _rotationGrab;
            private readonly PanelButton _reset;
            private bool _syncing;
            private bool _driven;

            /// <param name="currentKey">The offset this row edits, or null while the device has none. It changes with the body part the device drives.</param>
            public Controls(RectTransform parent, Func<string> currentKey, Kind kind)
            {
                _currentKey = currentKey;
                _grabs = kind == Kind.Device;
                string positionTooltip = _grabs ? PositionTooltip : TitleKey(kind) + ".position.tooltip", rotationTooltip = _grabs ? RotationTooltip : TitleKey(kind) + ".rotation.tooltip";
                float limit = BasisDeviceOffsetMath.PositionLimit;
                _position = new[]
                {
                    CreateSlider(parent, "trackerLinking.deviceOffsets.positionX", positionTooltip, -limit, limit, 3, ValueDisplayMode.Meters),
                    CreateSlider(parent, "trackerLinking.deviceOffsets.positionY", positionTooltip, -limit, limit, 3, ValueDisplayMode.Meters),
                    CreateSlider(parent, "trackerLinking.deviceOffsets.positionZ", positionTooltip, -limit, limit, 3, ValueDisplayMode.Meters),
                };
                _positionGrab = _grabs ? CreateAxisRow(parent, "trackerLinking.deviceOffsets.grabPosition", "trackerLinking.deviceOffsets.grabPosition.description") : null;

                float pitch = BasisDeviceOffsetMath.PitchLimit;
                _rotation = new[]
                {
                    CreateSlider(parent, "trackerLinking.deviceOffsets.rotationX", rotationTooltip, -pitch, pitch, 1, ValueDisplayMode.Degrees),
                    CreateSlider(parent, "trackerLinking.deviceOffsets.rotationY", rotationTooltip, -180f, 180f, 1, ValueDisplayMode.Degrees),
                    CreateSlider(parent, "trackerLinking.deviceOffsets.rotationZ", rotationTooltip, -180f, 180f, 1, ValueDisplayMode.Degrees),
                };
                _rotationGrab = _grabs ? CreateAxisRow(parent, "trackerLinking.deviceOffsets.grabRotation", "trackerLinking.deviceOffsets.grabRotation.description") : null;

                _reset = PanelButton.CreateNew(parent);
                Basis.Scripts.UI.BasisExactClick.Mark(_reset);
                _reset.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.deviceOffsets.reset"));
                _reset.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.deviceOffsets.reset.tooltip"));
                _reset.OnClicked += () =>
                {
                    string key = _currentKey();
                    if (key != null)
                    {
                        BasisDeviceOffsets.Clear(key, null);
                    }
                };

                for (int axis = 0; axis < 3; axis++)
                {
                    WireSlider(_position[axis]);
                    WireSlider(_rotation[axis]);
                    if (_grabs)
                    {
                        WireAxis(_positionGrab[axis], PositionAxes[axis]);
                        WireAxis(_rotationGrab[axis], RotationAxes[axis]);
                    }
                }
                Refresh();
            }

            public void Refresh()
            {
                if (_reset == null || _reset.IsReleased)
                {
                    return;
                }
                string key = _currentKey();
                ShowValues(key);
                bool canGrab = key != null && BasisDeviceOffsetEditor.HasGrabbingHand();
                bool selected = key != null && BasisDeviceOffsetEditor.SelectedKey == key;
                string unavailable = canGrab ? null : BasisLocalization.Get("trackerLinking.deviceOffsets.grab.unavailable");
                for (int axis = 0; axis < 3; axis++)
                {
                    _position[axis].SetInteractable(key != null);
                    _rotation[axis].SetInteractable(key != null);
                    if (_grabs)
                    {
                        ShowAxis(_positionGrab[axis], PositionAxes[axis], selected, canGrab, unavailable);
                        ShowAxis(_rotationGrab[axis], RotationAxes[axis], selected, canGrab, unavailable);
                    }
                }
                _reset.SetInteractable(HasOffset(key));
            }

            public void HandleOffsetChanged(object source)
            {
                if (ReferenceEquals(source, this) || _reset == null || _reset.IsReleased)
                {
                    return;
                }
                string key = _currentKey();
                ShowValues(key);
                _reset.SetInteractable(HasOffset(key));
            }

            private void ShowValues(string key)
            {
                BasisDeviceOffsets.TryGet(key, out Vector3 offsetPosition, out Quaternion offsetRotation);
                bool drive = key != null && BasisDeviceOffsetEditor.IsGrabbing && BasisDeviceOffsetEditor.TargetKey == key;
                Vector3 euler = BasisDeviceOffsetMath.ToEuler(offsetRotation);
                _syncing = true;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (drive != _driven)
                    {
                        _position[axis].SetExternalDrive(drive);
                        _rotation[axis].SetExternalDrive(drive);
                    }
                    _position[axis].SetValueWithoutNotify(offsetPosition[axis]);
                    _rotation[axis].SetValueWithoutNotify(euler[axis]);
                }
                _driven = drive;
                _syncing = false;
            }

            private void ApplyFromSliders(bool persist)
            {
                string key = _currentKey();
                if (_syncing || key == null)
                {
                    return;
                }
                Vector3 offsetPosition = new Vector3(_position[0].SliderComponent.value, _position[1].SliderComponent.value, _position[2].SliderComponent.value);
                Quaternion offsetRotation = BasisDeviceOffsetMath.FromEuler(new Vector3(_rotation[0].SliderComponent.value, _rotation[1].SliderComponent.value, _rotation[2].SliderComponent.value));
                BasisDeviceOffsets.Set(key, offsetPosition, offsetRotation, persist, this);
                _reset.SetInteractable(HasOffset(key));
            }

            private void WireSlider(PanelSlider slider)
            {
                slider.SliderComponent.onValueChanged.AddListener(_ => ApplyFromSliders(false));
                slider.OnValueChanged += _ => ApplyFromSliders(true);
            }

            /// <summary>Only one device can be grabbed at a time. Picking an axis here ends the grabbing of another device.</summary>
            private void WireAxis(PanelButton button, BasisDeviceOffsetAxes axis)
            {
                button.OnClicked += () =>
                {
                    string key = _currentKey();
                    if (key == null)
                    {
                        return;
                    }
                    if (BasisDeviceOffsetEditor.SelectedKey != key)
                    {
                        BasisDeviceOffsetEditor.SetEditAxes(BasisDeviceOffsetAxes.None);
                        BasisDeviceOffsetEditor.Select(key);
                    }
                    BasisDeviceOffsetEditor.SetAxisEnabled(axis, !BasisDeviceOffsetEditor.IsAxisEnabled(axis));
                };
            }
        }

        private static PanelSlider CreateSlider(RectTransform container, string titleKey, string tooltipKey, float min, float max, int decimals, ValueDisplayMode mode)
        {
            PanelSlider slider = PanelSlider.CreateNew(PanelSlider.SliderStyles.Entry, container);
            slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(titleKey), min, max, false, decimals, mode));
            slider.Descriptor.SetTooltip(BasisLocalization.Get(tooltipKey));
            slider.SetResetDefault(0f);
            slider.ShareHooks = new PanelShareHooks { LocationOnly = true };
            slider.SetValueWithoutNotify(0f);
            return slider;
        }

        private static PanelButton[] CreateAxisRow(RectTransform container, string titleKey, string descriptionKey)
        {
            PanelElementDescriptor group = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
            group.SetBackgroundVisible(false);
            group.SetTitle(BasisLocalization.Get(titleKey));
            group.SetDescription(BasisLocalization.Get(descriptionKey));
            PanelTabGroup row = PanelTabGroup.CreateNew(group.ContentParent, LayoutDirection.HorizontalNoBackground);
            row.Descriptor.SetHeight(AxisRowHeight);
            string tooltip = BasisLocalization.Get("trackerLinking.deviceOffsets.grabAxis.tooltip");
            PanelButton[] buttons = new PanelButton[AxisNames.Length];
            for (int axis = 0; axis < AxisNames.Length; axis++)
            {
                PanelButton button = PanelButton.CreateNew(PanelButton.ButtonStyles.StandardButton, row.TabButtonParent);
                button.Descriptor.SetTitle("<b><color=#" + ColorUtility.ToHtmlStringRGB(BasisDeviceOffsetEditor.AxisColor(axis)) + ">" + AxisNames[axis] + "</color></b>");
                button.ButtonStyling.SetIndicatorStyle("Indicator");
                button.Descriptor.SetTooltip(tooltip);
                buttons[axis] = button;
            }
            return buttons;
        }

        private static void ShowAxis(PanelButton button, BasisDeviceOffsetAxes axis, bool selected, bool canGrab, string unavailable)
        {
            bool enabled = selected && BasisDeviceOffsetEditor.IsAxisEnabled(axis);
            if (button.ButtonStyling != null)
            {
                button.ButtonStyling.ShowIndicator(enabled);
            }
            button.SetInteractable(enabled || canGrab, enabled || canGrab ? null : unavailable);
        }
    }
}
