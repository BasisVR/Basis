using System;
using System.Collections.Generic;
using Basis;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using Basis.Scripts.Settings;
using UnityEngine;

/// <summary>The menu's own colours on the appearance page.</summary>
public static class SettingsProviderUIStyle
{
    private static string GroupKey(BasisUiColorGroup group)
    {
        switch (group)
        {
            case BasisUiColorGroup.Backgrounds: return "settings.uiColors.group.backgrounds";
            case BasisUiColorGroup.Buttons: return "settings.uiColors.group.buttons";
            case BasisUiColorGroup.Text: return "settings.uiColors.group.text";
            case BasisUiColorGroup.Switches: return "settings.uiColors.group.switches";
            case BasisUiColorGroup.Status: return "settings.uiColors.group.status";
            case BasisUiColorGroup.Voice: return "settings.uiColors.group.voice";
            default: return "settings.uiColors.group.pointer";
        }
    }

    public static void BuildColorSection(RectTransform page)
    {
        PanelSectionToggleHelpers.CreateDeferredBoxedSection(page, BasisLocalization.Get("settings.chat.uicolors.title"), content =>
        {
            BuildSets(content);
            for (BasisUiColorGroup group = BasisUiColorGroup.Backgrounds; group < BasisUiColorGroup.None; group++)
            {
                BasisUiColorGroup shown = group;
                PanelSectionToggleHelpers.CreateDeferredBoxedSection(content, BasisLocalization.Get(GroupKey(group)), rows =>
                {
                    foreach (BasisUiColor color in BasisUiColors.All)
                    {
                        if (color.Group == shown)
                        {
                            PanelColorRow.CreateNew(rows, color);
                        }
                    }
                }, _ => PanelElementDescriptor.RebuildLayoutChain(content, page));
            }
        });
    }

    private static void BuildSets(RectTransform content)
    {
        const string custom = "custom";
        List<string> ids = new List<string>(), textKeys = new List<string>();
        foreach (BasisUiColorSet set in BasisUiColors.Sets)
        {
            ids.Add(set.Id);
            textKeys.Add(set.TextKey);
        }
        ids.Add(custom);
        textKeys.Add(PanelPresetRow.CustomTextKey);

        PanelDropdown sets = PanelDropdown.CreateNewEntry(content);
        sets.Descriptor.SetTitle(BasisLocalization.Get("settings.uiColors.set"));
        sets.Descriptor.SetTooltip(BasisLocalization.Get("settings.uiColors.set.tooltip"));
        sets.AssignLocalizedEntries(ids, textKeys);
        // A shared section carries the colours themselves.
        sets.ExcludeFromShare = true;

        void Show()
        {
            string now = BasisUiColors.CurrentSet()?.Id ?? custom;
            if (sets != null && sets.Value != now)
            {
                sets.SetValueWithoutNotify(now);
            }
        }
        Show();
        UiStyleSettings.Updated += Show;
        sets.OnInstanceReleased += () => UiStyleSettings.Updated -= Show;

        sets.OnValueChanged += id =>
        {
            BasisUiColorSet picked = Array.Find(BasisUiColors.Sets, set => set.Id == id), now = BasisUiColors.CurrentSet();
            if (picked == null || picked == now)
            {
                Show();
                return;
            }
            if (now != null)
            {
                BasisUiColors.ApplySet(picked);
                return;
            }
            BasisMenuBase<BasisMainMenu> menu = BasisMenuBase<BasisMainMenu>.Instance;
            if (menu == null || menu.Dialogue != null)
            {
                Show();
                return;
            }
            menu.OpenDialogue(BasisLocalization.Get("settings.uiColors.set"), BasisLocalization.Get("settings.uiColors.set.question"),
                BasisLocalization.Get("settings.uiColors.set.replace"), BasisLocalization.Get("ui.cancel"), agreed =>
            {
                if (agreed)
                {
                    BasisUiColors.ApplySet(picked);
                }
                Show();
            });
        };
    }

    /// <summary>The old switch still decides between two edges, so a colour chosen for the edge gives way to it.</summary>
    public static void WhiteEdgePressed()
    {
        if (!string.IsNullOrEmpty(BasisSettingsDefaults.UIPaletteEdge.RawValue))
        {
            BasisSettingsDefaults.UIPaletteEdge.ResetToDefault();
        }
        BasisUiColors.Sync();
    }

    public static void ResetUIStyleDefaults()
    {
        using (BasisSettingsSystem.Batch())
        {
            BasisUiColors.ResetAll();
            BasisSettingsDefaults.MenuEdgeWhite.ResetToDefault();
            BasisSettingsDefaults.MenuStyle.ResetToDefault();
            BasisSettingsDefaults.MenuReducedMotion.ResetToDefault();
        }
        BasisUiColors.Sync();
    }
}
