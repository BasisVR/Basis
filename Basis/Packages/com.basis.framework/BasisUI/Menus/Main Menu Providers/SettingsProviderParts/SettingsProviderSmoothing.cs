using System;
using System.Collections.Generic;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// The two layers of smoothing: one for a device and what is on it, one for the body part it drives. Both are chosen in the
    /// rows of <see cref="SettingsProviderDeviceList"/>, and both go by the kind of device until the player says otherwise.
    /// </summary>
    internal static class SettingsProviderSmoothing
    {
        private const string Key = "settings.smoothing.", PresetKey = "settings.bodyTracking.smoothing.preset.";
        private const string PositionHzTitle = "settings.bodyTracking.posSmoothingHz.title", RotationHzTitle = "settings.bodyTracking.rotSmoothingHz.title", DerivativeTitle = "settings.bodyTracking.derivativeCutoff.title";
        private const float AmountMax = 10f, CutoffMin = 0.1f, CutoffMax = 10f;

        private static string Get(string name) => BasisLocalization.Get(Key + name);
        private static string PresetName(string preset) => BasisLocalization.Get(PresetKey + preset.ToLowerInvariant());
        private static string AutoLabel(string preset) => preset == null ? PresetName(BasisSmoothingProfiles.PresetAuto) : $"{PresetName(BasisSmoothingProfiles.PresetAuto)} ({PresetName(preset)})";

        public static void ResetToDefaults()
        {
            for (int Index = 0; Index < BasisSettingsDefaults.BodySmoothing.Length; Index++)
            {
                BasisSettingsDefaults.BodySmoothingBindings part = BasisSettingsDefaults.BodySmoothing[Index];
                part.Preset.ResetToDefault();
                part.Amount.ResetToDefault();
                part.MinCutoff.ResetToDefault();
                part.Beta.ResetToDefault();
                part.DerivativeCutoff.ResetToDefault();
                part.PositionHz.ResetToDefault();
                part.RotationHz.ResetToDefault();
            }
        }

        /// <summary>Whether the player set a smoothing for this body part.</summary>
        internal static bool HasChoice(BasisBoneTrackedRole role)
        {
            return BasisSettingsDefaults.TryGetBodySmoothing(role, out BasisSettingsDefaults.BodySmoothingBindings part) && (!BasisSmoothingProfiles.IsAuto(part.Preset.RawValue) || AmountSet(part.Amount.RawValue));
        }

        private static bool AmountSet(float amount) => !Mathf.Approximately(amount, BasisSmoothingValues.Default.Amount);
        // An amount from before it was part of Custom still counts with the other profiles, so there it is shown too.
        private static bool ShowsAmount(string preset, float amount) => BasisSmoothingProfiles.IsCustom(preset) || (AmountSet(amount) && !BasisSmoothingProfiles.IsOff(preset));

        internal static float SteadinessOf(float cutoff) => Mathf.Clamp01((CutoffMax - cutoff) / (CutoffMax - CutoffMin)) * 100f;
        internal static float CutoffOf(float steadiness) => CutoffMax - Mathf.Clamp01(steadiness / 100f) * (CutoffMax - CutoffMin);

        // ---- Rows --------------------------------------------------------------------------------

        /// <summary>The choice of a profile, whose Automatic says what that comes to at the moment.</summary>
        private sealed class PresetRow
        {
            public readonly PanelDropdown Dropdown;
            private readonly Func<string> _automatic;
            private string _shown;
            private bool _filled;

            public PresetRow(RectTransform parent, string title, string tooltip, Func<string> automatic, bool measured)
            {
                _automatic = automatic;
                Dropdown = PanelDropdown.CreateNewEntry(parent);
                Dropdown.Descriptor.SetTitle(Get(title));
                Dropdown.Descriptor.SetTooltip(measured ? Get(tooltip) + "\n" + Get("now.description") : Get(tooltip));
                if (measured)
                {
                    Dropdown.Descriptor.AddSearchWords(Key + "now");
                }
                Refresh();
            }

            public void Refresh()
            {
                if (Dropdown == null || Dropdown.IsReleased || (_filled && Dropdown.DropdownComponent.IsExpanded))
                {
                    return;
                }
                string automatic = _automatic();
                if (_filled && automatic == _shown)
                {
                    return;
                }
                _filled = true;
                _shown = automatic;
                string[] presets = BasisSmoothingProfiles.PresetOrder;
                List<string> labels = new List<string>(presets.Length), tooltips = new List<string>(presets.Length);
                for (int Index = 0; Index < presets.Length; Index++)
                {
                    labels.Add(BasisSmoothingProfiles.IsAuto(presets[Index]) ? AutoLabel(automatic) : PresetName(presets[Index]));
                    tooltips.Add(BasisLocalization.Get(PresetKey + presets[Index].ToLowerInvariant() + ".tooltip"));
                }
                Dropdown.AssignEntries(new List<string>(presets), labels, tooltips);
            }
        }

        /// <summary>The finer values of Custom.</summary>
        private sealed class FineRows
        {
            public readonly PanelSlider Rest, CatchUp, PositionHz, RotationHz, Derivative;

            public FineRows(RectTransform parent, PanelElementDescriptor standIn)
            {
                Rest = Add(parent, Get("rest"), Get("rest.tooltip"), 0f, 100f, 0, ValueDisplayMode.PercentageAsSet, standIn, "settings.bodyTracking.minCutoff.title");
                CatchUp = Add(parent, Get("catchUp"), Get("catchUp.tooltip"), 0f, 10f, 2, ValueDisplayMode.Percentage, standIn, "settings.bodyTracking.beta.title");
                PositionHz = Add(parent, BasisLocalization.Get(PositionHzTitle), BasisLocalization.Get(PositionHzTitle + ".tooltip"), 0.01f, 60f, 2, ValueDisplayMode.Raw, standIn, null);
                RotationHz = Add(parent, BasisLocalization.Get(RotationHzTitle), BasisLocalization.Get(RotationHzTitle + ".tooltip"), 0.01f, 60f, 2, ValueDisplayMode.Raw, standIn, null);
                if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
                {
                    Derivative = Add(parent, BasisLocalization.Get(DerivativeTitle), BasisLocalization.Get(DerivativeTitle + ".tooltip"), 0.1f, 10f, 2, ValueDisplayMode.Raw, standIn, null);
                }
            }

            public void SetVisible(bool custom, bool hz)
            {
                Rest.Descriptor.SetActive(custom);
                CatchUp.Descriptor.SetActive(custom);
                PositionHz.Descriptor.SetActive(custom && hz);
                RotationHz.Descriptor.SetActive(custom && hz);
                Derivative?.Descriptor.SetActive(custom);
            }
        }

        private static PanelSlider Add(RectTransform parent, string title, string tooltip, float min, float max, int decimals, ValueDisplayMode display, PanelElementDescriptor standIn, string oldNameKey)
        {
            PanelSlider slider = PanelSlider.CreateNew(PanelSlider.SliderStyles.Entry, parent);
            slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(title, min, max, false, decimals, display));
            SettingsProviderGraphicsRows.WidenTitle(slider);
            slider.Descriptor.SetTooltip(tooltip);
            slider.Descriptor.SearchStandIn = standIn;
            if (oldNameKey != null)
            {
                slider.Descriptor.AddSearchWords(oldNameKey);
            }
            return slider;
        }

        private static PanelSlider AddAmount(RectTransform parent, PanelElementDescriptor standIn)
        {
            return Add(parent, Get("amount"), Get("amount.tooltip"), 0f, AmountMax, 1, ValueDisplayMode.Raw, standIn, "settings.bodyTracking.smoothingStrength.title");
        }

        // ---- What it does right now --------------------------------------------------------------

        private static string ReadoutText(BasisSmoothingMeter meter)
        {
            bool shaking = meter.TryGetShaking(out float millimetres), delay = meter.TryGetDelay(out float milliseconds);
            string text = BasisLocalization.Get(Key + "readout", shaking ? millimetres.ToString("0.0") + " mm" : "-", delay ? Mathf.RoundToInt(milliseconds) + " ms" : "-");
            return SettingsProviderTrackerSettings.Tint(shaking || delay
                ? SettingsProviderTrackerSettings.PaletteColor(p => p.SuccessColor, new Color(0.09f, 0.8f, 0.47f))
                : SettingsProviderTrackerSettings.PaletteColor(p => p.FontColor2, SettingsProviderTrackerSettings.MutedFallback), text);
        }

        private static bool ShowReadout(PanelDropdown row, BasisSmoothingMeter meter)
        {
            string text = meter.Device != null ? ReadoutText(meter) : string.Empty;
            bool taller = string.IsNullOrEmpty(row.Descriptor.Description) != string.IsNullOrEmpty(text);
            row.Descriptor.SetRichDescription(text);
            return taller;
        }

        // Only the turn of a shoulder is used, so there is no way to say in millimetres what is left.
        private static bool MeasuresBody(BasisInput device) => BasisLocalRigDriver.TryGetBodyPart(device, out BasisBoneTrackedRole role) && role != BasisBoneTrackedRole.LeftShoulder && role != BasisBoneTrackedRole.RightShoulder;

        // ---- A device ----------------------------------------------------------------------------

        /// <summary>What a device itself is shown with: a hand and its controller, or the model of a tracker.</summary>
        internal sealed class DeviceControls
        {
            private readonly Func<BasisInput> _driver;
            private readonly PresetRow _preset;
            private readonly PanelSlider _amount;
            private readonly PanelSectionToggle _fine;
            private readonly PanelElementDescriptor _fineBody;
            private readonly BasisSmoothingMeter _meter;
            private readonly RectTransform _page;
            private FineRows _values;
            private bool _syncing;

            public DeviceControls(RectTransform parent, RectTransform page, Func<BasisInput> driver)
            {
                _driver = driver;
                _page = page;
                _preset = new PresetRow(parent, "tracker", "device.tracker.tooltip", Automatic, true);
                _preset.Dropdown.ShareHooks = new PanelShareHooks { LocationOnly = true };
                _preset.Dropdown.OnValueChanged += value => Store(value, null);
                _amount = Follow(AddAmount(parent, _preset.Dropdown.Descriptor), BasisSmoothingValues.Default.Amount, (ref BasisSmoothingValues values, float value) => values.Amount = value);
                _fine = PanelSectionToggle.CreateNewEntry(parent);
                _fine.SetTitle(Get("fine"));
                _fine.Descriptor.SetTooltip(Get("fine.tooltip"));
                _fine.Descriptor.SearchStandIn = _preset.Dropdown.Descriptor;
                _fineBody = SettingsProviderDeviceList.CreateBody(_fine, parent, false, BuildFine, expanded => PanelElementDescriptor.RebuildLayoutChain(expanded ? _fineBody.ContentParent : parent, _page));
                SmoothingReadout readout = _preset.Dropdown.gameObject.AddComponent<SmoothingReadout>();
                _meter = readout.Add();
                readout.OnRefresh = Refresh;
            }

            private delegate void Setter(ref BasisSmoothingValues values, float value);

            private PanelSlider Follow(PanelSlider slider, float standard, Setter set)
            {
                if (slider == null)
                {
                    return null;
                }
                slider.ShareHooks = new PanelShareHooks { LocationOnly = true };
                slider.SetResetDefault(standard);
                slider.OnValueChanged += value => Store(null, (ref BasisSmoothingValues values) => set(ref values, value));
                return slider;
            }

            private delegate void Change(ref BasisSmoothingValues values);

            private void Store(string preset, Change change)
            {
                BasisInput device = _driver();
                if (_syncing || device == null)
                {
                    return;
                }
                BasisDeviceSmoothing now = device.TrackerSmoothing ?? BasisDeviceSmoothing.Auto;
                BasisSmoothingValues values = now.Values;
                change?.Invoke(ref values);
                BasisDeviceOverrides.SetSmoothing(device.OverrideKey, new BasisDeviceSmoothing(preset ?? now.Preset, values));
                Apply();
                PanelElementDescriptor.RebuildLayoutChain(_preset.Dropdown.transform.parent as RectTransform, _page);
            }

            private void BuildFine(RectTransform content)
            {
                BasisSmoothingValues standard = BasisSmoothingValues.Default;
                _values = new FineRows(content, _preset.Dropdown.Descriptor);
                Follow(_values.Rest, SteadinessOf(standard.MinCutoff), (ref BasisSmoothingValues values, float value) => values.MinCutoff = CutoffOf(value));
                Follow(_values.CatchUp, standard.Beta, (ref BasisSmoothingValues values, float value) => values.Beta = value);
                Follow(_values.PositionHz, standard.PositionHz, (ref BasisSmoothingValues values, float value) => values.PositionHz = value);
                Follow(_values.RotationHz, standard.RotationHz, (ref BasisSmoothingValues values, float value) => values.RotationHz = value);
                Follow(_values.Derivative, standard.DerivativeCutoff, (ref BasisSmoothingValues values, float value) => values.DerivativeCutoff = value);
                Apply();
            }

            private string Automatic()
            {
                BasisInput device = _driver();
                return device == null ? null : BasisLocalRigDriver.DrivesHand(device) ? BasisSmoothingProfiles.PresetForHardware(device.TrackingHardware) : BasisSmoothingProfiles.PresetOff;
            }

            /// <summary>Takes over what the device has now.</summary>
            public void Apply()
            {
                BasisInput device = _driver();
                bool reached = BasisLocalRigDriver.HasTrackerLayer(device);
                BasisDeviceSmoothing now = (reached ? device.TrackerSmoothing : null) ?? BasisDeviceSmoothing.Auto;
                BasisSmoothingValues values = now.Values;
                bool wasSyncing = _syncing, custom = reached && BasisSmoothingProfiles.IsCustom(now.Preset);
                _syncing = true;
                _preset.Dropdown.Descriptor.SetActive(reached);
                _preset.Dropdown.SetValueWithoutNotify(now.Preset);
                _amount.Descriptor.SetActive(reached && ShowsAmount(now.Preset, values.Amount));
                _amount.SetSliderMax(Mathf.Max(AmountMax, values.Amount));
                _amount.SetValueWithoutNotify(values.Amount);
                _fine.gameObject.SetActive(custom);
                _fineBody.SetActive(custom && _fine.Expanded);
                if (_values != null)
                {
                    // Only a hand can run the plain filter in this layer.
                    _values.SetVisible(custom, reached && BasisLocalRigDriver.DrivesHand(device) && device.TryGetRole(out BasisBoneTrackedRole role) && BasisLocalRigDriver.UsesPlainFilter(role));
                    _values.Rest.SetValueWithoutNotify(SteadinessOf(values.MinCutoff));
                    _values.CatchUp.SetValueWithoutNotify(values.Beta);
                    _values.PositionHz.SetValueWithoutNotify(values.PositionHz);
                    _values.RotationHz.SetValueWithoutNotify(values.RotationHz);
                    _values.Derivative?.SetValueWithoutNotify(values.DerivativeCutoff);
                }
                _syncing = wasSyncing;
                Refresh();
            }

            private void Refresh()
            {
                if (_preset.Dropdown == null || _preset.Dropdown.IsReleased || !_preset.Dropdown.gameObject.activeSelf)
                {
                    _meter.Follow(null, false);
                    return;
                }
                BasisInput device = _driver();
                _meter.Follow(MeasuresDevice(device) ? device : null, false);
                bool wasSyncing = _syncing;
                _syncing = true;
                _preset.Refresh();
                _syncing = wasSyncing;
                if (ShowReadout(_preset.Dropdown, _meter) && _preset.Dropdown.gameObject.activeInHierarchy)
                {
                    PanelElementDescriptor.RebuildLayoutChain(_preset.Dropdown.transform.parent as RectTransform, _page);
                }
            }

            // A tracker on the body is measured there, and here too only while its model is smoothed as well.
            private static bool MeasuresDevice(BasisInput device)
            {
                return !MeasuresBody(device) || (device.TrackerSmoothing != null && !BasisSmoothingProfiles.IsAuto(device.TrackerSmoothing.Preset) && !BasisSmoothingProfiles.IsOff(device.TrackerSmoothing.Preset));
            }
        }

        // ---- A body part -------------------------------------------------------------------------

        /// <summary>The smoothing of one body part, which stays with the part whichever device drives it.</summary>
        internal sealed class PartControls
        {
            private readonly Func<BasisInput> _driver;
            private readonly PresetRow _preset;
            private readonly PanelSlider _amount;
            private readonly BasisSmoothingMeter _meter;
            private readonly RectTransform _parent, _page;
            private FineRows _values;
            private BasisBoneTrackedRole _role;
            private BasisSettingsBinding<float> _steadiness;
            private bool _syncing;

            /// <param name="driver">The device whose row this is. Null for a part without one.</param>
            public PartControls(RectTransform parent, RectTransform page, BasisBoneTrackedRole role, Func<BasisInput> driver, Action onChanged)
            {
                _driver = driver;
                _parent = parent;
                _page = page;
                _role = role;
                _preset = new PresetRow(parent, "body", "part.tooltip", Automatic, driver != null);
                _preset.Dropdown.OnValueChanged += _ => Changed(onChanged);
                _amount = AddAmount(parent, _preset.Dropdown.Descriptor);
                _amount.OnValueChanged += _ => Changed(onChanged);
                SmoothingReadout readout = _preset.Dropdown.gameObject.AddComponent<SmoothingReadout>();
                readout.OnRefresh = Refresh;
                _meter = driver != null ? readout.Add() : null;
            }

            private void Changed(Action onChanged)
            {
                if (_syncing)
                {
                    return;
                }
                ShowRows();
                onChanged?.Invoke();
                PanelElementDescriptor.RebuildLayoutChain(_parent, _page);
            }

            private string Automatic() => BasisLocalRigDriver.TryGetHardware(_role, out BasisTrackingHardware hardware) ? BasisSmoothingProfiles.PresetForHardware(hardware) : null;

            /// <summary>Adds the finer values of Custom above the filters of the part.</summary>
            public void BuildFine(RectTransform content)
            {
                _values = new FineRows(content, _preset.Dropdown.Descriptor);
                PanelSlider rest = _values.Rest;
                rest.SetResetDefault(SteadinessOf(BasisSmoothingValues.Default.MinCutoff));
                rest.ShareHooks = new PanelShareHooks { Key = () => _steadiness == null ? null : _steadiness.BindingKey + ".steadiness" };
                rest.OnValueChanged += value =>
                {
                    float standard = BasisSmoothingValues.Default.MinCutoff;
                    _steadiness?.SetValue(Mathf.Abs(value - SteadinessOf(standard)) < 0.001f ? standard : CutoffOf(value));
                };
                rest.OnInstanceReleased += () => Follow(null);
                ShowValues();
            }

            /// <summary>Takes over what a part has now.</summary>
            public void Show(BasisBoneTrackedRole role)
            {
                _role = role;
                _syncing = true;
                if (BasisSettingsDefaults.TryGetBodySmoothing(role, out BasisSettingsDefaults.BodySmoothingBindings part))
                {
                    _preset.Dropdown.AssignBinding(part.Preset);
                    _amount.SetSliderMax(Mathf.Max(AmountMax, part.Amount.RawValue));
                    _amount.AssignBinding(part.Amount);
                }
                ShowValues();
                _syncing = false;
                Refresh();
            }

            private void ShowValues()
            {
                if (_values != null && BasisSettingsDefaults.TryGetBodySmoothing(_role, out BasisSettingsDefaults.BodySmoothingBindings part))
                {
                    Follow(part.MinCutoff);
                    _values.CatchUp.AssignBinding(part.Beta);
                    _values.PositionHz.AssignBinding(part.PositionHz);
                    _values.RotationHz.AssignBinding(part.RotationHz);
                    _values.Derivative?.AssignBinding(part.DerivativeCutoff);
                }
                ShowRows();
            }

            // The setting is a cutoff, where lower is calmer. The row turns it round so that further right is calmer.
            private void Follow(BasisSettingsBinding<float> binding)
            {
                if (_steadiness != null)
                {
                    _steadiness.OnChanged -= ShowSteadiness;
                }
                _steadiness = binding;
                if (binding != null)
                {
                    binding.OnChanged += ShowSteadiness;
                    ShowSteadiness(binding.RawValue);
                }
            }

            private void ShowSteadiness(float cutoff) => _values.Rest.SetValueWithoutNotify(SteadinessOf(cutoff));

            private void ShowRows()
            {
                bool known = BasisSettingsDefaults.TryGetBodySmoothing(_role, out BasisSettingsDefaults.BodySmoothingBindings part);
                string preset = known ? part.Preset.RawValue : BasisSmoothingProfiles.PresetOff;
                _preset.Dropdown.Descriptor.SetActive(known);
                _amount.Descriptor.SetActive(known && ShowsAmount(preset, part.Amount.RawValue));
                _values?.SetVisible(BasisSmoothingProfiles.IsCustom(preset), BasisLocalRigDriver.UsesPlainFilter(_role));
            }

            private void Refresh()
            {
                if (_preset.Dropdown == null || _preset.Dropdown.IsReleased)
                {
                    return;
                }
                bool wasSyncing = _syncing;
                _syncing = true;
                _preset.Refresh();
                _syncing = wasSyncing;
                if (_meter == null)
                {
                    return;
                }
                BasisInput device = _driver();
                _meter.Follow(MeasuresBody(device) ? device : null, true);
                if (ShowReadout(_preset.Dropdown, _meter) && _preset.Dropdown.gameObject.activeInHierarchy)
                {
                    PanelElementDescriptor.RebuildLayoutChain(_parent, _page);
                }
            }
        }
    }

    /// <summary>Has its meters fed while it is on screen, and asks for their text a few times a second.</summary>
    internal sealed class SmoothingReadout : MonoBehaviour
    {
        private const float Interval = 0.5f;

        public Action OnRefresh;
        public readonly List<BasisSmoothingMeter> Meters = new List<BasisSmoothingMeter>();

        private float _next;

        public BasisSmoothingMeter Add()
        {
            BasisSmoothingMeter meter = new BasisSmoothingMeter();
            Meters.Add(meter);
            if (isActiveAndEnabled)
            {
                BasisSmoothingMeter.Active.Add(meter);
            }
            return meter;
        }

        private void OnEnable()
        {
            _next = 0f;
            for (int Index = 0; Index < Meters.Count; Index++)
            {
                Meters[Index].Clear();
                BasisSmoothingMeter.Active.Add(Meters[Index]);
            }
        }

        private void OnDisable()
        {
            for (int Index = 0; Index < Meters.Count; Index++)
            {
                BasisSmoothingMeter.Active.Remove(Meters[Index]);
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + Interval;
            OnRefresh?.Invoke();
        }
    }
}
