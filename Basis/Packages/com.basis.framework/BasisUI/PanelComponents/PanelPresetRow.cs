using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// A dropdown in front of a group of sliders that belong together. A choice sets them all, "Custom" shows
    /// them. The choice itself is not saved: it is read back from the sliders' own settings.
    /// </summary>
    public static class PanelPresetRow
    {
        public const string Custom = "Custom";
        public const string CustomTextKey = "settings.graphics.builtin.option.custom";

        public readonly struct Preset
        {
            public readonly string Id;
            public readonly string TextKey;
            /// <summary>One value for each slider, in their order. Null takes the default of every setting.</summary>
            public readonly float[] Values;

            public Preset(string id, string textKey, float[] values = null)
            {
                Id = id;
                TextKey = textKey;
                Values = values;
            }
        }

        /// <summary>The dropdown alone, so that it stands above its sliders. The first preset is what a reset returns to.</summary>
        public static PanelDropdown Create(Component parent, string titleKey, string tooltipKey, Preset[] presets)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(parent);
            dropdown.Descriptor.SetTitle(BasisLocalization.Get(titleKey));
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get(tooltipKey));
            List<string> ids = new List<string>(presets.Length + 1);
            List<string> textKeys = new List<string>(presets.Length + 1);
            for (int i = 0; i < presets.Length; i++)
            {
                ids.Add(presets[i].Id);
                textKeys.Add(presets[i].TextKey);
            }
            ids.Add(Custom);
            textKeys.Add(CustomTextKey);
            dropdown.AssignLocalizedEntries(ids, textKeys);
            return dropdown;
        }

        /// <summary>
        /// Ties the dropdown to its sliders, which must have their bindings already. <paramref name="showCustom"/>
        /// shows or hides the rows of the custom values, <paramref name="changed"/> then lays the page out again.
        /// </summary>
        public static void Bind(PanelDropdown dropdown, Preset[] presets, PanelSlider[] sliders, Action<bool> showCustom, Action changed)
        {
            bool applying = false;
            dropdown.SetValueWithoutNotify(Current(presets, sliders));
            dropdown.SetResetDefault(presets[0].Id);
            showCustom(dropdown.Value == Custom);

            dropdown.OnValueChanged += id =>
            {
                for (int i = 0; i < presets.Length; i++)
                {
                    if (presets[i].Id != id)
                    {
                        continue;
                    }
                    applying = true;
                    for (int s = 0; s < sliders.Length; s++)
                    {
                        sliders[s].ApplyDrivenValue(ValueFor(presets[i], sliders, s));
                    }
                    applying = false;
                }
                showCustom(id == Custom);
                changed();
            };

            for (int s = 0; s < sliders.Length; s++)
            {
                dropdown.Descriptor.AddSearchText(sliders[s].Descriptor.Title);
                sliders[s].Descriptor.SearchStandIn = dropdown.Descriptor;
                sliders[s].OnValueChanged += _ =>
                {
                    if (applying || dropdown.Value == Custom || Current(presets, sliders) != Custom)
                    {
                        return;
                    }
                    dropdown.SetValueWithoutNotify(Custom);
                    showCustom(true);
                    changed();
                };
            }
        }

        private static float ValueFor(Preset preset, PanelSlider[] sliders, int index) =>
            preset.Values != null ? preset.Values[index] : sliders[index].SettingsBinding.DefaultValue.GetDefault();

        private static string Current(Preset[] presets, PanelSlider[] sliders)
        {
            for (int i = 0; i < presets.Length; i++)
            {
                bool same = true;
                for (int s = 0; s < sliders.Length && same; s++)
                {
                    float wanted = ValueFor(presets[i], sliders, s);
                    same = Mathf.Abs(sliders[s].SettingsBinding.RawValue - wanted) <= 0.001f * Mathf.Max(1f, Mathf.Abs(wanted));
                }
                if (same)
                {
                    return presets[i].Id;
                }
            }
            return Custom;
        }
    }
}
