using System;
using System.Collections.Generic;
using Basis.BasisUI;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSettings;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    // The "Freehand menu" tab of Basis' Settings: the same options as the Options page of the Freehand menu (and its Appearance page), reading and writing the menu's own
    // settings (FreehandMenuSettings), so a change here shows in the menu at once and the other way round when the tab is opened again.
    // Registered in SettingsProvider.ExternalTabs, which the framework lists as a tab of its own: no framework hook that another package uses is taken over.
    internal static class FreehandBasisSettingsTab
    {
        private const string TabName = "freehand.menu_title";   // a localization key: the framework shows its text as the tab's name

        // The texts only this tab shows are "freehand.settings.<name>" in the localization files.
        private const string Prefix = "freehand.settings.";
        internal static readonly string[] TextNames =
        {
            "not_loaded", "opening", "opening.description", "left_stick", "left_stick.description", "right_stick", "right_stick.description",
            "hold_main_menu", "hold_main_menu.description", "r_key", "r_key.description", "options.description", "appearance.description",
            "text_color_hue", "text_color_chroma",
        };
        internal static string TextKey(string name) { return Prefix + name; }
        private static string Local(string name) { return Text(TextKey(name)); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            for (int i = 0; i < SettingsProvider.ExternalTabs.Count; i++)
                if (SettingsProvider.ExternalTabs[i].TabName == TabName) return;
            SettingsProvider.ExternalTabs.Add((TabName, BuildTab));
        }

        private static PanelTabPage BuildTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;
            descriptor.SetIcon(AddressableAssets.Sprites.Settings);
            descriptor.SetTitle(Text(TabName));
            RectTransform container = descriptor.ContentParent;

            FreehandMenuCore menu = FreehandBootstrap.Menu;
            if (menu == null || menu._settings == null)
            {
                PanelElementDescriptor none = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
                none.SetTitle(Text(TabName));
                none.SetDescription(Local("not_loaded"));
                descriptor.ForceRebuild();
                return tab;
            }

            var refresh = new List<Action>();   // each sets its control from the settings, without notifying
            FreehandSettings s = menu._settings;
            FreehandMenuSettings o = s._options;
            FreehandTranslations t = menu._translations;

            // Three collapsible sections, as Basis' own tabs have them (a section header with its tooltip, then a titled group): Opening the menu, Options, Appearance; then Reset to defaults.

            // ---- How the menu is opened (only here, not in the menu's Options): at the very top. Short titles, the whole sentence in the tooltip ----
            FreehandOpenSettings open = s._open;
            Section(descriptor, Local("opening"), Local("opening.description"), op =>
            {
                Toggle(op, refresh, Local("left_stick"), () => open.LeftStick, v => { open.LeftStick = v; open.Save(); }, Local("left_stick.description"));
                Toggle(op, refresh, Local("right_stick"), () => open.RightStick, v => { open.RightStick = v; open.Save(); }, Local("right_stick.description"));
                Toggle(op, refresh, Local("hold_main_menu"), () => open.HoldMainMenu, v => { open.HoldMainMenu = v; open.Save(); }, Local("hold_main_menu.description"));
                Toggle(op, refresh, Local("r_key"), () => open.RKey, v => { open.RKey = v; open.Save(); }, Local("r_key.description"));
            });

            // ---- Options ----
            Section(descriptor, t.Label(T_Options), Local("options.description"), opt =>
            {
                Dropdown(opt, refresh, t.Label(T_Lock),
                    new[] { t.Label(T_BmEditable), t.Label(T_BmShown), t.Label(T_BmHidden) },
                    () => o.LockBookmarks, i => s.ActivateBookmarks(i));

                Dropdown(opt, refresh, t.Label(T_Snap),
                    SnapEntries(s), () => SnapPlaceOf(s, o.Snap), i => s.ActivateSnap(i));

                Toggle(opt, refresh, t.Label(T_StickSel), () => o.StickSelect == 1, v => { o.StickSelect = (byte)(v ? 1 : 0); menu._settingsFile.SettingsChanged(); });
                if (FreehandMenuSettings.HoldClickOffered) Toggle(opt, refresh, t.Label(T_HoldClick), () => o.HoldClick == 1, v => { o.HoldClick = (byte)(v ? 1 : 0); menu._settingsFile.SettingsChanged(); });

                Dropdown(opt, refresh, t.Label(T_ShareMenu),
                    new[] { t.Label(T_ShareYes), t.Label(T_ShareNoAv), t.Label(T_ShareNo) },
                    () => o.Share, i => s.ActivateShare(i + 1));

                Toggle(opt, refresh, t.Label(T_SeeOthers), () => o.SeeOthers == 1, v =>
                {
                    o.SeeOthers = (byte)(v ? 1 : 0);
                    if (!v) menu._ghostView.FreeAllGhosts();
                    menu._mirror.SeeChanged();
                    menu._settingsFile.SettingsChanged();
                });

                Toggle(opt, refresh, t.Label(T_Sound), () => o.Sound == 1, v => { o.Sound = (byte)(v ? 1 : 0); menu._settingsFile.SettingsChanged(); });

                Dropdown(opt, refresh, t.Label(T_ContentLang),
                    new[] { t.Label(T_ContentCurrentDefault), t.Label(T_ContentCurrentEnglishDefault), t.Label(T_ContentEnglishDefault), t.Label(T_ContentDefault) },
                    () => o.ContentLanguage, i => s.ActivateContentLanguage(i + 1), t.Label(T_ContentLangDesc));
            });

            // ---- Appearance ----
            Section(descriptor, t.Label(T_Appearance), Local("appearance.description"), ap =>
            {
                Dropdown(ap, refresh, t.Label(T_TextSize), new[] { s.SizeText(0), s.SizeText(1), s.SizeText(2), s.SizeText(3) },
                    () => o.TextSize, i => s.ActivateTextSize(i));
                Dropdown(ap, refresh, t.Label(T_TextSizeDesktop), new[] { s.SizeText(0), s.SizeText(1), s.SizeText(2), s.SizeText(3) },
                    () => o.TextSizeDesktop, i => s.ActivateTextSize(i, true));

                Slider(ap, refresh, Local("text_color_hue"), 0, 359, ValueDisplayMode.Degrees, () => o.TextHue, v => { o.TextHue = v; s.ApplyTextColor(); menu._settingsFile.SettingsChanged(); });
                Slider(ap, refresh, Local("text_color_chroma"), 0, 200, ValueDisplayMode.Raw, () => o.TextChroma, v => { o.TextChroma = v; s.ApplyTextColor(); menu._settingsFile.SettingsChanged(); });
                Slider(ap, refresh, t.Label(T_Brightness), 0, 100, ValueDisplayMode.Percentage, () => o.Brightness, v => s.OptSliderSet(OptBright, v));
                Slider(ap, refresh, t.Label(T_Shadow), 0, 100, ValueDisplayMode.Percentage, () => o.Shadow, v => s.OptSliderSet(OptShadow, v));
                Slider(ap, refresh, t.Label(T_Background), 0, 100, ValueDisplayMode.Percentage, () => o.Background, v => s.OptSliderSet(OptBackground, v));
                Slider(ap, refresh, t.Label(T_MenuBackground), 0, 100, ValueDisplayMode.Percentage, () => o.MenuBackground, v => s.OptSliderSet(OptMenuBackground, v));

                Toggle(ap, refresh, t.Label(T_Center), () => o.CenterVr == 1, v => { o.CenterVr = (byte)(v ? 1 : 0); menu._settingsFile.SettingsChanged(); });

                Toggle(ap, refresh, t.Label(T_RootTitle), () => o.RootTitle == 1, v => { o.RootTitle = (byte)(v ? 1 : 0); menu._settingsFile.SettingsChanged(); });
                Toggle(ap, refresh, t.Label(T_CloseBtn), () => o.CloseButton == 1, v => { o.CloseButton = (byte)(v ? 1 : 0); menu._settingsFile.SettingsChanged(); });
            });

            // Reset to defaults: as in the menu's Debug page (the language and the bookmarks stay).
            PanelButton reset = PanelButton.CreateNew(container);
            reset.Descriptor.SetTitle(t.Label(T_Reset));
            reset.OnClicked += () =>
            {
                s.ResetSettings();
                for (int i = 0; i < refresh.Count; i++) refresh[i]();
            };

            for (int i = 0; i < refresh.Count; i++) refresh[i]();
            descriptor.ForceRebuild();
            return tab;
        }

        // ---- controls ----

        // A collapsible section of the tab, open by default (Basis remembers it open or closed), as in Basis' Body Tracking tab: the header shows the tooltip on hover, the content is a group with the same title.
        private static void Section(PanelElementDescriptor tab, string title, string tooltip, Action<RectTransform> addContent)
        {
            RectTransform parent = tab.ContentParent;
            PanelSectionToggle header = PanelSectionToggle.CreateNewEntry(parent);
            header.Descriptor.SetTooltip(tooltip);
            PanelElementDescriptor group = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(header, parent, title);
            group.SetIcon(AddressableAssets.Sprites.Settings);
            addContent(group.ContentParent);   // (while the group is still active, so that its controls start)
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(header, group, true, _ =>
            {
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(group.ContentParent);
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(parent);
            });
        }

        private static void Toggle(RectTransform parent, List<Action> refresh, string title, Func<bool> get, Action<bool> set, string tooltip = null)
        {
            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.Descriptor.SetTitle(title);
            if (tooltip != null) toggle.Descriptor.SetTooltip(tooltip);
            toggle.OnValueChanged += v => set(v);
            refresh.Add(() => toggle.SetValueWithoutNotify(get()));
        }

        // A list of choices; get is the place in the list (0-based), set gets the place chosen.
        private static void Dropdown(RectTransform parent, List<Action> refresh, string title, string[] entries, Func<int> get, Action<int> set, string tooltip = null)
        {
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(parent);
            dropdown.Descriptor.SetTitle(title);
            if (tooltip != null) dropdown.Descriptor.SetTooltip(tooltip);
            var list = new List<string>(entries);
            dropdown.AssignEntries(list);
            dropdown.OnValueChanged += choice =>
            {
                int at = list.IndexOf(choice);
                if (at >= 0) set(at);
            };
            refresh.Add(() =>
            {
                int at = get();
                if (at >= 0 && at < list.Count) dropdown.SetValueWithoutNotify(list[at]);
            });
        }

        private static void Slider(RectTransform parent, List<Action> refresh, string title, int min, int max, ValueDisplayMode mode, Func<int> get, Action<int> set)
        {
            PanelSlider slider = PanelSlider.CreateNew(parent);
            slider.SetSliderSettings(new PanelSlider.SliderSettings
            {
                SliderMin = min,
                SliderMax = max,
                UseWholeNumbers = true,
                DecimalPlaces = 0,
                DisplayMode = mode,
            });
            slider.Descriptor.SetTitle(title);
            slider.OnValueChanged += v => set(Mathf.RoundToInt(v));
            refresh.Add(() => slider.SetValueWithoutNotify(get()));
        }

        // ---- the order the menu lists things in ----

        // The snap modes are listed OFF, 50%, 25/50/75%, 10%, 5%, 1% (FreehandSettings.SnapModeAt turns a place into a mode, and back: the swap is its own inverse).
        private static string[] SnapEntries(FreehandSettings s)
        {
            var entries = new string[6];
            for (int place = 0; place < 6; place++) entries[place] = s.SnapText(s.SnapModeAt(place));
            return entries;
        }

        private static int SnapPlaceOf(FreehandSettings s, int mode) { return s.SnapModeAt(mode); }
    }
}
