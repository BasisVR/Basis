using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>What the groups of the Graphics page are made of: a heading that says how it is set, and rows with one line each.</summary>
    internal static class SettingsProviderGraphicsRows
    {
        internal const string FineTune = "settings.smoothing.fine", AsInWorld = "camera.fog.world", Off = "ui.option.off";
        internal static readonly string[] TierKeys = { "settings.graphics.quality.veryLow", "settings.graphics.quality.low", "settings.graphics.quality.medium", "settings.graphics.quality.high", "settings.graphics.quality.ultra" };
        private static readonly Color CautionFallback = new Color(1f, 0.82f, 0.34f);

        // ---- Groups --------------------------------------------------------------------------------

        /// <summary>
        /// A closed group. Its rows are made when it opens. <paramref name="nested"/> adds groups below them, whose headings are
        /// made at once: only then does the menu remember which of them were open.
        /// </summary>
        internal static PanelSectionToggle AddGroup(RectTransform parent, RectTransform page, string titleKey, Action<RectTransform> rows,
            BasisFrameCostSide cost = BasisFrameCostSide.None, Action<RectTransform> nested = null)
        {
            PanelSectionToggle section = PanelSectionToggle.CreateNewEntry(parent);
            PanelElementDescriptor box = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(section, parent, BasisLocalization.Get(titleKey), false);
            PanelElementDescriptor card = nested != null ? AddCard(box) : box;
            PanelSectionToggleHelpers.DeferRows(section, card, rows, cost: cost);
            nested?.Invoke(box.ContentParent);
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(section, box, false, visible =>
            {
                Relayout(card.ContentParent, page);
                if (visible && nested != null)
                {
                    // Groups that were left open inside have not been laid out while this one was closed.
                    PanelElementDescriptor.SettleLayout(page.GetComponentInParent<ScrollRect>());
                }
            });
            return section;
        }

        /// <summary>The card for the rows of a box that also holds groups. The box itself then draws none.</summary>
        internal static PanelElementDescriptor AddCard(PanelElementDescriptor box)
        {
            box.SetBackgroundVisible(false);
            PanelElementDescriptor card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, box.ContentParent);
            if (card.Header != null)
            {
                card.Header.gameObject.SetActive(false);
            }
            return card;
        }

        internal static void Relayout(Transform from, RectTransform page)
        {
            RectTransform start = from as RectTransform;
            while (start != null && start != page && !start.gameObject.activeInHierarchy)
            {
                start = start.parent as RectTransform;
            }
            if (start != null)
            {
                PanelElementDescriptor.RebuildLayoutChain(start, page);
            }
        }

        /// <summary>Takes a whole group off the page while there is nothing for it to act on.</summary>
        internal static void SetGroupVisible(PanelSectionToggle section, bool visible)
        {
            List<Transform> boxes = new List<Transform>(1);
            section.GetContentContainers(boxes);
            PanelSectionToggleHelpers.SetSectionVisible(section, boxes.Count > 0 && boxes[0].TryGetComponent(out PanelElementDescriptor box) ? box : null, visible);
        }

        // ---- Headings ------------------------------------------------------------------------------

        /// <summary>Keeps the words in a heading up to date with the settings they are read off.</summary>
        internal static void ShowState(PanelSectionToggle section, Func<string> state, params IBasisSettingsBinding[] bindings)
        {
            void Show() => section.SetState(state());
            for (int Index = 0; Index < bindings.Length; Index++)
            {
                Follow(section, bindings[Index], Show);
            }
            Show();
        }

        internal static string CountOn(BasisSettingsBinding<bool>[] switches)
        {
            return BasisLocalization.Get("settings.graphics.state.of", On(switches), switches.Length);
        }

        internal static int On(BasisSettingsBinding<bool>[] switches)
        {
            int on = 0;
            for (int Index = 0; Index < switches.Length; Index++)
            {
                on += switches[Index].RawValue ? 1 : 0;
            }
            return on;
        }

        internal static void Follow(PanelComponent row, IBasisSettingsBinding binding, Action changed)
        {
            switch (binding)
            {
                case BasisSettingsBinding<bool> flag:
                    Listen(row, flag, _ => changed());
                    break;
                case BasisSettingsBinding<float> number:
                    Listen(row, number, _ => changed());
                    break;
                case BasisSettingsBinding<string> choice:
                    Listen(row, choice, _ => changed());
                    break;
                default:
                    throw new ArgumentException($"No heading can follow a {binding?.GetType().Name}.", nameof(binding));
            }
        }

        private static void Listen<T>(PanelComponent row, BasisSettingsBinding<T> binding, Action<T> changed)
        {
            binding.OnChanged += changed;
            row.OnInstanceReleased += () => binding.OnChanged -= changed;
        }

        // ---- Rows ----------------------------------------------------------------------------------

        /// <summary>The row's name, one line below it, and the longer explanation it shows when it is pointed at.</summary>
        internal static void Name(PanelComponent row, string key)
        {
            row.Descriptor.SetTitle(BasisLocalization.Get(key));
            row.Descriptor.SetTooltip(BasisLocalization.Get(key + ".tooltip"));
            row.Descriptor.SetDescription(BasisLocalization.Get(key + ".line"));
        }

        /// <summary>The same for a row whose explanation is one short line itself.</summary>
        internal static void NameShort(PanelComponent row, string key)
        {
            row.Descriptor.SetTitle(BasisLocalization.Get(key));
            row.Descriptor.SetDescription(BasisLocalization.Get(key + ".tooltip"));
        }

        /// <summary>For the rarer rows, which explain themselves when they are pointed at.</summary>
        internal static void NameOnly(PanelComponent row, string key)
        {
            row.Descriptor.SetTitle(BasisLocalization.Get(key));
            row.Descriptor.SetTooltip(BasisLocalization.Get(key + ".tooltip"));
        }

        internal static PanelToggle AddToggle(RectTransform parent, BasisSettingsBinding<bool> binding, string key, Action<PanelComponent, string> name)
        {
            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.AssignBinding(binding);
            name(toggle, key);
            return toggle;
        }

        internal static PanelDropdown AddDropdown(RectTransform parent, BasisSettingsBinding<string> binding, string key, Action<PanelComponent, string> name,
            List<string> entries, List<string> textKeys, List<string> tooltipKeys = null)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(parent);
            name(dropdown, key);
            dropdown.AssignLocalizedEntries(entries, textKeys, tooltipKeys);
            dropdown.AssignBinding(binding);
            return dropdown;
        }

        internal static PanelSlider AddSlider(RectTransform parent, BasisSettingsBinding<float> binding, string key, Action<PanelComponent, string> name, PanelSlider.SliderSettings settings)
        {
            PanelSlider slider = PanelSlider.CreateEntryAndBind(parent, settings, binding);
            name(slider, key);
            if (name != NameOnly)
            {
                WidenTitle(slider);
            }
            return slider;
        }

        private const float SliderTitleWidth = 460f;

        /// <summary>Room for the line under a slider's name. The bar takes what is left.</summary>
        internal static void WidenTitle(PanelSlider slider)
        {
            if (slider.Descriptor.TitleLabel != null && slider.Descriptor.TitleLabel.transform.parent.TryGetComponent(out LayoutElement layout))
            {
                layout.minWidth = SliderTitleWidth;
            }
        }

        // ---- Held back by the quality level --------------------------------------------------------

        internal static int Tier => BasisQualityTier.Current;
        internal static string TierName(int tier) => BasisLocalization.Get(TierKeys[tier]);
        internal static string OffAtTier() => BasisLocalization.Get("settings.graphics.held.off", TierName(Tier));
        internal static string HeldAt(string value) => BasisLocalization.Get("settings.graphics.held.at", value);

        /// <summary>Puts the reason in place of the row's line for as long as the quality level leaves the row without its full effect.</summary>
        internal static void HoldBack(PanelComponent row, RectTransform page, Func<string> reason, params IBasisSettingsBinding[] bindings)
        {
            string line = row.Descriptor.Description, shown = null;
            void Show()
            {
                string now = reason();
                if (shown == now)
                {
                    return;
                }
                shown = now;
                row.Descriptor.SetRichDescription(now != null
                    ? SettingsProviderTrackerSettings.Tint(SettingsProviderTrackerSettings.PaletteColor(p => p.CautionColor, CautionFallback), now)
                    : line);
                Relayout(row.rectTransform.parent, page);
            }
            Follow(row, BasisSettingsDefaults.QualityLevel, Show);
            for (int Index = 0; Index < bindings.Length; Index++)
            {
                Follow(row, bindings[Index], Show);
            }
            Show();
        }
    }
}
