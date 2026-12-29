using System;
using System.Collections.Generic;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The two layers of smoothing: the one in front of the body on the Tracker Settings page and with each device,
    /// the one of the body on the Body Tracking page. Both show the same small picture of what goes where.
    /// </summary>
    internal static class SettingsProviderSmoothing
    {
        private const string Key = "settings.smoothing.", PresetKey = "settings.bodyTracking.smoothing.preset.";
        private const float AmountMax = 10f, CutoffMin = 0.1f, CutoffMax = 10f;
        private const float PictureRowHeight = 52f, PictureArrowWidth = 26f;
        private static readonly string[] AllPresets = BasisSmoothingProfiles.PresetOrder;
        private static readonly string[] ProfilePresets = { BasisSmoothingProfiles.PresetAuto, BasisSmoothingProfiles.PresetOff, BasisSmoothingProfiles.PresetLight, BasisSmoothingProfiles.PresetHeavy, BasisSmoothingProfiles.PresetOptical, BasisSmoothingProfiles.PresetCustom };
        private static readonly string[] TrackerPresets = { BasisSmoothingProfiles.PresetOff, BasisSmoothingProfiles.PresetAuto, BasisSmoothingProfiles.PresetLight, BasisSmoothingProfiles.PresetHeavy, BasisSmoothingProfiles.PresetOptical };
        // The first stands for no choice of its own.
        private static readonly string[] DevicePresets = { BasisSmoothingProfiles.PresetAuto, BasisSmoothingProfiles.PresetOff, BasisSmoothingProfiles.PresetLight, BasisSmoothingProfiles.PresetHeavy, BasisSmoothingProfiles.PresetOptical };
        private static readonly BasisSmoothingGroup[] BodyParts = { BasisSmoothingGroup.Shoulders, BasisSmoothingGroup.Elbows, BasisSmoothingGroup.Chest, BasisSmoothingGroup.Hips, BasisSmoothingGroup.Knees, BasisSmoothingGroup.Feet };

        private static string Get(string name) => BasisLocalization.Get(Key + name);
        private static string PresetName(string preset) => BasisLocalization.Get(PresetKey + preset.ToLowerInvariant());
        private static string With(string text, string preset) => preset == null ? text : $"{text} ({PresetName(preset)})";

        // ---- The pages ---------------------------------------------------------------------------

        public static void BuildTrackerSection(RectTransform container)
        {
            PanelSectionToggle section = null;
            section = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container, BasisLocalization.Get("settings.bodyTracking.section.filter"), () =>
            {
                AddPicture(container, true);
                PresetRow controllers = AddGroup(container, container, BasisSmoothingGroup.Hands, BasisLocalization.Get("trackerLinking.devices.controllers"), "controllers.tooltip", ControllersLabel);
                controllers.Dropdown.Descriptor.AddSearchWords("settings.bodyTracking.smoothing.group.hands");
                PresetRow trackers = new PresetRow(container, BasisLocalization.Get("trackerLinking.devices.trackers"), "trackers.tooltip", TrackerPresets, TrackersLabel);
                trackers.Dropdown.AssignBinding(BasisSettingsDefaults.TrackerSmoothingPreset);
                AddAmount(container, Get("amount"), BasisSettingsDefaults.TrackerSmoothingAmount);
                AddReadouts(container, () =>
                {
                    controllers.Refresh();
                    trackers.Refresh();
                });
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(section, container));
            section.Descriptor.SetTooltip(Get("tracker.tooltip"));
            section.Descriptor.AddSearchWords(Key + "tracker", "settings.bodyTracking.section.smoothing.title");
        }

        public static void ResetTracker()
        {
            BasisSettingsDefaults.TrackerSmoothingPreset.ResetToDefault();
            BasisSettingsDefaults.TrackerSmoothingAmount.ResetToDefault();
            ResetGroup(BasisSmoothingGroup.Hands);
        }

        public static void BuildBodySection(RectTransform content, RectTransform page)
        {
            PanelElementDescriptor picture = AddPicture(content, false);
            PresetRow profile = new PresetRow(content, Get("profile"), "profile.tooltip", ProfilePresets, ProfileLabel);
            profile.Dropdown.AssignBinding(BasisSettingsDefaults.BodySmoothingProfile);
            AddAmount(content, Get("amount"), BasisSettingsDefaults.FBIKSmoothingStrength);

            PanelSlider elbow = PanelSlider.CreateAndBind(content, PanelSlider.SliderSettings.Advanced(Get("elbow"), 0f, 0.3f, false, 3, ValueDisplayMode.Raw), BasisSettingsDefaults.FBIKArmSwivelSmoothTime);
            elbow.Descriptor.SetTooltip(Get("elbow.tooltip"));
            elbow.Descriptor.AddSearchWords("settings.bodyTracking.armSwivelSmoothTime.title");

            List<PresetRow> parts = new List<PresetRow>(BodyParts.Length);
            PanelSectionToggle partsSection = null;
            partsSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(content, Get("parts"), () =>
            {
                for (int Index = 0; Index < BodyParts.Length; Index++)
                {
                    BasisSmoothingGroup part = BodyParts[Index];
                    parts.Add(AddGroup(content, page, part, BasisLocalization.Get(BasisSettingsDefaults.FBIKSmoothingGroups[(int)part].NameKey), "profile.tooltip", () => PartLabel(part)));
                }
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(partsSection, page));

            PanelSlider positionHz = null, rotationHz = null;
            PanelSectionToggle fine = PanelSectionToggle.CreateNewEntry(content);
            fine.SetTitle(Get("fine"));
            fine.Descriptor.SetTooltip(Get("fine.tooltip"));
            fine.Descriptor.SearchStandIn = profile.Dropdown.Descriptor;
            int start = content.childCount;
            AddSteadiness(content, Get("rest"), BasisSettingsDefaults.FBIKMinCutoff);
            AddCatchUp(content, Get("catchUp"), BasisSettingsDefaults.FBIKBeta);
            positionHz = AddHz(content, null, "settings.bodyTracking.posSmoothingHz.title", BasisSettingsDefaults.FBIKPositionSmoothingHz);
            rotationHz = AddHz(content, null, "settings.bodyTracking.rotSmoothingHz.title", BasisSettingsDefaults.FBIKRotationSmoothingHz);
            if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
            {
                PanelSlider derivative = PanelSlider.CreateAndBind(content, PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.bodyTracking.derivativeCutoff.title"), 0.1f, 10f, false, 2, ValueDisplayMode.Raw), BasisSettingsDefaults.FBIKDerivativeCutoff);
                derivative.Descriptor.SetTooltip(BasisLocalization.Get("settings.bodyTracking.derivativeCutoff.title.tooltip"));
            }
            PanelElementDescriptor fineBox = PanelSectionToggleHelpers.FinalizeBoxedSectionFromIndex(fine, content, start, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(fine, page));

            bool? shownFine = null, shownHz = null;
            void Show()
            {
                profile.Refresh();
                for (int Index = 0; Index < parts.Count; Index++)
                {
                    parts[Index].Refresh();
                }
                bool used = UsesFineTuning(), hz = AnyPlainFilter();
                if (used == shownFine && hz == shownHz)
                {
                    return;
                }
                shownFine = used;
                shownHz = hz;
                positionHz.Descriptor.SetActive(hz);
                rotationHz.Descriptor.SetActive(hz);
                PanelSectionToggleHelpers.SetSectionVisible(fine, fineBox, used);
                if (content.gameObject.activeInHierarchy)
                {
                    PanelElementDescriptor.RebuildLayoutChain(content, page);
                }
            }
            Show();
            profile.Dropdown.OnValueChanged += _ => Show();
            for (int Index = 0; Index < parts.Count; Index++)
            {
                parts[Index].Dropdown.OnValueChanged += _ => Show();
            }
            // Which devices there are and what the other page is set to announces nothing here.
            picture.gameObject.AddComponent<PanelSlowRefresh>().OnRefresh = Show;
        }

        public static void ResetBody()
        {
            BasisSettingsDefaults.BodySmoothingProfile.ResetToDefault();
            BasisSettingsDefaults.FBIKSmoothingStrength.ResetToDefault();
            BasisSettingsDefaults.FBIKMinCutoff.ResetToDefault();
            BasisSettingsDefaults.FBIKBeta.ResetToDefault();
            BasisSettingsDefaults.FBIKDerivativeCutoff.ResetToDefault();
            BasisSettingsDefaults.FBIKPositionSmoothingHz.ResetToDefault();
            BasisSettingsDefaults.FBIKRotationSmoothingHz.ResetToDefault();
            ResetGroup(BasisSmoothingGroup.Head);
            for (int Index = 0; Index < BodyParts.Length; Index++)
            {
                ResetGroup(BodyParts[Index]);
            }
        }

        private static void ResetGroup(BasisSmoothingGroup part)
        {
            BasisSettingsDefaults.SmoothingGroupBindings group = BasisSettingsDefaults.FBIKSmoothingGroups[(int)part];
            group.Preset.ResetToDefault();
            group.MinCutoff.ResetToDefault();
            group.Beta.ResetToDefault();
            group.Strength.ResetToDefault();
            group.PositionHz.ResetToDefault();
            group.RotationHz.ResetToDefault();
        }

        // ---- What a choice comes to --------------------------------------------------------------

        private static string ControllersLabel()
        {
            return With(PresetName(BasisSmoothingProfiles.PresetAuto), BasisLocalRigDriver.TryGetGroupPreset((int)BasisSmoothingGroup.Hands, out string preset) && BasisSmoothingProfiles.IsAuto(HandsPreset) ? preset : null);
        }

        private static string HandsPreset => BasisSettingsDefaults.FBIKSmoothingGroups[(int)BasisSmoothingGroup.Hands].Preset.RawValue;

        private static string TrackersLabel()
        {
            BasisObservableList<BasisInput> devices = BasisDeviceManagement.Instance != null ? BasisDeviceManagement.Instance.AllInputDevices : null;
            string shared = null;
            for (int Index = 0; devices != null && Index < devices.Count; Index++)
            {
                if (BasisLocalRigDriver.HasTrackerLayer(devices[Index]) && !BasisLocalRigDriver.DrivesHand(devices[Index]) && !Shares(ref shared, BasisSmoothingProfiles.PresetForHardware(devices[Index].TrackingHardware)))
                {
                    break;
                }
            }
            return With(PresetName(BasisSmoothingProfiles.PresetAuto), string.IsNullOrEmpty(shared) ? null : shared);
        }

        // Null before the first, empty once two of them differ.
        private static bool Shares(ref string shared, string preset)
        {
            shared = shared == null || shared == preset ? preset : string.Empty;
            return shared.Length > 0;
        }

        private static string ProfileLabel()
        {
            string shared = null;
            if (BasisSmoothingProfiles.IsAuto(BasisSettingsDefaults.BodySmoothingProfile.RawValue))
            {
                for (int Index = 0; Index < BodyParts.Length; Index++)
                {
                    int group = (int)BodyParts[Index];
                    if (BasisSmoothingProfiles.IsAuto(BasisSettingsDefaults.FBIKSmoothingGroups[group].Preset.RawValue) && BasisLocalRigDriver.TryGetGroupPreset(group, out string preset) && !Shares(ref shared, preset))
                    {
                        break;
                    }
                }
            }
            return With(PresetName(BasisSmoothingProfiles.PresetAuto), string.IsNullOrEmpty(shared) ? null : shared);
        }

        private static string PartLabel(BasisSmoothingGroup part)
        {
            string profile = BasisSettingsDefaults.BodySmoothingProfile.RawValue;
            if (BasisSmoothingProfiles.IsAuto(profile))
            {
                bool automatic = BasisSmoothingProfiles.IsAuto(BasisSettingsDefaults.FBIKSmoothingGroups[(int)part].Preset.RawValue);
                profile = BasisLocalRigDriver.TryGetGroupPreset((int)part, out string preset) && automatic ? preset : null;
            }
            return With(Get("sameAsAll"), profile);
        }

        private static string DeviceTrackerLabel(BasisInput device)
        {
            string preset;
            if (BasisLocalRigDriver.DrivesHand(device))
            {
                BasisLocalRigDriver.TryGetGroupPreset((int)BasisSmoothingGroup.Hands, out preset);
            }
            else
            {
                preset = BasisSettingsDefaults.TrackerSmoothingPreset.RawValue;
                if (BasisSmoothingProfiles.IsAuto(preset))
                {
                    preset = BasisSmoothingProfiles.PresetForHardware(device.TrackingHardware);
                }
            }
            return With(Get("sameAsAll"), preset);
        }

        private static string DeviceBodyLabel(BasisInput device)
        {
            string preset = null;
            if (BasisLocalRigDriver.TryGetBodyGroup(device, out int group))
            {
                BasisLocalRigDriver.TryGetGroupPreset(group, out preset);
            }
            return With(Get("sameAsPart"), preset);
        }

        /// <summary>Whether anything takes the shared values: the profile on Custom, a choice of Standard, or a kind of device that is not known.</summary>
        private static bool UsesFineTuning()
        {
            if (BasisSmoothingProfiles.IsCustom(BasisSettingsDefaults.BodySmoothingProfile.RawValue) || HandsPreset == BasisSmoothingProfiles.PresetStandard)
            {
                return true;
            }
            for (int Index = (int)BasisSmoothingGroup.Hands; Index < BasisSmoothingProfiles.GroupCount; Index++)
            {
                bool chosen = BasisSettingsDefaults.FBIKSmoothingGroups[Index].Preset.RawValue == BasisSmoothingProfiles.PresetStandard;
                if (chosen || (BasisLocalRigDriver.TryGetGroupPreset(Index, out string preset) && preset == BasisSmoothingProfiles.PresetStandard))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool AnyPlainFilter()
        {
            for (int Index = (int)BasisSmoothingGroup.Hands; Index < BasisSmoothingProfiles.GroupCount; Index++)
            {
                if (BasisLocalRigDriver.UsesPlainFilter(Index))
                {
                    return true;
                }
            }
            return false;
        }

        // ---- Rows --------------------------------------------------------------------------------

        /// <summary>A choice of preset whose Auto, or whose "same as", says what that comes to at the moment.</summary>
        private sealed class PresetRow
        {
            public readonly PanelDropdown Dropdown;
            private readonly string[] _presets;
            private readonly Func<string> _autoLabel;
            private string _shown;

            public PresetRow(RectTransform parent, string title, string tooltip, string[] presets, Func<string> autoLabel)
            {
                _presets = presets;
                _autoLabel = autoLabel;
                Dropdown = PanelDropdown.CreateNewEntry(parent);
                Dropdown.Descriptor.SetTitle(title);
                Dropdown.Descriptor.SetTooltip(Get(tooltip));
                Refresh();
            }

            public void Refresh()
            {
                if (Dropdown == null || Dropdown.IsReleased || (_shown != null && Dropdown.DropdownComponent.IsExpanded))
                {
                    return;
                }
                string auto = _autoLabel();
                if (auto == _shown)
                {
                    return;
                }
                _shown = auto;
                List<string> labels = new List<string>(_presets.Length), tooltips = new List<string>(_presets.Length);
                for (int Index = 0; Index < _presets.Length; Index++)
                {
                    labels.Add(BasisSmoothingProfiles.IsAuto(_presets[Index]) ? auto : PresetName(_presets[Index]));
                    tooltips.Add(BasisLocalization.Get(PresetKey + _presets[Index].ToLowerInvariant() + ".tooltip"));
                }
                Dropdown.AssignEntries(new List<string>(_presets), labels, tooltips);
            }
        }

        private static PresetRow AddGroup(RectTransform parent, RectTransform page, BasisSmoothingGroup part, string title, string tooltip, Func<string> autoLabel)
        {
            BasisSettingsDefaults.SmoothingGroupBindings group = BasisSettingsDefaults.FBIKSmoothingGroups[(int)part];
            PresetRow row = new PresetRow(parent, title, tooltip, AllPresets, autoLabel);
            row.Dropdown.AssignBinding(group.Preset);

            // Two parts tuned by hand have the same rows, so each says whose it is.
            PanelSlider rest = AddSteadiness(parent, $"{title}: {Get("rest")}", group.MinCutoff);
            PanelSlider catchUp = AddCatchUp(parent, $"{title}: {Get("catchUp")}", group.Beta);
            PanelSlider amount = AddAmount(parent, $"{title}: {Get("amount")}", group.Strength);
            PanelSlider positionHz = AddHz(parent, title, "settings.bodyTracking.posSmoothingHz.title", group.PositionHz);
            PanelSlider rotationHz = AddHz(parent, title, "settings.bodyTracking.rotSmoothingHz.title", group.RotationHz);
            void Show(string preset)
            {
                bool custom = BasisSmoothingProfiles.IsCustom(preset), hz = custom && BasisLocalRigDriver.UsesPlainFilter((int)part);
                rest.Descriptor.SetActive(custom);
                catchUp.Descriptor.SetActive(custom);
                amount.Descriptor.SetActive(custom);
                positionHz.Descriptor.SetActive(hz);
                rotationHz.Descriptor.SetActive(hz);
            }
            rest.Descriptor.SearchStandIn = catchUp.Descriptor.SearchStandIn = amount.Descriptor.SearchStandIn = positionHz.Descriptor.SearchStandIn = rotationHz.Descriptor.SearchStandIn = row.Dropdown.Descriptor;
            Show(row.Dropdown.Value);
            row.Dropdown.OnValueChanged += value =>
            {
                Show(value);
                PanelElementDescriptor.RebuildLayoutChain(row.Dropdown.transform.parent as RectTransform, page);
            };
            return row;
        }

        private static PanelSlider AddAmount(RectTransform parent, string title, BasisSettingsBinding<float> binding)
        {
            // The slider used to go to 100. A value from up there still counts, so it is still shown.
            PanelSlider slider = PanelSlider.CreateAndBind(parent, PanelSlider.SliderSettings.Advanced(title, 0f, Mathf.Max(AmountMax, binding.RawValue), false, 1, ValueDisplayMode.Raw), binding);
            slider.Descriptor.SetTooltip(Get("amount.tooltip"));
            slider.Descriptor.AddSearchWords("settings.bodyTracking.smoothingStrength.title");
            return slider;
        }

        /// <summary>The setting is a cutoff, where lower is calmer. The row turns it round so that further right is calmer.</summary>
        private static PanelSlider AddSteadiness(RectTransform parent, string title, BasisSettingsBinding<float> binding)
        {
            float standard = binding.DefaultValue.GetDefault(), standardShown = SteadinessOf(standard);
            PanelSlider slider = PanelSlider.CreateNew(parent);
            slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(title, 0f, 100f, false, 0, ValueDisplayMode.PercentageAsSet));
            slider.Descriptor.SetTooltip(Get("rest.tooltip"));
            slider.Descriptor.AddSearchWords("settings.bodyTracking.minCutoff.title");
            slider.ShareHooks = new PanelShareHooks { Key = () => binding.BindingKey + ".steadiness" };
            slider.SetResetDefault(standardShown);
            slider.SetValueWithoutNotify(SteadinessOf(binding.RawValue));
            slider.OnValueChanged += value => binding.SetValue(Mathf.Abs(value - standardShown) < 0.001f ? standard : CutoffOf(value));
            Action<float> follow = value =>
            {
                if (slider != null && !slider.IsReleased)
                {
                    slider.SetValueWithoutNotify(SteadinessOf(value));
                }
            };
            binding.OnChanged += follow;
            slider.OnInstanceReleased += () => binding.OnChanged -= follow;
            return slider;
        }

        internal static float SteadinessOf(float cutoff) => Mathf.Clamp01((CutoffMax - cutoff) / (CutoffMax - CutoffMin)) * 100f;
        internal static float CutoffOf(float steadiness) => CutoffMax - Mathf.Clamp01(steadiness / 100f) * (CutoffMax - CutoffMin);

        private static PanelSlider AddCatchUp(RectTransform parent, string title, BasisSettingsBinding<float> binding)
        {
            PanelSlider slider = PanelSlider.CreateAndBind(parent, PanelSlider.SliderSettings.Advanced(title, 0f, 10f, false, 2, ValueDisplayMode.Percentage), binding);
            slider.Descriptor.SetTooltip(Get("catchUp.tooltip"));
            slider.Descriptor.AddSearchWords("settings.bodyTracking.beta.title");
            return slider;
        }

        private static PanelSlider AddHz(RectTransform parent, string owner, string titleKey, BasisSettingsBinding<float> binding)
        {
            string title = BasisLocalization.Get(titleKey);
            PanelSlider slider = PanelSlider.CreateAndBind(parent, PanelSlider.SliderSettings.Advanced(owner == null ? title : $"{owner}: {title}", 0.01f, 60f, false, 2, ValueDisplayMode.Raw), binding);
            slider.Descriptor.SetTooltip(BasisLocalization.Get(titleKey + ".tooltip"));
            return slider;
        }

        // ---- The picture -------------------------------------------------------------------------

        /// <summary>What goes from the device to the hands and to the body, with this page's layer lit.</summary>
        private static PanelElementDescriptor AddPicture(RectTransform parent, bool tracker)
        {
            PanelElementDescriptor card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
            if (card.Header != null)
            {
                card.Header.gameObject.SetActive(false);
            }
            AddPictureRow(card, Get("tracker"), Get("handsPropsModels"), tracker);
            AddPictureRow(card, Get("body"), Get("bodyResult"), !tracker);
            return card;
        }

        private static void AddPictureRow(PanelElementDescriptor card, string layer, string result, bool lit)
        {
            Color plain = SettingsProviderTrackerSettings.PaletteColor(p => p.BackgroundColor3, new Color(0.154f, 0.155f, 0.163f));
            Color accent = SettingsProviderTrackerSettings.PaletteColor(p => p.AccentColor, new Color(0.14f, 0.46f, 0.93f));
            Color success = SettingsProviderTrackerSettings.PaletteColor(p => p.SuccessColor, new Color(0.09f, 0.8f, 0.47f));
            GameObject row = new GameObject("Layer", typeof(RectTransform)) { layer = card.gameObject.layer };
            row.transform.SetParent(card.ContentParent, false);
            HorizontalLayoutGroup line = row.AddComponent<HorizontalLayoutGroup>();
            line.childControlWidth = line.childControlHeight = line.childForceExpandHeight = true;
            line.childForceExpandWidth = false;
            line.spacing = 6f;
            SetSize(row, 0f, 1f, PictureRowHeight);
            AddBox(card, row.transform, Get("device"), plain, 1.1f);
            AddWord(card, row.transform, ">", 0f, PictureArrowWidth);
            AddBox(card, row.transform, layer, lit ? accent : plain, 2.2f);
            AddWord(card, row.transform, ">", 0f, PictureArrowWidth);
            AddBox(card, row.transform, result, plain, 2.2f);
            TextMeshProUGUI note = AddWord(card, row.transform, lit ? Get("thisPage") : string.Empty, 1.1f, 0f);
            note.color = SettingsProviderTrackerSettings.ReadableOn(success, plain);
        }

        private static void AddBox(PanelElementDescriptor card, Transform row, string text, Color color, float share)
        {
            Image box = SettingsProviderDeviceList.CreateBar(row, card);
            box.color = color;
            SetSize(box.gameObject, 0f, share, PictureRowHeight);
            TextMeshProUGUI label = SettingsProviderDeviceList.CreateLabel("Text", box.transform, card.TitleLabel);
            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(8f, 2f);
            rect.offsetMax = new Vector2(-8f, -2f);
            Fit(label, text);
            label.color = SettingsProviderTrackerSettings.ReadableOn(card.TitleLabel.color, color);
        }

        private static TextMeshProUGUI AddWord(PanelElementDescriptor card, Transform row, string text, float share, float width)
        {
            TextMeshProUGUI label = SettingsProviderDeviceList.CreateLabel("Text", row, card.DescriptionLabel);
            Fit(label, text);
            SetSize(label.gameObject, width, share, PictureRowHeight);
            return label;
        }

        // A long word in some language gets smaller letters, and never runs out of its box.
        private static void Fit(TextMeshProUGUI label, string text)
        {
            float size = label.fontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMax = size;
            label.fontSizeMin = size * 0.5f;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.richText = false;
            label.SetText(text);
        }

        private static void SetSize(GameObject target, float width, float share, float height)
        {
            LayoutElement layout = target.AddComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = width;
            layout.flexibleWidth = share;
            layout.minHeight = layout.preferredHeight = height;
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

        private static string NameOf(BasisInput device)
        {
            if (device.TryGetRole(out BasisBoneTrackedRole role))
            {
                string name = role.ToString();
                if (BasisLocalization.TryGet("ui.bodyRole." + char.ToLowerInvariant(name[0]) + name.Substring(1), out string text))
                {
                    return text;
                }
            }
            return SettingsProviderTrackerSettings.BuildTrackerLabel(device);
        }

        private static void AddReadouts(RectTransform page, Action refreshChoices)
        {
            PanelElementDescriptor card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, page);
            card.SetTitle(Get("now"));
            card.SetDescription(Get("now.description"));
            SmoothingReadout readout = card.gameObject.AddComponent<SmoothingReadout>();
            List<PanelElementDescriptor> rows = new List<PanelElementDescriptor>();
            int shown = -1;
            readout.OnRefresh = () =>
            {
                refreshChoices();
                BasisObservableList<BasisInput> devices = BasisDeviceManagement.Instance != null ? BasisDeviceManagement.Instance.AllInputDevices : null;
                int used = 0;
                for (int Index = 0; devices != null && Index < devices.Count; Index++)
                {
                    BasisInput device = devices[Index];
                    if (!BasisLocalRigDriver.HasTrackerLayer(device))
                    {
                        continue;
                    }
                    if (used == rows.Count)
                    {
                        PanelElementDescriptor added = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, card.ContentParent);
                        added.TitleLabel.richText = false;
                        rows.Add(added);
                        readout.Add();
                    }
                    readout.Meters[used].Follow(device, false);
                    rows[used].SetActive(true);
                    rows[used].SetTitle(NameOf(device));
                    rows[used].SetRichDescription(ReadoutText(readout.Meters[used]));
                    used++;
                }
                if (used == shown)
                {
                    return;
                }
                shown = used;
                for (int Index = used; Index < rows.Count; Index++)
                {
                    rows[Index].SetActive(false);
                    readout.Meters[Index].Follow(null, false);
                }
                PanelElementDescriptor.RebuildLayoutChain(card.ContentParent, page);
            };
        }

        /// <summary>One device's own choice for each layer, with what it does right now under it. Part of a row of <see cref="SettingsProviderDeviceList"/>.</summary>
        internal sealed class DeviceControls
        {
            private readonly Func<BasisInput> _driver;
            private readonly PresetRow _tracker, _body;
            private readonly SmoothingReadout _readout;
            private readonly BasisSmoothingMeter _trackerMeter, _bodyMeter;
            private readonly RectTransform _page;
            private bool _syncing;

            public DeviceControls(RectTransform parent, RectTransform page, Func<BasisInput> driver)
            {
                _driver = driver;
                _page = page;
                _tracker = Create(parent, "tracker", "device.tracker.tooltip", false, () => driver() is BasisInput device ? DeviceTrackerLabel(device) : Get("sameAsAll"));
                _body = Create(parent, "body", "device.body.tooltip", true, () => driver() is BasisInput device ? DeviceBodyLabel(device) : Get("sameAsPart"));
                _readout = _tracker.Dropdown.gameObject.AddComponent<SmoothingReadout>();
                _trackerMeter = _readout.Add();
                _bodyMeter = _readout.Add();
                _readout.OnRefresh = Refresh;
            }

            private PresetRow Create(RectTransform parent, string title, string tooltip, bool body, Func<string> label)
            {
                PresetRow row = new PresetRow(parent, Get(title), tooltip, DevicePresets, label);
                row.Dropdown.ShareHooks = new PanelShareHooks { LocationOnly = true };
                row.Dropdown.OnValueChanged += value =>
                {
                    BasisInput device = _driver();
                    if (!_syncing && device != null)
                    {
                        BasisDeviceOverrides.SetSmoothing(device.OverrideKey, body, value);
                    }
                };
                return row;
            }

            /// <summary>Takes over what the device has now, and which layers reach it.</summary>
            public void Apply()
            {
                _syncing = true;
                BasisInput device = _driver();
                bool tracker = BasisLocalRigDriver.HasTrackerLayer(device), body = BasisLocalRigDriver.TryGetBodyGroup(device, out int group);
                _tracker.Dropdown.Descriptor.SetActive(tracker);
                _body.Dropdown.Descriptor.SetActive(body);
                _trackerMeter.Follow(tracker ? device : null, false);
                // Only the turn of a shoulder is used, so there is no way to say in millimetres what is left.
                _bodyMeter.Follow(body && group != (int)BasisSmoothingGroup.Shoulders ? device : null, true);
                if (tracker)
                {
                    _tracker.Dropdown.SetValueWithoutNotify(BasisDeviceOverrides.GetSmoothing(device.OverrideKey, false) ?? BasisSmoothingProfiles.PresetAuto);
                }
                if (body)
                {
                    _body.Dropdown.SetValueWithoutNotify(BasisDeviceOverrides.GetSmoothing(device.OverrideKey, true) ?? BasisSmoothingProfiles.PresetAuto);
                }
                Refresh();
                _syncing = false;
            }

            private void Refresh()
            {
                bool wasSyncing = _syncing;
                _syncing = true;
                bool taller = Show(_tracker, _trackerMeter) | Show(_body, _bodyMeter);
                _syncing = wasSyncing;
                if (taller && _tracker.Dropdown.gameObject.activeInHierarchy)
                {
                    PanelElementDescriptor.RebuildLayoutChain(_tracker.Dropdown.transform.parent as RectTransform, _page);
                }
            }

            private static bool Show(PresetRow row, BasisSmoothingMeter meter)
            {
                if (row.Dropdown == null || row.Dropdown.IsReleased || !row.Dropdown.gameObject.activeSelf)
                {
                    return false;
                }
                row.Refresh();
                string text = meter.Device != null ? ReadoutText(meter) : string.Empty;
                bool taller = string.IsNullOrEmpty(row.Dropdown.Descriptor.Description) != string.IsNullOrEmpty(text);
                row.Dropdown.Descriptor.SetRichDescription(text);
                return taller;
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
