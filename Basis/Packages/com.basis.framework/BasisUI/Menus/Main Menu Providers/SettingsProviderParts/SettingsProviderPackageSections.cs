using System;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Where on the built-in settings pages an optional package's rows go. A page's own name is the end of that
    /// page; the longer names are places inside it.
    /// </summary>
    public enum SettingsPackageSlot
    {
        General,
        GeneralDeveloper,
        Audio,
        AudioAdvanced,
        Microphone,
        Graphics,
        GraphicsLighting,
        GraphicsOverrides,
        GraphicsDeveloper,
        Controls,
        ChatUI,
        BodyTracking,
        TrackerSettings,
        DownloadsUrls,
        ThirdPartyLicenses,
        Moderator,
        Admin,
    }

    public partial class SettingsProvider
    {
        private static readonly List<(SettingsPackageSlot Slot, int Order, Action<RectTransform, RectTransform> Builder)> _packageSections = new();

        /// <summary>
        /// Adds a package's rows to a built-in page, from [RuntimeInitializeOnLoadMethod], so the rows exist only
        /// where the package is installed. The builder gets the container to fill and the page's own content, which
        /// a relayout ends at. Lower orders come first. <paramref name="reset"/> runs with the page's reset.
        /// </summary>
        public static void AddPackageSection(SettingsPackageSlot slot, int order, Action<RectTransform, RectTransform> builder, Action reset = null)
        {
            if (builder == null)
            {
                return;
            }
            _packageSections.Remove((slot, order, builder));
            int index = 0;
            while (index < _packageSections.Count && _packageSections[index].Order <= order)
            {
                index++;
            }
            _packageSections.Insert(index, (slot, order, builder));
            AddPageResetAction(PackageSlotTabKey(slot), reset);
        }

        private static string PackageSlotTabKey(SettingsPackageSlot slot)
        {
            switch (slot)
            {
                case SettingsPackageSlot.General:
                case SettingsPackageSlot.GeneralDeveloper:
                    return "settings.tab.general";
                case SettingsPackageSlot.Audio:
                case SettingsPackageSlot.AudioAdvanced:
                    return "settings.tab.audio";
                case SettingsPackageSlot.Microphone:
                    return "settings.tab.microphone";
                case SettingsPackageSlot.Graphics:
                case SettingsPackageSlot.GraphicsLighting:
                case SettingsPackageSlot.GraphicsOverrides:
                case SettingsPackageSlot.GraphicsDeveloper:
                    return "settings.tab.graphics";
                case SettingsPackageSlot.Controls:
                    return "settings.tab.controls";
                case SettingsPackageSlot.ChatUI:
                    return ChatTabKey;
                case SettingsPackageSlot.BodyTracking:
                    return "settings.tab.bodytracking";
                case SettingsPackageSlot.TrackerSettings:
                    return "settings.tab.trackerlinking";
                case SettingsPackageSlot.DownloadsUrls:
                    return "settings.tab.downloadsurls";
                case SettingsPackageSlot.ThirdPartyLicenses:
                    return "settings.tab.thirdpartylicenses";
                case SettingsPackageSlot.Moderator:
                    return ModeratorTabKey;
                case SettingsPackageSlot.Admin:
                    return AdminTabKey;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot), slot, null);
            }
        }

        private static bool IsPageEndSlot(SettingsPackageSlot slot)
        {
            return slot != SettingsPackageSlot.GeneralDeveloper
                && slot != SettingsPackageSlot.AudioAdvanced
                && slot != SettingsPackageSlot.GraphicsLighting
                && slot != SettingsPackageSlot.GraphicsOverrides
                && slot != SettingsPackageSlot.GraphicsDeveloper;
        }

        internal static bool BuildPackageSections(SettingsPackageSlot slot, RectTransform container, RectTransform page)
        {
            bool built = false;
            for (int i = 0; i < _packageSections.Count; i++)
            {
                if (_packageSections[i].Slot != slot)
                {
                    continue;
                }
                built = true;
                try
                {
                    _packageSections[i].Builder(container, page);
                }
                catch (Exception ex)
                {
                    BasisDebug.LogError($"Package settings section failed: {ex}");
                }
            }
            return built;
        }

        private static void BuildPageEndSections(string tabKey, PanelTabPage page)
        {
            foreach (SettingsPackageSlot slot in Enum.GetValues(typeof(SettingsPackageSlot)))
            {
                if (IsPageEndSlot(slot) && PackageSlotTabKey(slot) == tabKey)
                {
                    RectTransform content = page.Descriptor.ContentParent;
                    if (BuildPackageSections(slot, content, content))
                    {
                        page.Descriptor.ForceRebuild();
                    }
                    return;
                }
            }
        }
    }
}
