using Basis.BasisUI.Styling;
using Basis.Scripts.Avatar;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Debugging;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Device_Management.EyeTracking;
using Basis.Scripts.Drivers;
using Basis.Scripts.TransformBinders.BoneControl;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// Tracker Settings page, top to bottom: every controller and tracker with all that can be set for it
    /// (<see cref="SettingsProviderDeviceList"/>) and the switches that count for all of them, eye and face tracking,
    /// the sections of other packages, how two paired trackers act as one, then the developer-only tools.
    /// </summary>
    public static class SettingsProviderTrackerSettings
    {
        private const string AutoRoleEntry = "auto";
        // Localization key — kept as the historical "trackerlinking" so existing
        // translations and any saved last-tab pointers still resolve.
        public const string TabKey = "settings.tab.trackerlinking";

        // Roles we let the user force a tracker into. Mirrors the FB-tracker priors
        // in BasisAvatarIKStageCalibration.BuildPriors so anything you can pick here
        // is something the constellation classifier would have considered anyway.
        private static readonly BasisBoneTrackedRole[] OverrideableRoles =
        {
            BasisBoneTrackedRole.Hips,
            BasisBoneTrackedRole.Chest,
            BasisBoneTrackedRole.LeftShoulder,
            BasisBoneTrackedRole.RightShoulder,
            BasisBoneTrackedRole.LeftLowerArm,
            BasisBoneTrackedRole.RightLowerArm,
            BasisBoneTrackedRole.LeftLowerLeg,
            BasisBoneTrackedRole.RightLowerLeg,
            BasisBoneTrackedRole.LeftFoot,
            BasisBoneTrackedRole.RightFoot,
            BasisBoneTrackedRole.LeftToes,
            BasisBoneTrackedRole.RightToes,
        };

        public static PanelTabPage TrackerSettingsTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tabPage = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor tabDesc = tabPage.Descriptor;
            tabDesc.SetTitle(BasisLocalization.Get(TabKey));
            tabDesc.SetIcon(AddressableAssets.Sprites.Calibrate);

            RectTransform tabRoot = tabDesc.ContentParent;

            BuildDevicesSection(tabRoot);
            BuildEyeFaceSection(tabRoot);
            // Webcam and other tracking added by packages (e.g. MediaPipe).
            SettingsProvider.TrackerSettingsExtraBuilder?.Invoke(tabRoot);
            BuildTuningSection(tabRoot);
            if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
            {
                BuildCalibrationDebugSection(tabRoot);
                BuildTrackingDiagnosticsSection(tabRoot);
            }

            SettingsProvider.RegisterPageReset(TabKey, ResetTrackerSettingsDefaults);

            tabDesc.ForceRebuild();
            return tabPage;
        }

        internal static void ApplyIdentifyVisual(PanelButton button, BasisInput input, bool named)
        {
            if (button == null || button.IsReleased || input == null) return;
            PanelElementDescriptor descriptor = button.Descriptor;
            if (descriptor == null || !descriptor.HasTitle) return;

            bool showing = BasisTrackerIdentifyGizmos.IsShowing(input);
            Color color = TextColorFor(input);
            string text = BasisLocalization.Get(showing
                ? "trackerLinking.identifyShowing"
                : "trackerLinking.devices.lightUp");

            // On a pair row there are two of these side by side, so the label has to
            // name which half it lights up — the swatch alone is no help to anyone who
            // can't separate the two colours.
            if (named)
            {
                text = $"{text} {NoParse(BuildTrackerLabel(input))}";
            }

            descriptor.SetTitle($"<b>{Tint(color, text)}</b>");
            if (button.ButtonStyling != null)
            {
                button.ButtonStyling.ShowIndicator(showing);
            }
        }

        internal static readonly Color MutedFallback = new Color(0.65f, 0.67f, 0.69f);

        internal static Color PaletteColor(Func<UiStylePalette, Color> pick, Color fallback)
        {
            UiStylePalette palette = UiStyleSettings.GetActivePalette();
            return palette != null ? pick(palette) : fallback;
        }

        private static Color TextColorFor(BasisInput input)
            => ReadableOn(BasisTrackerIdentifyGizmos.ColorFor(input), PaletteColor(p => p.ButtonColor, ButtonFallback));

        private static readonly Color ButtonFallback = new Color(0.426f, 0.412f, 0.572f);
        internal const float ReadableContrast = 4.5f;
        private const int LightenSteps = 20;

        /// <summary>
        /// The colour for text on this background: mixed towards white only as far as it takes to be readable,
        /// or towards black on a background so light that white would not be.
        /// </summary>
        internal static Color ReadableOn(Color color, Color background)
        {
            Color goal = Contrast(Color.white, background) >= Contrast(Color.black, background) ? Color.white : Color.black;
            for (int Step = 0; Step < LightenSteps; Step++)
            {
                Color mixed = Color.Lerp(color, goal, (float)Step / LightenSteps);
                if (Contrast(mixed, background) >= ReadableContrast)
                {
                    return mixed;
                }
            }
            return goal;
        }

        /// <summary>From 1, the same brightness, to 21, black on white.</summary>
        internal static float Contrast(Color a, Color b)
        {
            float first = Luminance(a), second = Luminance(b);
            return (Mathf.Max(first, second) + 0.05f) / (Mathf.Min(first, second) + 0.05f);
        }

        private static float Luminance(Color color) => 0.2126f * Linear(color.r) + 0.7152f * Linear(color.g) + 0.0722f * Linear(color.b);
        private static float Linear(float value) => value <= 0.04045f ? value / 12.92f : Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);

        internal static string Tint(Color color, string text)
            => $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";

        /// <summary>
        /// The tracker's name, in the colour its identify sphere lights up. The name
        /// carries the colour rather than a separate swatch block — a block wants to be
        /// a small square, and every way of drawing one in this menu is worse than not:
        /// a shape glyph (●) has no guaranteed entry in the Latin SDF atlas, a TMP mark
        /// highlight comes out as a bar the full height of the line, and a PanelImage
        /// gets its own full-width row in the vertical layout.
        /// </summary>
        internal static string TintedName(BasisInput input)
            => Tint(TextColorFor(input), NoParse(BuildTrackerLabel(input)));

        // Device names come off the hardware, so they are not ours to trust as markup.
        internal static string NoParse(string text) => $"<noparse>{text}</noparse>";

        /// <summary>What a tracker, or either half of a pair, is set to be, as an entry of the dropdown.</summary>
        internal static string CurrentRoleOverride(BasisInput a, BasisInput b)
        {
            if (BasisTrackerRoleOverride.TryGetOverride(a.UniqueDeviceIdentifier, out BasisBoneTrackedRole role)
                || (b != null && BasisTrackerRoleOverride.TryGetOverride(b.UniqueDeviceIdentifier, out role)))
            {
                return role.ToString();
            }
            return AutoRoleEntry;
        }

        internal static void AssignRoleEntries(PanelDropdown dropdown)
        {
            List<string> entries = new List<string>(OverrideableRoles.Length + 1) { AutoRoleEntry };
            List<string> labels = new List<string>(OverrideableRoles.Length + 1) { BasisLocalization.Get("trackerLinking.roleOverride.auto") };
            for (int i = 0; i < OverrideableRoles.Length; i++)
            {
                entries.Add(OverrideableRoles[i].ToString());
                labels.Add(FormatRole(OverrideableRoles[i]));
            }
            dropdown.AssignEntries(entries, labels);
        }

        internal static string FormatRole(BasisBoneTrackedRole role)
        {
            string raw = role.ToString();
            StringBuilder sb = new StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (i > 0 && char.IsUpper(c) && char.IsLower(raw[i - 1]))
                {
                    sb.Append(' ');
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        internal static string BuildTrackerLabel(BasisInput input)
        {
            if (input == null) return BasisLocalization.Get("trackerLinking.trackerFallback");

            string name = input.CommonDeviceIdentifier;
            if (string.IsNullOrEmpty(name)) name = input.ClassName;
            if (string.IsNullOrEmpty(name) && input.gameObject != null) name = input.gameObject.name;

            string id = input.UniqueDeviceIdentifier;
            if (string.IsNullOrEmpty(name)) name = string.IsNullOrEmpty(id) ? BasisLocalization.Get("trackerLinking.trackerFallback") : id;

            if (!string.IsNullOrEmpty(id) && !string.Equals(name, id))
            {
                string shortId = id.Length > 6 ? id.Substring(id.Length - 6) : id;
                name = $"{name} ({shortId})";
            }
            return name;
        }

        internal static bool TryParseOverrideRole(string value, out BasisBoneTrackedRole role)
        {
            for (int i = 0; i < OverrideableRoles.Length; i++)
            {
                if (OverrideableRoles[i].ToString() == value)
                {
                    role = OverrideableRoles[i];
                    return true;
                }
            }
            role = BasisBoneTrackedRole.CenterEye;
            return false;
        }

        private static void BuildDevicesSection(RectTransform container)
        {
            PanelSectionToggle section = null;
            section = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("trackerLinking.group.trackersDevices"), () =>
            {
                SettingsProviderDeviceList.Build(container, container);

                PanelElementDescriptor all = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
                all.SetTitle(BasisLocalization.Get("trackerLinking.devices.all"));
                RectTransform rows = all.ContentParent;

                // Off by default, since most setups leave the roles set in SteamVR empty or out of date.
                PanelToggle trustSteamVRToggle = PanelToggle.CreateNewEntry(rows);
                trustSteamVRToggle.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.trustSteamVRRoles"));
                trustSteamVRToggle.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.trustSteamVRRoles.tooltip"));
                trustSteamVRToggle.Descriptor.AddSearchWords("trackerLinking.trustSteamVRRoles.description");
                trustSteamVRToggle.AssignBinding(BasisSettingsDefaults.TrustSteamVRRoles);

                // Off by default, since it goes by the device's name only and a real tracker can report the same one.
                PanelToggle ignoreHandTrackingToggle = PanelToggle.CreateNewEntry(rows);
                ignoreHandTrackingToggle.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.ignoreHandTracking"));
                ignoreHandTrackingToggle.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.ignoreHandTracking.tooltip"));
                ignoreHandTrackingToggle.Descriptor.AddSearchWords("trackerLinking.ignoreHandTracking.description");
                ignoreHandTrackingToggle.AssignBinding(BasisSettingsDefaults.IgnoreHandTrackingDevices);

                SettingsProvider.AddDeveloperGizmoToggle(rows, "settings.developer.trackerGizmos", BasisSettingsDefaults.TrackerGizmos);
                SettingsProvider.AddDeveloperGizmoToggle(rows, "settings.developer.linkedTrackerLines", BasisSettingsDefaults.LinkedTrackerLines);
            }, true, _ => PanelSectionToggleHelpers.RebuildSectionLayout(section, container));
        }

        private static bool SteamVRSupportedPlatform =>
            Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor ||
            Application.platform == RuntimePlatform.LinuxPlayer || Application.platform == RuntimePlatform.LinuxEditor;

        private static void BuildTuningSection(RectTransform container)
        {
            PanelSectionToggle section = PanelSectionToggle.CreateNewEntry(container);
            section.SetTitle(BasisLocalization.Get("ui.advanced"));
            section.Descriptor.AddSearchWords("trackerLinking.advanced");
            section.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.advanced.tooltip"));
            section.BindToToggle(BasisSettingsDefaults.TrackerLinkingAdvancedVisible);

            PanelElementDescriptor group = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
            group.Header.gameObject.SetActive(false);
            SettingsProviderPairTuning.Build(group.ContentParent, container);

            PanelSectionToggleHelpers.FinalizeCollapsibleContents(
                section,
                BasisSettingsDefaults.TrackerLinkingAdvancedVisible.RawValue,
                _ => PanelElementDescriptor.RebuildLayoutChain(group.ContentParent, container),
                group);
        }

        private static void BuildEyeFaceSection(RectTransform container)
        {
            PanelSectionToggle section = PanelSectionToggle.CreateNewEntry(container);
            section.SetTitle(BasisLocalization.Get("trackerLinking.eyeFace"));
            int start = container.childCount;

            PanelElementDescriptor eyes = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
            eyes.SetTitle(BasisLocalization.Get("trackerLinking.eyeFace.eyes"));
            PanelElementDescriptor face = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
            face.SetTitle(BasisLocalization.Get("trackerLinking.eyeFace.face"));
            int shownEyes = -1;
            bool? shownFace = null;
            void ShowStatus()
            {
                BasisEyeTrackingManager.BasisEyeArbitration now = BasisEyeTrackingManager.Arbitration;
                int eyeState = now.GazeFromHmd ? 3 : now.GazeFromOsc ? 2 : now.HmdActive || now.OscActive ? 1 : 0;
                BasisLocalPlayer player = BasisLocalPlayer.Instance;
                bool faceTracked = player != null && player.BasisAvatar != null && player.BasisAvatar.FaceExpressionTrackingActive;
                if (eyeState == shownEyes && faceTracked == shownFace)
                {
                    return;
                }
                shownEyes = eyeState;
                shownFace = faceTracked;
                Color success = PaletteColor(p => p.SuccessColor, new Color(0.09f, 0.8f, 0.47f));
                Color muted = PaletteColor(p => p.FontColor2, MutedFallback);
                eyes.SetRichDescription(Tint(eyeState > 1 ? success : muted, BasisLocalization.Get(
                    eyeState == 3 ? "trackerLinking.eyeFace.headset"
                    : eyeState == 2 ? "trackerLinking.eyeFace.osc"
                    : eyeState == 1 ? "trackerLinking.eyeFace.noGaze"
                    : "trackerLinking.eyeFace.none")));
                face.SetRichDescription(Tint(faceTracked ? success : muted, BasisLocalization.Get(
                    faceTracked ? "trackerLinking.eyeFace.osc" : "trackerLinking.eyeFace.none")));
            }
            ShowStatus();
            eyes.gameObject.AddComponent<PanelSlowRefresh>().OnRefresh = ShowStatus;

            CreateRenamedToggle(container, "trackerLinking.eyeFace.preferOsc", "trackerLinking.eyeTracking.preferOsc", BasisSettingsDefaults.EyeTrackingPreferOsc);
            CreateRenamedToggle(container, "trackerLinking.eyeFace.foveation", "trackerLinking.eyeTracking.autoFoveation", BasisSettingsDefaults.EyeFoveationAutoManage);
            CreateRenamedToggle(container, "trackerLinking.eyeFace.mouth", "settings.main.title.disableLipSyncForFaceTrackedPlayers", BasisSettingsDefaults.DisableLipSyncForFaceTracking);
            if (SteamVRSupportedPlatform)
            {
                CreateNewestSdkToggle(container);
            }

            PanelSectionToggleHelpers.FinalizeBoxedSectionFromIndex(section, container, start, false,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(section, container));
        }

        private static void CreateNewestSdkToggle(RectTransform container)
        {
            PanelToggle newestSdkToggle = PanelToggle.CreateNewEntry(container);
            newestSdkToggle.Descriptor.AddSearchWords("settings.tracker.steamvr.title");
            newestSdkToggle.AssignBinding(BasisSettingsDefaults.SteamVRNewestSdk);
            newestSdkToggle.Descriptor.SetTooltip(BasisLocalization.Get("settings.tracker.steamvr.newestSdk.tooltip"));

            void SyncRestartNotice(bool _)
            {
                newestSdkToggle.Descriptor.SetTitle(BasisSteamVRSdkSetting.NeedsRestart
                    ? BasisLocalization.Get("settings.tracker.steamvr.newestSdk.restart")
                    : BasisLocalization.Get("settings.tracker.steamvr.newestSdk"));
            }

            SyncRestartNotice(false);
            BasisSettingsDefaults.SteamVRNewestSdk.OnChanged += SyncRestartNotice;
            newestSdkToggle.OnInstanceReleased += () => BasisSettingsDefaults.SteamVRNewestSdk.OnChanged -= SyncRestartNotice;

            newestSdkToggle.OnValueChanged += _ => BasisSteamVRSdkSetting.OfferRestart();
        }

        private static void CreateRenamedToggle(RectTransform parent, string key, string oldKey, BasisSettingsBinding<bool> binding)
        {
            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.Descriptor.SetTitle(BasisLocalization.Get(key));
            toggle.Descriptor.SetTooltip(BasisLocalization.Get(key + ".description") + "\n" + SettingsProviderDeviceList.WithOldName(oldKey + ".tooltip", oldKey));
            toggle.AssignBinding(binding);
        }

        // Developer only: calibration overlays and the CSV dump.
        private static void BuildCalibrationDebugSection(RectTransform container)
        {
            PanelSectionToggle section = PanelSectionToggle.CreateNewEntry(container);
            section.SetTitle(BasisLocalization.Get("trackerLinking.group.calibrationDebug"));
            int start = container.childCount;

            PanelToggle toggleAlwaysShowCalibration = PanelToggle.CreateNewEntry(container);
            toggleAlwaysShowCalibration.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.alwaysShowCalibration"));
            toggleAlwaysShowCalibration.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.alwaysShowCalibration.tooltip"));
            toggleAlwaysShowCalibration.AssignBinding(BasisSettingsDefaults.DevAlwaysShowCalibration);

            PanelToggle toggleCalibrationCsv = PanelToggle.CreateNewEntry(container);
            toggleCalibrationCsv.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.calibrationCsv"));
            toggleCalibrationCsv.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.calibrationCsv.tooltip"));
            toggleCalibrationCsv.AssignBinding(BasisSettingsDefaults.DumpCalibrationCsv);

            PanelToggle toggleCalibrationDebug = PanelToggle.CreateNewEntry(container);
            toggleCalibrationDebug.Descriptor.SetTitle(BasisLocalization.Get("trackerLinking.calibrationDebug"));
            toggleCalibrationDebug.Descriptor.SetTooltip(BasisLocalization.Get("trackerLinking.calibrationDebug.tooltip"));
            toggleCalibrationDebug.AssignBinding(BasisSettingsDefaults.DevShowCalibrationDebug);

            // Auto-estimate scale before calibrating: guess standing height from the live HMD so an uncalibrated
            // VR session is roughly the right size. Superseded the moment you calibrate. (Developer-only.)
            // PanelToggle toggleAutoScale = PanelToggle.CreateNewEntry(container);
            // toggleAutoScale.Descriptor.SetTitle("Auto-estimate scale (uncalibrated)");
            // toggleAutoScale.Descriptor.SetTooltip("Before you calibrate, guess your height from the headset so the avatar isn't wildly mis-scaled. A real calibration overrides it.");
            // toggleAutoScale.AssignBinding(BasisSettingsDefaults.AutoScaleEstimateEnabled);

            PanelSectionToggleHelpers.FinalizeBoxedSectionFromIndex(section, container, start, false,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(section, container));
        }

        // Face / eye builders are owned by the comms package (HVR types the framework can't see).
        private static void BuildTrackingDiagnosticsSection(RectTransform container)
        {
            PanelSectionToggle section = null;
            section = PanelSectionToggleHelpers.CreateLazyBoxedSection(container,
                BasisLocalization.Get("settings.developer.group.trackingDiagnostics"), () =>
                {
                    PanelElementDescriptor faceGroup = SettingsProvider.CreateDiagnosticSubGroup(container,
                        BasisLocalization.Get("settings.developer.debugFaceTracking"));
                    if (SettingsProvider.FaceTrackingDebugBuilder == null)
                    {
                        faceGroup.SetDescription(BasisLocalization.Get("settings.developer.debugFaceTracking.unavailable"));
                    }
                    else
                    {
                        SettingsProvider.FaceTrackingDebugBuilder(faceGroup.ContentParent);
                    }

                    PanelElementDescriptor eyeGroup = SettingsProvider.CreateDiagnosticSubGroup(container,
                        BasisLocalization.Get("settings.developer.debugEyeTracking"));
                    if (SettingsProvider.EyeTrackingDebugBuilder == null)
                    {
                        eyeGroup.SetDescription(BasisLocalization.Get("settings.developer.debugEyeTracking.unavailable"));
                    }
                    else
                    {
                        SettingsProvider.EyeTrackingDebugBuilder(eyeGroup.ContentParent);
                    }

                    PanelElementDescriptor trackerRoles = SettingsProvider.CreateDiagnosticSubGroup(container,
                        BasisLocalization.Get("settings.developer.assignedTrackers"));
                    SettingsProviderAvatarStats.PopulateTrackerRoles(trackerRoles);
                }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(section, container));
        }

        private static void ResetTrackerSettingsDefaults()
        {
            BasisSettingsDefaults.TrackerLinkingAdvancedVisible.ResetToDefault();
            BasisSettingsDefaults.TrustSteamVRRoles.ResetToDefault();
            BasisSettingsDefaults.SteamVRNewestSdk.ResetToDefault();
            BasisSettingsDefaults.IgnoreHandTrackingDevices.ResetToDefault();
            BasisSettingsDefaults.TrackerGizmos.ResetToDefault();
            BasisSettingsDefaults.LinkedTrackerLines.ResetToDefault();
            SettingsProviderPairTuning.ResetToDefaults();
            BasisSettingsDefaults.EyeTrackingPreferOsc.ResetToDefault();
            BasisSettingsDefaults.EyeFoveationAutoManage.ResetToDefault();
            BasisSettingsDefaults.DisableLipSyncForFaceTracking.ResetToDefault();
            BasisSettingsDefaults.DevAlwaysShowCalibration.ResetToDefault();
            BasisSettingsDefaults.DumpCalibrationCsv.ResetToDefault();
            BasisSettingsDefaults.DevShowCalibrationDebug.ResetToDefault();
            BasisSettingsDefaults.AutoScaleEstimateEnabled.ResetToDefault();
            BasisTrackerRoleOverride.ClearAll();
            BasisTrackerPairing.ClearAll();
            BasisTrackerIdentifyGizmos.ClearAll();
            BasisDeviceOverrides.ClearAll();
            BasisDeviceOffsets.ClearAll(null);
        }
    }
}
