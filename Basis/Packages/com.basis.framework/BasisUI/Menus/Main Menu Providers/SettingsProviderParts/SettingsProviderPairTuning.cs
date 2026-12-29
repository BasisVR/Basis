using System.Collections.Generic;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Device_Management.Devices.Pairing;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// How two paired trackers act as one. One choice sets all of it, the sliders below show and change what it set.
    /// The choice itself is not saved: it is read off the sliders, so values from before it existed show as what they are.
    /// </summary>
    public static class SettingsProviderPairTuning
    {
        internal const string Steady = "steady", Balanced = "balanced", Responsive = "responsive", Custom = "custom";
        private static readonly string[] Feels = { Steady, Balanced, Responsive, Custom };

        private sealed class Tuning
        {
            public BasisSettingsBinding<float> Binding;
            public string Key;
            public string OldKey;
            public float Min;
            public float Max;
            public int Decimals;
            public ValueDisplayMode Mode;
            public float? Steady;
            public float? Responsive;

            public float ValueFor(string feel)
            {
                float? value = feel == SettingsProviderPairTuning.Steady ? Steady : feel == SettingsProviderPairTuning.Responsive ? Responsive : null;
                return value ?? Binding.DefaultValue.GetDefault();
            }
        }

        // Steady never gets used to jumps of a half, so flicker stays distrusted, and it smooths turns.
        // Responsive takes quick movement as normal, so the point follows at once when one half sets off alone.
        private static readonly Tuning[] Main =
        {
            new Tuning { Binding = BasisSettingsDefaults.PairingEmaFloor, Key = "trust", OldKey = "emaFloor", Min = 0.0005f, Max = 0.05f, Decimals = 4, Mode = ValueDisplayMode.Meters, Responsive = 0.015f },
            new Tuning { Binding = BasisSettingsDefaults.PairingWeightSmoothing, Key = "reaction", OldKey = "weightSmoothing", Min = 0.05f, Max = 1f, Decimals = 2, Mode = ValueDisplayMode.Raw },
            new Tuning { Binding = BasisSettingsDefaults.PairingRotationHalfLife, Key = "turn", OldKey = "rotationHalfLife", Min = 0f, Max = 0.3f, Decimals = 3, Mode = ValueDisplayMode.Raw, Steady = 0.02f },
        };

        private static readonly Tuning[] Distrust =
        {
            new Tuning { Binding = BasisSettingsDefaults.PairingSurprisePenalty, Key = "distrust", OldKey = "surprisePenalty", Min = 0.5f, Max = 10f, Decimals = 2, Mode = ValueDisplayMode.Raw },
            new Tuning { Binding = BasisSettingsDefaults.PairingSurpriseClamp, Key = "limit", OldKey = "surpriseClamp", Min = 1.5f, Max = 10f, Decimals = 2, Mode = ValueDisplayMode.Raw, Steady = 2f },
            new Tuning { Binding = BasisSettingsDefaults.PairingEmaAlpha, Key = "adapt", OldKey = "emaAlpha", Min = 0.005f, Max = 0.5f, Decimals = 3, Mode = ValueDisplayMode.Raw },
        };

        private static readonly Tuning[] Distance =
        {
            new Tuning { Binding = BasisSettingsDefaults.PairingMaxCorrectionStrength, Key = "hold", OldKey = "maxCorrection", Min = 0f, Max = 1f, Decimals = 2, Mode = ValueDisplayMode.Percentage },
            new Tuning { Binding = BasisSettingsDefaults.PairingSoftSnapHalfLife, Key = "give", OldKey = "softSnapHalfLife", Min = 0.005f, Max = 0.5f, Decimals = 3, Mode = ValueDisplayMode.Meters },
            new Tuning { Binding = BasisSettingsDefaults.PairingLockstepTolerance, Key = "slip", OldKey = "lockstepTolerance", Min = 0.005f, Max = 0.5f, Decimals = 3, Mode = ValueDisplayMode.Meters },
            new Tuning { Binding = BasisSettingsDefaults.PairingDistanceEmaAlpha, Key = "learn", OldKey = "distanceEmaAlpha", Min = 0.005f, Max = 0.5f, Decimals = 3, Mode = ValueDisplayMode.Raw },
        };

        private static readonly Tuning[][] Groups = { Main, Distrust, Distance };

        /// <summary>The choice the present values amount to, Custom when they match none.</summary>
        internal static string CurrentFeel()
        {
            // Balanced first: it is what a player who never touched this has.
            return Matches(Balanced) ? Balanced : Matches(Steady) ? Steady : Matches(Responsive) ? Responsive : Custom;
        }

        private static bool Matches(string feel)
        {
            for (int GroupIndex = 0; GroupIndex < Groups.Length; GroupIndex++)
            {
                Tuning[] group = Groups[GroupIndex];
                for (int Index = 0; Index < group.Length; Index++)
                {
                    float wanted = group[Index].ValueFor(feel);
                    if (Mathf.Abs(group[Index].Binding.RawValue - wanted) > 0.0001f * Mathf.Max(0.01f, Mathf.Abs(wanted)))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        internal static void Apply(string feel)
        {
            if (feel != Steady && feel != Balanced && feel != Responsive)
            {
                return;
            }
            for (int GroupIndex = 0; GroupIndex < Groups.Length; GroupIndex++)
            {
                Tuning[] group = Groups[GroupIndex];
                for (int Index = 0; Index < group.Length; Index++)
                {
                    float value = group[Index].ValueFor(feel);
                    if (group[Index].Binding.RawValue != value)
                    {
                        group[Index].Binding.SetValue(value);
                    }
                }
            }
        }

        internal static void ResetToDefaults()
        {
            for (int GroupIndex = 0; GroupIndex < Groups.Length; GroupIndex++)
            {
                for (int Index = 0; Index < Groups[GroupIndex].Length; Index++)
                {
                    Groups[GroupIndex][Index].Binding.ResetToDefault();
                }
            }
        }

        public static void Build(RectTransform container, RectTransform page)
        {
            PanelElementDescriptor notice = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
            Color caution = SettingsProviderTrackerSettings.PaletteColor(p => p.CautionColor, new Color(1f, 0.82f, 0.34f));
            notice.SetRichDescription(SettingsProviderTrackerSettings.Tint(caution, BasisLocalization.Get("trackerLinking.tuning.notPaired")));

            PanelDropdown feel = PanelDropdown.CreateNewEntry(container);
            feel.ShareHooks = new PanelShareHooks { LocationOnly = true };
            feel.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.tuning.feel"));
            feel.Descriptor.SetDescription(BasisLocalization.Get("trackerLinking.tuning.feel.description"));
            feel.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.tuning.feel.tooltip"));
            List<string> labels = new List<string>(Feels.Length);
            List<string> tooltips = new List<string>(Feels.Length);
            for (int Index = 0; Index < Feels.Length; Index++)
            {
                labels.Add(BasisLocalization.Get("trackerLinking.tuning.feel." + Feels[Index]));
                tooltips.Add(BasisLocalization.Get("trackerLinking.tuning.feel." + Feels[Index] + ".tooltip"));
            }
            feel.AssignEntries(new List<string>(Feels), labels, tooltips);
            feel.SetResetDefault(Balanced);

            List<KeyValuePair<PanelSlider, Tuning>> sliders = new List<KeyValuePair<PanelSlider, Tuning>>();
            CreateSliders(container, Main, sliders);

            PanelSectionToggle expert = null;
            expert = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container, BasisLocalization.Get("trackerLinking.tuning.expert"), () =>
            {
                CreateGroup(container, page, "trackerLinking.tuning.group.distrust", Distrust, sliders);
                CreateGroup(container, page, "trackerLinking.tuning.group.distance", Distance, sliders);
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(expert, page));

            bool applying = false;
            void ShowFeel(float _)
            {
                if (!applying)
                {
                    feel.SetValueWithoutNotify(CurrentFeel());
                }
            }
            feel.OnValueChanged += value =>
            {
                if (value == Custom)
                {
                    expert.SetExpanded(true);
                    return;
                }
                applying = true;
                Apply(value);
                for (int Index = 0; Index < sliders.Count; Index++)
                {
                    sliders[Index].Key.SetValueWithoutNotify(sliders[Index].Value.Binding.RawValue);
                }
                applying = false;
                ShowFeel(0f);
            };

            BasisObservableList<BasisInput> devices = BasisDeviceManagement.Instance != null ? BasisDeviceManagement.Instance.AllInputDevices : null;
            void ShowNotice()
            {
                bool unpaired = !AnyPairInUse(devices);
                if (notice.gameObject.activeSelf == unpaired)
                {
                    return;
                }
                notice.SetActive(unpaired);
                if (container.gameObject.activeInHierarchy)
                {
                    PanelElementDescriptor.RebuildLayoutChain(container, page);
                }
            }

            ShowFeel(0f);
            ShowNotice();
            for (int Index = 0; Index < sliders.Count; Index++)
            {
                sliders[Index].Value.Binding.OnChanged += ShowFeel;
            }
            if (devices != null)
            {
                devices.OnListChanged += ShowNotice;
            }
            feel.OnInstanceReleased += () =>
            {
                for (int Index = 0; Index < sliders.Count; Index++)
                {
                    sliders[Index].Value.Binding.OnChanged -= ShowFeel;
                }
                if (devices != null)
                {
                    devices.OnListChanged -= ShowNotice;
                }
            };
        }

        private static bool AnyPairInUse(BasisObservableList<BasisInput> devices)
        {
            int count = devices != null ? devices.Count : 0;
            for (int Index = 0; Index < count; Index++)
            {
                if (devices[Index] is BasisVirtualMidpointInput)
                {
                    return true;
                }
            }
            return false;
        }

        private static void CreateGroup(RectTransform container, RectTransform page, string titleKey, Tuning[] group, List<KeyValuePair<PanelSlider, Tuning>> sliders)
        {
            PanelSectionToggle section = null;
            section = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container, BasisLocalization.Get(titleKey),
                () => CreateSliders(container, group, sliders), true, _ => PanelSectionToggleHelpers.RebuildSectionLayout(section, page));
        }

        private static void CreateSliders(RectTransform parent, Tuning[] group, List<KeyValuePair<PanelSlider, Tuning>> sliders)
        {
            for (int Index = 0; Index < group.Length; Index++)
            {
                Tuning tuning = group[Index];
                string key = "trackerLinking.tuning." + tuning.Key;
                PanelSlider slider = PanelSlider.CreateAndBind(parent,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(key), tuning.Min, tuning.Max, false, tuning.Decimals, tuning.Mode),
                    tuning.Binding);
                if (slider == null)
                {
                    continue;
                }
                string oldKey = "trackerLinking.tuning." + tuning.OldKey;
                slider.Descriptor.SetDescription(BasisLocalization.Get(key + ".description"));
                slider.Descriptor.SetTooltip(SettingsProviderDeviceList.WithOldName(oldKey + ".tooltip", oldKey));
                sliders.Add(new KeyValuePair<PanelSlider, Tuning>(slider, tuning));
            }
        }
    }
}
