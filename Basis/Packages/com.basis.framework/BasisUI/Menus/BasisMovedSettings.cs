using System;
using System.Collections.Generic;
using static SerializableBasis;

namespace Basis.BasisUI
{
    /// <summary>Where a share from before a setting moved to another page leads to now.</summary>
    public static class BasisMovedSettings
    {
        private const string BodyTracking = "settings.tab.bodytracking", Graphics = "settings.tab.graphics", ContentTags = "settings.perf.contentTags.title";
        private const string Smoothing = "settings.bodyTracking.section.filter", Parts = "trackerLinking.parts.title", Devices = "trackerLinking.group.trackersDevices", SmoothingParts = "settings.smoothing.parts";
        private const string Steadiness = ".steadiness";
        private const string TrackerPairs = "trackerLinking.pairs";
        // What a device is not used for has a section of its own in the device's row now.
        private const string IgnoreOnly = "trackerLinking.devices.ignoreOnly", Ignore = "trackerLinking.deviceOverrides.ignore";
        private static readonly string[] AdvancedTitles = { "ui.advanced", "settings.bodyTracking.advanced", "trackerLinking.advanced" };
        private static readonly string[] SmoothingTitles = { Smoothing, "settings.smoothing.all", "settings.smoothing.body", "settings.bodyTracking.section.smoothing.title" };
        private static readonly string[] PartsTitles = { "settings.bodyTracking.section.perBone.title", "settings.ik.title.perBoneSettings", "settings.ik.title.calibrationSmoothing", "settings.ik.title.bone" };

        internal static void Follow(ContentShareSetting.Contents setting)
        {
            if (TryFollow(setting.Tab, setting.Key, out string tab, out string key))
            {
                setting.Tab = tab;
                setting.Key = key;
            }
        }

        public static bool TryFollow(string tab, string key, out string newTab, out string newKey)
        {
            newTab = tab;
            newKey = key;
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }
            if (tab == Graphics)
            {
                // The limits stayed on this page, the tags they stood with are on the page for downloads.
                int tags = key[0] == '#' ? Array.IndexOf(key.Substring(1).Split('>'), ContentTags) : -1;
                if (tags < 0)
                {
                    return false;
                }
                newTab = SettingsProviderStorage.TabKey;
                return Set(out newKey, "#" + key.Substring(key.IndexOf(ContentTags, StringComparison.Ordinal)));
            }
            bool followed = (tab == BodyTracking || tab == SettingsProviderTrackerSettings.TabKey) && TryFollowValue(key, out newKey);
            if (followed)
            {
                newTab = SettingsProviderTrackerSettings.TabKey;
                return true;
            }
            newKey = key;
            if (tab == SettingsProviderTrackerSettings.TabKey)
            {
                if (key[0] == '#' && Array.IndexOf(key.Substring(1).Split('>'), IgnoreOnly) >= 0)
                {
                    string last = key.Substring(key.LastIndexOfAny(new[] { '#', '>' }) + 1);
                    return Set(out newKey, "#" + (last == IgnoreOnly ? Ignore : last));
                }
                // Advanced on this page has a name of its own now.
                return TrySplitAdvanced(key, out string rest) ? Set(out newKey, "#" + TrackerPairs + rest) : TryFollowSmoothing(key, out newKey);
            }
            if (tab != BodyTracking)
            {
                return false;
            }
            if (key[0] == '#')
            {
                List<string> titles = new List<string>(key.Substring(1).Split('>'));
                if (TryFollowSmoothing(key, out string moved))
                {
                    newKey = moved;
                }
                else if (titles.Exists(title => Array.IndexOf(PartsTitles, title) >= 0))
                {
                    newKey = "#" + Parts;
                }
                else
                {
                    // The sections that stayed are no longer inside Advanced.
                    return TrySplitAdvanced(key, out string rest) && rest.Length > 0 && Set(out newKey, "#" + rest.Substring(1));
                }
            }
            else
            {
                string bound = key[0] == '!' ? key.Substring(1) : key;
                bound = bound.EndsWith(Steadiness, StringComparison.Ordinal) ? bound.Substring(0, bound.Length - Steadiness.Length) : bound;
                if (bound == "selectedbone")
                {
                    // The choice of a bone is gone, every part has its own rows.
                    newKey = "#" + Parts;
                }
                else if (!HasMoved(bound))
                {
                    return false;
                }
            }
            newTab = SettingsProviderTrackerSettings.TabKey;
            return true;
        }

        /// <summary>A path of titles that starts in an Advanced section, and what follows it with its step in front.</summary>
        private static bool TrySplitAdvanced(string key, out string rest)
        {
            int end = key.IndexOf('>');
            string first = key[0] != '#' ? null : end < 0 ? key.Substring(1) : key.Substring(1, end - 1);
            rest = end < 0 ? string.Empty : key.Substring(end);
            // A share names a title by any key with the same words.
            return first != null && (Array.IndexOf(AdvancedTitles, first) >= 0 || (BasisLocalization.TryGet(first, out string words) && words == BasisLocalization.Get(AdvancedTitles[0])));
        }

        /// <summary>A smoothing that counted for two sides leads to the left one, and one that counted for everything to the list of devices.</summary>
        private static bool TryFollowValue(string key, out string newKey)
        {
            string mark = key[0] == '!' ? "!" : string.Empty, bound = key.Substring(mark.Length), end = bound.EndsWith(Steadiness, StringComparison.Ordinal) ? Steadiness : string.Empty;
            bound = bound.Substring(0, bound.Length - end.Length);
            newKey = BasisSmoothingTakeover.NowAt(bound);
            newKey = newKey == null ? null : newKey.Length == 0 ? "#" + Devices : mark + newKey + end;
            return newKey != null;
        }

        /// <summary>The section both layers used to have. What was in it is with each device and each body part now.</summary>
        private static bool TryFollowSmoothing(string key, out string newKey)
        {
            newKey = key;
            if (key[0] != '#')
            {
                return false;
            }
            List<string> titles = new List<string>(key.Substring(1).Split('>'));
            int smoothing = titles.FindIndex(title => Array.IndexOf(SmoothingTitles, title) >= 0);
            if (smoothing < 0)
            {
                return false;
            }
            return Set(out newKey, "#" + (titles.Contains(SmoothingParts) ? Parts : Devices));
        }

        private static bool Set(out string target, string value)
        {
            target = value;
            return true;
        }

        private static bool HasMoved(string key)
        {
            if (Is(BasisSettingsDefaults.GizmoCalibrationSpheres))
            {
                return true;
            }
            for (int Index = 0; Index < SettingsProviderBodyParts.All.Length; Index++)
            {
                SettingsProviderBodyParts.Bindings part = SettingsProviderBodyParts.Find(SettingsProviderBodyParts.All[Index]);
                if (Is(part.Calibration) || Is(part.SmoothPosition) || Is(part.AdaptivePosition) || Is(part.SmoothRotation) || Is(part.AdaptiveRotation) || Is(part.RegionScale))
                {
                    return true;
                }
            }
            return false;

            bool Is<T>(BasisSettingsBinding<T> binding) => binding != null && binding.BindingKey == key;
        }
    }
}
