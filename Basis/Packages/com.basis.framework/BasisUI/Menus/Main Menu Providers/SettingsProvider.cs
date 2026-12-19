using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Rendering;
using Basis.Network.Core;
using BasisNetworkClient;
using BasisPermissions;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using Basis.Scripts.Settings;
using GatorDragonGames.JigglePhysics;

namespace Basis.BasisUI
{
    public partial class SettingsProvider : BasisMenuActionProvider<BasisMainMenu>
    {
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
        private static readonly List<string> GiResolutionValues = new List<string> { "Full", "85", "75", "67", "Half", "Third", "Quarter" };

        private static List<string> GiResolutionLabels(bool pathTraced)
        {
            Vector2Int source = BasisGlobalIlluminationPass.LastSourceSize;
            if (source.x <= 0) { source = UnityEngine.XR.XRSettings.enabled && UnityEngine.XR.XRSettings.eyeTextureWidth > 0 ? new Vector2Int(UnityEngine.XR.XRSettings.eyeTextureWidth, UnityEngine.XR.XRSettings.eyeTextureHeight) : new Vector2Int(Screen.width, Screen.height); }
            List<string> labels = new List<string>(GiResolutionValues.Count);
            foreach (string value in GiResolutionValues)
            {
                Vector2Int size = BasisGlobalIlluminationSettings.TracedSize(SMModuleGlobalIlluminationURP.ReadResolution(value), pathTraced, source.x, source.y);
                labels.Add(size.x + " x " + size.y);
            }
            return labels;
        }
#endif

        /// <summary>Tab key of the Chat &amp; UI page, for packages that add to its reset via <see cref="AddPageResetAction"/>.</summary>
        public const string ChatTabKey = "settings.tab.chatui";
        private static string _pendingTabKey;
        private static string _sessionTabKey = string.Empty;
        private static string _lastSelectedTabKey
        {
            get => BasisMenuStateMemory.Enabled ? BasisMenuStateMemory.ActiveTab : _sessionTabKey;
            set
            {
                _sessionTabKey = value;
                if (BasisMenuStateMemory.Enabled)
                {
                    BasisMenuStateMemory.ActiveTab = value;
                }
            }
        }
        private static PanelTextField _chatTextField;
        private static string _pendingChatComposerText;
        private static bool _pendingChatComposerFocus;
        private static bool _pendingChatComposerPlaySound;
        private static bool _chatComposerPlayNotificationSound = true;

        /// <summary>
        /// Maps a tab localization key to the index of its button inside
        /// <see cref="PanelTabGroup.SelectionButtons"/>. Rebuilt each time the
        /// Settings menu is opened so navigation survives a language switch.
        /// </summary>
        private static readonly Dictionary<string, int> _tabKeyToIndex = new();

        /// <summary>
        /// External packages can register additional settings tabs here via [RuntimeInitializeOnLoadMethod].
        /// Each entry is (tabName, builder) where builder receives the PanelTabGroup and returns a PanelTabPage.
        /// </summary>
        public static readonly List<(string TabName, Func<PanelTabGroup, PanelTabPage> Builder)> ExternalTabs = new();

        /// <summary>
        /// External hook for the Tracker Settings tab's "Debug Face Tracking" section.
        /// The comms package owns the face tracking pipeline types (relays, OSC,
        /// blendshape actuation) and registers a builder here that populates the
        /// passed-in container with live diagnostic fields.
        /// </summary>
        public static Action<RectTransform> FaceTrackingDebugBuilder;

        /// <summary>
        /// External hook for the Tracker Settings tab's "Debug Eye Tracking" section.
        /// Same shape as <see cref="FaceTrackingDebugBuilder"/> — the comms
        /// package registers a builder that populates the container.
        /// </summary>
        public static Action<RectTransform> EyeTrackingDebugBuilder;


        /// <summary>
        /// External hook to append extra sections to the Tracker Settings tab. Packages
        /// (e.g. com.basis.mediapipe) register a builder here that populates the passed-in
        /// tab content with their own controls.
        /// </summary>
        public static Action<RectTransform> TrackerSettingsExtraBuilder;

        /// <summary>
        /// External hook to append a section to the Audio tab. Packages (e.g.
        /// com.basis.mediaplayer) register a builder that populates the passed-in
        /// tab content with their own controls.
        /// </summary>
        public static Action<RectTransform> AudioTabExtraBuilder;

        public static Action<RectTransform> LicensesBuilder;

        /// <summary>
        /// Feature packages append (title key, builder) here (typically via
        /// [RuntimeInitializeOnLoadMethod]); the General tab's Developer section gives each one its
        /// own collapsible section (Show Developer Tab only), built when opened, so a package can
        /// own its diagnostics UI without the framework referencing the package.
        /// </summary>
        public static readonly List<(string TitleKey, Action<RectTransform> Builder)> DeveloperSectionBuilders = new();
        public static readonly List<(string TitleKey, Action<RectTransform> Builder)> GeneralSectionBuilders = new();

        /// <summary>
        /// Reset callbacks paired with <see cref="DeveloperSectionBuilders"/>; the General
        /// page's reset button runs these so a package can reset its own settings.
        /// </summary>
        public static readonly List<Action> DeveloperResetActions = new();

        [RuntimeInitializeOnLoadMethod]
        public static void AddToMenu()
        {
            BasisMenuBase<BasisMainMenu>.AddProvider(new SettingsProvider());
            _avatarRateTickSubscribed = false;
#if !BASIS_DISABLE_MICROPHONE
            SMDMicrophone.OnMicrophoneSettingsChanged += SyncUiFromSnapshot;
            SMDMicrophone.OnMicrophoneDevicesChanged += RefreshMicrophoneDeviceEntries;
#endif
            ApplyOpenLipSyncMaxSlots();
            BasisSettingsSystem.OnSettingsFinishedChanges -= ApplyOpenLipSyncMaxSlots;
            BasisSettingsSystem.OnSettingsFinishedChanges += ApplyOpenLipSyncMaxSlots;
            ApplyJiggleCollisionCulling();
            BasisSettingsSystem.OnSettingsFinishedChanges -= ApplyJiggleCollisionCulling;
            BasisSettingsSystem.OnSettingsFinishedChanges += ApplyJiggleCollisionCulling;
            BasisJiggleColliderLOD.ApplyFromSettings();
            BasisSettingsSystem.OnSettingsFinishedChanges -= BasisJiggleColliderLOD.ApplyFromSettings;
            BasisSettingsSystem.OnSettingsFinishedChanges += BasisJiggleColliderLOD.ApplyFromSettings;
            BasisJiggleSimulationLOD.ApplyFromSettings();
            BasisSettingsSystem.OnSettingsFinishedChanges -= BasisJiggleSimulationLOD.ApplyFromSettings;
            BasisSettingsSystem.OnSettingsFinishedChanges += BasisJiggleSimulationLOD.ApplyFromSettings;
            BasisAvatarSkinLOD.ApplyFromSettings();
            BasisSettingsSystem.OnSettingsFinishedChanges -= BasisAvatarSkinLOD.ApplyFromSettings;
            BasisSettingsSystem.OnSettingsFinishedChanges += BasisAvatarSkinLOD.ApplyFromSettings;
            BasisAvatarShadowLOD.ApplyFromSettings();
            BasisSettingsSystem.OnSettingsFinishedChanges -= BasisAvatarShadowLOD.ApplyFromSettings;
            BasisSettingsSystem.OnSettingsFinishedChanges += BasisAvatarShadowLOD.ApplyFromSettings;
            Basis.Scripts.Rendering.BasisVisibilitySystem.ApplyFromSettings();
            BasisSettingsSystem.OnSettingsFinishedChanges -= Basis.Scripts.Rendering.BasisVisibilitySystem.ApplyFromSettings;
            BasisSettingsSystem.OnSettingsFinishedChanges += Basis.Scripts.Rendering.BasisVisibilitySystem.ApplyFromSettings;
            BasisAvatarFarLOD.ApplyFromSettings();
            BasisSettingsSystem.OnSettingsFinishedChanges -= BasisAvatarFarLOD.ApplyFromSettings;
            BasisSettingsSystem.OnSettingsFinishedChanges += BasisAvatarFarLOD.ApplyFromSettings;
            ApplyDesktopInputInVR();
            BasisSettingsSystem.OnSettingsFinishedChanges -= ApplyDesktopInputInVR;
            BasisSettingsSystem.OnSettingsFinishedChanges += ApplyDesktopInputInVR;
        }

        private static void ApplyDesktopInputInVR()
        {
            string mode = BasisSettingsDefaults.DesktopInputInVR.RawValue;
            if (string.Equals(mode, BasisSettingsDefaults.DesktopInputInVR_AlwaysOn, StringComparison.Ordinal))
            {
                BasisInputSystemPump.Mode = BasisInputPumpMode.AllInputs;
            }
            else if (string.Equals(mode, BasisSettingsDefaults.DesktopInputInVR_Off, StringComparison.Ordinal))
            {
                BasisInputSystemPump.Mode = BasisInputPumpMode.VRDesktopInputOff;
            }
            else
            {
                BasisInputSystemPump.Mode = BasisInputPumpMode.Adaptive;
            }
        }

        private static void ApplyOpenLipSyncMaxSlots()
        {
            BasisOpenLipSyncDriver.UseSlotLimit = BasisSettingsDefaults.UseOpenLipSyncLimit.RawValue;
            BasisOpenLipSyncDriver.MaxSlots = Mathf.Max(0, (int)BasisSettingsDefaults.OpenLipSyncMaxSlots.RawValue);
            BasisOpenLipSyncDriver.EnforceSlotLimit();
        }

        private static void ApplyJiggleCollisionCulling()
        {
            JiggleSettings.CullFrustumExpansion = BasisSettingsDefaults.JiggleCullFrustumExpansion.RawValue;
            JiggleSettings.CullNearKeepRadius = BasisSettingsDefaults.JiggleCullNearKeepRadius.RawValue;
            JigglePhysics.SetCollisionCulling(
                BasisSettingsDefaults.UseJiggleCollisionFrustumCull.RawValue,
                BasisSettingsDefaults.UseJiggleCollisionDistanceCull.RawValue,
                Mathf.Max(0f, BasisSettingsDefaults.JiggleCollisionCullDistance.RawValue));
        }

        private static float appliedJiggleBroadPhaseCellSize = float.NaN;

        public static void ApplyJiggleStartupSettings()
        {
            JiggleSettings.BroadPhaseCellSize = BasisSettingsDefaults.JiggleBroadPhaseCellSize.RawValue;
            appliedJiggleBroadPhaseCellSize = JiggleSettings.BroadPhaseCellSize;
            JiggleMemoryBus.SetTreeAddCoalesceCommits(6);
        }

        public static bool JiggleBroadPhaseCellSizeNeedsRestart =>
            !float.IsNaN(appliedJiggleBroadPhaseCellSize)
            && !Mathf.Approximately(appliedJiggleBroadPhaseCellSize,
                Mathf.Max(0.01f, BasisSettingsDefaults.JiggleBroadPhaseCellSize.RawValue));

        public const string StaticTitleKey = "settings.title";
        public static string StaticTitle => BasisLocalization.Get(StaticTitleKey);
        public override string Title => StaticTitle;
        public override string IconAddress => AddressableAssets.Sprites.Settings;
        public override int Order => 10;
        public override bool Hidden => false;

        /// <summary>
        /// Opens the Settings menu and navigates directly to the specified tab.
        /// The <paramref name="tabKey"/> is the same localization key that was
        /// registered via <see cref="AddLazyTab"/>, so navigation is
        /// language-independent.
        /// </summary>
        public static void OpenToTab(string tabKey)
        {
            _pendingTabKey = tabKey;
            BasisMainMenu.OpenWithProvider(StaticTitle);
        }

        /// <summary>
        /// Opens the Settings menu and navigates directly to the Body Tracking tab.
        /// </summary>
        public static void OpenBodyTrackingTab()
        {
            OpenToTab("settings.tab.bodytracking");
        }

        public static void OpenChatComposer(string presetText, bool focusInput, bool playSound)
        {
            _pendingChatComposerText = BasisChatSanitizer.Sanitize(presetText);
            _pendingChatComposerFocus = focusInput;
            _pendingChatComposerPlaySound = playSound;
            OpenToTab(ChatTabKey);
        }

        private static void NavigateToTab(PanelTabGroup tabGroup, string tabKey)
        {
            if (string.IsNullOrEmpty(tabKey))
            {
                return;
            }

            if (_tabKeyToIndex.TryGetValue(tabKey, out int index) &&
                index >= 0 && index < tabGroup.SelectionButtons.Count)
            {
                PanelButton button = tabGroup.SelectionButtons[index];
                if (button == null || !button.gameObject.activeSelf)
                {
                    return;
                }
                button.OnClicked?.Invoke();

                if (tabKey == ChatTabKey)
                {
                    ApplyPendingChatComposerRequest();
                }
            }
        }

        private const string ModeratorTabKey = "settings.tab.moderator";
        private const string AdminTabKey = "settings.tab.admin";

        /// <summary>
        /// Shows or hides the permission-gated tabs to match the local player's current
        /// permissions. Runs at panel build and again whenever the server re-sends permissions,
        /// so being promoted or demoted while Settings is open updates the tab strip immediately.
        /// </summary>
        private static void ApplyPermissionGatedTabs()
        {
            PanelTabGroup tabGroup = _searchTabGroup;
            if (tabGroup == null)
            {
                return;
            }

            HashSet<string> perms = BasisNetworkManagement.LocalPermissions;
            SetTabVisible(tabGroup, ModeratorTabKey, BasisNetworkModeration.LocalPlayerIsModerator());
            SetTabVisible(tabGroup, AdminTabKey, perms != null && perms.Contains(PermNodes.PermissionsView));
        }

        private static void SetTabVisible(PanelTabGroup tabGroup, string tabKey, bool visible)
        {
            if (!_tabKeyToIndex.TryGetValue(tabKey, out int index) ||
                index < 0 || index >= tabGroup.SelectionButtons.Count)
            {
                return;
            }

            PanelButton button = tabGroup.SelectionButtons[index];
            if (button == null || button.gameObject.activeSelf == visible)
            {
                return;
            }

            button.gameObject.SetActive(visible);
            if (!visible && tabGroup.Value == index)
            {
                NavigateToTab(tabGroup, "settings.tab.general");
            }
        }

        public override void RunAction()
        {
            if (BasisMainMenu.ActiveMenuTitle == Title)
            {
                BasisMainMenu.CloseActivePanel();
                return;
            }

            BasisMenuPanel panel = BasisMainMenu.CreateActiveMenu(
                BasisMenuPanel.PanelData.Standard(Title),
                BasisMenuPanel.PanelStyles.Page,
                this);

            TextMeshProUGUI TitleLabel = panel.Descriptor.TitleLabel;
            BasisFrameRateVisualization FRV = TitleLabel.gameObject.AddComponent<BasisFrameRateVisualization>();
            FRV.Title = Title;
            FRV.TimeLabel = BasisLocalization.Get("settings.header.time");
            FRV.fpsText = TitleLabel;

            BoundButton?.BindActiveStateToAddressablesInstance(panel);

            PanelTabGroup tabGroup = PanelTabGroup.CreateNew(panel.Descriptor.ContentParent, LayoutDirection.Vertical);
            _tabKeyToIndex.Clear();
            ResetSearch(tabGroup);

            // Search lives on the header, not on every page. The popup outlives nothing: switching to
            // another provider tears this panel down, and a palette still listing its settings would
            // navigate into a menu that is no longer there.
            BasisPanelMoveHandle.SetPanelSearch(panel, Title, CollectSearchResults);
            panel.OnInstanceReleased += BasisPanelSearchPopup.Close;

            // First tab is eager (shown immediately on open)
            const string generalKey = "settings.tab.general";
            _tabKeyToIndex[generalKey] = 0;
            PanelTabPage generalPage;
            BasisMenuStateMemory.BeginScope(generalKey);
            try
            {
                generalPage = GeneralTab(tabGroup);
            }
            finally
            {
                BasisMenuStateMemory.EndScope();
            }
            tabGroup.AddTab(BasisLocalization.Get(generalKey), () =>
            {
                _lastSelectedTabKey = generalKey;
                BindPageReset(generalKey, generalPage);
            }, generalPage);
            PanelScrollMemory.Attach(generalPage.Descriptor.ContentParent, generalKey);
            AttachTabSearch(generalKey, 0, generalPage);
            // Remaining tabs are lazy-loaded on first selection to reduce stuttering
            AddLazyTab(tabGroup, "settings.tab.audio", () => AudioTab(tabGroup));
            AddLazyTab(tabGroup, "settings.tab.microphone", () => MicrophoneTab(tabGroup));
            AddLazyTab(tabGroup, "settings.tab.graphics", () => GraphicsTab(tabGroup));
            AddLazyTab(tabGroup, "settings.tab.controls", () => SettingsProviderControllerConfig.OpenControllerConfig(tabGroup));
            AddLazyTab(tabGroup, ChatTabKey, () => ChatTab(tabGroup));
            AddLazyTab(tabGroup, "settings.tab.bodytracking", () => SettingsProviderIK.IKTab(tabGroup));
            AddLazyTab(tabGroup, "settings.tab.trackerlinking", () => SettingsProviderTrackerSettings.TrackerSettingsTab(tabGroup));
            AddLazyTab(tabGroup, "settings.tab.downloadsurls", () => SettingsProviderStorage.DownloadsUrlsTab(tabGroup));
          //  AddLazyTab(tabGroup, "settings.tab.uistyle", () => SettingsProviderUIStyle.UIStyleTab(tabGroup));
            if (SettingsProvider.LicensesBuilder != null)
            {
                AddLazyTab(tabGroup, "settings.tab.thirdpartylicenses", () =>
                {
                    PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
                    PanelElementDescriptor descriptor = tab.Descriptor;
                    descriptor.SetIcon(AddressableAssets.Sprites.Settings);
                    descriptor.SetTitle(BasisLocalization.Get("settings.tab.thirdpartylicenses"));
                    descriptor.ForceRebuild();

                    SettingsProvider.LicensesBuilder.Invoke(tab.Descriptor.ContentParent);
                    return tab;
                });
            }

            // External package tabs (registered via SettingsProvider.ExternalTabs).
            // TabName is treated as a localization key — packages that don't localize
            // can still register with a plain English string, which falls back to itself.
            for (int i = 0; i < ExternalTabs.Count; i++)
            {
                var ext = ExternalTabs[i];
                AddLazyTab(tabGroup, ext.TabName, () => ext.Builder(tabGroup));
            }

            AddLazyTab(tabGroup, ModeratorTabKey, () => SettingsProviderModeratorTab.ModeratorTab(tabGroup));
            AddLazyTab(tabGroup, AdminTabKey, () => SettingsProviderAdminTab.AdminTab(tabGroup));
            AddContentTabs(tabGroup);
            ApplyPermissionGatedTabs();
            BasisNetworkManagement.OnlocalPermissionsChanged -= ApplyPermissionGatedTabs;
            BasisNetworkManagement.OnlocalPermissionsChanged += ApplyPermissionGatedTabs;

            // Navigate to a specific tab if requested via OpenToTab, otherwise
            // restore the tab the user was on the last time Settings was open.
            if (!string.IsNullOrEmpty(_pendingTabKey))
            {
                NavigateToTab(tabGroup, _pendingTabKey);
                _pendingTabKey = null;
            }
            else if (!string.IsNullOrEmpty(_lastSelectedTabKey))
            {
                NavigateToTab(tabGroup, _lastSelectedTabKey);
            }

            panel.Descriptor.ForceRebuild();
        }

        public override void OnReleaseEvent()
        {
            BasisNetworkManagement.OnlocalPermissionsChanged -= ApplyPermissionGatedTabs;
            ClearChatComposerReference();
            ResetSearch(null);
        }

        /// <summary>
        /// A tab whose page has not been built yet. Selecting it is the usual trigger, but search
        /// realizes them too — a setting the user has never opened the tab for still has to be
        /// findable — so building and showing are kept apart.
        /// </summary>
        private sealed class LazyTab
        {
            public string Key;
            public int Index;
            public Func<PanelTabPage> Builder;
            public PanelTabPage Placeholder;
            public PanelTabPage Page;
            public bool Built;
        }

        private static readonly List<LazyTab> _lazyTabs = new();

        /// <summary>
        /// Adds a tab with an empty placeholder page. On first selection the real
        /// content is built, the placeholder is released, and the Pages entry is swapped.
        /// <paramref name="tabKey"/> is the localization key used both for the
        /// displayed label and for stable navigation across language changes.
        /// </summary>
        private static void AddLazyTab(PanelTabGroup tabGroup, string tabKey, Func<PanelTabPage> builder) => AddLazyTab(tabGroup, tabKey, BasisLocalization.Get(tabKey), builder);

        private static void AddLazyTab(PanelTabGroup tabGroup, string tabKey, string label, Func<PanelTabPage> builder)
        {
            PanelTabPage placeholder = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            LazyTab tab = new LazyTab
            {
                Key = tabKey,
                Index = tabGroup.Pages.Count,
                Builder = builder,
                Placeholder = placeholder,
            };
            _lazyTabs.Add(tab);
            _tabKeyToIndex[tabKey] = tab.Index;

            tabGroup.AddTab(label, () =>
            {
                _lastSelectedTabKey = tabKey;
                PanelTabPage page = RealizeTab(tabGroup, tab, forSearch: false);
                BindPageReset(tabKey, page);
            }, placeholder);
        }

        /// <summary>
        /// Builds a lazy tab's real page and swaps it in for the placeholder. When
        /// <paramref name="forSearch"/> is set the page is built without being shown, so indexing a
        /// tab the user has not selected does not flash it over the one they are on.
        /// </summary>
        private static PanelTabPage RealizeTab(PanelTabGroup tabGroup, LazyTab tab, bool forSearch)
        {
            if (tab.Built) return tab.Page;
            tab.Built = true;

            PanelTabPage realPage;
            BasisMenuStateMemory.BeginScope(tab.Key);
            try
            {
                realPage = tab.Builder();
            }
            finally
            {
                BasisMenuStateMemory.EndScope();
            }

            tab.Page = realPage;
            tabGroup.Pages[tab.Index] = realPage;
            if (FindContentTab(tab.Key) == null) PanelScrollMemory.Attach(realPage.Descriptor.ContentParent, tab.Key);

            if (tab.Placeholder != null && !tab.Placeholder.IsReleased)
            {
                tab.Placeholder.ReleaseInstance();
            }
            tab.Placeholder = null;

            // Attach before hiding: the field and its rows initialize off OnEnable, which never runs
            // for anything instantiated under a page that is already switched off.
            AttachTabSearch(tab.Key, tab.Index, realPage);
            if (forSearch) realPage.HideImmediate();
            return realPage;
        }


        // ------------------
        // RESET HELPERS (ONE PER PAGE)
        // ------------------

        /// <summary>
        /// What "reset this page" means, per tab. Populated as each tab builds and read back when
        /// that tab is shown, so the panel's Reset button always offers the page in front of the
        /// user rather than whichever one happened to be built last.
        /// </summary>
        private static readonly Dictionary<string, Action> _pageResets = new();

        /// <summary>
        /// Registers this page's "back to defaults" action. Running it also closes the menu and
        /// reopens Settings on the same tab, which is how the page picks up the new values.
        /// <para>
        /// There is no longer a "Reset &lt;page&gt;" button in the page itself — the panel header's
        /// Reset offers it, alongside putting the panel back where it started, so one control covers
        /// both meanings of "reset" instead of two that are easy to confuse.
        /// </para>
        /// <paramref name="tabKey"/> is the localization key registered via <see cref="AddLazyTab"/>;
        /// it resolves the page label and navigates back after the reset.
        /// </summary>
        public static void RegisterPageReset(string tabKey, Action resetAction)
        {
            _pageResets[tabKey] = () =>
            {
                resetAction?.Invoke();
                if (_pageResetActions.TryGetValue(tabKey, out List<Action> extras))
                {
                    for (int i = 0; i < extras.Count; i++)
                    {
                        try { extras[i]?.Invoke(); }
                        catch (Exception ex) { BasisDebug.LogWarning($"Page reset action failed: {ex.Message}"); }
                    }
                }
                BasisMainMenu.Close();
                OpenToTab(tabKey);
            };
        }

        private static readonly Dictionary<string, List<Action>> _pageResetActions = new();

        /// <summary>
        /// Adds a package's own "back to defaults" work to an existing page's reset, so settings a
        /// package moved out of the framework are still reset with the page they belong to.
        /// <see cref="RegisterPageReset"/> keeps one action per page (the page's own); these run
        /// after it. Adding the same action twice is a no-op, so packages can call this from
        /// [RuntimeInitializeOnLoadMethod] every play session.
        /// </summary>
        public static void AddPageResetAction(string tabKey, Action resetAction)
        {
            if (resetAction == null)
            {
                return;
            }
            if (!_pageResetActions.TryGetValue(tabKey, out List<Action> actions))
            {
                actions = new List<Action>();
                _pageResetActions[tabKey] = actions;
            }
            if (!actions.Contains(resetAction))
            {
                actions.Add(resetAction);
            }
        }

        /// <summary>
        /// Points the panel header's Reset at the page now on show. Runs on every tab selection,
        /// after the tab has been realized, so a lazily built page has already registered itself.
        /// </summary>
        private static void BindPageReset(string tabKey, PanelTabPage page)
        {
            if (BasisMainMenu.Instance == null)
            {
                return;
            }

            // Assign unconditionally, including the pages that have nothing to reset. Skipping those
            // would leave the last page's action in place and offer "Reset Graphics" to someone
            // looking at My Avatar.
            _pageResets.TryGetValue(tabKey, out Action reset);
            string pageName = reset == null ? null : BasisLocalization.Get(tabKey);

            BasisPanelMoveHandle.SetPanelReset(
                BasisMainMenu.Instance.ActiveMenu,
                reset == null ? null : BasisLocalization.Get("ui.resetPage.title", pageName),
                reset == null ? null : BasisLocalization.Get("menu.panel.reset.choose", pageName),
                reset,
                reset == null || page == null ? null : () => CollectChangedSettings(page));
        }

        /// <summary>
        /// Every bound control on <paramref name="page"/> whose setting is off its default, as
        /// rows for the reset dialogue's change list — the row's own title, then the value the way
        /// the control shows it next to the default it would go back to. Hidden and collapsed rows
        /// are included: a page reset puts those back too.
        /// </summary>
        private static List<BasisMenuDialoguePanel.DetailRow> CollectChangedSettings(PanelTabPage page)
        {
            if (page == null || page.IsReleased)
            {
                return null;
            }

            List<BasisMenuDialoguePanel.DetailRow> rows = new();
            HashSet<string> seen = new();
            string entryFormat = BasisLocalization.Get("menu.panel.reset.changed.entry");
            PanelComponent[] components = page.GetComponentsInChildren<PanelComponent>(true);
            for (int Index = 0; Index < components.Length; Index++)
            {
                if (!components[Index].TryDescribeSettingChange(out string label, out string current, out string standard) ||
                    !seen.Add(label + "\n" + current + "\n" + standard))
                {
                    continue;
                }

                rows.Add(new BasisMenuDialoguePanel.DetailRow(label, string.Format(entryFormat, current, standard)));
            }

            return rows;
        }

        // ------------------
        // GENERAL TAB (ONE RESET BUTTON)
        // ------------------
        public static PanelTabPage GeneralTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;
            descriptor.SetIcon(AddressableAssets.Sprites.Settings);
            descriptor.SetTitle(BasisLocalization.Get("settings.general.title"));

            RectTransform container = descriptor.ContentParent;

            SettingsProviderPlatform.BuildDeviceModeUI(container, _ => descriptor.ForceRebuild());

            BuildLanguageSelector(container, descriptor);

            // Range / visibility / audio-source-limit settings moved out of General:
            //   Avatar Range / Limit Avatars / View Cone Avatars → Graphics
            //   Hearing Range / Limit Audio Sources              → Audio
            //   Microphone Range                                 → Microphone

            // Passthrough / mixed reality — standalone VR only (Quest).
            if (BasisDeviceManagement.IsMobileHardware() && BasisDeviceManagement.IsCurrentModeVR())
            {
                PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                    BasisLocalization.Get("settings.general.passthrough.title"), () =>
                {
                    PanelToggle togglePassthrough = PanelToggle.CreateNewEntry(container);
                    togglePassthrough.AssignBinding(BasisSettingsDefaults.EnablePassthrough);
                    togglePassthrough.Descriptor.SetTitle(BasisLocalization.Get("settings.general.passthrough"));
                    togglePassthrough.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.passthrough.tooltip"));
                }, false, _ => descriptor.ForceRebuild());
            }

            BuildNetworkingSection(container, descriptor);

            PanelSectionToggle cilboxPermissionsSection = null;
            cilboxPermissionsSection = PanelSectionToggleHelpers.CreateLazyBoxedSection(container,
                BasisLocalization.Get("settings.cilboxPermissions.title"),
                () => SettingsProviderCilboxPermissions.BuildSection(container, descriptor),
                false, _ => SettingsProviderCilboxPermissions.SettleSection(cilboxPermissionsSection, container));

            for (int i = 0; i < GeneralSectionBuilders.Count; i++)
            {
                Action<RectTransform> builder = GeneralSectionBuilders[i].Builder;
                PanelSectionToggle packageSection = null;
                packageSection = PanelSectionToggleHelpers.CreateLazyBoxedSection(container,
                    BasisLocalization.Get(GeneralSectionBuilders[i].TitleKey),
                    () =>
                    {
                        int builderStart = container.childCount;
                        try { builder?.Invoke(container); }
                        catch (Exception ex) { BasisDebug.LogWarning($"General section builder failed: {ex.Message}"); }
                        for (int c = builderStart; c < container.childCount; c++)
                        {
                            if (container.GetChild(c).TryGetComponent(out PanelSectionToggle inner))
                            {
                                inner.OnExpandedChanged += _ => PanelSectionToggleHelpers.RebuildSectionLayout(packageSection, container);
                            }
                        }
                    },
                    false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(packageSection, container));
            }

            PanelSectionToggle developerSection = null;
            developerSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("settings.general.developer.title"), () =>
            {
                PanelToggle toggleShowDeveloperTab = PanelToggle.CreateNewEntry(container);
                toggleShowDeveloperTab.AssignBinding(BasisSettingsDefaults.ShowDeveloperTab);
                toggleShowDeveloperTab.Descriptor.SetTitle(BasisLocalization.Get("settings.general.showDeveloperTab"));
                toggleShowDeveloperTab.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.showDeveloperTab.tooltip"));
                toggleShowDeveloperTab.OnValueChanged += _ =>
                {
                    BasisMainMenu.Close();
                    OpenToTab("settings.tab.general");
                };

                // Frame time (ms) readout, appended to the Time/FPS line every menu panel shows in
                // its header (BasisFrameRateVisualization)
                PanelToggle toggleShowFrameTimeMs = PanelToggle.CreateNewEntry(container);
                toggleShowFrameTimeMs.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.showFrameTimeMs"));
                toggleShowFrameTimeMs.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.showFrameTimeMs.tooltip"));
                toggleShowFrameTimeMs.AssignBinding(BasisSettingsDefaults.ShowFrameTimeMs);

                BuildIdentitySection(container);

                AddDeveloperGizmoToggle(container, "settings.developer.gizmoLabels", BasisSettingsDefaults.GizmoLabels);
                AddDeveloperGizmoToggle(container, "settings.developer.gizmoDrawOnTop", BasisSettingsDefaults.GizmoDrawOnTop);
                AddDeveloperGizmoToggle(container, "settings.developer.gizmoAllCameras", BasisSettingsDefaults.GizmoRenderInAllCameras);

                if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
                {
                    PanelButton turnOffAllGizmos = PanelButton.CreateNew(container);
                    turnOffAllGizmos.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.turnOffAllGizmos"));
                    turnOffAllGizmos.Descriptor.SetDescription(BasisLocalization.Get("settings.developer.turnOffAllGizmos.description"));
                    turnOffAllGizmos.OnClicked += SMModuleDebugOptions.TurnOffAllGizmos;

                    BuildLoggingSection(container);

                    PanelSectionToggle consoleSection = null;
                    consoleSection = PanelSectionToggleHelpers.CreateLazyFlatSection(container,
                        BasisLocalization.Get("settings.developer.console"),
                        () => SettingsProviderConsoleTab.BuildConsoleUI(container),
                        false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(consoleSection, container));

                    PanelSectionToggle buildInfoSection = null;
                    buildInfoSection = PanelSectionToggleHelpers.CreateLazyFlatSection(container,
                        BasisLocalization.Get("settings.developer.buildInfo"),
                        () => CreateBuildInfoSection(container),
                        false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(buildInfoSection, container));

                    // Sections contributed by feature packages, e.g. Avatar Recorder.
                    for (int i = 0; i < DeveloperSectionBuilders.Count; i++)
                    {
                        Action<RectTransform> builder = DeveloperSectionBuilders[i].Builder;
                        PanelSectionToggle packageSection = null;
                        packageSection = PanelSectionToggleHelpers.CreateLazyFlatSection(container,
                            BasisLocalization.Get(DeveloperSectionBuilders[i].TitleKey),
                            () =>
                            {
                                try { builder?.Invoke(container); }
                                catch (Exception ex) { BasisDebug.LogWarning($"Developer section builder failed: {ex.Message}"); }
                            },
                            false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(packageSection, container));
                    }
                }
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(developerSection, container));

            // One reset button for this whole page
            RegisterPageReset("settings.tab.general", ResetGeneralDefaults);
            descriptor.ForceRebuild();
            return tab;
        }

        private static void BuildInteractionsSection(RectTransform container)
        {
            PanelSlider sliderMenuTeleportDistance = null;
            PanelToggle toggleBodyHapticsFromOthers = null, toggleBodyHapticsFromSelf = null;
            PanelSlider sliderBodyHapticsIntensity = null;
            void SetBodyHapticRowsActive(bool on)
            {
                toggleBodyHapticsFromOthers?.Descriptor.SetActive(on);
                toggleBodyHapticsFromSelf?.Descriptor.SetActive(on);
                sliderBodyHapticsIntensity?.Descriptor.SetActive(on);
            }
            void RebuildInteractionRows()
            {
                PanelElementDescriptor.RebuildLayoutChain(sliderMenuTeleportDistance != null ? sliderMenuTeleportDistance.transform.parent as RectTransform : null, container);
            }
            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("settings.general.interactions.title"), () =>
            {
                PanelToggle toggleRememberMenuState = PanelToggle.CreateNewEntry(container);
                toggleRememberMenuState.AssignBinding(BasisSettingsDefaults.RememberMenuState);
                toggleRememberMenuState.Descriptor.SetTitle(BasisLocalization.Get("settings.general.rememberMenuState"));
                toggleRememberMenuState.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.rememberMenuState.tooltip"));

                PanelToggle toggleMenuTeleport = PanelToggle.CreateNewEntry(container);
                toggleMenuTeleport.AssignBinding(BasisSettingsDefaults.MenuTeleport);
                toggleMenuTeleport.Descriptor.SetTitle(BasisLocalization.Get("settings.general.menuTeleport"));
                toggleMenuTeleport.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.menuTeleport.tooltip"));

                sliderMenuTeleportDistance = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.menuTeleportDistance"), 0.75f, 5f, false, 2, ValueDisplayMode.Meters),
                    BasisSettingsDefaults.MenuTeleportDistance);
                sliderMenuTeleportDistance.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.menuTeleportDistance.tooltip"));

                sliderMenuTeleportDistance.Descriptor.SetActive(BasisSettingsDefaults.MenuTeleport.RawValue);
                toggleMenuTeleport.OnValueChanged += val =>
                {
                    sliderMenuTeleportDistance.Descriptor.SetActive(val);
                    RebuildInteractionRows();
                };

                PanelToggle toggleDisableSeats = PanelToggle.CreateNewEntry(container);
                toggleDisableSeats.AssignBinding(BasisSettingsDefaults.DisableSeats);
                toggleDisableSeats.Descriptor.SetTitle(BasisLocalization.Get("settings.general.disableSeats"));
                toggleDisableSeats.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.disableSeats.tooltip"));

                PanelToggle toggleDisablePropPickup = PanelToggle.CreateNewEntry(container);
                toggleDisablePropPickup.AssignBinding(BasisSettingsDefaults.DisablePropPickup);
                toggleDisablePropPickup.Descriptor.SetTitle(BasisLocalization.Get("settings.general.disablePropPickup"));
                toggleDisablePropPickup.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.disablePropPickup.tooltip"));

                PanelToggle toggleDisableVRAutoHold = PanelToggle.CreateNewEntry(container);
                toggleDisableVRAutoHold.AssignBinding(BasisSettingsDefaults.DisableVRAutoHold);
                toggleDisableVRAutoHold.Descriptor.SetTitle(BasisLocalization.Get("settings.general.disableVRAutoHold"));
                toggleDisableVRAutoHold.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.disableVRAutoHold.tooltip"));

                PanelToggle toggleJiggleGrabInteractions = PanelToggle.CreateNewEntry(container);
                toggleJiggleGrabInteractions.AssignBinding(BasisSettingsDefaults.JiggleGrabInteractions);
                toggleJiggleGrabInteractions.Descriptor.SetTitle(BasisLocalization.Get("settings.general.jiggleGrabInteractions"));
                toggleJiggleGrabInteractions.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.jiggleGrabInteractions.tooltip"));

                PanelToggle toggleWeatherWindMovesJiggle = PanelToggle.CreateNewEntry(container);
                toggleWeatherWindMovesJiggle.AssignBinding(BasisSettingsDefaults.WeatherWindMovesJiggle);
                toggleWeatherWindMovesJiggle.Descriptor.SetTitle(BasisLocalization.Get("settings.general.weatherWindMovesJiggle"));
                toggleWeatherWindMovesJiggle.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.weatherWindMovesJiggle.tooltip"));

                PanelToggle toggleContactsFromOthers = PanelToggle.CreateNewEntry(container);
                toggleContactsFromOthers.AssignBinding(BasisSettingsDefaults.ContactsFromOthers);
                toggleContactsFromOthers.Descriptor.SetTitle(BasisLocalization.Get("settings.general.contactsFromOthers"));
                toggleContactsFromOthers.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.contactsFromOthers.tooltip"));

                PanelToggle toggleBodyHaptics = PanelToggle.CreateNewEntry(container);
                toggleBodyHaptics.AssignBinding(BasisSettingsDefaults.BodyHaptics);
                toggleBodyHaptics.Descriptor.SetTitle(BasisLocalization.Get("settings.general.bodyHaptics"));
                toggleBodyHaptics.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.bodyHaptics.tooltip"));

                toggleBodyHapticsFromOthers = PanelToggle.CreateNewEntry(container);
                toggleBodyHapticsFromOthers.AssignBinding(BasisSettingsDefaults.BodyHapticsFromOthers);
                toggleBodyHapticsFromOthers.Descriptor.SetTitle(BasisLocalization.Get("settings.general.bodyHapticsFromOthers"));
                toggleBodyHapticsFromOthers.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.bodyHapticsFromOthers.tooltip"));

                toggleBodyHapticsFromSelf = PanelToggle.CreateNewEntry(container);
                toggleBodyHapticsFromSelf.AssignBinding(BasisSettingsDefaults.BodyHapticsFromSelf);
                toggleBodyHapticsFromSelf.Descriptor.SetTitle(BasisLocalization.Get("settings.general.bodyHapticsFromSelf"));
                toggleBodyHapticsFromSelf.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.bodyHapticsFromSelf.tooltip"));

                sliderBodyHapticsIntensity = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.bodyHapticsIntensity"), 0.05f, 1f, false, 2, ValueDisplayMode.Percentage),
                    BasisSettingsDefaults.BodyHapticsIntensity);
                sliderBodyHapticsIntensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.bodyHapticsIntensity.tooltip"));

                SetBodyHapticRowsActive(BasisSettingsDefaults.BodyHaptics.RawValue);
                toggleBodyHaptics.OnValueChanged += val =>
                {
                    SetBodyHapticRowsActive(val);
                    RebuildInteractionRows();
                };

                PanelToggle toggleUIHaptics = PanelToggle.CreateNewEntry(container);
                toggleUIHaptics.AssignBinding(BasisSettingsDefaults.UIHaptics);
                toggleUIHaptics.Descriptor.SetTitle(BasisLocalization.Get("settings.general.uiHaptics"));
                toggleUIHaptics.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.uiHaptics.tooltip"));

                PanelToggle toggleHideRemoteCameras = PanelToggle.CreateNewEntry(container);
                toggleHideRemoteCameras.AssignBinding(BasisSettingsDefaults.HideRemoteCameraPucks);
                toggleHideRemoteCameras.Descriptor.SetTitle(BasisLocalization.Get("settings.general.hideRemoteCameras"));
                toggleHideRemoteCameras.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.hideRemoteCameras.tooltip"));

                PanelToggle toggleExternalLinkRequests = PanelToggle.CreateNewEntry(container);
                toggleExternalLinkRequests.AssignBinding(BasisSettingsDefaults.ExternalLinkRequests);
                toggleExternalLinkRequests.Descriptor.SetTitle(BasisLocalization.Get("settings.general.externalLinkRequests"));
                toggleExternalLinkRequests.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.externalLinkRequests.tooltip"));

                AddDeveloperGizmoToggle(container, "settings.developer.pointerRay", BasisSettingsDefaults.GizmoPointerRay);
                AddDeveloperGizmoToggle(container, "settings.developer.interactionHover", BasisSettingsDefaults.GizmoInteractionHover);
                AddDeveloperGizmoToggle(container, "settings.developer.handGrip", BasisSettingsDefaults.GizmoHandGrip);
                AddDeveloperGizmoToggle(container, "settings.developer.jiggleGrab", BasisSettingsDefaults.GizmoJiggleGrab);
            }, false, visible =>
            {
                if (visible && sliderMenuTeleportDistance != null)
                {
                    sliderMenuTeleportDistance.Descriptor.SetActive(BasisSettingsDefaults.MenuTeleport.RawValue);
                }
                if (visible)
                {
                    SetBodyHapticRowsActive(BasisSettingsDefaults.BodyHaptics.RawValue);
                }
                RebuildInteractionRows();
            });
        }

        private static void BuildHudSection(RectTransform container)
        {
            // HUD overlays — heads-up display elements rendered over the scene.
            PanelToggle toggleAvatarPreview = null;
            PanelToggle toggleAvatarPreviewMirror = null;
            PanelDropdown dropdownAvatarPreviewFraming = null;
            PanelDropdown dropdownAvatarPreviewPosition = null;
            PanelDropdown dropdownAvatarPreviewRotation = null;
            PanelSlider sliderAvatarPreviewSize = null;
            PanelSlider sliderAvatarPreviewZoom = null;
            PanelSlider sliderAvatarPreviewOffsetX = null;
            PanelSlider sliderAvatarPreviewOffsetY = null;
            PanelSlider sliderAvatarPreviewMaxYaw = null;
            PanelSlider sliderAvatarPreviewMaxPitch = null;
            void RebuildAvatarPreviewRows()
            {
                PanelElementDescriptor.RebuildLayoutChain(toggleAvatarPreview != null ? toggleAvatarPreview.transform.parent as RectTransform : null, container);
            }
            void ApplyAvatarPreviewSubOptions(bool on)
            {
                if (toggleAvatarPreviewMirror != null) toggleAvatarPreviewMirror.Descriptor.SetActive(on);
                if (dropdownAvatarPreviewFraming != null) dropdownAvatarPreviewFraming.Descriptor.SetActive(on);
                if (dropdownAvatarPreviewPosition != null) dropdownAvatarPreviewPosition.Descriptor.SetActive(on);
                if (dropdownAvatarPreviewRotation != null) dropdownAvatarPreviewRotation.Descriptor.SetActive(on);
                if (sliderAvatarPreviewSize != null) sliderAvatarPreviewSize.Descriptor.SetActive(on);
                if (sliderAvatarPreviewZoom != null) sliderAvatarPreviewZoom.Descriptor.SetActive(on);
                if (sliderAvatarPreviewOffsetX != null) sliderAvatarPreviewOffsetX.Descriptor.SetActive(on);
                if (sliderAvatarPreviewOffsetY != null) sliderAvatarPreviewOffsetY.Descriptor.SetActive(on);
                if (sliderAvatarPreviewMaxYaw != null) sliderAvatarPreviewMaxYaw.Descriptor.SetActive(on);
                if (sliderAvatarPreviewMaxPitch != null) sliderAvatarPreviewMaxPitch.Descriptor.SetActive(on);
            }
            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("settings.general.hud.title"), () =>
            {
                PanelToggle toggleDesktopReticle = PanelToggle.CreateNewEntry(container);
                toggleDesktopReticle.AssignBinding(BasisSettingsDefaults.DesktopReticle);
                toggleDesktopReticle.Descriptor.SetTitle(BasisLocalization.Get("settings.general.desktopReticle"));
                toggleDesktopReticle.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.desktopReticle.tooltip"));

                toggleAvatarPreview = PanelToggle.CreateNewEntry(container);
                toggleAvatarPreview.AssignBinding(BasisSettingsDefaults.AvatarPreview);
                toggleAvatarPreview.Descriptor.SetTitle(BasisLocalization.Get("settings.general.avatarPreview"));
                toggleAvatarPreview.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreview.tooltip"));

                toggleAvatarPreviewMirror = PanelToggle.CreateNewEntry(container);
                toggleAvatarPreviewMirror.AssignBinding(BasisSettingsDefaults.AvatarPreviewMirror);
                toggleAvatarPreviewMirror.Descriptor.SetTitle(BasisLocalization.Get("settings.general.avatarPreviewMirror"));
                toggleAvatarPreviewMirror.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewMirror.tooltip"));

                dropdownAvatarPreviewFraming = PanelDropdown.CreateNewEntry(container);
                dropdownAvatarPreviewFraming.Descriptor.SetTitle(BasisLocalization.Get("settings.general.avatarPreviewFraming"));
                dropdownAvatarPreviewFraming.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewFraming.tooltip"));
                dropdownAvatarPreviewFraming.AssignLocalizedEntries(
                    new List<string> { "FullBody", "UpperBody", "Face" },
                    new List<string> { "settings.general.avatarPreviewFraming.fullBody", "settings.general.avatarPreviewFraming.upperBody", "settings.general.avatarPreviewFraming.face" });
                dropdownAvatarPreviewFraming.AssignBinding(BasisSettingsDefaults.AvatarPreviewFraming);

                dropdownAvatarPreviewPosition = PanelDropdown.CreateNewEntry(container);
                dropdownAvatarPreviewPosition.Descriptor.SetTitle(BasisLocalization.Get("settings.general.avatarPreviewPosition"));
                dropdownAvatarPreviewPosition.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewPosition.tooltip"));
                dropdownAvatarPreviewPosition.AssignLocalizedEntries(
                    new List<string> { "BottomRight", "BottomLeft", "MiddleRight", "MiddleLeft", "TopRight", "TopLeft" },
                    new List<string> { "settings.general.avatarPreviewPosition.bottomRight", "settings.general.avatarPreviewPosition.bottomLeft", "settings.general.avatarPreviewPosition.middleRight", "settings.general.avatarPreviewPosition.middleLeft", "settings.general.avatarPreviewPosition.topRight", "settings.general.avatarPreviewPosition.topLeft" });
                dropdownAvatarPreviewPosition.AssignBinding(BasisSettingsDefaults.AvatarPreviewPosition);

                dropdownAvatarPreviewRotation = PanelDropdown.CreateNewEntry(container);
                dropdownAvatarPreviewRotation.Descriptor.SetTitle(BasisLocalization.Get("settings.general.avatarPreviewRotation"));
                dropdownAvatarPreviewRotation.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewRotation.tooltip"));
                dropdownAvatarPreviewRotation.AssignLocalizedEntries(
                    new List<string> { "LockFace", "AllowYaw", "AllowPitch", "AllowAll" },
                    new List<string> { "settings.general.avatarPreviewRotation.lockFace", "settings.general.avatarPreviewRotation.allowYaw", "settings.general.avatarPreviewRotation.allowPitch", "settings.general.avatarPreviewRotation.allowAll" });
                dropdownAvatarPreviewRotation.AssignBinding(BasisSettingsDefaults.AvatarPreviewRotation);

                sliderAvatarPreviewSize = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.avatarPreviewSize"), 0.5f, 2f, false, 2, ValueDisplayMode.percentageFromZero),
                    BasisSettingsDefaults.AvatarPreviewSize);
                sliderAvatarPreviewSize.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewSize.tooltip"));

                sliderAvatarPreviewZoom = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.avatarPreviewZoom"), 0.5f, 2f, false, 2, ValueDisplayMode.percentageFromZero),
                    BasisSettingsDefaults.AvatarPreviewZoom);
                sliderAvatarPreviewZoom.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewZoom.tooltip"));

                sliderAvatarPreviewOffsetX = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.avatarPreviewOffsetX"), -0.5f, 0.5f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.AvatarPreviewOffsetX);
                sliderAvatarPreviewOffsetX.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewOffsetX.tooltip"));

                sliderAvatarPreviewOffsetY = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.avatarPreviewOffsetY"), -0.5f, 0.5f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.AvatarPreviewOffsetY);
                sliderAvatarPreviewOffsetY.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewOffsetY.tooltip"));

                sliderAvatarPreviewMaxYaw = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.avatarPreviewMaxYaw"), 0f, 180f, true, 0, ValueDisplayMode.Degrees),
                    BasisSettingsDefaults.AvatarPreviewMaxYaw);
                sliderAvatarPreviewMaxYaw.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewMaxYaw.tooltip"));

                sliderAvatarPreviewMaxPitch = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.avatarPreviewMaxPitch"), 0f, 89f, true, 0, ValueDisplayMode.Degrees),
                    BasisSettingsDefaults.AvatarPreviewMaxPitch);
                sliderAvatarPreviewMaxPitch.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarPreviewMaxPitch.tooltip"));

                // Mirror and the layout options are sub-options of avatar preview — only show them when preview is on.
                ApplyAvatarPreviewSubOptions(BasisSettingsDefaults.AvatarPreview.RawValue);
                toggleAvatarPreview.OnValueChanged += val =>
                {
                    ApplyAvatarPreviewSubOptions(val);
                    RebuildAvatarPreviewRows();
                };
            }, false, visible =>
            {
                if (visible)
                {
                    ApplyAvatarPreviewSubOptions(BasisSettingsDefaults.AvatarPreview.RawValue);
                }
                RebuildAvatarPreviewRows();
            });
        }

        private static void BuildCameraSection(RectTransform container)
        {
            // Third-person camera is desktop-only; hide the entire section in VR/XR.
            if (BasisDeviceManagement.IsUserInDesktop())
            {
                PanelToggle toggleAudioFromHead = null;
                void RebuildCameraRows()
                {
                    PanelElementDescriptor.RebuildLayoutChain(toggleAudioFromHead != null ? toggleAudioFromHead.transform.parent as RectTransform : null, container);
                }
                PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                    BasisLocalization.Get("settings.general.camera.title"), () =>
                {
                    PanelToggle toggleThirdPerson = PanelToggle.CreateNewEntry(container);
                    toggleThirdPerson.AssignBinding(BasisSettingsDefaults.EnableThirdPersonCamera);
                    toggleThirdPerson.Descriptor.SetTitle(BasisLocalization.Get("settings.general.thirdPerson"));
                    toggleThirdPerson.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.thirdPerson.tooltip"));

                    toggleAudioFromHead = PanelToggle.CreateNewEntry(container);
                    toggleAudioFromHead.AssignBinding(BasisSettingsDefaults.AudioListenerFollowsHead);
                    toggleAudioFromHead.Descriptor.SetTitle(BasisLocalization.Get("settings.general.thirdPerson.audioFromHead"));
                    toggleAudioFromHead.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.thirdPerson.audioFromHead.tooltip"));

                    // Audio-from-head is a sub-option of third person — only show it when on.
                    toggleAudioFromHead.Descriptor.SetActive(BasisSettingsDefaults.EnableThirdPersonCamera.RawValue);
                    toggleThirdPerson.OnValueChanged += val =>
                    {
                        toggleAudioFromHead.Descriptor.SetActive(val);
                        RebuildCameraRows();
                    };
                }, false, visible =>
                {
                    if (visible && toggleAudioFromHead != null)
                    {
                        toggleAudioFromHead.Descriptor.SetActive(BasisSettingsDefaults.EnableThirdPersonCamera.RawValue);
                    }
                    RebuildCameraRows();
                });
            }
        }

        /// <summary>
        /// Builds the Language dropdown in the General tab. Each entry shows
        /// the native name (e.g. "日本語"); on selection the choice is persisted
        /// via BasisLocalization.SetLanguage and the menu is reopened so every
        /// string re-resolves against the new table.
        /// </summary>
        private static void BuildLanguageSelector(RectTransform container, PanelElementDescriptor tabDescriptor = null)
        {
            PanelSectionToggle languageToggle = PanelSectionToggle.CreateNewEntry(container);
            languageToggle.SetTitle(BasisLocalization.Get("settings.general.language.title"));
            int languageStart = container.childCount;

            PanelDropdown dropdownLanguage = PanelDropdown.CreateNewEntry(container);
            dropdownLanguage.Descriptor.SetTitle(BasisLocalization.Get("settings.general.language.title"));
            dropdownLanguage.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.language.title.tooltip"));
            var languages = BasisLocalization.Available;
            int LanguageCount = languages.Count;
            var codes = new List<string>(LanguageCount);
            var displayNames = new List<string>(LanguageCount);
            int currentIndex = 0;
            for (int i = 0; i < LanguageCount; i++)
            {
                codes.Add(languages[i].Code);
                displayNames.Add(languages[i].NativeName);
                if (languages[i].Code == BasisLocalization.CurrentLanguage)
                {

                    currentIndex = i;
                }
            }

            dropdownLanguage.AssignEntries(codes, displayNames);
            int CodesCount = codes.Count;
            if (CodesCount > 0)
            {
                dropdownLanguage.SetValueWithoutNotify(codes[currentIndex]);
            }
            dropdownLanguage.AssignBinding(BasisSettingsDefaults.Language);

            dropdownLanguage.OnValueChanged += OnLanguageChanged;

            PanelDropdown dropdownCjkStyle = PanelDropdown.CreateNewEntry(container);
            dropdownCjkStyle.Descriptor.SetTitle(BasisLocalization.Get("settings.general.cjkGlyphStyle"));
            dropdownCjkStyle.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.cjkGlyphStyle.tooltip"));
            dropdownCjkStyle.AssignLocalizedEntries(
                new List<string>
                {
                    BasisTMPFontFallbacks.StyleAuto,
                    BasisTMPFontFallbacks.StyleJapanese,
                    BasisTMPFontFallbacks.StyleSimplifiedChinese,
                    BasisTMPFontFallbacks.StyleTraditionalChinese,
                    BasisTMPFontFallbacks.StyleHongKongChinese,
                    BasisTMPFontFallbacks.StyleKorean,
                },
                new List<string>
                {
                    "settings.general.cjkGlyphStyle.auto",
                    "settings.general.cjkGlyphStyle.ja",
                    "settings.general.cjkGlyphStyle.zhHans",
                    "settings.general.cjkGlyphStyle.zhHant",
                    "settings.general.cjkGlyphStyle.zhHK",
                    "settings.general.cjkGlyphStyle.ko",
                });
            dropdownCjkStyle.AssignBinding(BasisSettingsDefaults.CjkGlyphStyle);

            PanelSectionToggleHelpers.FinalizeBoxedSectionFromIndex(languageToggle, container, languageStart, false,_ => tabDescriptor?.ForceRebuild());
        }
        public static void OnLanguageChanged(string selected)
        {
            var languages = BasisLocalization.Available;
            int LanguageCount = languages.Count;
            var codes = new List<string>(LanguageCount);
            for (int i = 0; i < LanguageCount; i++)
            {
                codes.Add(languages[i].Code);
            }
            int CodesCount = codes.Count;
            for (int Index = 0; Index < CodesCount; Index++)
            {
                if (codes[Index] == selected)
                {
                   // BasisSettingsDefaults.Language.SetValue(codes[Index]);
                    BasisLocalization.LoadLanguage(codes[Index]);
                    BasisMainMenu.Close();
                    OpenToTab("settings.tab.general");
                    return;
                }
            }
            BasisDebug.LogError($"Unable To Set that langauge! Missing Code Index ID {selected}");
        }

        private static void BuildNetworkingSection(RectTransform container, PanelElementDescriptor tabDescriptor = null)
        {
            // Open by default when at least one direct (P2P) connection is live.
            bool directConnected = BasisP2PManager.HasAnyConnectedSession();

            PanelSectionToggle networkingToggle = PanelSectionToggle.CreateNewEntry(container);
            networkingToggle.SetTitle(BasisLocalization.Get("settings.general.networking.title"));
            int networkingStart = container.childCount;

            PanelToggle toggleDirectConnections = PanelToggle.CreateNewEntry(container);
            toggleDirectConnections.Descriptor.SetTitle(BasisLocalization.Get("settings.general.networking.directConnections"));
            toggleDirectConnections.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.networking.directConnections.tooltip"));
            toggleDirectConnections.SetValueWithoutNotify(!BasisSettingsDefaults.DisableDirectConnections.RawValue);

            // The in-app prompt turns this on for a player behind a Fake-IP proxy; it lives here so
            // it can be found (and turned back off) without waiting for a failed download to ask.
            PanelToggle toggleProxyBenchmarkRange = PanelToggle.CreateNewEntry(container);
            toggleProxyBenchmarkRange.AssignBinding(BasisSettingsDefaults.AllowProxyBenchmarkRange);
            toggleProxyBenchmarkRange.Descriptor.SetTitle(BasisLocalization.Get("settings.general.networking.proxyBenchmarkRange"));
            toggleProxyBenchmarkRange.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.networking.proxyBenchmarkRange.tooltip"));

            PanelSlider sliderP2PRate = PanelSlider.CreateEntryAndBind(
                container,
                new PanelSlider.SliderSettings(
                    BasisLocalization.Get("settings.general.networking.p2pAvatarRate"),
                    BasisLocalization.Get("settings.general.networking.p2pAvatarRate.description"),
                    BasisP2PManager.MinAvatarSyncHz, BasisP2PManager.MaxAvatarSyncHz, true, 0, ValueDisplayMode.Hz),
                BasisSettingsDefaults.P2PAvatarSyncRate);
            sliderP2PRate.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.networking.p2pAvatarRate.tooltip"));

            PanelToggle toggleP2PVoiceBitrateOverride = PanelToggle.CreateNewEntry(container);
            toggleP2PVoiceBitrateOverride.AssignBinding(BasisSettingsDefaults.P2PVoiceBitrateOverride);
            toggleP2PVoiceBitrateOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.general.networking.p2pVoiceBitrateOverride"));
            toggleP2PVoiceBitrateOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.networking.p2pVoiceBitrateOverride.tooltip"));

            PanelSlider sliderP2PVoiceBitrate = PanelSlider.CreateEntryAndBind(
                container,
                new PanelSlider.SliderSettings(
                    BasisLocalization.Get("settings.general.networking.p2pVoiceBitrate"),
                    BasisLocalization.Get("settings.general.networking.p2pVoiceBitrate.description"),
                    6000f, 128000f, true, 0, ValueDisplayMode.Compact),
                BasisSettingsDefaults.P2PVoiceBitrate);
            sliderP2PVoiceBitrate.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.networking.p2pVoiceBitrate.tooltip"));
            sliderP2PVoiceBitrate.OnValueChanged += _ => LocalOpusSettings.ReevaluateEffectiveBitrate();

            // Live encryption/avatar-rate status shown as its own row (the bar header
            // carries no description, so the status moves to a dedicated element).
            PanelElementDescriptor statusField = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);

            _avatarRateSlider = sliderP2PRate;
            _networkingGroup = statusField;
            _networkingTint = BasisPanelTint.Capture(statusField);
            _avatarRateTint = BasisPanelTint.Capture(sliderP2PRate.Descriptor);
            _avatarRateLastFps = -1;
            _avatarRateLastRate = -1;
            _avatarRateWarnShown = false;
            if (!_avatarRateTickSubscribed)
            {
                BasisFrameClock.OnTick += UpdateAvatarRateWarning;
                BasisFrameClock.AddRequest();
                _avatarRateTickSubscribed = true;
            }

            void RefreshDirectConnectionVisibility(bool directOn)
            {
                sliderP2PRate.Descriptor.SetActive(directOn);
                toggleP2PVoiceBitrateOverride.Descriptor.SetActive(directOn);
                sliderP2PVoiceBitrate.Descriptor.SetActive(directOn && toggleP2PVoiceBitrateOverride.Value);
                if (!directOn)
                {
                    _avatarRateWarnShown = false;
                }
                RefreshNetworkingStatus(_networkingStatusPainted);
                _networkingStatusPainted = true;
                statusField.ForceRebuild();
                PanelElementDescriptor.RebuildLayoutChain(statusField.transform.parent as RectTransform, container);
            }
            _networkingStatusPainted = false;
            RefreshDirectConnectionVisibility(toggleDirectConnections.Value);
            toggleDirectConnections.OnValueChanged += (directOn) =>
            {
                BasisSettingsDefaults.DisableDirectConnections.SetValue(!directOn);
                RefreshDirectConnectionVisibility(directOn);
            };
            // Inverted from the binding it writes (this toggle is "on" when DisableDirectConnections
            // is "off"), so it's wired manually rather than through AssignBinding — needs an explicit
            // reset default rather than getting one for free from a bound settings binding.
            toggleDirectConnections.SetResetDefault(!BasisSettingsDefaults.DisableDirectConnections.DefaultValue.GetDefault());
            toggleP2PVoiceBitrateOverride.OnValueChanged += _ =>
            {
                LocalOpusSettings.ReevaluateEffectiveBitrate();
                RefreshDirectConnectionVisibility(toggleDirectConnections.Value);
            };

            AddDeveloperGizmoToggle(container, "settings.developer.networkSync", BasisSettingsDefaults.GizmoNetworkSync);
            AddDeveloperGizmoToggle(container, "settings.developer.networkSyncBandwidth", BasisSettingsDefaults.GizmoNetworkSyncBandwidth);
            AddDeveloperGizmoToggle(container, "settings.developer.networkPlayers", BasisSettingsDefaults.GizmoNetworkPlayers);
            AddDeveloperGizmoToggle(container, "settings.developer.networkPlayersBandwidth", BasisSettingsDefaults.GizmoNetworkPlayersBandwidth);
            AddDeveloperGizmoToggle(container, "settings.developer.networkAdditionalInfo", BasisSettingsDefaults.GizmoNetworkAdditionalInfo);

            PanelSectionToggleHelpers.FinalizeBoxedSectionFromIndex(networkingToggle, container, networkingStart, directConnected, visible =>
            {
                if (visible)
                {
                    RefreshDirectConnectionVisibility(toggleDirectConnections.Value);
                }
                PanelSectionToggleHelpers.RebuildSectionLayout(networkingToggle, container);
            });
        }

        private static string BuildEncryptionStatusText()
        {
            string serverStatus = BasisLocalization.Get("settings.general.networking.encryption.serverOff");
            string p2pStatus = BasisSettingsDefaults.DisableDirectConnections.RawValue
                ? BasisLocalization.Get("settings.general.networking.encryption.p2pDisabled")
                : BasisLocalization.Get("settings.general.networking.encryption.p2pOn");

            return BasisLocalization.Get("settings.general.networking.encryption.serverLabel") + ": " + serverStatus + "\n"
                 + BasisLocalization.Get("settings.general.networking.encryption.p2pLabel") + ": " + p2pStatus;
        }

        private static void ResetGeneralDefaults()
        {
            BasisSettingsDefaults.AllowUntrustedScriptPermissions.ResetToDefault();
            BasisSettingsDefaults.EnablePassthrough.ResetToDefault();
            BasisSettingsDefaults.DisableDirectConnections.ResetToDefault();
            BasisSettingsDefaults.P2PVoiceBitrateOverride.ResetToDefault();
            BasisSettingsDefaults.P2PVoiceBitrate.ResetToDefault();
            BasisSettingsDefaults.GizmoNetworkSync.ResetToDefault();
            BasisSettingsDefaults.GizmoNetworkSyncBandwidth.ResetToDefault();
            BasisSettingsDefaults.GizmoNetworkPlayers.ResetToDefault();
            BasisSettingsDefaults.GizmoNetworkPlayersBandwidth.ResetToDefault();
            BasisSettingsDefaults.GizmoNetworkAdditionalInfo.ResetToDefault();
            BasisSettingsDefaults.ShowDeveloperTab.ResetToDefault();
            BasisSettingsDefaults.GizmoLabels.ResetToDefault();
            BasisSettingsDefaults.GizmoDrawOnTop.ResetToDefault();
            BasisSettingsDefaults.GizmoRenderInAllCameras.ResetToDefault();
            BasisSettingsDefaults.EnableStatistics.ResetToDefault();
            BasisSettingsDefaults.DisableLogging.ResetToDefault();
            BasisSettingsDefaults.ContentPoliceLogging.ResetToDefault();
            BasisSettingsDefaults.ExceptionNotifications.ResetToDefault();
            BasisSettingsDefaults.ErrorNotifications.ResetToDefault();
            BasisSettingsDefaults.SwapMode.ResetToDefault();
            BasisSettingsDefaults.UsePresenceSensor.ResetToDefault();

            for (int i = 0; i < DeveloperResetActions.Count; i++)
            {
                try { DeveloperResetActions[i]?.Invoke(); }
                catch (Exception ex) { BasisDebug.LogWarning($"Developer reset action failed: {ex.Message}"); }
            }
        }

        private static PanelSlider _avatarRateSlider;
        private static PanelElementDescriptor _networkingGroup;
        private static BasisPanelTint.Handle _networkingTint;
        private static BasisPanelTint.Handle _avatarRateTint;
        private static bool _avatarRateTickSubscribed;
        private static bool _networkingStatusPainted;
        private static int _avatarRateLastFps = -1;
        private static int _avatarRateLastRate = -1;
        private static bool _avatarRateWarnShown;
        private const int AvatarRateWarningPollInterval = 15;

        private static void RefreshNetworkingStatus(bool animateTint = true)
        {
            PanelElementDescriptor group = _networkingGroup;
            if (group == null)
            {
                return;
            }

            string status = BuildEncryptionStatusText();
            if (_avatarRateWarnShown)
            {
                status += "\n<color=#FFC747>"
                    + BasisLocalization.Get("settings.general.networking.p2pAvatarRate.fpsWarning", _avatarRateLastFps, _avatarRateLastRate)
                    + "</color>";
                BasisPanelTint.Apply(_networkingTint, BasisPanelTint.Caution, animateTint);
                BasisPanelTint.Apply(_avatarRateTint, BasisPanelTint.Caution, animateTint);
            }
            else
            {
                BasisPanelTint.Clear(_networkingTint, animateTint);
                BasisPanelTint.Clear(_avatarRateTint, animateTint);
            }
            group.SetRichDescription(status);
        }

        private static void UpdateAvatarRateWarning()
        {
            PanelElementDescriptor group = _networkingGroup;
            if (group == null)
            {
                BasisFrameClock.OnTick -= UpdateAvatarRateWarning;
                BasisFrameClock.RemoveRequest();
                _avatarRateTickSubscribed = false;
                return;
            }

            if (_avatarRateSlider == null || !_avatarRateSlider.gameObject.activeInHierarchy)
            {
                return;
            }

            if (Time.frameCount % AvatarRateWarningPollInterval != 0)
            {
                return;
            }

            int fps = Mathf.RoundToInt(BasisFrameClock.SmoothedFramesPerSecond);
            int rate = Mathf.RoundToInt(BasisSettingsDefaults.P2PAvatarSyncRate.RawValue);
            bool insufficient = fps > 0 && rate > Mathf.RoundToInt(fps * 1.02f);

            if (!insufficient)
            {
                if (_avatarRateWarnShown)
                {
                    _avatarRateWarnShown = false;
                    RefreshNetworkingStatus();
                    group.ForceRebuild();
                }
                return;
            }

            if (_avatarRateWarnShown && fps == _avatarRateLastFps && rate == _avatarRateLastRate)
            {
                return;
            }
            _avatarRateWarnShown = true;
            _avatarRateLastFps = fps;
            _avatarRateLastRate = rate;
            RefreshNetworkingStatus();
            group.ForceRebuild();
        }

        // ------------------
        // AUDIO TAB (ONE RESET BUTTON)
        // ------------------
        public static PanelTabPage AudioTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;

            descriptor.SetTitle(BasisLocalization.Get("settings.audio.title"));
            RectTransform container = descriptor.ContentParent;

            // MIXER GROUP
            PanelSectionToggle mixerToggle = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor mixerGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                mixerToggle,
                container,
                BasisLocalization.Get("settings.audio.mixer.title"),
                showGroupTitle: false);

            PanelSlider sliderMainVolume = PanelSlider.CreateEntryAndBind(
                mixerGroup,
                PanelSlider.SliderSettings.Percentage(BasisLocalization.Get("settings.audio.mainVolume")),
                BasisSettingsDefaults.MainVolume);
            sliderMainVolume.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.masterVolume"));
            sliderMainVolume.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.masterVolume.tooltip"));
            sliderMainVolume.SliderComponent.onValueChanged.AddListener(SMModuleAudio.ApplyMainVolume);

            PanelSlider sliderMenuVolume = PanelSlider.CreateEntryAndBind(
                mixerGroup,
                PanelSlider.SliderSettings.Percentage(BasisLocalization.Get("settings.audio.menuVolume")),
                BasisSettingsDefaults.MenuVolume);
            sliderMenuVolume.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.menuVolume.tooltip"));
            sliderMenuVolume.SliderComponent.onValueChanged.AddListener(SMModuleAudio.ApplyMenuVolume);

            PanelSlider sliderWorldVolume = PanelSlider.CreateEntryAndBind(
                mixerGroup,
                PanelSlider.SliderSettings.Percentage(BasisLocalization.Get("settings.audio.worldVolume")),
                BasisSettingsDefaults.WorldVolume);
            sliderWorldVolume.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.worldVolume.tooltip"));
            sliderWorldVolume.SliderComponent.onValueChanged.AddListener(SMModuleAudio.ApplyWorldVolume);

            PanelSlider sliderVoiceVolume = PanelSlider.CreateEntryAndBind(
                mixerGroup,
                PanelSlider.SliderSettings.Percentage(BasisLocalization.Get("settings.audio.voiceVolume")),
                BasisSettingsDefaults.VoiceVolume);
            sliderVoiceVolume.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.voiceVolume.tooltip"));
            sliderVoiceVolume.SliderComponent.onValueChanged.AddListener(SMModuleAudio.ApplyVoiceVolume);

            PanelSlider sliderAvatarVolume = PanelSlider.CreateEntryAndBind(
                mixerGroup,
                PanelSlider.SliderSettings.Percentage(BasisLocalization.Get("settings.audio.avatarVolume")),
                BasisSettingsDefaults.AvatarVolume);
            sliderAvatarVolume.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.avatarVolume.tooltip"));
            sliderAvatarVolume.SliderComponent.onValueChanged.AddListener(SMModuleAudio.ApplyAvatarVolume);

            PanelSlider sliderPropVolume = PanelSlider.CreateEntryAndBind(
                mixerGroup,
                PanelSlider.SliderSettings.Percentage(BasisLocalization.Get("settings.audio.propVolume")),
                BasisSettingsDefaults.PropVolume);
            sliderPropVolume.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.propVolume.tooltip"));
            sliderPropVolume.SliderComponent.onValueChanged.AddListener(SMModuleAudio.ApplyPropVolume);

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(mixerToggle, mixerGroup, true,
                _ => descriptor.ForceRebuild());

            AudioTabExtraBuilder?.Invoke(container);

            // OUTPUT DEVICE
            if (BasisAudioOutputDevices.IsSupported)
            {
                PanelSectionToggle outputToggle = PanelSectionToggle.CreateNewEntry(container);
                PanelElementDescriptor outputGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                    outputToggle,
                    container,
                    BasisLocalization.Get("settings.audio.output.title"),
                    showGroupTitle: false);

                PanelDropdown dropdownOutputDevice = PanelDropdown.CreateNewEntry(outputGroup);
                dropdownOutputDevice.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.outputDevice"));
                dropdownOutputDevice.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.outputDevice.tooltip"));

                List<BasisAudioOutputDevices.OutputDevice> outputDevices = BasisAudioOutputDevices.GetDevices();
                List<string> outputIds = new List<string>(outputDevices.Count + 1) { string.Empty };
                List<string> outputNames = new List<string>(outputDevices.Count + 1) { BasisLocalization.Get("settings.audio.outputDevice.systemDefault") };
                for (int i = 0; i < outputDevices.Count; i++)
                {
                    outputIds.Add(outputDevices[i].Id);
                    outputNames.Add(outputDevices[i].Name);
                }
                dropdownOutputDevice.AssignEntries(outputIds, outputNames);
                dropdownOutputDevice.SetValueWithoutNotify(BasisAudioOutputDevices.GetRoutedDeviceId());

                void OutputDeviceChanged(string deviceId)
                {
                    if (!BasisAudioOutputDevices.SetRoutedDevice(deviceId))
                        BasisDebug.LogWarning("Failed to route audio to the selected output device.");
                }
                dropdownOutputDevice.OnValueChanged += OutputDeviceChanged;
                // Callback-driven (routes through BasisAudioOutputDevices, not a settings binding);
                // empty string is the "System Default" entry seeded at index 0 above.
                dropdownOutputDevice.SetResetDefault(string.Empty);

                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(outputToggle, outputGroup, true,
                    _ => descriptor.ForceRebuild());
            }

            // Remote Players (Spatial Audio) — also hosts Hearing Range and the
            // Audio Source cap, since both are "how do I hear other players" controls.
            SettingsProviderRemoteAudio.BuildRemoteAudioUI(container);

            // One reset button for this whole page
            RegisterPageReset("settings.tab.audio", ResetAudioDefaults);
            descriptor.ForceRebuild();
            return tab;
        }

        private static void ResetAudioDefaults()
        {
            BasisSettingsDefaults.HearingRangeIndicator.ResetToDefault();
            BasisSettingsDefaults.MainVolume.ResetToDefault();
            BasisSettingsDefaults.MenuVolume.ResetToDefault();
            BasisSettingsDefaults.WorldVolume.ResetToDefault();
            BasisSettingsDefaults.VoiceVolume.ResetToDefault();
            BasisSettingsDefaults.AvatarVolume.ResetToDefault();
            BasisSettingsDefaults.PropVolume.ResetToDefault();
            BasisSettingsDefaults.SoundHover.ResetToDefault();
            BasisSettingsDefaults.SoundPress.ResetToDefault();
            BasisSettingsDefaults.SoundGrab.ResetToDefault();
            BasisSettingsDefaults.SoundChat.ResetToDefault();
            BasisSettingsDefaults.SoundMicrophone.ResetToDefault();
            BasisSettingsDefaults.SoundMicrophonePushToTalk.ResetToDefault();
            BasisSettingsDefaults.SoundCamera.ResetToDefault();
            BasisSettingsDefaults.UseOpenLipSyncLimit.ResetToDefault();
            BasisSettingsDefaults.OpenLipSyncMaxSlots.ResetToDefault();
            BasisSettingsDefaults.HearingRange.ResetToDefault();
            BasisSettingsDefaults.UseMaxAudioSources.ResetToDefault();
            BasisSettingsDefaults.MaxAudioSources.ResetToDefault();
            BasisSettingsDefaults.GizmoAudioRanges.ResetToDefault();
            BasisSettingsDefaults.GizmoAudioListenerCone.ResetToDefault();
            BasisSettingsDefaults.GizmoAudioLevels.ResetToDefault();
            SettingsProviderRemoteAudio.ResetRemoteAudioToDefaults();
        }

        // ------------------
        // MICROPHONE TAB
        // ------------------
        public static PanelTabPage MicrophoneTab(PanelTabGroup tabGroup)
        {
#if !BASIS_DISABLE_MICROPHONE
            SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);
#endif

            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;

            descriptor.SetTitle(BasisLocalization.Get("settings.microphone.title"));
            RectTransform container = descriptor.ContentParent;

            void RebuildFrom(RectTransform changed) =>
                PanelElementDescriptor.RebuildLayoutChain(changed, container);

#if !BASIS_DISABLE_MICROPHONE
            // Snapshot
            SMDMicrophone.MicSettings snap = SMDMicrophone.Current;

            // MICROPHONE GROUP
            PanelSectionToggle microphoneToggle = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor microphoneGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                microphoneToggle,
                container,
                BasisLocalization.Get("settings.microphone.group.title"),
                showGroupTitle: false);

            PanelSectionToggle testToggle = null;
            testToggle = SettingsProviderMicrophoneTest.BuildMicrophoneTestSection(microphoneGroup.ContentParent,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(testToggle, container));

            // Microphone Selection (device list)
            dropdownMicrophoneSelection = PanelDropdown.CreateNewEntry(microphoneGroup);
            dropdownMicrophoneSelection.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.selection"));
            dropdownMicrophoneSelection.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.selection.tooltip"));
            dropdownMicrophoneSelection.AssignEntries(SMDMicrophone.MicrophoneDevices?.ToList() ?? new List<string>());
            dropdownMicrophoneSelection.SetValueWithoutNotify(snap.Microphone);

            void MicrophoneSelectionChanged(string name)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                SMDMicrophone.SetMicrophone(name);
            }
            dropdownMicrophoneSelection.OnValueChanged += MicrophoneSelectionChanged;

            // Microphone Volume (0..1)
            sliderMicrophoneVolume = PanelSlider.CreateEntryAndBind(
               microphoneGroup,
               PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.volume"), 0, 1, false, 4, ValueDisplayMode.Percentage),
               BasisSettingsDefaults.MicrophoneVolume);
            sliderMicrophoneVolume.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.volume.tooltip"));
            sliderMicrophoneVolume.SetValueWithoutNotify(snap.Volume01);

            void MicrophoneVolumeChanged(float value)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                SMDMicrophone.SetVolume(value);
            }
            sliderMicrophoneVolume.SliderComponent.onValueChanged.AddListener(MicrophoneVolumeChanged);

            PanelDropdown dropdownMicrophoneMode = PanelDropdown.CreateNewEntry(microphoneGroup);
            dropdownMicrophoneMode.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.mode"));
            dropdownMicrophoneMode.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.mode.tooltip"));
            dropdownMicrophoneMode.AssignLocalizedEntries(
                new List<string> { "On Activation", "Push To Talk" },
                new List<string> { "settings.microphone.mode.onActivation", "settings.microphone.mode.pushToTalk" });
            dropdownMicrophoneMode.AssignBinding(BasisSettingsDefaults.MicrophoneMode);

            // Microphone broadcast range (relocated from General).
            PanelSlider sliderMicrophoneRange = PanelSlider.CreateEntryAndBind(
                microphoneGroup,
                PanelSlider.SliderSettings.Distance(BasisLocalization.Get("settings.general.microphoneRange"), BasisNetworkModeration.ServerMaxMicrophoneRangeMeters),
                BasisSettingsDefaults.MicrophoneRange);
            sliderMicrophoneRange.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.microphoneRange.tooltip"));
            BasisAudioRangeSliderLimit.Attach(sliderMicrophoneRange, BasisAudioRangeSliderLimit.RangeKind.Microphone);

            PanelToggle toggleMicrophoneRangeIndicator = PanelToggle.CreateNewEntry(microphoneGroup);
            toggleMicrophoneRangeIndicator.AssignBinding(BasisSettingsDefaults.MicrophoneRangeIndicator);
            toggleMicrophoneRangeIndicator.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.rangeIndicator"));
            toggleMicrophoneRangeIndicator.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.rangeIndicator.tooltip"));

            PanelDropdown dropdownMicrophoneIcon = PanelDropdown.CreateNewEntry(microphoneGroup);
            dropdownMicrophoneIcon.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.icon"));
            dropdownMicrophoneIcon.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.icon.tooltip"));
            dropdownMicrophoneIcon.AssignLocalizedEntries(
                new List<string> { "AlwaysVisible", "ActivityDetection", "Hidden" },
                new List<string> { "settings.microphone.icon.alwaysVisible", "settings.microphone.icon.activityDetection", "settings.microphone.icon.hidden" });
            dropdownMicrophoneIcon.AssignBinding(BasisSettingsDefaults.MicrophoneIcon);

            PanelToggle toggleMicrophoneIconLevelRing = PanelToggle.CreateNewEntry(microphoneGroup);
            toggleMicrophoneIconLevelRing.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.icon.levelRing"));
            toggleMicrophoneIconLevelRing.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.icon.levelRing.tooltip"));
            toggleMicrophoneIconLevelRing.AssignBinding(BasisSettingsDefaults.MicrophoneIconLevelRing);

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(microphoneToggle, microphoneGroup, true,
                _ => RebuildFrom(microphoneGroup.rectTransform));

            PanelSectionToggle processingToggle = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor processingGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                processingToggle,
                container,
                BasisLocalization.Get("settings.microphone.processing.title"),
                showGroupTitle: false);

            RectTransform processingContent = processingGroup.ContentParent;
            BasisMicrophoneWaveformView scope = BasisMicrophoneWaveformView.Create(processingContent);

            void PreviewWhileDragging(PanelSlider slider, Func<SMDMicrophone.MicSettings, float, SMDMicrophone.MicSettings> apply) =>
                slider.SliderComponent.onValueChanged.AddListener(value => scope.Preview(apply(SMDMicrophone.Current, value)));

            PanelToggle toggleMicrophoneDenoiser = null;
            PanelToggle toggleNoiseGate = null;
            PanelToggle toggleAutoNoiseGate = null;
            PanelToggle toggleAGC = null;
            PanelSectionToggle denoiserSection = null;
            PanelSectionToggle noiseGateSection = null;
            PanelSectionToggle agcSection = null;
            PanelSectionToggle limiterSection = null;

            void DenoiseWetChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetDenoiseParams(s.DenoiseMakeupDb, v);
            }
            void DenoiseMakeupChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetDenoiseParams(v, s.DenoiseWet);
            }

            denoiserSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(processingContent,
                BasisLocalization.Get("settings.microphone.denoiser.title"), () =>
            {
                toggleMicrophoneDenoiser = PanelToggle.CreateNewEntry(processingContent);
                toggleMicrophoneDenoiser.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.denoiser"));
                toggleMicrophoneDenoiser.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.denoiser.tooltip"));
                toggleMicrophoneDenoiser.AssignBinding(BasisSettingsDefaults.MicrophoneDenoiser);

                sliderDenoiseWet = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.denoiser.wet"), 0f, 1f, false, 3, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.DenoiseWet);
                sliderDenoiseWet.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.denoiser.wet.tooltip"));
                sliderDenoiseWet.SetValueWithoutNotify(snap.DenoiseWet);

                sliderDenoiseMakeup = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.denoiser.makeup"), -12f, 24f, false, 2, ValueDisplayMode.Raw),
                   BasisSettingsDefaults.DenoiseMakeupDb);
                sliderDenoiseMakeup.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.denoiser.makeup.tooltip"));
                sliderDenoiseMakeup.SetValueWithoutNotify(snap.DenoiseMakeupDb);

                sliderDenoiseWet.SliderComponent.onValueChanged.AddListener(DenoiseWetChanged);
                sliderDenoiseMakeup.SliderComponent.onValueChanged.AddListener(DenoiseMakeupChanged);
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(denoiserSection, container));

            void NoiseGateThresholdChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetNoiseGateParams(v, s.NoiseGateAttack, s.NoiseGateRelease);
            }
            void NoiseGateAttackChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetNoiseGateParams(s.NoiseGateThreshold, v, s.NoiseGateRelease);
            }
            void NoiseGateReleaseChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetNoiseGateParams(s.NoiseGateThreshold, s.NoiseGateAttack, v);
            }

            noiseGateSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(processingContent,
                BasisLocalization.Get("settings.microphone.noiseGate.title"), () =>
            {
                toggleNoiseGate = PanelToggle.CreateNewEntry(processingContent);
                toggleNoiseGate.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.noiseGate.enable"));
                toggleNoiseGate.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.noiseGate.enable.tooltip"));
                toggleNoiseGate.AssignBinding(BasisSettingsDefaults.UseNoiseGate);

                toggleAutoNoiseGate = PanelToggle.CreateNewEntry(processingContent);
                toggleAutoNoiseGate.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.noiseGate.auto"));
                toggleAutoNoiseGate.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.noiseGate.auto.tooltip"));
                toggleAutoNoiseGate.AssignBinding(BasisSettingsDefaults.AutoNoiseGate);

                sliderNoiseGateThreshold = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.noiseGate.threshold"), 0f, SMDMicrophone.NoiseGateThresholdMax, false, 4, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.NoiseGateThreshold);
                sliderNoiseGateThreshold.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.noiseGate.threshold.tooltip"));
                sliderNoiseGateThreshold.SetValueWithoutNotify(snap.NoiseGateThreshold);

                sliderNoiseGateAttack = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.noiseGate.attack"), 0f, 1f, false, 3, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.NoiseGateAttack);
                sliderNoiseGateAttack.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.noiseGate.attack.tooltip"));
                sliderNoiseGateAttack.SetValueWithoutNotify(snap.NoiseGateAttack);

                sliderNoiseGateRelease = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.noiseGate.release"), 0f, 1f, false, 3, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.NoiseGateRelease);
                sliderNoiseGateRelease.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.noiseGate.release.tooltip"));
                sliderNoiseGateRelease.SetValueWithoutNotify(snap.NoiseGateRelease);

                sliderNoiseGateThreshold.OnValueChanged += NoiseGateThresholdChanged;
                sliderNoiseGateAttack.OnValueChanged += NoiseGateAttackChanged;
                sliderNoiseGateRelease.OnValueChanged += NoiseGateReleaseChanged;
                PreviewWhileDragging(sliderNoiseGateThreshold, (m, v) => { m.NoiseGateThreshold = v; return m; });
                PreviewWhileDragging(sliderNoiseGateAttack, (m, v) => { m.NoiseGateAttack = v; return m; });
                PreviewWhileDragging(sliderNoiseGateRelease, (m, v) => { m.NoiseGateRelease = v; return m; });
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(noiseGateSection, container));

            // void AgcTargetChanged(float v)
            // {
            //     if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
            //         SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);
            //
            //     var s = SMDMicrophone.Current;
            //     SMDMicrophone.SetAgcParams(v, s.AgcMaxGainDb, s.AgcAttack, s.AgcRelease);
            // }
            void AgcMaxGainChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetAgcParams(s.AgcTargetRms, v, s.AgcAttack, s.AgcRelease);
            }
            void AgcAttackChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetAgcParams(s.AgcTargetRms, s.AgcMaxGainDb, v, s.AgcRelease);
            }
            void AgcReleaseChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetAgcParams(s.AgcTargetRms, s.AgcMaxGainDb, s.AgcAttack, v);
            }

            agcSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(processingContent,
                BasisLocalization.Get("settings.microphone.agc.title"), () =>
            {
                toggleAGC = PanelToggle.CreateNewEntry(processingContent);
                toggleAGC.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.agc"));
                toggleAGC.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.agc.tooltip"));
                toggleAGC.AssignBinding(BasisSettingsDefaults.UseAutomaticGain);

                // Target loudness is fixed in BasisMicrophoneAgc.DefaultTargetRms — see the binding.
                // sliderAgcTarget = PanelSlider.CreateEntryAndBind(
                //    processingContent,
                //    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.agc.targetRms"), 0.001f, 0.25f, false, 4, ValueDisplayMode.Raw),
                //    BasisSettingsDefaults.AgcTargetRms);
                // sliderAgcTarget.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.agc.targetRms.tooltip"));
                // sliderAgcTarget.SetValueWithoutNotify(snap.AgcTargetRms);

                sliderAgcMaxGain = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.agc.maxGain"), 0f, 36f, false, 1, ValueDisplayMode.Raw),
                   BasisSettingsDefaults.AgcMaxGainDb);
                sliderAgcMaxGain.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.agc.maxGain.tooltip"));
                sliderAgcMaxGain.SetValueWithoutNotify(snap.AgcMaxGainDb);

                sliderAgcAttack = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.agc.attack"), 0f, 1f, false, 3, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.AgcAttack);
                sliderAgcAttack.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.agc.attack.tooltip"));
                sliderAgcAttack.SetValueWithoutNotify(snap.AgcAttack);

                sliderAgcRelease = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.agc.release"), 0f, 1f, false, 3, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.AgcRelease);
                sliderAgcRelease.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.agc.release.tooltip"));
                sliderAgcRelease.SetValueWithoutNotify(snap.AgcRelease);

                // sliderAgcTarget.OnValueChanged += AgcTargetChanged;
                sliderAgcMaxGain.OnValueChanged += AgcMaxGainChanged;
                sliderAgcAttack.OnValueChanged += AgcAttackChanged;
                sliderAgcRelease.OnValueChanged += AgcReleaseChanged;
                PreviewWhileDragging(sliderAgcMaxGain, (m, v) => { m.AgcMaxGainDb = v; return m; });
                PreviewWhileDragging(sliderAgcAttack, (m, v) => { m.AgcAttack = v; return m; });
                PreviewWhileDragging(sliderAgcRelease, (m, v) => { m.AgcRelease = v; return m; });
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(agcSection, container));

            void LimitThresholdChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetLimiter(v, s.LimitKnee);
            }
            void LimitKneeChanged(float v)
            {
                if (SMDMicrophone.CurrentMode != BasisDeviceManagement.StaticCurrentMode)
                    SMDMicrophone.LoadInMicrophoneData(BasisDeviceManagement.StaticCurrentMode);

                var s = SMDMicrophone.Current;
                SMDMicrophone.SetLimiter(s.LimitThreshold, v);
            }

            limiterSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(processingContent,
                BasisLocalization.Get("settings.microphone.limiter.title"), () =>
            {
                sliderLimitThreshold = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.limiter.threshold"), 0f, 1f, false, 3, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.LimitThreshold);
                sliderLimitThreshold.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.limiter.threshold.tooltip"));
                sliderLimitThreshold.SetValueWithoutNotify(snap.LimitThreshold);

                sliderLimitKnee = PanelSlider.CreateEntryAndBind(
                   processingContent,
                   PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.limiter.knee"), 0f, 1f, false, 3, ValueDisplayMode.Percentage),
                   BasisSettingsDefaults.LimitKnee);
                sliderLimitKnee.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.limiter.knee.tooltip"));
                sliderLimitKnee.SetValueWithoutNotify(snap.LimitKnee);

                sliderLimitThreshold.SliderComponent.onValueChanged.AddListener(LimitThresholdChanged);
                sliderLimitKnee.SliderComponent.onValueChanged.AddListener(LimitKneeChanged);
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(limiterSection, container));

            void RefreshProcessingRows()
            {
                bool denoiser = toggleMicrophoneDenoiser.Value;
                bool gate = toggleNoiseGate.Value;
                bool agc = toggleAGC.Value;

                sliderDenoiseWet.Descriptor.SetActive(denoiser);
                sliderDenoiseMakeup.Descriptor.SetActive(denoiser);
                toggleAutoNoiseGate.Descriptor.SetActive(gate);
                sliderNoiseGateThreshold.Descriptor.SetActive(gate && !toggleAutoNoiseGate.Value);
                sliderNoiseGateAttack.Descriptor.SetActive(gate);
                sliderNoiseGateRelease.Descriptor.SetActive(gate);
                sliderAgcMaxGain.Descriptor.SetActive(agc);
                sliderAgcAttack.Descriptor.SetActive(agc);
                sliderAgcRelease.Descriptor.SetActive(agc);
            }

            void StageToggled(PanelSectionToggle section)
            {
                RefreshProcessingRows();
                PanelSectionToggleHelpers.RebuildSectionLayout(section, container);
            }

            RefreshProcessingRows();
            toggleMicrophoneDenoiser.OnValueChanged += _ => StageToggled(denoiserSection);
            toggleNoiseGate.OnValueChanged += _ => StageToggled(noiseGateSection);
            toggleAutoNoiseGate.OnValueChanged += _ => StageToggled(noiseGateSection);
            toggleAGC.OnValueChanged += _ => StageToggled(agcSection);

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(processingToggle, processingGroup, true,
                _ => RebuildFrom(processingGroup.rectTransform));

            // Mute & Start Behaviour
            PanelSectionToggle muteSection = null;
            muteSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("settings.microphone.muteBehavior.title"), () =>
            {
                PanelDropdown dropdownMicStartBehavior = PanelDropdown.CreateNewEntry(container);
                dropdownMicStartBehavior.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.startBehavior"));
                dropdownMicStartBehavior.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.startBehavior.tooltip"));
                dropdownMicStartBehavior.AssignLocalizedEntries(
                    new List<string>
                    {
                        BasisLocalMicrophoneDriver.SettingStartOff,
                        BasisLocalMicrophoneDriver.SettingStartOn,
                        BasisLocalMicrophoneDriver.SettingStartRememberLast,
                    },
                    new List<string> { "settings.microphone.start.muted", "settings.microphone.start.unmuted", "settings.microphone.start.rememberLast" });
                dropdownMicStartBehavior.AssignBinding(BasisSettingsDefaults.MicStartBehavior);

                PanelDropdown dropdownMicMuteBehavior = PanelDropdown.CreateNewEntry(container);
                dropdownMicMuteBehavior.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.muteBehavior"));
                dropdownMicMuteBehavior.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.muteBehavior.tooltip"));
                dropdownMicMuteBehavior.AssignLocalizedEntries(
                    new List<string>
                    {
                        BasisLocalMicrophoneDriver.SettingMuteShutdown,
                        BasisLocalMicrophoneDriver.SettingMuteSuppress,
                    },
                    new List<string> { "settings.microphone.mute.shutdown", "settings.microphone.mute.keepOpen" });
                dropdownMicMuteBehavior.AssignBinding(BasisSettingsDefaults.MicMuteBehavior);

                PanelToggle toggleTalkToNoOne = PanelToggle.CreateNewEntry(container);
                toggleTalkToNoOne.Descriptor.SetTitle(BasisLocalization.Get("settings.microphone.talkToNoOne"));
                toggleTalkToNoOne.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.talkToNoOne.tooltip"));
                toggleTalkToNoOne.AssignBinding(BasisSettingsDefaults.TalkToNoOne);

                PanelToggle toggleMuteSound = PanelToggle.CreateNewEntry(container);
                toggleMuteSound.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.microphone"));
                toggleMuteSound.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.microphone.tooltip"));
                toggleMuteSound.AssignBinding(BasisSettingsDefaults.SoundMicrophone);

                PanelToggle toggleMuteSoundPushToTalk = PanelToggle.CreateNewEntry(container);
                toggleMuteSoundPushToTalk.Descriptor.SetTitle(BasisLocalization.Get("settings.audio.sounds.microphone.pushToTalk"));
                toggleMuteSoundPushToTalk.Descriptor.SetTooltip(BasisLocalization.Get("settings.audio.sounds.microphone.pushToTalk.tooltip"));
                toggleMuteSoundPushToTalk.AssignBinding(BasisSettingsDefaults.SoundMicrophonePushToTalk);
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(muteSection, container));

            // Mic Icon Position
            PanelSectionToggle iconPositionSection = null;
            iconPositionSection = PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("settings.microphone.iconPosition.title"), () =>
            {
                PanelSlider sliderMicIconOffsetX = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.iconPosition.horizontal"), -0.5f, 0.5f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.MicrophoneIconOffsetX);
                sliderMicIconOffsetX.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.iconPosition.horizontal.tooltip"));

                PanelSlider sliderMicIconOffsetY = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.microphone.iconPosition.vertical"), -0.5f, 0.5f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.MicrophoneIconOffsetY);
                sliderMicIconOffsetY.Descriptor.SetTooltip(BasisLocalization.Get("settings.microphone.iconPosition.vertical.tooltip"));
            }, false, _ => PanelSectionToggleHelpers.RebuildSectionLayout(iconPositionSection, container));

            RegisterPageReset("settings.tab.microphone", ResetMicrophoneDefaults);
#endif
            RebuildFrom(container);
            return tab;
        }

        private static void ResetMicrophoneDefaults()
        {
            BasisSettingsDefaults.MicrophoneRangeIndicator.ResetToDefault();
#if !BASIS_DISABLE_MICROPHONE
            BasisSettingsDefaults.MicrophoneVolume.ResetToDefault();
            BasisSettingsDefaults.MicrophoneRange.ResetToDefault();
            BasisSettingsDefaults.MicrophoneDenoiser.ResetToDefault();
            BasisSettingsDefaults.UseAutomaticGain.ResetToDefault();
            BasisSettingsDefaults.MicrophoneMode.ResetToDefault();
            BasisSettingsDefaults.MicMuteBehavior.ResetToDefault();
            BasisSettingsDefaults.TalkToNoOne.ResetToDefault();
            BasisSettingsDefaults.SoundMicrophone.ResetToDefault();
            BasisSettingsDefaults.SoundMicrophonePushToTalk.ResetToDefault();
            BasisSettingsDefaults.ShoutMode.ResetToDefault();
            BasisSettingsDefaults.MicrophoneIcon.ResetToDefault();
            BasisSettingsDefaults.MicrophoneIconLevelRing.ResetToDefault();
            BasisSettingsDefaults.MicrophoneIconOffsetX.ResetToDefault();
            BasisSettingsDefaults.MicrophoneIconOffsetY.ResetToDefault();
            BasisSettingsDefaults.LimitThreshold.ResetToDefault();
            BasisSettingsDefaults.LimitKnee.ResetToDefault();
            BasisSettingsDefaults.DenoiseWet.ResetToDefault();
            BasisSettingsDefaults.DenoiseMakeupDb.ResetToDefault();
            // BasisSettingsDefaults.AgcTargetRms.ResetToDefault();
            BasisSettingsDefaults.AgcMaxGainDb.ResetToDefault();
            BasisSettingsDefaults.AgcAttack.ResetToDefault();
            BasisSettingsDefaults.AgcRelease.ResetToDefault();
            BasisSettingsDefaults.UseNoiseGate.ResetToDefault();
            BasisSettingsDefaults.AutoNoiseGate.ResetToDefault();
            BasisSettingsDefaults.NoiseGateThreshold.ResetToDefault();
            BasisSettingsDefaults.NoiseGateAttack.ResetToDefault();
            BasisSettingsDefaults.NoiseGateRelease.ResetToDefault();
            SyncUiFromSnapshot(SMDMicrophone.Current);
#endif
        }

#if !BASIS_DISABLE_MICROPHONE
        public static PanelSlider sliderMicrophoneVolume;
        public static PanelDropdown dropdownMicrophoneSelection;
        public static PanelSlider sliderLimitThreshold;
        public static PanelSlider sliderLimitKnee;
        public static PanelSlider sliderDenoiseWet;
        public static PanelSlider sliderDenoiseMakeup;
        public static PanelSlider sliderAgcTarget;
        public static PanelSlider sliderAgcMaxGain;
        public static PanelSlider sliderAgcAttack;
        public static PanelSlider sliderAgcRelease;
        public static PanelSlider sliderNoiseGateThreshold;
        public static PanelSlider sliderNoiseGateAttack;
        public static PanelSlider sliderNoiseGateRelease;

        /// <summary>
        /// allows us to get up to date information directly from the microphone
        /// </summary>
        public static void RefreshMicrophoneDeviceEntries()
        {
            if (dropdownMicrophoneSelection == null) return;
            dropdownMicrophoneSelection.AssignEntries(SMDMicrophone.MicrophoneDevices?.ToList() ?? new List<string>());
            dropdownMicrophoneSelection.SetValueWithoutNotify(SMDMicrophone.Current.Microphone);
        }

        public static void SyncUiFromSnapshot(SMDMicrophone.MicSettings s)
        {
            if (BasisMainMenu.ActiveMenuTitle == SettingsProvider.StaticTitle)
            {
                if (sliderMicrophoneVolume != null)
                    sliderMicrophoneVolume.SetValueWithoutNotify(s.Volume01);

                if (dropdownMicrophoneSelection != null)
                    dropdownMicrophoneSelection.SetValueWithoutNotify(s.Microphone);

                if (sliderLimitThreshold != null)
                    sliderLimitThreshold.SetValueWithoutNotify(s.LimitThreshold);

                if (sliderLimitKnee != null)
                    sliderLimitKnee.SetValueWithoutNotify(s.LimitKnee);

                if (sliderDenoiseWet != null)
                    sliderDenoiseWet.SetValueWithoutNotify(s.DenoiseWet);

                if (sliderDenoiseMakeup != null)
                    sliderDenoiseMakeup.SetValueWithoutNotify(s.DenoiseMakeupDb);

                // if (sliderAgcTarget != null)
                //     sliderAgcTarget.SetValueWithoutNotify(s.AgcTargetRms);

                if (sliderAgcMaxGain != null)
                    sliderAgcMaxGain.SetValueWithoutNotify(s.AgcMaxGainDb);

                if (sliderAgcAttack != null)
                    sliderAgcAttack.SetValueWithoutNotify(s.AgcAttack);

                if (sliderAgcRelease != null)
                    sliderAgcRelease.SetValueWithoutNotify(s.AgcRelease);

                if (sliderNoiseGateThreshold != null)
                    sliderNoiseGateThreshold.SetValueWithoutNotify(s.NoiseGateThreshold);

                if (sliderNoiseGateAttack != null)
                    sliderNoiseGateAttack.SetValueWithoutNotify(s.NoiseGateAttack);

                if (sliderNoiseGateRelease != null)
                    sliderNoiseGateRelease.SetValueWithoutNotify(s.NoiseGateRelease);
            }
        }
#endif

        // ------------------
        // GRAPHICS TAB
        // ------------------
        public static PanelTabPage GraphicsTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;
            descriptor.SetTitle(BasisLocalization.Get("settings.graphics.title"));

            RectTransform container = descriptor.ContentParent;

            BuildPerformanceModeSection(container);

            SettingsProviderFrameBottleneck.BuildFrameBottleneckGroup(container, descriptor);

            // Every segment here reads from Unity's Sampler/Recorder/ProfilerMarker APIs, which are
            // stripped/disabled outside the Editor and Development Builds — the whole breakdown would
            // just read zeros in a release build, so it isn't built there at all. Also gated behind the
            // Developer toggle (General tab) even in a Development Build, per the maintainer's call.
            if (Debug.isDebugBuild && BasisSettingsDefaults.ShowDeveloperTab.RawValue)
            {
                SettingsProviderPerformanceBar.BuildPerformanceBarGroup(container, descriptor);
            }

            // Renderer (+ its explicit-API PSO cache control) moved up here, right under the
            // performance breakdown, instead of sitting at the foot of the page.
            BuildRendererSection(container, descriptor);

            // Each section is a collapse bar over one card. RebuildGroup walks out from the card's own
            // content so the card resizes before the page measures it.
            void RebuildGroup(PanelElementDescriptor group) =>
                PanelElementDescriptor.RebuildLayoutChain(group.ContentParent, container);

            PanelElementDescriptor CreateSection(string titleKey, out PanelSectionToggle toggle)
            {
                toggle = PanelSectionToggle.CreateNewEntry(container);
                return PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                    toggle, container, BasisLocalization.Get(titleKey), showGroupTitle: false);
            }

            PanelToggle CreateGazeEffectToggle(PanelElementDescriptor group, string key, BasisSettingsBinding<bool> binding)
            {
                PanelToggle toggle = PanelToggle.CreateNewEntry(group.ContentParent);
                toggle.Descriptor.SetTitle(BasisLocalization.Get(key));
                toggle.Descriptor.SetTooltip(BasisLocalization.Get(key + ".tooltip"));
                toggle.AssignBinding(binding);
                return toggle;
            }

            // --- Display: what reaches the screen, and how often ---
            PanelElementDescriptor displayGroup = CreateSection("settings.graphics.group.display", out PanelSectionToggle displayToggle);

            dropdownResolution = PanelDropdown.CreateNewEntry(displayGroup.ContentParent);
            dropdownResolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.resolution"));
            dropdownResolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.resolution.tooltip"));
            uniqueResolutions = new List<Vector2Int>();
            resolutionOptions = new List<string>();

            foreach (Resolution res in Screen.resolutions)
            {
                Vector2Int size = new Vector2Int(res.width, res.height);
                if (!uniqueResolutions.Contains(size))
                {
                    uniqueResolutions.Add(size);
                    resolutionOptions.Add(size.x + " x " + size.y);
                }
            }

            dropdownResolution.AssignEntries(resolutionOptions);
            dropdownResolution.DropdownComponent.onValueChanged.AddListener(ResolutionChanged);
            SettingsProviderBottleneckHints.Mark(dropdownResolution, BasisFrameCostSide.Gpu);

            int currentIndex = Mathf.Max(0, uniqueResolutions.FindIndex(r => r.x == Screen.width && r.y == Screen.height));
            dropdownResolution.DropdownComponent.SetValueWithoutNotify(currentIndex);

            dropdownScreenMode = PanelDropdown.CreateNewEntry(displayGroup.ContentParent);
            // Screen mode entries stay as stable identifiers; GetScreenModeFromIndex
            // depends on fixed ordering, so these aren't localized.
            List<string> screenModeOptions = new List<string> { "Fullscreen", "Borderless Window", "Windowed" };

            dropdownScreenMode.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.screenMode"));
            dropdownScreenMode.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.screenMode.tooltip"));
            dropdownScreenMode.AssignLocalizedEntries(
                screenModeOptions,
                new List<string> { "settings.graphics.screenMode.fullscreen", "settings.graphics.screenMode.borderless", "settings.graphics.screenMode.windowed" });
            dropdownScreenMode.DropdownComponent.onValueChanged.AddListener(ScreenMode);
            dropdownScreenMode.DropdownComponent.SetValueWithoutNotify(GetIndexFromScreenMode(Screen.fullScreenMode));

            if (BasisDeviceManagement.IsUserInDesktop())
            {
                PanelDropdown dropdownVSync = PanelDropdown.CreateNewEntry(displayGroup.ContentParent);
                dropdownVSync.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.verticalSync"));
                dropdownVSync.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.verticalSync.tooltip"));
                dropdownVSync.AssignLocalizedEntries(
                    new List<string> { "On", "Capped", "Off", "Half" },
                    new List<string> { "ui.option.on", "settings.graphics.vsync.capped", "ui.option.off", "settings.graphics.vsync.half" },
                    new List<string> { "settings.graphics.vsync.on.tooltip", null, "settings.graphics.vsync.off.tooltip" });
                dropdownVSync.AssignBinding(BasisSettingsDefaults.VSync);

                PanelTextField fpsCapField = PanelTextField.CreateNewEntry(displayGroup.ContentParent);
                fpsCapField.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.frameRateCap"));
                fpsCapField.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.frameRateCap.tooltip"));
                fpsCapField.AssignBinding(BasisSettingsDefaults.VSyncCapFps);

                TMP_InputField fpsInput = fpsCapField._inputField;
                if (fpsInput != null)
                {
                    fpsInput.contentType = TMP_InputField.ContentType.IntegerNumber;
                    fpsInput.lineType = TMP_InputField.LineType.SingleLine;
                }

                fpsCapField.Descriptor.SetActive(dropdownVSync.Value == "Capped");

                dropdownVSync.OnValueChanged += (val) =>
                {
                    fpsCapField.Descriptor.SetActive(val == "Capped");
                    RebuildGroup(displayGroup);
                };
            }

            if (BasisDeviceManagement.IsCurrentModeVR())
            {
                PanelDropdown dropdownRefreshRate = PanelDropdown.CreateNewEntry(displayGroup.ContentParent);
                dropdownRefreshRate.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.refreshRate"));
                dropdownRefreshRate.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.refreshRate.tooltip"));
                dropdownRefreshRate.AssignLocalizedEntries(
                    new List<string> { "Auto", "72", "90", "120", "144" },
                    new List<string> { "settings.graphics.refreshRate.auto", "settings.graphics.refreshRate.72", "settings.graphics.refreshRate.90", "settings.graphics.refreshRate.120", "settings.graphics.refreshRate.144" },
                    new List<string> { "settings.graphics.refreshRate.auto.tooltip" });
                dropdownRefreshRate.AssignBinding(BasisSettingsDefaults.HeadsetRefreshRate);
            }

            PanelSlider sliderRenderResolution = PanelSlider.CreateEntryAndBind(
                displayGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.renderScale"), "", 0.5f, 1.5f, false, 3, ValueDisplayMode.percentageFromZero),
                BasisSettingsDefaults.RenderResolution);
            sliderRenderResolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.renderScale.tooltip"));

            // PanelToggle toggleDynamicResolution = PanelToggle.CreateNewEntry(displayGroup.ContentParent);
            // toggleDynamicResolution.AssignBinding(BasisSettingsDefaults.DynamicResolutionEnabled);
            // toggleDynamicResolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.dynamicResolution"));
            // toggleDynamicResolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.tooltip"));

            // PanelSlider sliderDynamicMinimum = PanelSlider.CreateEntryAndBind(
            //     displayGroup.ContentParent,
            //     new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.dynamicResolution.minimum"),
            //         "",
            //         0.25f, 1f, false, 3, ValueDisplayMode.Percentage),
            //     BasisSettingsDefaults.DynamicResolutionMinimumScale);
            // sliderDynamicMinimum.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.minimum.tooltip"));

            // PanelSlider sliderDynamicMaximum = PanelSlider.CreateEntryAndBind(
            //     displayGroup.ContentParent,
            //     new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.dynamicResolution.maximum"),
            //         "",
            //         0.5f, 1.5f, false, 3, ValueDisplayMode.Percentage),
            //     BasisSettingsDefaults.DynamicResolutionMaximumScale);
            // sliderDynamicMaximum.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.maximum.tooltip"));

            // PanelToggle toggleDynamicTargetOverride = PanelToggle.CreateNewEntry(displayGroup.ContentParent);
            // toggleDynamicTargetOverride.AssignBinding(BasisSettingsDefaults.DynamicResolutionTargetOverride);
            // toggleDynamicTargetOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.dynamicResolution.targetOverride"));
            // toggleDynamicTargetOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.targetOverride.tooltip"));

            // PanelSlider sliderDynamicTarget = PanelSlider.CreateEntryAndBind(
            //     displayGroup.ContentParent,
            //     new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.dynamicResolution.target"),
            //         "",
            //         30, 240, true, 0, ValueDisplayMode.Hz),
            //     BasisSettingsDefaults.DynamicResolutionTargetFrameRate);
            // sliderDynamicTarget.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dynamicResolution.target.tooltip"));

            // void ApplyDynamicResolutionVisibility()
            // {
            //     bool dynamicEnabled = toggleDynamicResolution.Value;
            //     sliderDynamicMinimum.Descriptor.SetActive(dynamicEnabled);
            //     sliderDynamicMaximum.Descriptor.SetActive(dynamicEnabled);
            //     toggleDynamicTargetOverride.Descriptor.SetActive(dynamicEnabled);
            //     sliderDynamicTarget.Descriptor.SetActive(dynamicEnabled && toggleDynamicTargetOverride.Value);
            // }
            // toggleDynamicResolution.OnValueChanged += (val) =>
            // {
            //     ApplyDynamicResolutionVisibility();
            //     RebuildGroup(displayGroup);
            // };
            // toggleDynamicTargetOverride.OnValueChanged += (val) =>
            // {
            //     ApplyDynamicResolutionVisibility();
            //     RebuildGroup(displayGroup);
            // };

            PanelDropdown dropdownHDR = PanelDropdown.CreateNewEntry(displayGroup.ContentParent);
            dropdownHDR.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.hdrSupport"));
            dropdownHDR.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.hdrSupport.tooltip"));
            dropdownHDR.AssignLocalizedEntries(
                new List<string> { "Off", "32bit", "64bit" },
                new List<string> { "ui.option.off", "settings.graphics.hdr.32bit", "settings.graphics.hdr.64bit" },
                new List<string> { "settings.graphics.hdr.off.tooltip" });
            dropdownHDR.AssignBinding(BasisSettingsDefaults.HDRSupport);

            PanelSlider sliderFieldOfView = PanelSlider.CreateEntryAndBind(
                displayGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.fov"),
                    "",
                    BasisSettingsDefaults.FOV_MIN, BasisSettingsDefaults.FOV_MAX, true, 0, ValueDisplayMode.Degrees),
                BasisSettingsDefaults.FieldOfView);
            sliderFieldOfView.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fov.tooltip"));

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(displayToggle, displayGroup, true,
                _ => RebuildGroup(displayGroup));

            // --- Quality: how detailed each frame is ---
            PanelElementDescriptor qualityGroup = CreateSection("settings.graphics.quality.title", out PanelSectionToggle qualityToggle);

            PanelDropdown dropdownQualityLevel = PanelDropdown.CreateNewEntry(qualityGroup.ContentParent);
            dropdownQualityLevel.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.qualityLevel"));
            dropdownQualityLevel.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.qualityLevel.tooltip"));
            dropdownQualityLevel.AssignLocalizedEntries(
                new List<string> { "Very Low", "Low", "Medium", "High", "Ultra" },
                new List<string> { "settings.graphics.quality.veryLow", "settings.graphics.quality.low", "settings.graphics.quality.medium", "settings.graphics.quality.high", "settings.graphics.quality.ultra" });
            dropdownQualityLevel.AssignBinding(BasisSettingsDefaults.QualityLevel);

            PanelDropdown dropdownOpaqueDownsampling = PanelDropdown.CreateNewEntry(qualityGroup.ContentParent);
            dropdownOpaqueDownsampling.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.opaqueDownsampling"));
            dropdownOpaqueDownsampling.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.opaqueDownsampling.tooltip"));
            dropdownOpaqueDownsampling.AssignLocalizedEntries(
                new List<string> { "None", "2x Bilinear", "4x Box", "4x Bilinear" },
                new List<string> { "settings.graphics.opaqueDownsampling.none", "settings.graphics.opaqueDownsampling.2xBilinear", "settings.graphics.opaqueDownsampling.4xBox", "settings.graphics.opaqueDownsampling.4xBilinear" },
                new List<string> { "settings.graphics.opaqueDownsampling.none.tooltip", "settings.graphics.opaqueDownsampling.2xBilinear.tooltip", "settings.graphics.opaqueDownsampling.4xBox.tooltip", "settings.graphics.opaqueDownsampling.4xBilinear.tooltip" });
            dropdownOpaqueDownsampling.AssignBinding(BasisSettingsDefaults.OpaqueDownsampling);

            PanelDropdown dropdownShadowQuality = PanelDropdown.CreateNewEntry(qualityGroup.ContentParent);
            dropdownShadowQuality.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.shadowQuality"));
            dropdownShadowQuality.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.shadowQuality.tooltip"));
            dropdownShadowQuality.AssignLocalizedEntries(
                new List<string> { "Very Low", "Low", "Medium", "High", "Ultra" },
                new List<string> { "settings.graphics.quality.veryLow", "settings.graphics.quality.low", "settings.graphics.quality.medium", "settings.graphics.quality.high", "settings.graphics.quality.ultra" });
            dropdownShadowQuality.AssignBinding(BasisSettingsDefaults.ShadowQuality);

            PanelDropdown dropdownAntialiasing = PanelDropdown.CreateNewEntry(qualityGroup.ContentParent);
            dropdownAntialiasing.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.antialiasing"));
            dropdownAntialiasing.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.antialiasing.tooltip"));
            List<string> antialiasingEntries = new List<string> { "Off","MSAA 2X","MSAA 4X","MSAA 8X","Linear","Point","FSR"/*,"STP"*/ };
            List<string> antialiasingKeys = new List<string> { "ui.option.off", "settings.graphics.aa.msaa2x", "settings.graphics.aa.msaa4x", "settings.graphics.aa.msaa8x", "settings.graphics.aa.linear", "settings.graphics.aa.point", "settings.graphics.aa.fsr" };
            for (int upscalerIndex = 0; upscalerIndex < SMModuleAntialiasingURP.TemporalUpscalerOptions.Length; upscalerIndex++)
            {
                if (SMModuleAntialiasingURP.IsUpscalerSupported(SMModuleAntialiasingURP.TemporalUpscalerOptions[upscalerIndex]))
                {
                    antialiasingEntries.Add(SMModuleAntialiasingURP.TemporalUpscalerOptions[upscalerIndex]);
                    antialiasingKeys.Add(SMModuleAntialiasingURP.TemporalUpscalerLabelKeys[upscalerIndex]);
                }
            }
            dropdownAntialiasing.AssignLocalizedEntries(antialiasingEntries, antialiasingKeys, new List<string> { "settings.graphics.aa.off.tooltip" });
            dropdownAntialiasing.AssignBinding(BasisSettingsDefaults.Antialiasing);
            if (dropdownAntialiasing.Index < 0)
            {
                dropdownAntialiasing.SetValueWithoutNotify(BasisSettingsDefaults.Antialiasing.DefaultValue.GetDefault());
            }

            PanelDropdown dropdownUpscalerQuality = PanelDropdown.CreateNewEntry(qualityGroup.ContentParent);
            dropdownUpscalerQuality.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.upscalerQuality"));
            dropdownUpscalerQuality.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.upscalerQuality.tooltip"));
            dropdownUpscalerQuality.AssignLocalizedEntries(new List<string>(SMModuleAntialiasingURP.UpscalerQualityOptions), new List<string>(SMModuleAntialiasingURP.UpscalerQualityLabelKeys));
            dropdownUpscalerQuality.AssignBinding(BasisSettingsDefaults.UpscalerQuality);
            dropdownUpscalerQuality.Descriptor.SetActive(SMModuleAntialiasingURP.IsTemporalUpscalerOption(dropdownAntialiasing.Value) && !BasisDeviceManagement.IsCurrentModeVR());

            PanelSlider sliderUpscalerSharpness = PanelSlider.CreateEntryAndBind(
                qualityGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.upscalerSharpness"),
                    "",
                    BasisSettingsDefaults.UPSCALER_SHARPNESS_MIN, BasisSettingsDefaults.UPSCALER_SHARPNESS_MAX, false, 0, ValueDisplayMode.Percentage),
                BasisSettingsDefaults.UpscalerSharpness);
            sliderUpscalerSharpness.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.upscalerSharpness.tooltip"));
            sliderUpscalerSharpness.Descriptor.SetActive(SMModuleAntialiasingURP.IsTemporalUpscalerOption(dropdownAntialiasing.Value));

            PanelDropdown dropdownDlssModel = PanelDropdown.CreateNewEntry(qualityGroup.ContentParent);
            dropdownDlssModel.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.dlssModel"));
            dropdownDlssModel.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.dlssModel.tooltip"));
            dropdownDlssModel.AssignLocalizedEntries(new List<string>(SMModuleAntialiasingURP.DlssModelOptions), new List<string>(SMModuleAntialiasingURP.DlssModelLabelKeys));
            dropdownDlssModel.AssignBinding(BasisSettingsDefaults.DlssModel);
            dropdownDlssModel.Descriptor.SetActive(SMModuleAntialiasingURP.IsDlssOption(dropdownAntialiasing.Value));

            dropdownAntialiasing.OnValueChanged += (val) =>
            {
                dropdownUpscalerQuality.Descriptor.SetActive(SMModuleAntialiasingURP.IsTemporalUpscalerOption(val) && !BasisDeviceManagement.IsCurrentModeVR());
                sliderUpscalerSharpness.Descriptor.SetActive(SMModuleAntialiasingURP.IsTemporalUpscalerOption(val));
                dropdownDlssModel.Descriptor.SetActive(SMModuleAntialiasingURP.IsDlssOption(val));
                RebuildGroup(qualityGroup);
            };

            PanelDropdown dropdownMemoryAllocation = PanelDropdown.CreateNewEntry(qualityGroup.ContentParent);
            dropdownMemoryAllocation.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.memoryAllocation"));
            dropdownMemoryAllocation.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.memoryAllocation.tooltip"));
            dropdownMemoryAllocation.AssignEntries(
                new List<string> { "Dynamic", "256", "512", "1024", "2048", "4096", "8192" },
                new List<string> { BasisLocalization.Get("settings.graphics.memoryAllocation.dynamic"), "256", "512", "1024", "2048", "4096", "8192" },
                new List<string> { BasisLocalization.Get("settings.graphics.memoryAllocation.dynamic.tooltip") });
            dropdownMemoryAllocation.AssignBinding(BasisSettingsDefaults.MemoryAllocation);

            PanelSlider sliderGlobalMeshLOD = PanelSlider.CreateEntryAndBind(
                qualityGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.worldLod"),
                    "",
                    0, 100, true, 0, ValueDisplayMode.Percentage),
                BasisSettingsDefaults.GlobalMeshLOD);
            sliderGlobalMeshLOD.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.worldLod.tooltip"));

            // Read once, when the GPU Resident Drawer is built at startup — the toggle saves now and
            // lands on the next launch. Not built at all where the drawer is off (Android, headless).
            if (BasisGpuOcclusionCulling.IsSupported)
            {
                PanelToggle toggleGpuOcclusionCulling = PanelToggle.CreateNewEntry(qualityGroup.ContentParent);
                toggleGpuOcclusionCulling.AssignBinding(BasisSettingsDefaults.UseGpuOcclusionCulling);
                toggleGpuOcclusionCulling.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.tooltip"));

                void SyncGpuOcclusionRestartNotice(bool _)
                {
                    toggleGpuOcclusionCulling.Descriptor.SetTitle(BasisGpuOcclusionCulling.NeedsRestart
                        ? BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart")
                        : BasisLocalization.Get("settings.graphics.gpuOcclusionCulling"));
                }

                SyncGpuOcclusionRestartNotice(false);
                BasisSettingsDefaults.UseGpuOcclusionCulling.OnChanged += SyncGpuOcclusionRestartNotice;
                toggleGpuOcclusionCulling.OnInstanceReleased += () =>
                    BasisSettingsDefaults.UseGpuOcclusionCulling.OnChanged -= SyncGpuOcclusionRestartNotice;

                // Offered on the control's own change only, so resetting the whole graphics tab
                // doesn't throw a relaunch prompt. Flipping back to the booted value clears
                // NeedsRestart and asks nothing.
                toggleGpuOcclusionCulling.OnValueChanged += _ =>
                {
                    if (!BasisGpuOcclusionCulling.NeedsRestart || !BasisAppRelaunch.IsSupported)
                    {
                        return;
                    }

                    if (BasisMainMenu.Instance == null)
                    {
                        return;
                    }

                    if (BasisMainMenu.Instance.Dialogue)
                    {
                        BasisMainMenu.Instance.Dialogue.ReleaseInstance();
                    }

                    BasisMainMenu.Instance.OpenDialogue(
                        BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.title"),
                        BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.prompt"),
                        BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.now"),
                        BasisLocalization.Get("settings.graphics.gpuOcclusionCulling.restart.later"),
                        accepted =>
                        {
                            if (accepted) BasisAppRelaunch.RebootAndReconnect();
                        });
                };
            }

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(qualityToggle, qualityGroup, true,
                _ => RebuildGroup(qualityGroup));

#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            {
                PanelSectionToggle giToggle = PanelSectionToggle.CreateNewEntry(container);
                PanelElementDescriptor giGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                    giToggle,
                    container,
                    BasisLocalization.Get("settings.graphics.gi.title"),
                    showGroupTitle: false);
                // Assigned with the fold below; declared here because the Unity lighting rows and the
                // relayout both read it before the fold exists.
                PanelElementDescriptor giAdvanced = null;

                PanelToggle toggleGi = PanelToggle.CreateNewEntry(giGroup.ContentParent);
                toggleGi.AssignBinding(BasisSettingsDefaults.UseGlobalIllumination);
                toggleGi.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.enable"));
                toggleGi.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.enable.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleGi, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownGiSolution = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiSolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.solution"));
                dropdownGiSolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.solution.tooltip"));
                // AssignLightingSolutionEntries(dropdownGiSolution, BasisLightingSolutions.HasUnityGlobalIllumination, BasisSettingsDefaults.GlobalIlluminationSolution);
                if (BasisLightingSolutions.PicksUnityGlobalIllumination(BasisSettingsDefaults.GlobalIlluminationSolution.RawValue)) { BasisSettingsDefaults.GlobalIlluminationSolution.SetValue(BasisLightingSolutions.SolutionBasis); }
                AssignLightingSolutionEntries(dropdownGiSolution, false, BasisSettingsDefaults.GlobalIlluminationSolution);
                SettingsProviderBottleneckHints.Mark(dropdownGiSolution, BasisFrameCostSide.Gpu);
                Action<bool> showUnityGi = SettingsProviderUnityLighting.BuildGlobalIllumination(giGroup.ContentParent, RebuildGiLayout);

                bool giCanTrace = BasisGlobalIlluminationRayContext.HardwareSupported;

                PanelDropdown dropdownGiMode = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiMode.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.mode"));
                dropdownGiMode.Descriptor.SetTooltip(WithRayTracingNote(BasisLocalization.Get("settings.graphics.gi.mode.tooltip"), giCanTrace));
                SMModuleGlobalIlluminationURP.AssignModeEntries(dropdownGiMode);
                dropdownGiMode.AssignBinding(BasisSettingsDefaults.GlobalIlluminationMode);
                SMModuleGlobalIlluminationURP.ShowRunningMode(dropdownGiMode);
                SettingsProviderBottleneckHints.Mark(dropdownGiMode, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownGiPathTracerBackend = null;
                if (BasisExternalRayTracer.BackendSelectable)
                {
                    dropdownGiPathTracerBackend = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                    dropdownGiPathTracerBackend.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.pathTracerBackend"));
                    dropdownGiPathTracerBackend.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.pathTracerBackend.tooltip"));
                    dropdownGiPathTracerBackend.AssignLocalizedEntries(
                        new List<string>(SMModuleGlobalIlluminationURP.PathTracerBackendOptions),
                        new List<string> { "settings.graphics.gi.pathTracerBackend.directx", "settings.graphics.gi.pathTracerBackend.vulkan" });
                    dropdownGiPathTracerBackend.AssignBinding(BasisSettingsDefaults.GlobalIlluminationPathTracerBackend);
                }

                PanelDropdown dropdownGiPathTracerGpu = null;
                if (BasisExternalRayTracer.AdapterSelectable)
                {
                    List<string> gpuEntries = new List<string> { BasisExternalRayTracer.AdapterDefault };
                    List<string> gpuLabels = new List<string> { BasisLocalization.Get("settings.graphics.gi.pathTracerGpu.sameAsGame") };
                    foreach (string gpu in BasisExternalRayTracer.Adapters) { gpuEntries.Add(gpu); gpuLabels.Add(gpu); }
                    string savedGpu = BasisSettingsDefaults.GlobalIlluminationPathTracerGpu.RawValue;
                    if (!string.IsNullOrEmpty(savedGpu) && !gpuEntries.Contains(savedGpu)) { gpuEntries.Add(savedGpu); gpuLabels.Add(savedGpu); }
                    dropdownGiPathTracerGpu = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                    dropdownGiPathTracerGpu.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.pathTracerGpu"));
                    dropdownGiPathTracerGpu.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.pathTracerGpu.tooltip"));
                    dropdownGiPathTracerGpu.AssignEntries(gpuEntries, gpuLabels);
                    dropdownGiPathTracerGpu.AssignBinding(BasisSettingsDefaults.GlobalIlluminationPathTracerGpu);
                }

                PanelToggle toggleGiPathTracerInProcess = null;
                if (BasisExternalRayTracer.IsWindows)
                {
                    toggleGiPathTracerInProcess = PanelToggle.CreateNewEntry(giGroup.ContentParent);
                    toggleGiPathTracerInProcess.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.pathTracerInProcess"));
                    toggleGiPathTracerInProcess.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.pathTracerInProcess.tooltip"));
                    toggleGiPathTracerInProcess.AssignBinding(BasisSettingsDefaults.GlobalIlluminationPathTracerInProcess);
                }

                PanelDropdown dropdownGiPathTracerRays = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiPathTracerRays.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.pathTracerRays"));
                dropdownGiPathTracerRays.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.pathTracerRays.tooltip"));
                dropdownGiPathTracerRays.AssignLocalizedEntries(
                    new List<string>(SMModuleGlobalIlluminationURP.PathTracerRayOptions),
                    new List<string> { "settings.graphics.gi.pathTracerRays.auto", "settings.graphics.gi.pathTracerRays.2", "settings.graphics.gi.pathTracerRays.4", "settings.graphics.gi.pathTracerRays.8", "settings.graphics.gi.pathTracerRays.16", "settings.graphics.gi.pathTracerRays.32" });
                dropdownGiPathTracerRays.AssignBinding(BasisSettingsDefaults.GlobalIlluminationPathTracerRays);
                SettingsProviderBottleneckHints.Mark(dropdownGiPathTracerRays, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownGiPathTracerAvatarRays = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiPathTracerAvatarRays.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.pathTracerAvatarRays"));
                dropdownGiPathTracerAvatarRays.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.pathTracerAvatarRays.tooltip"));
                dropdownGiPathTracerAvatarRays.AssignLocalizedEntries(
                    new List<string>(SMModuleGlobalIlluminationURP.PathTracerAvatarRayOptions),
                    new List<string> { "settings.graphics.gi.pathTracerAvatarRays.off", "settings.graphics.gi.pathTracerRays.2", "settings.graphics.gi.pathTracerRays.4", "settings.graphics.gi.pathTracerRays.8", "settings.graphics.gi.pathTracerRays.16" });
                dropdownGiPathTracerAvatarRays.AssignBinding(BasisSettingsDefaults.GlobalIlluminationPathTracerAvatarRays);
                SettingsProviderBottleneckHints.Mark(dropdownGiPathTracerAvatarRays, BasisFrameCostSide.Gpu);

                PanelToggle toggleGiPathTracerRestir = PanelToggle.CreateNewEntry(giGroup.ContentParent);
                toggleGiPathTracerRestir.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.pathTracerRestir"));
                toggleGiPathTracerRestir.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.pathTracerRestir.tooltip"));
                toggleGiPathTracerRestir.AssignBinding(BasisSettingsDefaults.GlobalIlluminationPathTracerRestir);
                SettingsProviderBottleneckHints.Mark(toggleGiPathTracerRestir, BasisFrameCostSide.Gpu);

                PanelToggle toggleGiWorldSpace = PanelToggle.CreateNewEntry(giGroup.ContentParent);
                toggleGiWorldSpace.AssignBinding(BasisSettingsDefaults.GlobalIlluminationWorldSpace);
                toggleGiWorldSpace.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.worldSpace"));
                toggleGiWorldSpace.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.worldSpace.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleGiWorldSpace, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownGiLayers = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiLayers.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.layers"));
                dropdownGiLayers.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.layers.tooltip"));
                dropdownGiLayers.AssignLocalizedEntries(
                    new List<string> { "Avatars", "World", "World And Avatars" },
                    new List<string> { "settings.graphics.gi.layers.avatars", "settings.graphics.gi.layers.world", "settings.graphics.gi.layers.worldAndAvatars" });
                dropdownGiLayers.AssignBinding(BasisSettingsDefaults.GlobalIlluminationLayers);
                SettingsProviderBottleneckHints.Mark(dropdownGiLayers, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownGiSkinned = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiSkinned.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.skinned"));
                dropdownGiSkinned.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.skinned.tooltip"));
                dropdownGiSkinned.AssignLocalizedEntries(
                    new List<string> { "Off", "Proxy" },
                    new List<string> { "settings.graphics.gi.skinned.off", "settings.graphics.gi.skinned.proxy" });
                dropdownGiSkinned.AssignBinding(BasisSettingsDefaults.GlobalIlluminationSkinnedMeshes);
                SettingsProviderBottleneckHints.Mark(dropdownGiSkinned, BasisFrameCostSide.Cpu);

                PanelDropdown dropdownGiQuality = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiQuality.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.quality"));
                dropdownGiQuality.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.quality.tooltip"));
                dropdownGiQuality.AssignLocalizedEntries(
                    new List<string> { "Low", "Medium", "High", "Ultra" },
                    new List<string> { "settings.graphics.quality.low", "settings.graphics.quality.medium", "settings.graphics.quality.high", "settings.graphics.quality.ultra" });
                dropdownGiQuality.AssignBinding(BasisSettingsDefaults.GlobalIlluminationQuality);
                SettingsProviderBottleneckHints.Mark(dropdownGiQuality, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownGiResolution = PanelDropdown.CreateNewEntry(giGroup.ContentParent);
                dropdownGiResolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.resolution"));
                dropdownGiResolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.resolution.tooltip"));
                dropdownGiResolution.AssignEntries(GiResolutionValues, GiResolutionLabels(false));
                dropdownGiResolution.AssignBinding(BasisSettingsDefaults.GlobalIlluminationResolution);
                SettingsProviderBottleneckHints.Mark(dropdownGiResolution, BasisFrameCostSide.Gpu);

                PanelSlider sliderGiIntensity = PanelSlider.CreateEntryAndBind(
                    giGroup.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.intensity"),
                        "",
                        BasisSettingsDefaults.GI_INTENSITY_MIN,
                        BasisSettingsDefaults.GI_INTENSITY_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationIntensity);
                sliderGiIntensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.intensity.tooltip"));


                // The tracing internals live behind their own fold. They are the values that were fixed
                // constants until an artifact needed explaining, and moving one is how you find out which
                // of them is responsible - but none of them is a setting anybody should need to touch to
                // get a good picture, so they do not sit in front of the people who do not.
                PanelSectionToggle giAdvancedToggle = PanelSectionToggle.CreateNewEntry(giGroup.ContentParent);
                giAdvanced = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                    giAdvancedToggle,
                    giGroup.ContentParent,
                    BasisLocalization.Get("settings.graphics.gi.advanced"),
                    showGroupTitle: false);
                PanelSlider sliderGiSaturation = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.saturation"),
                        "",
                        BasisSettingsDefaults.GI_SATURATION_MIN,
                        BasisSettingsDefaults.GI_SATURATION_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationSaturation);
                sliderGiSaturation.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.saturation.tooltip"));

                PanelSlider sliderGiObscurance = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.obscurance"),
                        "",
                        BasisSettingsDefaults.GI_OBSCURANCE_MIN,
                        BasisSettingsDefaults.GI_OBSCURANCE_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationObscurance);
                sliderGiObscurance.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.obscurance.tooltip"));

                PanelSlider sliderGiRayLength = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.rayLength"),
                        "",
                        BasisSettingsDefaults.GI_RAY_LENGTH_MIN,
                        BasisSettingsDefaults.GI_RAY_LENGTH_MAX,
                        false, 1, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationRayLength);
                sliderGiRayLength.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.rayLength.tooltip"));
                SettingsProviderBottleneckHints.Mark(sliderGiRayLength, BasisFrameCostSide.Gpu);

                PanelToggle toggleGiCascadeOverride = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiCascadeOverride.AssignBinding(BasisSettingsDefaults.GlobalIlluminationCascadeOverride);
                toggleGiCascadeOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.cascadeOverride"));
                toggleGiCascadeOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.cascadeOverride.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleGiCascadeOverride, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownGiCascadeSpacing = PanelDropdown.CreateNewEntry(giAdvanced.ContentParent);
                dropdownGiCascadeSpacing.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.cascadeSpacing"));
                dropdownGiCascadeSpacing.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.cascadeSpacing.tooltip"));
                dropdownGiCascadeSpacing.AssignEntries(new List<string>(SMModuleGlobalIlluminationURP.CascadeSpacingOptions));
                dropdownGiCascadeSpacing.AssignBinding(BasisSettingsDefaults.GlobalIlluminationCascadeSpacing);
                SettingsProviderBottleneckHints.Mark(dropdownGiCascadeSpacing, BasisFrameCostSide.Gpu);

                PanelSlider sliderGiCascadeCount = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.cascadeCount"),
                        "",
                        BasisSettingsDefaults.GI_CASCADE_COUNT_MIN,
                        BasisSettingsDefaults.GI_CASCADE_COUNT_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationCascadeCount);
                sliderGiCascadeCount.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.cascadeCount.tooltip"));

                PanelSlider sliderGiCascadeSteps = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.cascadeSteps"),
                        "",
                        BasisSettingsDefaults.GI_CASCADE_STEPS_MIN,
                        BasisSettingsDefaults.GI_CASCADE_STEPS_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationCascadeSteps);
                sliderGiCascadeSteps.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.cascadeSteps.tooltip"));
                SettingsProviderBottleneckHints.Mark(sliderGiCascadeSteps, BasisFrameCostSide.Gpu);

                PanelSlider sliderGiWorldLevels = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.worldLevels"),
                        "",
                        BasisSettingsDefaults.GI_WORLD_LEVELS_MIN,
                        BasisSettingsDefaults.GI_WORLD_LEVELS_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationWorldLevels);
                sliderGiWorldLevels.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.worldLevels.tooltip"));
                SettingsProviderBottleneckHints.Mark(sliderGiWorldLevels, BasisFrameCostSide.Gpu);

                PanelSlider sliderGiWorldVoxelSize = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.worldVoxelSize"),
                        "",
                        BasisSettingsDefaults.GI_WORLD_VOXEL_SIZE_MIN,
                        BasisSettingsDefaults.GI_WORLD_VOXEL_SIZE_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationWorldVoxelSize);
                sliderGiWorldVoxelSize.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.worldVoxelSize.tooltip"));

                PanelToggle toggleGiCascadeMergeFix = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiCascadeMergeFix.AssignBinding(BasisSettingsDefaults.GlobalIlluminationCascadeMergeFix);
                toggleGiCascadeMergeFix.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.cascadeMergeFix"));
                toggleGiCascadeMergeFix.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.cascadeMergeFix.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleGiCascadeMergeFix, BasisFrameCostSide.Gpu);

                PanelToggle toggleGiWideBlur = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiWideBlur.AssignBinding(BasisSettingsDefaults.GlobalIlluminationWideBlur);
                toggleGiWideBlur.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.wideBlur"));
                toggleGiWideBlur.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.wideBlur.tooltip"));

                PanelToggle toggleGiAlternateEyes = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiAlternateEyes.AssignBinding(BasisSettingsDefaults.GlobalIlluminationAlternateEyes);
                toggleGiAlternateEyes.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.alternateEyes"));
                toggleGiAlternateEyes.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.alternateEyes.tooltip"));

                PanelToggle toggleGiTemporal = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiTemporal.AssignBinding(BasisSettingsDefaults.GlobalIlluminationTemporalFilter);
                toggleGiTemporal.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.temporalFilter"));
                toggleGiTemporal.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.temporalFilter.tooltip"));

                PanelSlider sliderGiTemporalResponse = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.temporalResponse"),
                        "",
                        BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MIN,
                        BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationTemporalResponse);
                sliderGiTemporalResponse.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.temporalResponse.tooltip"));

                PanelDropdown dropdownGiFallback = PanelDropdown.CreateNewEntry(giAdvanced.ContentParent);
                dropdownGiFallback.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.fallback"));
                dropdownGiFallback.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.fallback.tooltip"));
                dropdownGiFallback.AssignLocalizedEntries(
                    new List<string> { "None", "Sky", "Reflection Probe" },
                    new List<string> { "settings.graphics.gi.fallback.none", "settings.graphics.gi.fallback.sky", "settings.graphics.gi.fallback.probe" });
                dropdownGiFallback.AssignBinding(BasisSettingsDefaults.GlobalIlluminationFallback);

                // Ray traced only - screen space has no per-surface baked-emissive flag to check, it just
                // reads whatever is already on screen.
                PanelToggle toggleGiIgnoreBakedEmission = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiIgnoreBakedEmission.AssignBinding(BasisSettingsDefaults.GlobalIlluminationIgnoreBakedEmission);
                toggleGiIgnoreBakedEmission.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.ignoreBakedEmission"));
                toggleGiIgnoreBakedEmission.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.ignoreBakedEmission.tooltip"));

                // Both modes: a lightmapped surface's own bounce and occlusion are already in its lightmap,
                // and this is how much of the realtime effect it still receives on top.
                PanelSlider sliderGiLightmappedReceive = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.lightmappedReceive"),
                        "",
                        BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MIN,
                        BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationLightmappedReceive);
                sliderGiLightmappedReceive.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.lightmappedReceive.tooltip"));

                PanelToggle toggleGiRayReuse = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiRayReuse.AssignBinding(BasisSettingsDefaults.GlobalIlluminationRayReuse);
                toggleGiRayReuse.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.rayReuse"));
                toggleGiRayReuse.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.rayReuse.tooltip"));

                PanelToggle toggleGiEmitters = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiEmitters.AssignBinding(BasisSettingsDefaults.GlobalIlluminationEmitters);
                toggleGiEmitters.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.emitters"));
                toggleGiEmitters.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.emitters.tooltip"));

                PanelSlider sliderGiEmitterIntensity = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.emitterIntensity"),
                        "",
                        BasisSettingsDefaults.GI_EMITTER_INTENSITY_MIN,
                        BasisSettingsDefaults.GI_EMITTER_INTENSITY_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationEmitterIntensity);
                sliderGiEmitterIntensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.emitterIntensity.tooltip"));

                PanelToggle toggleGiReflectionProbes = PanelToggle.CreateNewEntry(giAdvanced.ContentParent);
                toggleGiReflectionProbes.AssignBinding(BasisSettingsDefaults.GlobalIlluminationReflectionProbes);
                toggleGiReflectionProbes.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.gi.reflectionProbes"));
                toggleGiReflectionProbes.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.reflectionProbes.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleGiReflectionProbes, BasisFrameCostSide.Gpu);

                PanelSlider sliderGiObscuranceRadius = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.obscuranceRadius"),
                        "",
                        BasisSettingsDefaults.GI_OBSCURANCE_RADIUS_MIN,
                        BasisSettingsDefaults.GI_OBSCURANCE_RADIUS_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationObscuranceRadius);
                sliderGiObscuranceRadius.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.obscuranceRadius.tooltip"));

                PanelSlider sliderGiFadeDistance = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.fadeDistance"),
                        "",
                        BasisSettingsDefaults.GI_FADE_DISTANCE_MIN,
                        BasisSettingsDefaults.GI_FADE_DISTANCE_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationFadeDistance);
                sliderGiFadeDistance.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.fadeDistance.tooltip"));

                PanelSlider sliderGiNormalBias = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.normalBias"),
                        "",
                        BasisSettingsDefaults.GI_NORMAL_BIAS_MIN,
                        BasisSettingsDefaults.GI_NORMAL_BIAS_MAX,
                        false, 3, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationNormalBias);
                sliderGiNormalBias.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.normalBias.tooltip"));

                PanelSlider sliderGiDistanceBias = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.distanceBias"),
                        "",
                        BasisSettingsDefaults.GI_DISTANCE_BIAS_MIN,
                        BasisSettingsDefaults.GI_DISTANCE_BIAS_MAX,
                        false, 4, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationDistanceBias);
                sliderGiDistanceBias.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.distanceBias.tooltip"));

                PanelSlider sliderGiBounceThreshold = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.bounceThreshold"),
                        "",
                        BasisSettingsDefaults.GI_BOUNCE_THRESHOLD_MIN,
                        BasisSettingsDefaults.GI_BOUNCE_THRESHOLD_MAX,
                        false, 3, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationBounceThreshold);
                sliderGiBounceThreshold.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.bounceThreshold.tooltip"));

                PanelSlider sliderGiFireflyClamp = PanelSlider.CreateEntryAndBind(
                    giAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.fireflyClamp"),
                        "",
                        BasisSettingsDefaults.GI_FIREFLY_CLAMP_MIN,
                        BasisSettingsDefaults.GI_FIREFLY_CLAMP_MAX,
                        false, 1, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationFireflyClamp);
                sliderGiFireflyClamp.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.fireflyClamp.tooltip"));

                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(giAdvancedToggle, giAdvanced, false,
                    _ => RebuildGiLayout());

                void SetGiRowsActive(bool val)
                {
                    bool basisSolution = !BasisLightingSolutions.PicksUnityGlobalIllumination(dropdownGiSolution.Value);
                    bool basis = val && basisSolution;
                    bool rayTraced = basis && giCanTrace && dropdownGiMode.Value == "Ray Traced";
                    // dropdownGiSolution.Descriptor.SetActive(val);
                    dropdownGiSolution.Descriptor.SetActive(false);
                    showUnityGi(val && !basis);
                    dropdownGiMode.Descriptor.SetActive(basisSolution);
                    bool pathTracedPicked = basisSolution && dropdownGiMode.Value == "Path Traced (Baked)";
                    bool pathTraced = basis && pathTracedPicked;
                    if (dropdownGiPathTracerBackend != null) { dropdownGiPathTracerBackend.Descriptor.SetActive(pathTracedPicked); }
                    if (dropdownGiPathTracerGpu != null) { dropdownGiPathTracerGpu.Descriptor.SetActive(pathTracedPicked); }
                    dropdownGiPathTracerRays.Descriptor.SetActive(pathTraced);
                    dropdownGiPathTracerAvatarRays.Descriptor.SetActive(pathTraced);
                    toggleGiPathTracerRestir.Descriptor.SetActive(pathTraced);
                    bool cascades = basis && !rayTraced;
                    toggleGiWorldSpace.Descriptor.SetActive(cascades);
                    sliderGiWorldLevels.Descriptor.SetActive(cascades && toggleGiWorldSpace.Value);
                    sliderGiWorldVoxelSize.Descriptor.SetActive(cascades && toggleGiWorldSpace.Value);
                    toggleGiCascadeOverride.Descriptor.SetActive(cascades);
                    dropdownGiCascadeSpacing.Descriptor.SetActive(cascades && toggleGiCascadeOverride.Value);
                    sliderGiCascadeCount.Descriptor.SetActive(cascades && toggleGiCascadeOverride.Value);
                    sliderGiCascadeSteps.Descriptor.SetActive(cascades && toggleGiCascadeOverride.Value);
                    toggleGiCascadeMergeFix.Descriptor.SetActive(cascades && toggleGiCascadeOverride.Value);
                    // Both of these describe what goes into the acceleration structure, which only the ray
                    // traced path builds. On screen space the trace walks the depth buffer, so neither has
                    // anything to act on and showing them promises a control that does nothing.
                    dropdownGiLayers.Descriptor.SetActive(rayTraced);
                    dropdownGiSkinned.Descriptor.SetActive(rayTraced);
                    dropdownGiQuality.Descriptor.SetActive(basis);
                    dropdownGiResolution.Descriptor.SetActive(basis);
                    if (basis) { dropdownGiResolution.AssignEntries(GiResolutionValues, GiResolutionLabels(pathTraced)); }
                    sliderGiIntensity.Descriptor.SetActive(basis);
                    sliderGiSaturation.Descriptor.SetActive(basis);
                    sliderGiObscurance.Descriptor.SetActive(basis);
                    sliderGiRayLength.Descriptor.SetActive(basis);
                    toggleGiWideBlur.Descriptor.SetActive(basis);
                    toggleGiAlternateEyes.Descriptor.SetActive(cascades);
                    toggleGiTemporal.Descriptor.SetActive(basis);
                    sliderGiTemporalResponse.Descriptor.SetActive(basis && toggleGiTemporal.Value);
                    dropdownGiFallback.Descriptor.SetActive(basis);
                    toggleGiIgnoreBakedEmission.Descriptor.SetActive(rayTraced);
                    sliderGiLightmappedReceive.Descriptor.SetActive(basis);
                    toggleGiRayReuse.Descriptor.SetActive(basis && !rayTraced);
                    toggleGiEmitters.Descriptor.SetActive(basis);
                    sliderGiEmitterIntensity.Descriptor.SetActive(basis && toggleGiEmitters.Value);
                    toggleGiReflectionProbes.Descriptor.SetActive(basis);

                    // The fold itself goes with the effect, so turning global illumination off does not
                    // leave a section header standing over nothing.
                    giAdvancedToggle.Descriptor.SetActive(basis);

                    // Obscurance radius, fade distance and the firefly ceiling are read by both traces.
                    sliderGiObscuranceRadius.Descriptor.SetActive(basis);
                    sliderGiFadeDistance.Descriptor.SetActive(basis);
                    sliderGiFireflyClamp.Descriptor.SetActive(basis);

                    // The ray origin offsets and the bounce cutoff only exist on the traced path - the
                    // screen space march walks the depth buffer and has no ray origin to push off a surface.
                    sliderGiNormalBias.Descriptor.SetActive(rayTraced);
                    sliderGiDistanceBias.Descriptor.SetActive(rayTraced);
                    sliderGiBounceThreshold.Descriptor.SetActive(rayTraced);
                }

                // Innermost open card first: from the Advanced fold when it is showing, so a row toggled
                // inside it resizes the fold, then giGroup, then the page.
                void RebuildGiLayout() =>
                    PanelElementDescriptor.RebuildLayoutChain(
                        giAdvanced != null && giAdvanced.gameObject.activeInHierarchy ? giAdvanced.ContentParent : giGroup.ContentParent,
                        container);

                SetGiRowsActive(toggleGi.Value);
                dropdownGiMode.OnValueChanged += (_) =>
                {
                    SetGiRowsActive(toggleGi.Value);
                    RebuildGiLayout();
                };
                toggleGiWorldSpace.OnValueChanged += (_) =>
                {
                    SetGiRowsActive(toggleGi.Value);
                    RebuildGiLayout();
                };
                toggleGiCascadeOverride.OnValueChanged += (_) =>
                {
                    SetGiRowsActive(toggleGi.Value);
                    RebuildGiLayout();
                };
                toggleGiTemporal.OnValueChanged += (_) =>
                {
                    SetGiRowsActive(toggleGi.Value);
                    RebuildGiLayout();
                };
                toggleGiEmitters.OnValueChanged += (_) =>
                {
                    SetGiRowsActive(toggleGi.Value);
                    RebuildGiLayout();
                };
                dropdownGiSolution.OnValueChanged += (_) =>
                {
                    SetGiRowsActive(toggleGi.Value);
                    RebuildGiLayout();
                };
                toggleGi.OnValueChanged += (val) =>
                {
                    SetGiRowsActive(val);
                    RebuildGiLayout();
                };

                if (Application.platform == RuntimePlatform.Android)
                {
                    toggleGi.SetInteractable(false, BasisLocalization.Get("settings.graphics.gi.unsupported"));
                }

                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(giToggle, giGroup, false,
                    _ => RebuildGiLayout());
            }

            {
                PanelSectionToggle reflectionsToggle = PanelSectionToggle.CreateNewEntry(container);
                PanelElementDescriptor reflectionsGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                    reflectionsToggle,
                    container,
                    BasisLocalization.Get("settings.graphics.reflections.title"),
                    showGroupTitle: false);

                PanelToggle toggleWorldReflections = PanelToggle.CreateNewEntry(reflectionsGroup.ContentParent);
                toggleWorldReflections.AssignBinding(BasisSettingsDefaults.GlobalIlluminationWorldReflections);
                toggleWorldReflections.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.reflections.world"));
                toggleWorldReflections.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.reflections.world.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleWorldReflections, BasisFrameCostSide.Gpu);

                PanelToggle toggleReflections = PanelToggle.CreateNewEntry(reflectionsGroup.ContentParent);
                toggleReflections.AssignBinding(BasisSettingsDefaults.GlobalIlluminationSpecular);
                toggleReflections.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.reflections.enable"));
                toggleReflections.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.reflections.enable.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleReflections, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownReflectionsSolution = PanelDropdown.CreateNewEntry(reflectionsGroup.ContentParent);
                dropdownReflectionsSolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.reflections.solution"));
                dropdownReflectionsSolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.reflections.solution.tooltip"));
                AssignLightingSolutionEntries(dropdownReflectionsSolution, BasisLightingSolutions.HasUnityReflections, BasisSettingsDefaults.ReflectionsSolution);
                SettingsProviderBottleneckHints.Mark(dropdownReflectionsSolution, BasisFrameCostSide.Gpu);
                Action<bool> showUnityReflections = SettingsProviderUnityLighting.BuildReflections(reflectionsGroup.ContentParent, RebuildReflectionsLayout);

                bool reflectionsCanTrace = BasisGlobalIlluminationRayContext.HardwareSupported;

                PanelDropdown dropdownReflectionsMode = PanelDropdown.CreateNewEntry(reflectionsGroup.ContentParent);
                dropdownReflectionsMode.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.reflections.mode"));
                dropdownReflectionsMode.Descriptor.SetTooltip(WithRayTracingNote(BasisLocalization.Get("settings.graphics.reflections.mode.tooltip"), reflectionsCanTrace));
                dropdownReflectionsMode.AssignLocalizedEntries(
                    new List<string> { "Screen Space", "Ray Traced" },
                    new List<string> { "settings.graphics.gi.mode.screenSpace", "settings.graphics.gi.mode.rayTraced" });
                dropdownReflectionsMode.AssignBinding(BasisSettingsDefaults.ReflectionsMode);
                SettingsProviderBottleneckHints.Mark(dropdownReflectionsMode, BasisFrameCostSide.Gpu);

                PanelSlider sliderReflectionsIntensity = PanelSlider.CreateEntryAndBind(
                    reflectionsGroup.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.specularIntensity"),
                        "",
                        BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MIN,
                        BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationSpecularIntensity);
                sliderReflectionsIntensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.specularIntensity.tooltip"));

                PanelSlider sliderReflectionsMaxRoughness = PanelSlider.CreateEntryAndBind(
                    reflectionsGroup.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.specularMaxRoughness"),
                        "",
                        BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MIN,
                        BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness);
                sliderReflectionsMaxRoughness.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.specularMaxRoughness.tooltip"));

                PanelSlider sliderReflectionsRayLength = PanelSlider.CreateEntryAndBind(
                    reflectionsGroup.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.specularRayLength"),
                        "",
                        BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MIN,
                        BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationSpecularRayLength);
                sliderReflectionsRayLength.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.specularRayLength.tooltip"));
                SettingsProviderBottleneckHints.Mark(sliderReflectionsRayLength, BasisFrameCostSide.Gpu);

                PanelSlider sliderReflectionsFadeDistance = PanelSlider.CreateEntryAndBind(
                    reflectionsGroup.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.gi.specularFadeDistance"),
                        "",
                        BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MIN,
                        BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance);
                sliderReflectionsFadeDistance.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.gi.specularFadeDistance.tooltip"));

                void SetReflectionRowsActive(bool val)
                {
                    bool basis = val && !BasisLightingSolutions.PicksUnityReflections(dropdownReflectionsSolution.Value);
                    dropdownReflectionsSolution.Descriptor.SetActive(val);
                    showUnityReflections(val && !basis);
                    dropdownReflectionsMode.Descriptor.SetActive(basis);
                    sliderReflectionsIntensity.Descriptor.SetActive(basis);
                    sliderReflectionsMaxRoughness.Descriptor.SetActive(basis);
                    sliderReflectionsRayLength.Descriptor.SetActive(basis);
                    sliderReflectionsFadeDistance.Descriptor.SetActive(basis);
                }

                void RebuildReflectionsLayout() =>
                    PanelElementDescriptor.RebuildLayoutChain(reflectionsGroup.ContentParent, container);

                SetReflectionRowsActive(toggleReflections.Value);
                dropdownReflectionsSolution.OnValueChanged += (_) =>
                {
                    SetReflectionRowsActive(toggleReflections.Value);
                    RebuildReflectionsLayout();
                };
                toggleReflections.OnValueChanged += (val) =>
                {
                    SetReflectionRowsActive(val);
                    RebuildReflectionsLayout();
                };

                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(reflectionsToggle, reflectionsGroup, false,
                    _ => RebuildReflectionsLayout());
            }
#endif

#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            {
                PanelSectionToggle rtaoToggle = PanelSectionToggle.CreateNewEntry(container);
                PanelElementDescriptor rtaoGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                    rtaoToggle,
                    container,
                    BasisLocalization.Get("settings.graphics.rtao.title"),
                    showGroupTitle: false);
                // Assigned with the fold below, read earlier by the relayout (same as giAdvanced).
                PanelElementDescriptor rtaoAdvanced = null;

                PanelToggle toggleRtao = PanelToggle.CreateNewEntry(rtaoGroup.ContentParent);
                toggleRtao.AssignBinding(BasisSettingsDefaults.UseRayTracedAmbientOcclusion);
                toggleRtao.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.enable"));
                toggleRtao.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.enable.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleRtao, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownRtaoSolution = PanelDropdown.CreateNewEntry(rtaoGroup.ContentParent);
                dropdownRtaoSolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.solution"));
                dropdownRtaoSolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.solution.tooltip"));
                AssignLightingSolutionEntries(dropdownRtaoSolution, BasisLightingSolutions.HasUnityAmbientOcclusion, BasisSettingsDefaults.AmbientOcclusionSolution);
                SettingsProviderBottleneckHints.Mark(dropdownRtaoSolution, BasisFrameCostSide.Gpu);
                Action<bool> showUnityAo = SettingsProviderUnityLighting.BuildAmbientOcclusion(rtaoGroup.ContentParent, RebuildRtaoLayout);

                bool rtaoCanTrace = Basis.Rendering.RTAO.BasisRTAOContext.HardwareSupported;

                PanelDropdown dropdownRtaoMode = PanelDropdown.CreateNewEntry(rtaoGroup.ContentParent);
                dropdownRtaoMode.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.mode"));
                dropdownRtaoMode.Descriptor.SetTooltip(WithRayTracingNote(BasisLocalization.Get("settings.graphics.rtao.mode.tooltip"), rtaoCanTrace));
                dropdownRtaoMode.AssignLocalizedEntries(
                    new List<string> { "Screen Space", "Ray Traced" },
                    new List<string> { "settings.graphics.rtao.mode.screenSpace", "settings.graphics.rtao.mode.rayTraced" });
                dropdownRtaoMode.AssignBinding(BasisSettingsDefaults.RayTracedAmbientOcclusionMode);
                SettingsProviderBottleneckHints.Mark(dropdownRtaoMode, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownRtaoQuality = PanelDropdown.CreateNewEntry(rtaoGroup.ContentParent);
                dropdownRtaoQuality.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.quality"));
                dropdownRtaoQuality.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.quality.tooltip"));
                dropdownRtaoQuality.AssignLocalizedEntries(
                    new List<string> { "Low", "Medium", "High", "Ultra" },
                    new List<string> { "settings.graphics.quality.low", "settings.graphics.quality.medium", "settings.graphics.quality.high", "settings.graphics.quality.ultra" });
                dropdownRtaoQuality.AssignBinding(BasisSettingsDefaults.RayTracedAmbientOcclusionQuality);
                SettingsProviderBottleneckHints.Mark(dropdownRtaoQuality, BasisFrameCostSide.Gpu);

                PanelSlider sliderRtaoIntensity = PanelSlider.CreateEntryAndBind(
                    rtaoGroup.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.intensity"),
                        "",
                        BasisSettingsDefaults.RTAO_INTENSITY_MIN,
                        BasisSettingsDefaults.RTAO_INTENSITY_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionIntensity);
                sliderRtaoIntensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.intensity.tooltip"));

                PanelSlider sliderRtaoRadius = PanelSlider.CreateEntryAndBind(
                    rtaoGroup.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.radius"),
                        "",
                        BasisSettingsDefaults.RTAO_RADIUS_MIN,
                        BasisSettingsDefaults.RTAO_RADIUS_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionRadius);
                sliderRtaoRadius.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.radius.tooltip"));
                SettingsProviderBottleneckHints.Mark(sliderRtaoRadius, BasisFrameCostSide.Gpu);

                AddDeveloperGizmoToggle(rtaoGroup.ContentParent, "settings.developer.avatarProxy", BasisSettingsDefaults.GizmoAvatarProxy);


                // Same fold, same reason as global illumination: these were fixed values on the renderer
                // feature, and moving one is how you find out which of them owns an artifact. The ray
                // start offsets matter more here than they look - avatars are traced as capsules rather
                // than as their real mesh, so a ray leaving a visible body surface can start inside that
                // body's capsule and report itself fully occluded.
                PanelSectionToggle rtaoAdvancedToggle = PanelSectionToggle.CreateNewEntry(rtaoGroup.ContentParent);
                rtaoAdvanced = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                    rtaoAdvancedToggle,
                    rtaoGroup.ContentParent,
                    BasisLocalization.Get("settings.graphics.rtao.advanced"),
                    showGroupTitle: false);
                PanelDropdown dropdownRtaoApply = PanelDropdown.CreateNewEntry(rtaoAdvanced.ContentParent);
                dropdownRtaoApply.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.apply"));
                dropdownRtaoApply.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.apply.tooltip"));
                dropdownRtaoApply.AssignLocalizedEntries(
                    new List<string> { "Lighting", "Final Image" },
                    new List<string> { "settings.graphics.rtao.apply.lighting", "settings.graphics.rtao.apply.finalImage" });
                dropdownRtaoApply.AssignBinding(BasisSettingsDefaults.RayTracedAmbientOcclusionApply);

                PanelDropdown dropdownRtaoDenoise = PanelDropdown.CreateNewEntry(rtaoAdvanced.ContentParent);
                dropdownRtaoDenoise.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.denoise"));
                dropdownRtaoDenoise.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.denoise.tooltip"));
                dropdownRtaoDenoise.AssignLocalizedEntries(
                    new List<string> { "Off", "Standard", "High", "Maximum" },
                    new List<string> { "ui.option.off", "settings.graphics.rtao.denoise.standard", "settings.graphics.rtao.denoise.high", "settings.graphics.rtao.denoise.maximum" });
                dropdownRtaoDenoise.AssignBinding(BasisSettingsDefaults.RayTracedAmbientOcclusionDenoise);
                SettingsProviderBottleneckHints.Mark(dropdownRtaoDenoise, BasisFrameCostSide.Gpu);

                PanelSlider sliderRtaoDirect = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.directStrength"),
                        "",
                        BasisSettingsDefaults.RTAO_DIRECT_STRENGTH_MIN,
                        BasisSettingsDefaults.RTAO_DIRECT_STRENGTH_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionDirectStrength);
                sliderRtaoDirect.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.directStrength.tooltip"));

                PanelToggle toggleRtaoOtherCameras = PanelToggle.CreateNewEntry(rtaoAdvanced.ContentParent);
                toggleRtaoOtherCameras.AssignBinding(BasisSettingsDefaults.RayTracedAmbientOcclusionOtherCameras);
                toggleRtaoOtherCameras.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.otherCameras"));
                toggleRtaoOtherCameras.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.otherCameras.tooltip"));
                SettingsProviderBottleneckHints.Mark(toggleRtaoOtherCameras, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownRtaoLayers = PanelDropdown.CreateNewEntry(rtaoAdvanced.ContentParent);
                dropdownRtaoLayers.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.layers"));
                dropdownRtaoLayers.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.layers.tooltip"));
                dropdownRtaoLayers.AssignLocalizedEntries(
                    new List<string> { "Avatars", "World", "World And Avatars" },
                    new List<string> { "settings.graphics.rtao.layers.avatars", "settings.graphics.rtao.layers.world", "settings.graphics.rtao.layers.worldAndAvatars" });
                dropdownRtaoLayers.AssignBinding(BasisSettingsDefaults.RayTracedAmbientOcclusionLayers);
                SettingsProviderBottleneckHints.Mark(dropdownRtaoLayers, BasisFrameCostSide.Gpu);

                PanelDropdown dropdownRtaoSkinned = PanelDropdown.CreateNewEntry(rtaoAdvanced.ContentParent);
                dropdownRtaoSkinned.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.rtao.skinned"));
                dropdownRtaoSkinned.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.skinned.tooltip"));
                dropdownRtaoSkinned.AssignLocalizedEntries(
                    new List<string> { "Off", "Proxy" },
                    new List<string> { "settings.graphics.rtao.skinned.off", "settings.graphics.rtao.skinned.proxy" });
                dropdownRtaoSkinned.AssignBinding(BasisSettingsDefaults.RayTracedAmbientOcclusionSkinnedMeshes);
                SettingsProviderBottleneckHints.Mark(dropdownRtaoSkinned, BasisFrameCostSide.Cpu);

                PanelSlider sliderRtaoNormalBias = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.normalBias"),
                        "",
                        BasisSettingsDefaults.RTAO_NORMAL_BIAS_MIN,
                        BasisSettingsDefaults.RTAO_NORMAL_BIAS_MAX,
                        false, 3, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionNormalBias);
                sliderRtaoNormalBias.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.normalBias.tooltip"));

                PanelSlider sliderRtaoDistanceBias = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.distanceBias"),
                        "",
                        BasisSettingsDefaults.RTAO_DISTANCE_BIAS_MIN,
                        BasisSettingsDefaults.RTAO_DISTANCE_BIAS_MAX,
                        false, 4, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionDistanceBias);
                sliderRtaoDistanceBias.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.distanceBias.tooltip"));

                PanelSlider sliderRtaoFalloff = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.falloff"),
                        "",
                        BasisSettingsDefaults.RTAO_FALLOFF_MIN,
                        BasisSettingsDefaults.RTAO_FALLOFF_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionFalloff);
                sliderRtaoFalloff.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.falloff.tooltip"));

                PanelSlider sliderRtaoPower = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.power"),
                        "",
                        BasisSettingsDefaults.RTAO_POWER_MIN,
                        BasisSettingsDefaults.RTAO_POWER_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionPower);
                sliderRtaoPower.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.power.tooltip"));

                PanelSlider sliderRtaoFadeStart = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.fadeStart"),
                        "",
                        BasisSettingsDefaults.RTAO_FADE_MIN,
                        BasisSettingsDefaults.RTAO_FADE_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionFadeStart);
                sliderRtaoFadeStart.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.fadeStart.tooltip"));

                PanelSlider sliderRtaoFadeEnd = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.fadeEnd"),
                        "",
                        BasisSettingsDefaults.RTAO_FADE_MIN,
                        BasisSettingsDefaults.RTAO_FADE_MAX,
                        false, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionFadeEnd);
                sliderRtaoFadeEnd.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.fadeEnd.tooltip"));

                PanelSlider sliderRtaoSpecularRelief = PanelSlider.CreateEntryAndBind(
                    rtaoAdvanced.ContentParent,
                    new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.rtao.specularRelief"),
                        "",
                        BasisSettingsDefaults.RTAO_SPECULAR_RELIEF_MIN,
                        BasisSettingsDefaults.RTAO_SPECULAR_RELIEF_MAX,
                        false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RayTracedAmbientOcclusionSpecularRelief);
                sliderRtaoSpecularRelief.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.rtao.specularRelief.tooltip"));

                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(rtaoAdvancedToggle, rtaoAdvanced, false,
                    _ => RebuildRtaoLayout());

                void SetRtaoRowsActive(bool val)
                {
                    bool basis = val && !BasisLightingSolutions.PicksUnityAmbientOcclusion(dropdownRtaoSolution.Value);
                    showUnityAo(val && !basis);
                    bool tracesGeometry = basis && rtaoCanTrace && Basis.Rendering.RTAO.BasisRTAOTracing.IsRayTraced(
                        Basis.Rendering.RTAO.BasisRTAOTracing.Resolve(Basis.Rendering.RTAO.BasisRTAOSettingsMap.ReadMode(dropdownRtaoMode.Value)));
                    dropdownRtaoSolution.Descriptor.SetActive(val);
                    dropdownRtaoMode.Descriptor.SetActive(basis);
                    dropdownRtaoQuality.Descriptor.SetActive(basis);
                    sliderRtaoIntensity.Descriptor.SetActive(basis);
                    sliderRtaoRadius.Descriptor.SetActive(basis);
                    dropdownRtaoApply.Descriptor.SetActive(basis);
                    dropdownRtaoDenoise.Descriptor.SetActive(basis);
                    // Occlusion On Direct Light only means anything on the lighting path; the final image
                    // multiply dims everything by definition.
                    bool throughLighting = basis && dropdownRtaoApply.Value != "Final Image";
                    sliderRtaoDirect.Descriptor.SetActive(throughLighting);
                    toggleRtaoOtherCameras.Descriptor.SetActive(basis);
                    // Both describe the acceleration structure, which only the traced path builds. On the
                    // screen space estimator there is no structure for either to fill or filter, and a GPU
                    // that cannot trace runs the estimator whatever the mode row says, so tracesGeometry -
                    // not the dropdown alone - is what decides these.
                    dropdownRtaoLayers.Descriptor.SetActive(tracesGeometry);
                    dropdownRtaoSkinned.Descriptor.SetActive(tracesGeometry);

                    // The fold goes with the effect, so switching occlusion off does not leave a section
                    // header standing over nothing.
                    rtaoAdvancedToggle.Descriptor.SetActive(basis);

                    // Falloff, contrast, the distance fade and the gloss relief shape the result whichever
                    // way it was gathered, so they stay for the screen space estimator too.
                    sliderRtaoFalloff.Descriptor.SetActive(basis);
                    sliderRtaoPower.Descriptor.SetActive(basis);
                    sliderRtaoFadeStart.Descriptor.SetActive(basis);
                    sliderRtaoFadeEnd.Descriptor.SetActive(basis);
                    sliderRtaoSpecularRelief.Descriptor.SetActive(basis);

                    // The ray start offsets only exist where there are rays. The screen space estimator
                    // marches the depth buffer and has no origin to push off a surface.
                    sliderRtaoNormalBias.Descriptor.SetActive(tracesGeometry);
                    sliderRtaoDistanceBias.Descriptor.SetActive(tracesGeometry);
                }

                // Innermost open card first, as with global illumination.
                void RebuildRtaoLayout() =>
                    PanelElementDescriptor.RebuildLayoutChain(
                        rtaoAdvanced != null && rtaoAdvanced.gameObject.activeInHierarchy ? rtaoAdvanced.ContentParent : rtaoGroup.ContentParent,
                        container);

                SetRtaoRowsActive(toggleRtao.Value);
                dropdownRtaoSolution.OnValueChanged += (_) =>
                {
                    SetRtaoRowsActive(toggleRtao.Value);
                    RebuildRtaoLayout();
                };
                dropdownRtaoApply.OnValueChanged += (_) =>
                {
                    SetRtaoRowsActive(toggleRtao.Value);
                    RebuildRtaoLayout();
                };
                dropdownRtaoMode.OnValueChanged += (_) =>
                {
                    SetRtaoRowsActive(toggleRtao.Value);
                    RebuildRtaoLayout();
                };
                toggleRtao.OnValueChanged += (val) =>
                {
                    SetRtaoRowsActive(val);
                    RebuildRtaoLayout();
                };

                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(rtaoToggle, rtaoGroup, false,
                    _ => RebuildRtaoLayout());
            }
#endif

            // --- Avatars: how far, how many and how detailed other players are ---
            PanelElementDescriptor avatarsGroup = CreateSection("settings.graphics.group.avatars", out PanelSectionToggle avatarsToggle);

            // Visibility limits first: how far and how many, before how detailed.
            PanelSlider sliderAvatarRange = PanelSlider.CreateEntryAndBind(
                avatarsGroup.ContentParent,
                PanelSlider.SliderSettings.Distance(BasisLocalization.Get("settings.general.avatarRange"), 250),
                BasisSettingsDefaults.AvatarRange);
            sliderAvatarRange.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.avatarRange.tooltip"));

            PanelToggle toggleRangeIndicator = PanelToggle.CreateNewEntry(avatarsGroup.ContentParent);
            toggleRangeIndicator.AssignBinding(BasisSettingsDefaults.AvatarRangeIndicator);
            toggleRangeIndicator.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.avatarRangeIndicator"));
            toggleRangeIndicator.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.avatarRangeIndicator.tooltip"));

            PanelToggle toggleLimitAvatars = PanelToggle.CreateNewEntry(avatarsGroup.ContentParent);
            toggleLimitAvatars.AssignBinding(BasisSettingsDefaults.UseMaxVisibleAvatars);
            toggleLimitAvatars.Descriptor.SetTitle(BasisLocalization.Get("settings.general.limitAvatars"));
            toggleLimitAvatars.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.limitAvatars.tooltip"));

            PanelSlider sliderMaxVisibleAvatars = PanelSlider.CreateEntryAndBind(
                avatarsGroup.ContentParent,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.general.maxAvatars"), 0, 250, true, 0, ValueDisplayMode.Raw),
                BasisSettingsDefaults.MaxVisibleAvatars);
            sliderMaxVisibleAvatars.Descriptor.SetTooltip(BasisLocalization.Get("settings.general.maxAvatars.tooltip"));

            sliderMaxVisibleAvatars.Descriptor.SetActive(toggleLimitAvatars.Value);
            toggleLimitAvatars.OnValueChanged += (val) =>
            {
                sliderMaxVisibleAvatars.Descriptor.SetActive(val);
                RebuildGroup(avatarsGroup);
            };

            PanelSlider sliderMeshLOD = PanelSlider.CreateEntryAndBind(
                avatarsGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.avatarLod"),
                    "",
                    0, 1, false, 3, ValueDisplayMode.Percentage),
                BasisSettingsDefaults.AvatarMeshLOD);
            sliderMeshLOD.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.avatarLod.tooltip"));

            PanelToggle toggleAvatarSkinLod = PanelToggle.CreateNewEntry(avatarsGroup.ContentParent);
            toggleAvatarSkinLod.AssignBinding(BasisSettingsDefaults.UseAvatarSkinLod);
            toggleAvatarSkinLod.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.avatarSkinLod"));
            toggleAvatarSkinLod.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.avatarSkinLod.tooltip"));

            PanelToggle toggleAvatarShadowLod = PanelToggle.CreateNewEntry(avatarsGroup.ContentParent);
            toggleAvatarShadowLod.AssignBinding(BasisSettingsDefaults.UseAvatarShadowLod);
            toggleAvatarShadowLod.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.avatarShadowLod"));
            toggleAvatarShadowLod.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.avatarShadowLod.tooltip"));

            PanelSlider sliderPoseLod = PanelSlider.CreateEntryAndBind(
                avatarsGroup.ContentParent,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.graphics.poseLod.bias"), 0, 5, true, 0, ValueDisplayMode.Raw),
                BasisSettingsDefaults.PoseLOD);
            sliderPoseLod.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.poseLod.bias.tooltip"));

            PanelToggle toggleAvatarVisibilityCull = PanelToggle.CreateNewEntry(avatarsGroup.ContentParent);
            toggleAvatarVisibilityCull.AssignBinding(BasisSettingsDefaults.UseAvatarVisibilityCull);
            toggleAvatarVisibilityCull.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.avatarVisibilityCull"));
            toggleAvatarVisibilityCull.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.avatarVisibilityCull.tooltip"));

            PanelToggle toggleLocalHeadBlendShapes = PanelToggle.CreateNewEntry(avatarsGroup.ContentParent);
            toggleLocalHeadBlendShapes.AssignBinding(BasisSettingsDefaults.LocalHeadBlendShapes);
            toggleLocalHeadBlendShapes.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.localHeadBlendShapes"));
            toggleLocalHeadBlendShapes.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.localHeadBlendShapes.tooltip"));

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(avatarsToggle, avatarsGroup, false,
                _ => RebuildGroup(avatarsGroup));

            // --- Foveated rendering: only where there is something to offer; on desktop only with Show Developer Tab ---
            if (BasisDeviceManagement.IsCurrentModeVR() || (BasisVariableRateShadingFeature.IsSupported && BasisSettingsDefaults.ShowDeveloperTab.RawValue))
            {
                PanelElementDescriptor foveatedGroup = CreateSection("settings.graphics.group.foveated", out PanelSectionToggle foveatedToggle);

                if (BasisDeviceManagement.IsCurrentModeVR())
                {
                    PanelSlider sliderFoveatedRendering = PanelSlider.CreateEntryAndBind(
                        foveatedGroup.ContentParent,
                        new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.foveated"),
                            "",
                            0, 1, false, 1, ValueDisplayMode.Percentage),
                        BasisSettingsDefaults.FoveatedRendering);
                    sliderFoveatedRendering.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.foveated.tooltip"));
                }

                // Gaze-foveated variable rate shading: Direct3D12, or Direct3D11 on NVIDIA; the rows are not built elsewhere.
                if (BasisVariableRateShadingFeature.IsSupported)
                {
                    PanelToggle toggleVrsVr = PanelToggle.CreateNewEntry(foveatedGroup.ContentParent);
                    toggleVrsVr.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.vrs"));
                    toggleVrsVr.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.vrs.tooltip"));
                    toggleVrsVr.AssignBinding(BasisSettingsDefaults.DevVariableRateShading);

                    PanelSlider sliderVrsInner = PanelSlider.CreateEntryAndBind(
                        foveatedGroup.ContentParent,
                        new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.vrs.inner"),
                            "",
                            BasisSettingsDefaults.VRS_RADIUS_MIN, BasisSettingsDefaults.VRS_RADIUS_MAX, false, 0, ValueDisplayMode.Percentage),
                        BasisSettingsDefaults.VrsFovealInnerRadius);
                    sliderVrsInner.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.vrs.inner.tooltip"));

                    PanelSlider sliderVrsOuter = PanelSlider.CreateEntryAndBind(
                        foveatedGroup.ContentParent,
                        new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.vrs.outer"),
                            "",
                            BasisSettingsDefaults.VRS_RADIUS_MIN, BasisSettingsDefaults.VRS_RADIUS_MAX, false, 0, ValueDisplayMode.Percentage),
                        BasisSettingsDefaults.VrsFovealOuterRadius);
                    sliderVrsOuter.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.vrs.outer.tooltip"));

                    PanelToggle toggleVrsAdaptive = PanelToggle.CreateNewEntry(foveatedGroup.ContentParent);
                    toggleVrsAdaptive.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.vrs.adaptive"));
                    toggleVrsAdaptive.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.vrs.adaptive.tooltip"));
                    toggleVrsAdaptive.AssignBinding(BasisSettingsDefaults.VrsContentAdaptive);

                    PanelToggle[] gazeEffectToggles =
                    {
                        CreateGazeEffectToggle(foveatedGroup, "settings.graphics.vrs.gazeReflections", BasisSettingsDefaults.GazeFoveateReflections),
                        CreateGazeEffectToggle(foveatedGroup, "settings.graphics.vrs.gazeFog", BasisSettingsDefaults.GazeFoveateFog),
                        CreateGazeEffectToggle(foveatedGroup, "settings.graphics.vrs.gazeGI", BasisSettingsDefaults.GazeFoveateGI),
                        CreateGazeEffectToggle(foveatedGroup, "settings.graphics.vrs.gazeRtGI", BasisSettingsDefaults.GazeFoveateRayTracedGI),
                    };

                    sliderVrsInner.Descriptor.SetActive(toggleVrsVr.Value);
                    sliderVrsOuter.Descriptor.SetActive(toggleVrsVr.Value);
                    toggleVrsAdaptive.Descriptor.SetActive(toggleVrsVr.Value);
                    foreach (PanelToggle t in gazeEffectToggles) t.Descriptor.SetActive(toggleVrsVr.Value);
                    toggleVrsVr.OnValueChanged += (val) =>
                    {
                        sliderVrsInner.Descriptor.SetActive(val);
                        sliderVrsOuter.Descriptor.SetActive(val);
                        toggleVrsAdaptive.Descriptor.SetActive(val);
                        foreach (PanelToggle t in gazeEffectToggles) t.Descriptor.SetActive(val);
                        RebuildGroup(foveatedGroup);
                    };
                }

                PanelSectionToggleHelpers.FinalizeCollapsibleGroup(foveatedToggle, foveatedGroup, false,
                    _ => RebuildGroup(foveatedGroup));
            }

            // --- Effect overrides (bloom / fog / motion blur / mirror / camera clip) ---
            // Dedicated content-parent (not the flat/sibling-sweep style) so this outer toggle only
            // ever shows/hides ONE container. The flat style re-registers and force-syncs every direct
            // child's active state on every outer toggle, which stomps each override's own independent
            // expand/collapse state now that they are nested PanelSectionToggles rather than plain rows.
            PanelSectionToggle overridesToggle = PanelSectionToggle.CreateNewEntry(container);
            PanelElementDescriptor overridesGroup = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(
                overridesToggle,
                container,
                BasisLocalization.Get("settings.graphics.overrides.title"),
                showGroupTitle: false);
            RectTransform overridesContent = overridesGroup.ContentParent;

            // Each override nests its own card inside overridesGroup, so every rebuild starts from
            // that override's own card (RebuildGroup) and walks out through overridesGroup.

            // --- Accessibility: Bloom Override ---
            PanelSectionToggle bloomToggle = PanelSectionToggle.CreateNewEntry(overridesContent);
            bloomToggle.SetTitle(BasisLocalization.Get("settings.graphics.bloom.title"));
            PanelElementDescriptor bloomGroup =
                PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, overridesContent);

            PanelToggle toggleBloomOverride = PanelToggle.CreateNewEntry(bloomGroup.ContentParent);
            toggleBloomOverride.AssignBinding(BasisSettingsDefaults.UseBloomOverride);
            toggleBloomOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.bloom.override"));
            toggleBloomOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.bloom.override.tooltip"));

            PanelSlider sliderBloomIntensity = PanelSlider.CreateEntryAndBind(
                bloomGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.bloom.intensity"),
                    "",
                    BasisSettingsDefaults.BLOOM_INTENSITY_MIN,
                    BasisSettingsDefaults.BLOOM_INTENSITY_MAX,
                    false, 2, ValueDisplayMode.Raw),
                BasisSettingsDefaults.BloomIntensity);
            sliderBloomIntensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.bloom.intensity.tooltip"));

            sliderBloomIntensity.Descriptor.SetActive(toggleBloomOverride.Value);
            toggleBloomOverride.OnValueChanged += (val) =>
            {
                sliderBloomIntensity.Descriptor.SetActive(val);
                RebuildGroup(bloomGroup);
            };
            bloomToggle.RegisterContentContainer(bloomGroup);
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(bloomToggle, bloomGroup, false,
                _ => RebuildGroup(bloomGroup));

            // --- Accessibility: Volumetric Fog Override ---
            PanelSectionToggle fogToggle = PanelSectionToggle.CreateNewEntry(overridesContent);
            fogToggle.SetTitle(BasisLocalization.Get("settings.graphics.fog.title"));
            PanelElementDescriptor fogGroup =
                PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, overridesContent);

            PanelToggle toggleFogOverride = PanelToggle.CreateNewEntry(fogGroup.ContentParent);
            toggleFogOverride.AssignBinding(BasisSettingsDefaults.UseVolumetricFogOverride);
            toggleFogOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.override"));
            toggleFogOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.override.tooltip"));

            PanelSlider sliderFogDensity = PanelSlider.CreateEntryAndBind(
                fogGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.fog.density"),
                    "",
                    BasisSettingsDefaults.FOG_DENSITY_MIN,
                    BasisSettingsDefaults.FOG_DENSITY_MAX,
                    false, 2, ValueDisplayMode.Raw),
                BasisSettingsDefaults.VolumetricFogDensity);
            sliderFogDensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.density.tooltip"));

            sliderFogDensity.Descriptor.SetActive(toggleFogOverride.Value);
            toggleFogOverride.OnValueChanged += (val) =>
            {
                sliderFogDensity.Descriptor.SetActive(val);
                RebuildGroup(fogGroup);
            };

            PanelToggle toggleFogBakedAPV = PanelToggle.CreateNewEntry(fogGroup.ContentParent);
            toggleFogBakedAPV.AssignBinding(BasisSettingsDefaults.VolumetricFogBakedAPV);
            toggleFogBakedAPV.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.bakedapv"));
            toggleFogBakedAPV.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.bakedapv.tooltip"));

            PanelDropdown dropdownFogResolution = PanelDropdown.CreateNewEntry(fogGroup.ContentParent);
            dropdownFogResolution.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.resolution"));
            dropdownFogResolution.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.resolution.tooltip"));
            dropdownFogResolution.AssignLocalizedEntries(
                new List<string> { "Full", "Half", "Quarter" },
                new List<string> { "settings.graphics.fog.resolution.full", "settings.graphics.fog.resolution.half", "settings.graphics.fog.resolution.quarter" });
            dropdownFogResolution.AssignBinding(BasisSettingsDefaults.VolumetricFogResolution);

            PanelSlider sliderFogMaxSteps = PanelSlider.CreateEntryAndBind(
                fogGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.fog.maxSteps"),
                    "",
                    BasisSettingsDefaults.FOG_MAX_STEPS_MIN,
                    BasisSettingsDefaults.FOG_MAX_STEPS_MAX,
                    true, 0, ValueDisplayMode.Raw),
                BasisSettingsDefaults.VolumetricFogMaxSteps);
            sliderFogMaxSteps.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.maxSteps.tooltip"));

            PanelSlider sliderFogBlur = PanelSlider.CreateEntryAndBind(
                fogGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.fog.blur"),
                    "",
                    BasisSettingsDefaults.FOG_BLUR_ITERATIONS_MIN,
                    BasisSettingsDefaults.FOG_BLUR_ITERATIONS_MAX,
                    true, 0, ValueDisplayMode.Raw),
                BasisSettingsDefaults.VolumetricFogBlurIterations);
            sliderFogBlur.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.blur.tooltip"));

            PanelToggle toggleFogTemporal = PanelToggle.CreateNewEntry(fogGroup.ContentParent);
            toggleFogTemporal.AssignBinding(BasisSettingsDefaults.VolumetricFogTemporal);
            toggleFogTemporal.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.temporal"));
            toggleFogTemporal.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.temporal.tooltip"));

            PanelToggle toggleFogFroxels = PanelToggle.CreateNewEntry(fogGroup.ContentParent);
            toggleFogFroxels.AssignBinding(BasisSettingsDefaults.VolumetricFogFroxels);
            toggleFogFroxels.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.froxels"));
            toggleFogFroxels.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.froxels.tooltip"));

            PanelToggle toggleFogAnalyticDepth = PanelToggle.CreateNewEntry(fogGroup.ContentParent);
            toggleFogAnalyticDepth.AssignBinding(BasisSettingsDefaults.VolumetricFogAnalyticDepth);
            toggleFogAnalyticDepth.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.analyticDepth"));
            toggleFogAnalyticDepth.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.analyticDepth.tooltip"));

            PanelToggle toggleFogScaleSteps = PanelToggle.CreateNewEntry(fogGroup.ContentParent);
            toggleFogScaleSteps.AssignBinding(BasisSettingsDefaults.VolumetricFogScaleSteps);
            toggleFogScaleSteps.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.scaleSteps"));
            toggleFogScaleSteps.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.scaleSteps.tooltip"));

            PanelToggle toggleFogSunTrims = PanelToggle.CreateNewEntry(fogGroup.ContentParent);
            toggleFogSunTrims.AssignBinding(BasisSettingsDefaults.VolumetricFogSunTrims);
            toggleFogSunTrims.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.sunTrims"));
            toggleFogSunTrims.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.sunTrims.tooltip"));

            PanelDropdown dropdownFogFroxelGrid = PanelDropdown.CreateNewEntry(fogGroup.ContentParent);
            dropdownFogFroxelGrid.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.fog.froxelGrid"));
            dropdownFogFroxelGrid.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.fog.froxelGrid.tooltip"));
            dropdownFogFroxelGrid.AssignLocalizedEntries(
                new List<string> { BasisSettingsDefaults.FogFroxelGridAuto, "Fine", "Balanced", "Coarse" },
                new List<string> { "settings.graphics.fog.froxelGrid.auto", "settings.graphics.fog.froxelGrid.fine", "settings.graphics.fog.froxelGrid.balanced", "settings.graphics.fog.froxelGrid.coarse" });
            dropdownFogFroxelGrid.AssignBinding(BasisSettingsDefaults.VolumetricFogFroxelGrid);

            fogToggle.RegisterContentContainer(fogGroup);
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(fogToggle, fogGroup, false,
                _ => RebuildGroup(fogGroup));

            // --- Accessibility: Motion Blur Override ---
            PanelSectionToggle motionBlurToggle = PanelSectionToggle.CreateNewEntry(overridesContent);
            motionBlurToggle.SetTitle(BasisLocalization.Get("settings.graphics.motionBlur.title"));
            PanelElementDescriptor motionBlurGroup =
                PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, overridesContent);

            PanelToggle toggleMotionBlurOverride = PanelToggle.CreateNewEntry(motionBlurGroup.ContentParent);
            toggleMotionBlurOverride.AssignBinding(BasisSettingsDefaults.UseMotionBlurOverride);
            toggleMotionBlurOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.motionBlur.override"));
            toggleMotionBlurOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.motionBlur.override.tooltip"));

            PanelSlider sliderMotionBlurIntensity = PanelSlider.CreateEntryAndBind(
                motionBlurGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.motionBlur.intensity"),
                    "",
                    BasisSettingsDefaults.MOTION_BLUR_INTENSITY_MIN,
                    BasisSettingsDefaults.MOTION_BLUR_INTENSITY_MAX,
                    false, 2, ValueDisplayMode.Raw),
                BasisSettingsDefaults.MotionBlurIntensity);
            sliderMotionBlurIntensity.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.motionBlur.intensity.tooltip"));

            PanelSlider sliderMotionBlurClamp = PanelSlider.CreateEntryAndBind(
                motionBlurGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.motionBlur.clamp"),
                    "",
                    BasisSettingsDefaults.MOTION_BLUR_CLAMP_MIN,
                    BasisSettingsDefaults.MOTION_BLUR_CLAMP_MAX,
                    false, 3, ValueDisplayMode.Raw),
                BasisSettingsDefaults.MotionBlurClamp);
            sliderMotionBlurClamp.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.motionBlur.clamp.tooltip"));

            PanelDropdown dropdownMotionBlurQuality = PanelDropdown.CreateNewEntry(motionBlurGroup.ContentParent);
            dropdownMotionBlurQuality.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.motionBlur.quality"));
            dropdownMotionBlurQuality.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.motionBlur.quality.tooltip"));
            dropdownMotionBlurQuality.AssignLocalizedEntries(
                new List<string> { "Low", "Medium", "High" },
                new List<string> { "settings.graphics.quality.low", "settings.graphics.quality.medium", "settings.graphics.quality.high" });
            dropdownMotionBlurQuality.AssignBinding(BasisSettingsDefaults.MotionBlurQuality);

            PanelDropdown dropdownMotionBlurMode = PanelDropdown.CreateNewEntry(motionBlurGroup.ContentParent);
            dropdownMotionBlurMode.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.motionBlur.mode"));
            dropdownMotionBlurMode.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.motionBlur.mode.tooltip"));
            dropdownMotionBlurMode.AssignLocalizedEntries(
                new List<string> { "Camera Only", "Camera And Objects" },
                new List<string> { "settings.graphics.motionBlur.mode.cameraOnly", "settings.graphics.motionBlur.mode.cameraAndObjects" });
            dropdownMotionBlurMode.AssignBinding(BasisSettingsDefaults.MotionBlurMode);

            sliderMotionBlurIntensity.Descriptor.SetActive(toggleMotionBlurOverride.Value);
            sliderMotionBlurClamp.Descriptor.SetActive(toggleMotionBlurOverride.Value);
            dropdownMotionBlurQuality.Descriptor.SetActive(toggleMotionBlurOverride.Value);
            dropdownMotionBlurMode.Descriptor.SetActive(toggleMotionBlurOverride.Value);
            toggleMotionBlurOverride.OnValueChanged += (val) =>
            {
                sliderMotionBlurIntensity.Descriptor.SetActive(val);
                sliderMotionBlurClamp.Descriptor.SetActive(val);
                dropdownMotionBlurQuality.Descriptor.SetActive(val);
                dropdownMotionBlurMode.Descriptor.SetActive(val);
                RebuildGroup(motionBlurGroup);
            };
            motionBlurToggle.RegisterContentContainer(motionBlurGroup);
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(motionBlurToggle, motionBlurGroup, false,
                _ => RebuildGroup(motionBlurGroup));

            // --- Mirror Quality Override ---
            PanelSectionToggle mirrorToggle = PanelSectionToggle.CreateNewEntry(overridesContent);
            mirrorToggle.SetTitle(BasisLocalization.Get("settings.graphics.mirrorQuality.title"));
            PanelElementDescriptor mirrorGroup =
                PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, overridesContent);

            PanelToggle toggleMirrorOverride = PanelToggle.CreateNewEntry(mirrorGroup.ContentParent);
            toggleMirrorOverride.AssignBinding(BasisSettingsDefaults.UseMirrorQualityOverride);
            toggleMirrorOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.mirrorQuality.override"));
            toggleMirrorOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorQuality.override.tooltip"));

            PanelDropdown dropdownMirrorQuality = PanelDropdown.CreateNewEntry(mirrorGroup.ContentParent);
            dropdownMirrorQuality.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.mirrorResolution"));
            dropdownMirrorQuality.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorResolution.tooltip"));
            dropdownMirrorQuality.AssignEntries(new List<string> { "256", "512", "1024", "2048", "4096", "8192" }, null, new List<string>
            {
                BasisLocalization.Get("settings.graphics.mirrorResolution.256.tooltip"),
                BasisLocalization.Get("settings.graphics.mirrorResolution.512.tooltip"),
                BasisLocalization.Get("settings.graphics.mirrorResolution.1024.tooltip"),
                BasisLocalization.Get("settings.graphics.mirrorResolution.2048.tooltip"),
                BasisLocalization.Get("settings.graphics.mirrorResolution.4096.tooltip"),
                BasisLocalization.Get("settings.graphics.mirrorResolution.8192.tooltip")
            });
            dropdownMirrorQuality.AssignBinding(BasisSettingsDefaults.MirrorQuality);

            dropdownMirrorQuality.Descriptor.SetActive(toggleMirrorOverride.Value);
            toggleMirrorOverride.OnValueChanged += (val) =>
            {
                dropdownMirrorQuality.Descriptor.SetActive(val);
                RebuildGroup(mirrorGroup);
            };

            PanelDropdown dropdownMirrorCap = PanelDropdown.CreateNewEntry(mirrorGroup.ContentParent);
            dropdownMirrorCap.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.mirrorCap"));
            dropdownMirrorCap.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorCap.tooltip"));
            dropdownMirrorCap.AssignEntries(new List<string> { BasisSettingsDefaults.MirrorAuto, "512", "768", "1024", "2048" });
            dropdownMirrorCap.AssignBinding(BasisSettingsDefaults.MirrorResolutionCap);

            PanelSlider sliderMirrorLodBias = PanelSlider.CreateEntryAndBind(
                mirrorGroup.ContentParent,
                new PanelSlider.SliderSettings(BasisLocalization.Get("settings.graphics.mirrorLodBias"),
                    "",
                    0.25f, 1f, false, 2, ValueDisplayMode.Raw),
                BasisSettingsDefaults.MirrorLodBias);
            sliderMirrorLodBias.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorLodBias.tooltip"));

            PanelDropdown dropdownMirrorDepth = PanelDropdown.CreateNewEntry(mirrorGroup.ContentParent);
            dropdownMirrorDepth.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.mirrorDepth"));
            dropdownMirrorDepth.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorDepth.tooltip"));
            dropdownMirrorDepth.AssignEntries(new List<string> { BasisSettingsDefaults.MirrorAuto, "16", "24", "32" });
            dropdownMirrorDepth.AssignBinding(BasisSettingsDefaults.MirrorDepthBits);

            PanelDropdown dropdownMirrorMsaa = PanelDropdown.CreateNewEntry(mirrorGroup.ContentParent);
            dropdownMirrorMsaa.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.mirrorMsaa"));
            dropdownMirrorMsaa.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorMsaa.tooltip"));
            dropdownMirrorMsaa.AssignEntries(new List<string> { BasisSettingsDefaults.MirrorAuto, "2", "4", "8" });
            dropdownMirrorMsaa.AssignBinding(BasisSettingsDefaults.MirrorMsaaFloor);

            PanelToggle toggleMirrorRateTiers = PanelToggle.CreateNewEntry(mirrorGroup.ContentParent);
            toggleMirrorRateTiers.AssignBinding(BasisSettingsDefaults.MirrorDistanceRateTiers);
            toggleMirrorRateTiers.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.mirrorRateTiers"));
            toggleMirrorRateTiers.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorRateTiers.tooltip"));

            PanelToggle toggleMirrorDepthGuard = PanelToggle.CreateNewEntry(mirrorGroup.ContentParent);
            toggleMirrorDepthGuard.AssignBinding(BasisSettingsDefaults.MirrorDepthPrecisionGuard);
            toggleMirrorDepthGuard.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.mirrorDepthGuard"));
            toggleMirrorDepthGuard.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.mirrorDepthGuard.tooltip"));

            mirrorToggle.RegisterContentContainer(mirrorGroup);
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(mirrorToggle, mirrorGroup, false,
                _ => RebuildGroup(mirrorGroup));

            // --- Camera Near/Far Override ---
            PanelSectionToggle cameraClipToggle = PanelSectionToggle.CreateNewEntry(overridesContent);
            cameraClipToggle.SetTitle(BasisLocalization.Get("settings.graphics.cameraClip.title"));
            PanelElementDescriptor cameraClipGroup =
                PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, overridesContent);

            PanelToggle toggleCameraClipOverride = PanelToggle.CreateNewEntry(cameraClipGroup.ContentParent);
            toggleCameraClipOverride.AssignBinding(BasisSettingsDefaults.UseCameraClipOverride);
            toggleCameraClipOverride.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.cameraClip.override"));
            toggleCameraClipOverride.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.cameraClip.override.tooltip"));

            PanelSlider sliderCameraNear = PanelSlider.CreateEntryAndBind(
                cameraClipGroup,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.graphics.cameraClip.near"), 0.001f, 0.1f, false, 3, ValueDisplayMode.Meters),
                BasisSettingsDefaults.CameraClipNear);
            sliderCameraNear.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.cameraClip.near.tooltip"));

            PanelSlider sliderCameraFar = PanelSlider.CreateEntryAndBind(
                cameraClipGroup,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.graphics.cameraClip.far"), 10f, 5000f, true, 0, ValueDisplayMode.Meters),
                BasisSettingsDefaults.CameraClipFar);
            sliderCameraFar.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.cameraClip.far.tooltip"));

            sliderCameraNear.Descriptor.SetActive(toggleCameraClipOverride.Value);
            sliderCameraFar.Descriptor.SetActive(toggleCameraClipOverride.Value);
            toggleCameraClipOverride.OnValueChanged += (val) =>
            {
                sliderCameraNear.Descriptor.SetActive(val);
                sliderCameraFar.Descriptor.SetActive(val);
                RebuildGroup(cameraClipGroup);
            };
            cameraClipToggle.RegisterContentContainer(cameraClipGroup);
            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(cameraClipToggle, cameraClipGroup, false,
                _ => RebuildGroup(cameraClipGroup));

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(overridesToggle, overridesGroup, false,
                _ => RebuildGroup(overridesGroup));

            // Performance limits live in the same tab — formerly its own page,
            // merged here so users see all rendering / quality / cost controls together.
            SettingsProviderPerformanceLimits.BuildPerformanceLimitsContent(container, true);

            if (BasisSettingsDefaults.ShowDeveloperTab.RawValue)
            {
                BuildDeveloperRenderingSection(container, descriptor);
            }

            // Every control this page carries now exists, so the bottleneck readout can find the
            // ones that move CPU or GPU cost and light them up while it is blaming that side.
            SettingsProviderBottleneckHints.Bind(descriptor);
            descriptor.OnInstanceReleased += () => SettingsProviderBottleneckHints.Release(descriptor);

            // One reset button for this whole page
            RegisterPageReset("settings.tab.graphics", ResetGraphicsDefaults);

            descriptor.ForceRebuild();
            return tab;
        }

        /// <summary>
        /// Developer-only rendering and shader switches, built at the foot of the Graphics page
        /// only while Show Developer Tab is on (flipping it reopens the menu, so the page rebuilds).
        /// </summary>
        private static void BuildDeveloperRenderingSection(RectTransform container, PanelElementDescriptor descriptor)
        {
            // VRS, shader pipeline switches, off-screen camera rates.
            PanelSectionToggle renderingToggle = PanelSectionToggle.CreateNewEntry(container);
            renderingToggle.SetTitle(BasisLocalization.Get("settings.developer.group.rendering"));
            int renderingStart = container.childCount;

            // Only Direct3D12, and Direct3D11 on NVIDIA, can do VRS here, so elsewhere the row is not built
            // rather than shown greyed out.
            if (BasisVariableRateShadingFeature.IsSupported)
            {
                PanelToggle toggleVrsDesktop = PanelToggle.CreateNewEntry(container);
                toggleVrsDesktop.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.vrs.desktop"));
                toggleVrsDesktop.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.vrs.desktop.tooltip"));
                toggleVrsDesktop.AssignBinding(BasisSettingsDefaults.DevVariableRateShadingDesktop);
            }

#if BASIS_HAS_RTAO && !UNITY_ANDROID && !UNITY_WEBGL
            PanelToggle toggleRtaoDebug = PanelToggle.CreateNewEntry(container);
            toggleRtaoDebug.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.rtaoDebug"));
            toggleRtaoDebug.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.rtaoDebug.tooltip"));
            toggleRtaoDebug.AssignBinding(BasisSettingsDefaults.DevRtaoDebugView);

            PanelDropdown dropdownRtaoStage = PanelDropdown.CreateNewEntry(container);
            dropdownRtaoStage.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.rtaoStage"));
            dropdownRtaoStage.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.rtaoStage.tooltip"));
            dropdownRtaoStage.AssignLocalizedEntries(
                new List<string> { "Final", "Raw", "Temporal", "Denoised", "Position", "Normal" },
                new List<string>
                {
                    "settings.developer.rtaoStage.final", "settings.developer.rtaoStage.raw",
                    "settings.developer.rtaoStage.temporal", "settings.developer.rtaoStage.denoised",
                    "settings.developer.rtaoStage.position", "settings.developer.rtaoStage.normal"
                });
            dropdownRtaoStage.AssignBinding(BasisSettingsDefaults.DevRtaoDebugStage);
#endif

#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
            PanelDropdown dropdownGiDebug = PanelDropdown.CreateNewEntry(container);
            dropdownGiDebug.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.giDebug"));
            dropdownGiDebug.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.giDebug.tooltip"));
            dropdownGiDebug.AssignLocalizedEntries(
                new List<string> { "Off", "Indirect", "Obscurance", "Normals", "Ray Hits", "Indirect Only" },
                new List<string> { "ui.option.off", "settings.developer.giDebug.indirect", "settings.developer.giDebug.obscurance", "settings.developer.giDebug.normals", "settings.developer.giDebug.rayHits", "settings.developer.giDebug.indirectOnly" });
            dropdownGiDebug.AssignBinding(BasisSettingsDefaults.DevGiDebugView);
#endif

            PanelToggle togglePrewarm = PanelToggle.CreateNewEntry(container);
            togglePrewarm.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.shaderPrewarm"));
            togglePrewarm.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.shaderPrewarm.tooltip"));
            togglePrewarm.AssignBinding(BasisSettingsDefaults.EnableShaderPrewarm);

            PanelToggle toggleMaterialCorrection = PanelToggle.CreateNewEntry(container);
            toggleMaterialCorrection.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.materialCorrection"));
            toggleMaterialCorrection.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.materialCorrection.tooltip"));
            toggleMaterialCorrection.AssignBinding(BasisSettingsDefaults.EnableMaterialCorrection);

            PanelToggle toggleShaderBlocklist = PanelToggle.CreateNewEntry(container);
            toggleShaderBlocklist.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.shaderBlocklist"));
            toggleShaderBlocklist.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.shaderBlocklist.tooltip"));
            toggleShaderBlocklist.AssignBinding(BasisSettingsDefaults.EnableShaderBlocklist);

            PanelTextField blocklistPatternsField = PanelTextField.CreateNewEntry(container);
            blocklistPatternsField.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.shaderBlocklistPatterns"));
            blocklistPatternsField.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.shaderBlocklistPatterns.tooltip"));
            blocklistPatternsField.AssignBinding(BasisSettingsDefaults.ShaderBlocklistPatterns);
            TMP_InputField blocklistInput = blocklistPatternsField._inputField;
            if (blocklistInput != null)
            {
                blocklistInput.contentType = TMP_InputField.ContentType.Standard;
                blocklistInput.characterLimit = 0;
            }

            PanelToggle toggleGraphicsStatePrewarm = PanelToggle.CreateNewEntry(container);
            toggleGraphicsStatePrewarm.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.graphicsStatePrewarm"));
            toggleGraphicsStatePrewarm.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.graphicsStatePrewarm.tooltip"));
            toggleGraphicsStatePrewarm.AssignBinding(BasisSettingsDefaults.EnableGraphicsStatePrewarm);

            PanelToggle toggleAvatarPreviewRate = PanelToggle.CreateNewEntry(container);
            toggleAvatarPreviewRate.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.avatarPreviewRate.limit"));
            toggleAvatarPreviewRate.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.avatarPreviewRate.limit.tooltip"));
            toggleAvatarPreviewRate.AssignBinding(BasisSettingsDefaults.LimitAvatarPreviewRate);

            PanelSlider sliderAvatarPreviewRate = PanelSlider.CreateEntryAndBind(
                container,
                new PanelSlider.SliderSettings(
                    BasisLocalization.Get("settings.developer.avatarPreviewRate"),
                    BasisLocalization.Get("settings.developer.avatarPreviewRate.description"),
                    1, 120, true, 0, ValueDisplayMode.Hz),
                BasisSettingsDefaults.AvatarPreviewRenderHz);
            sliderAvatarPreviewRate.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.avatarPreviewRate.tooltip"));

            PanelSectionToggleHelpers.FinalizeBoxedSectionFromIndex(renderingToggle, container, renderingStart, false,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(renderingToggle, container));
        }

        /// <summary>
        /// Performance Mode block at the head of the Graphics page: the level itself, whether it
        /// follows the instance population on its own, and whether a busy instance may offer it.
        /// The section is tinted by the active level so the page shows at a glance how hard the
        /// mode is cutting. Changing the level rewrites the settings the rest of this page shows,
        /// so the page is reopened afterwards the same way the reset button does it.
        /// </summary>
        private static void BuildPerformanceModeSection(RectTransform container)
        {
            BasisPerformanceMode.EnsureInitialized();

            PanelElementDescriptor group =
                PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
            group.SetTitle(BasisLocalization.Get("settings.performanceMode.title"));
            group.SetDescription(BasisLocalization.Get("settings.performanceMode.description"));

            PanelDropdown dropdownLevel = PanelDropdown.CreateNewEntry(group.ContentParent);
            dropdownLevel.Descriptor.SetTitle(BasisLocalization.Get("settings.performanceMode.level"));
            dropdownLevel.Descriptor.SetTooltip(BasisLocalization.Get("settings.performanceMode.level.tooltip"));

            // Each entry carries the occupant count that arms it, so the list reads as
            // "Light (250+)" — the tier the crowd prompt offers it at and the count
            // Follow Player Count switches to it on.
            List<string> levelIds = new List<string>
            {
                BasisPerformanceMode.LevelOff,
                BasisPerformanceMode.LevelLight,
                BasisPerformanceMode.LevelBalanced,
                BasisPerformanceMode.LevelAggressive
            };
            List<string> levelLabels = new List<string>(levelIds.Count);
            for (int Index = 0; Index < levelIds.Count; Index++)
            {
                levelLabels.Add(BasisPerformanceMode.DisplayNameWithThreshold(
                    BasisPerformanceMode.IdToLevel(levelIds[Index])));
            }
            dropdownLevel.AssignEntries(levelIds, levelLabels, new List<string>
            {
                BasisLocalization.Get("settings.performanceMode.level.off.tooltip"),
                BasisLocalization.Get("settings.performanceMode.level.light.tooltip"),
                BasisLocalization.Get("settings.performanceMode.level.balanced.tooltip"),
                BasisLocalization.Get("settings.performanceMode.level.aggressive.tooltip")
            });
            dropdownLevel.AssignBinding(BasisSettingsDefaults.PerformanceModeLevel);

            // Single dropdown combining what used to be two independent toggles (Follow Player Count /
            // Suggest Performance Mode) into one control covering all 4 real combinations, to save
            // vertical space. Nothing new is persisted — it just reads/writes the same two existing
            // bool bindings other code (BasisPerformanceMode.Simulate, the busy-instance prompt)
            // already keys off directly.
            PanelDropdown dropdownAssist = PanelDropdown.CreateNewEntry(group.ContentParent);
            dropdownAssist.Descriptor.SetTitle(BasisLocalization.Get("settings.performanceMode.assist"));
            dropdownAssist.Descriptor.SetTooltip(BasisLocalization.Get("settings.performanceMode.assist.tooltip"));
            dropdownAssist.AssignLocalizedEntries(
                new List<string> { "Off", "Suggest", "Follow", "Both" },
                new List<string>
                {
                    "ui.option.off", "settings.graphics.highPlayerCapSuggestions",
                    "settings.performanceMode.auto", "settings.performanceMode.assist.both"
                },
                new List<string>
                {
                    "settings.performanceMode.assist.off.tooltip", "settings.graphics.highPlayerCapSuggestions.tooltip",
                    "settings.performanceMode.auto.tooltip", "settings.performanceMode.assist.both.tooltip"
                });

            bool ComboIncludesAuto(string id) => id == "Follow" || id == "Both";
            bool ComboIncludesSuggest(string id) => id == "Suggest" || id == "Both";
            string ComboId(bool auto, bool suggest) => auto ? (suggest ? "Both" : "Follow") : (suggest ? "Suggest" : "Off");

            dropdownAssist.SetValueWithoutNotify(ComboId(
                BasisSettingsDefaults.PerformanceModeAuto.RawValue,
                BasisSettingsDefaults.HighPlayerCapSuggestions.RawValue));

            // Combines two real bindings rather than being bound to one itself, so the reset
            // gesture needs an explicit default built from each binding's own default value.
            dropdownAssist.SetResetDefault(ComboId(
                BasisSettingsDefaults.PerformanceModeAuto.DefaultValue.GetDefault(),
                BasisSettingsDefaults.HighPlayerCapSuggestions.DefaultValue.GetDefault()));

            string autoLocked = BasisLocalization.Get("settings.performanceMode.level.autoLocked");
            dropdownLevel.SetInteractable(!BasisSettingsDefaults.PerformanceModeAuto.RawValue, autoLocked);

            BasisPanelTint.Handle levelTint = BasisPanelTint.Capture(group);

            void ApplyLevelTint(BasisPerformanceLevel level, bool animate)
            {
                bool on = level != BasisPerformanceLevel.Off;

                group.SetTitle(on
                    ? BasisLocalization.Get("settings.performanceMode.title.on", BasisPerformanceMode.DisplayName(level))
                    : BasisLocalization.Get("settings.performanceMode.title"));

                if (on)
                {
                    BasisPanelTint.Apply(levelTint, BasisPerformanceMode.AccentColor(level), animate);
                }
                else
                {
                    BasisPanelTint.Clear(levelTint, animate);
                }
            }

            void OnLevelTintChanged(BasisPerformanceLevel level) => ApplyLevelTint(level, true);

            ApplyLevelTint(BasisPerformanceMode.ActiveLevel, false);
            BasisPerformanceMode.OnLevelChanged += OnLevelTintChanged;
            group.OnInstanceReleased += () => BasisPerformanceMode.OnLevelChanged -= OnLevelTintChanged;

            dropdownLevel.OnValueChanged += _ =>
            {
                BasisMainMenu.Close();
                OpenToTab("settings.tab.graphics");
            };

            dropdownAssist.OnValueChanged += id =>
            {
                bool wasAuto = BasisSettingsDefaults.PerformanceModeAuto.RawValue;
                bool auto = ComboIncludesAuto(id);
                bool suggest = ComboIncludesSuggest(id);

                if (BasisSettingsDefaults.PerformanceModeAuto.RawValue != auto)
                {
                    BasisSettingsDefaults.PerformanceModeAuto.SetValue(auto);
                }
                if (BasisSettingsDefaults.HighPlayerCapSuggestions.RawValue != suggest)
                {
                    BasisSettingsDefaults.HighPlayerCapSuggestions.SetValue(suggest);
                }

                dropdownLevel.SetInteractable(!auto, autoLocked);

                if (!auto || wasAuto)
                {
                    return;
                }

                BasisPerformanceMode.ApplyAutoNow();
                BasisMainMenu.Close();
                OpenToTab("settings.tab.graphics");
            };
        }

        /// <summary>
        /// Graphics API the player starts on, at the foot of the Graphics page. Only the APIs this
        /// build actually ships for the running platform are listed — a player cannot start on one
        /// it has no shaders for — and the entry the session is running is marked as such, so the
        /// list never claims a renderer that is not really on offer. Unity takes the API from the
        /// command line and nowhere else, so a change is carried by the same relaunch the rest of
        /// the menu uses; a single-choice platform never builds the section at all.
        /// </summary>
        private static void BuildRendererSection(RectTransform container, PanelElementDescriptor descriptor)
        {
            if (!BasisGraphicsApiSelection.IsOffered)
            {
                return;
            }

            PanelSectionToggle rendererToggle = PanelSectionToggle.CreateNewEntry(container);
            rendererToggle.SetTitle(BasisLocalization.Get("settings.graphics.renderer.title"));

            PanelElementDescriptor group =
                PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, container);
            // The collapse bar carries the section title, so the group header is left holding the
            // running-API line alone rather than printing the name twice.
            group.SetTitle(string.Empty);
            group.SetDescription(BasisLocalization.Get("settings.graphics.renderer.description",
                BasisGraphicsApiSelection.CurrentDisplayName));
            rendererToggle.RegisterContentContainer(group);

            PanelDropdown dropdownGraphicsApi = PanelDropdown.CreateNewEntry(group.ContentParent);
            dropdownGraphicsApi.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.renderer.api.tooltip"));

            List<string> apiIds = new List<string>();
            List<string> apiLabels = new List<string>();
            BasisGraphicsApiSelection.BuildDropdownEntries(apiIds, apiLabels);
            dropdownGraphicsApi.AssignEntries(apiIds, apiLabels);

            // Assigned first so the control writes through the binding, then moved onto the running
            // API: with nothing saved the binding is empty, which is no entry in this list.
            dropdownGraphicsApi.AssignBinding(BasisSettingsDefaults.GraphicsApi);
            dropdownGraphicsApi.SetValueWithoutNotify(BasisGraphicsApiSelection.SelectedId);

            void SyncGraphicsApiRestartNotice(string _)
            {
                dropdownGraphicsApi.SetValueWithoutNotify(BasisGraphicsApiSelection.SelectedId);
                dropdownGraphicsApi.Descriptor.SetTitle(BasisGraphicsApiSelection.NeedsRestart
                    ? BasisLocalization.Get("settings.graphics.renderer.api.restart")
                    : BasisLocalization.Get("settings.graphics.renderer.api"));
            }

            SyncGraphicsApiRestartNotice(null);

            // Shown but locked in the editor: the graphics device the editor started on is held for
            // its whole session, and toggling play mode cannot hand it a different one.
            if (!BasisGraphicsApiSelection.IsSupported)
            {
                dropdownGraphicsApi.SetInteractable(false, BasisLocalization.Get("settings.graphics.renderer.api.editorLocked"));
            }
            else
            {
                BasisSettingsDefaults.GraphicsApi.OnChanged += SyncGraphicsApiRestartNotice;
                dropdownGraphicsApi.OnInstanceReleased += () =>
                    BasisSettingsDefaults.GraphicsApi.OnChanged -= SyncGraphicsApiRestartNotice;

                // Offered on the control's own change only, the same way GPU occlusion culling does it,
                // so resetting the whole graphics tab doesn't throw a relaunch prompt. Picking the API
                // already running clears NeedsRestart and asks nothing.
                dropdownGraphicsApi.OnValueChanged += _ =>
                {
                    if (!BasisGraphicsApiSelection.NeedsRestart)
                    {
                        return;
                    }

                    if (BasisMainMenu.Instance == null)
                    {
                        return;
                    }

                    if (BasisMainMenu.Instance.Dialogue)
                    {
                        BasisMainMenu.Instance.Dialogue.ReleaseInstance();
                    }

                    BasisMainMenu.Instance.OpenDialogue(
                        BasisLocalization.Get("settings.graphics.renderer.restart.title"),
                        BasisLocalization.Get("settings.graphics.renderer.restart.prompt",
                            BasisGraphicsApiSelection.SelectedDisplayName),
                        BasisLocalization.Get("settings.graphics.renderer.restart.now"),
                        BasisLocalization.Get("settings.graphics.renderer.restart.later"),
                        accepted =>
                        {
                            if (accepted) BasisAppRelaunch.RebootAndReconnect();
                        });
                };
            }

            PanelToggle toggleDx12Warning = PanelToggle.CreateNewEntry(group.ContentParent);
            toggleDx12Warning.AssignBinding(BasisSettingsDefaults.Dx12Warning);
            toggleDx12Warning.Descriptor.SetTitle(BasisLocalization.Get("settings.graphics.renderer.dx12Warning"));
            toggleDx12Warning.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.renderer.dx12Warning.tooltip"));

            // Nested inside the Renderer section, under the API dropdown: explicit APIs only, so it
            // only appears alongside an API that actually needs it, not as its own page-level row.
            BuildPsoCacheSection(group.ContentParent);

            PanelSectionToggleHelpers.FinalizeCollapsibleGroup(rendererToggle, group, false,
                _ => PanelElementDescriptor.RebuildLayoutChain(group.ContentParent, container));
        }

        /// <summary>
        /// On-disk PSO cache budget for the explicit APIs that pay first-draw PSO costs.
        /// See BasisGraphicsStatePrewarm.
        /// </summary>
        private static void BuildPsoCacheSection(RectTransform container)
        {
            if (!BasisGraphicsStatePrewarm.BackendBenefits())
            {
                return;
            }

            PanelSlider sliderPsoCache = PanelSlider.CreateEntryAndBind(
                container,
                PanelSlider.SliderSettings.Advanced(
                    BasisLocalization.Get("settings.graphics.psoCacheSize"),
                    64, 1024, false, 0, ValueDisplayMode.MemorySize),
                BasisSettingsDefaults.PsoCacheSizeMb);
            sliderPsoCache.Descriptor.SetTooltip(BasisLocalization.Get("settings.graphics.psoCacheSize.tooltip"));
        }

        private static string WithRayTracingNote(string tooltip, bool canTrace)
        {
            return canTrace ? tooltip : tooltip + " " + BasisLocalization.Get("settings.graphics.rayTracing.unavailable");
        }

        private static void AssignLightingSolutionEntries(PanelDropdown dropdown, bool unityAvailable, BasisSettingsBinding<string> binding)
        {
            List<string> entries = new List<string> { BasisLightingSolutions.SolutionBasis };
            List<string> keys = new List<string> { BasisLightingSolutions.SolutionLabelKeys[0] };
            if (unityAvailable)
            {
                entries.Add(BasisLightingSolutions.SolutionBuiltin);
                keys.Add(BasisLightingSolutions.SolutionLabelKeys[1]);
            }
            dropdown.AssignLocalizedEntries(entries, keys);
            dropdown.AssignBinding(binding);
            if (dropdown.Index < 0)
            {
                dropdown.SetValueWithoutNotify(binding.DefaultValue.GetDefault());
            }
        }

        private static void ResetGraphicsDefaults()
        {
            BasisSettingsDefaults.AvatarRangeIndicator.ResetToDefault();
            BasisSettingsDefaults.DevVariableRateShadingDesktop.ResetToDefault();
            BasisSettingsDefaults.DevGiDebugView.ResetToDefault();
            BasisSettingsDefaults.EnableShaderPrewarm.ResetToDefault();
            BasisSettingsDefaults.EnableMaterialCorrection.ResetToDefault();
            BasisSettingsDefaults.EnableShaderBlocklist.ResetToDefault();
            BasisSettingsDefaults.ShaderBlocklistPatterns.ResetToDefault();
            BasisSettingsDefaults.EnableGraphicsStatePrewarm.ResetToDefault();
            BasisSettingsDefaults.LimitAvatarPreviewRate.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewRenderHz.ResetToDefault();

            BasisSettingsDefaults.PsoCacheSizeMb.ResetToDefault();
            BasisSettingsDefaults.Dx12Warning.ResetToDefault();
            BasisPerformanceMode.SetLevel(BasisPerformanceLevel.Off);
            BasisSettingsDefaults.PerformanceModeAuto.ResetToDefault();
            BasisSettingsDefaults.PerformanceModeLevel.ResetToDefault();
            BasisSettingsDefaults.PerformanceModeBaseline.ResetToDefault();
            BasisSettingsDefaults.HighPlayerCapSuggestions.ResetToDefault();

            SettingsProviderPerformanceLimits.ResetPerformanceLimitDefaults();

            BasisSettingsDefaults.AvatarRange.ResetToDefault();
            BasisSettingsDefaults.UseMaxVisibleAvatars.ResetToDefault();
            BasisSettingsDefaults.MaxVisibleAvatars.ResetToDefault();

            BasisSettingsDefaults.QualityLevel.ResetToDefault();
            BasisSettingsDefaults.ShadowQuality.ResetToDefault();
            BasisSettingsDefaults.Antialiasing.ResetToDefault();
            BasisSettingsDefaults.UpscalerQuality.ResetToDefault();
            BasisSettingsDefaults.UpscalerSharpness.ResetToDefault();
            BasisSettingsDefaults.DlssModel.ResetToDefault();
            BasisSettingsDefaults.VSync.ResetToDefault();
            BasisSettingsDefaults.VSyncCapFps.ResetToDefault();
            BasisSettingsDefaults.HeadsetRefreshRate.ResetToDefault();

            BasisSettingsDefaults.DevVariableRateShading.ResetToDefault();
            BasisSettingsDefaults.VrsFovealInnerRadius.ResetToDefault();
            BasisSettingsDefaults.VrsFovealOuterRadius.ResetToDefault();
            BasisSettingsDefaults.VrsContentAdaptive.ResetToDefault();
            BasisSettingsDefaults.GazeFoveateReflections.ResetToDefault();
            BasisSettingsDefaults.GazeFoveateFog.ResetToDefault();
            BasisSettingsDefaults.GazeFoveateGI.ResetToDefault();
            BasisSettingsDefaults.GazeFoveateRayTracedGI.ResetToDefault();

            BasisSettingsDefaults.HDRSupport.ResetToDefault();
            BasisSettingsDefaults.OpaqueDownsampling.ResetToDefault();
            BasisSettingsDefaults.MemoryAllocation.ResetToDefault();
            BasisSettingsDefaults.RenderResolution.ResetToDefault();
            BasisSettingsDefaults.DynamicResolutionEnabled.ResetToDefault();
            BasisSettingsDefaults.DynamicResolutionMinimumScale.ResetToDefault();
            BasisSettingsDefaults.DynamicResolutionMaximumScale.ResetToDefault();
            BasisSettingsDefaults.DynamicResolutionTargetOverride.ResetToDefault();
            BasisSettingsDefaults.DynamicResolutionTargetFrameRate.ResetToDefault();

            BasisSettingsDefaults.FoveatedRendering.ResetToDefault();
            BasisSettingsDefaults.FieldOfView.ResetToDefault();
            BasisSettingsDefaults.PoseLOD.ResetToDefault();
            BasisSettingsDefaults.AvatarMeshLOD.ResetToDefault();
            BasisSettingsDefaults.UseAvatarSkinLod.ResetToDefault();
            BasisSettingsDefaults.UseAvatarShadowLod.ResetToDefault();
            BasisSettingsDefaults.UseAvatarVisibilityCull.ResetToDefault();
            BasisSettingsDefaults.ShowPerformanceBar.ResetToDefault();
            BasisSettingsDefaults.PerformanceBarDetailed.ResetToDefault();
            BasisSettingsDefaults.UseGpuOcclusionCulling.ResetToDefault();
            BasisGraphicsApiSelection.ResetToRunning();
            BasisSettingsDefaults.GlobalMeshLOD.ResetToDefault();
            BasisSettingsDefaults.LocalHeadBlendShapes.ResetToDefault();

            BasisSettingsDefaults.UseMirrorQualityOverride.ResetToDefault();
            BasisSettingsDefaults.MirrorQuality.ResetToDefault();
            BasisSettingsDefaults.MirrorResolutionCap.ResetToDefault();
            BasisSettingsDefaults.MirrorLodBias.ResetToDefault();
            BasisSettingsDefaults.MirrorDepthBits.ResetToDefault();
            BasisSettingsDefaults.MirrorMsaaFloor.ResetToDefault();
            BasisSettingsDefaults.MirrorDepthPrecisionGuard.ResetToDefault();
            BasisSettingsDefaults.MirrorDistanceRateTiers.ResetToDefault();
            BasisSettingsDefaults.UseCameraClipOverride.ResetToDefault();
            BasisSettingsDefaults.CameraClipNear.ResetToDefault();
            BasisSettingsDefaults.CameraClipFar.ResetToDefault();

            BasisSettingsDefaults.UseBloomOverride.ResetToDefault();
            BasisSettingsDefaults.BloomIntensity.ResetToDefault();
            BasisSettingsDefaults.UseVolumetricFogOverride.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogDensity.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogBakedAPV.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogResolution.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogMaxSteps.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogBlurIterations.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogTemporal.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogFroxels.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogAnalyticDepth.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogScaleSteps.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogSunTrims.ResetToDefault();
            BasisSettingsDefaults.VolumetricFogFroxelGrid.ResetToDefault();
            BasisSettingsDefaults.UseMotionBlurOverride.ResetToDefault();
            BasisSettingsDefaults.MotionBlurIntensity.ResetToDefault();
            BasisSettingsDefaults.MotionBlurClamp.ResetToDefault();
            BasisSettingsDefaults.MotionBlurQuality.ResetToDefault();
            BasisSettingsDefaults.MotionBlurMode.ResetToDefault();
            BasisSettingsDefaults.UseGlobalIllumination.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSolution.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationMode.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationLayers.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationObscuranceRadius.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationFadeDistance.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationNormalBias.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationDistanceBias.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationBounceThreshold.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationFireflyClamp.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSkinnedMeshes.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationQuality.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationResolution.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationFallback.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationPathTracerBackend.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationPathTracerGpu.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationPathTracerInProcess.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationPathTracerRays.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationPathTracerAvatarRays.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationPathTracerRestir.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationIgnoreBakedEmission.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationLightmappedReceive.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationIntensity.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSaturation.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationObscurance.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationRayLength.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationCascadeOverride.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationCascadeCount.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationCascadeSpacing.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationCascadeSteps.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationCascadeMergeFix.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationWorldSpace.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationWorldLevels.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationWorldVoxelSize.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationTemporalResponse.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationTemporalFilter.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationWideBlur.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationAlternateEyes.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationWorldReflections.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationRayReuse.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationEmitters.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationEmitterIntensity.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationReflectionProbes.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSpecular.ResetToDefault();
            BasisSettingsDefaults.ReflectionsSolution.ResetToDefault();
            BasisSettingsDefaults.ReflectionsMode.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSpecularIntensity.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSpecularRayLength.ResetToDefault();
            BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance.ResetToDefault();
            BasisSettingsDefaults.UseRayTracedAmbientOcclusion.ResetToDefault();
            BasisSettingsDefaults.AmbientOcclusionSolution.ResetToDefault();
            BasisUnityLightingSettings.ResetToDefaults();
            BasisSettingsDefaults.RayTracedAmbientOcclusionMode.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionQuality.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionIntensity.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionRadius.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionLayers.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionNormalBias.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionDistanceBias.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionFalloff.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionPower.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionFadeStart.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionFadeEnd.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionSpecularRelief.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionSkinnedMeshes.ResetToDefault();
            BasisSettingsDefaults.GizmoAvatarProxy.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionDirectStrength.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionDenoise.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionOtherCameras.ResetToDefault();
            BasisSettingsDefaults.RayTracedAmbientOcclusionApply.ResetToDefault();

            // Note: Resolution & ScreenMode are not shown as BasisSettingsDefaults bindings in your snippet.
            // If you later add bindings for them, add them here.
        }

        public static PanelDropdown dropdownResolution;
        public static List<Vector2Int> uniqueResolutions;
        private static List<string> resolutionOptions;
        public static PanelDropdown dropdownScreenMode;

        private static void ScreenMode(int screenModeIndex)
        {
            FullScreenMode mode = GetScreenModeFromIndex(screenModeIndex);
            Vector2Int currentResolution = uniqueResolutions[dropdownResolution.DropdownComponent.value];

            Screen.SetResolution(currentResolution.x, currentResolution.y, mode);
            BasisDebug.Log("Changed Screen Mode: " + mode);
        }

        private static FullScreenMode GetScreenModeFromIndex(int index)
        {
            switch (index)
            {
                case 0: return FullScreenMode.ExclusiveFullScreen;
                case 1: return FullScreenMode.FullScreenWindow;
                case 2: return FullScreenMode.Windowed;
                default: return FullScreenMode.FullScreenWindow;
            }
        }

        private static int GetIndexFromScreenMode(FullScreenMode FullScreenMode)
        {
            switch (FullScreenMode)
            {
                case FullScreenMode.ExclusiveFullScreen: return 0;
                case FullScreenMode.FullScreenWindow: return 1;
                case FullScreenMode.Windowed: return 2;
                default: return 2;
            }
        }

        private static void ResolutionChanged(int resolutionIndex)
        {
            Vector2Int selectedResolution = uniqueResolutions[resolutionIndex];
            FullScreenMode mode = GetScreenModeFromIndex(dropdownScreenMode.DropdownComponent.value);

            Screen.SetResolution(selectedResolution.x, selectedResolution.y, mode);
            BasisDebug.Log("Changed Resolution: " + selectedResolution.x + "x" + selectedResolution.y);
        }
        // ------------------
        // Chat
        // ------------------
        public static PanelTabPage ChatTab(PanelTabGroup tabGroup)
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(tabGroup.Descriptor.ContentParent);
            PanelElementDescriptor descriptor = tab.Descriptor;

            descriptor.SetTitle(BasisLocalization.Get(ChatTabKey));
            RectTransform container = descriptor.ContentParent;

            PanelTextField chatTextField = null;
            PanelSlider sliderChatSize = null;
            PanelSlider sliderChatDuration = null;
            void RebuildChatRows()
            {
                PanelElementDescriptor.RebuildLayoutChain(chatTextField != null ? chatTextField.transform.parent as RectTransform : null, container);
            }
            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("settings.tab.chat"), () =>
            {
                PanelToggle toggleChatDisabled = PanelToggle.CreateNewEntry(container);
                toggleChatDisabled.Descriptor.SetTitle(BasisLocalization.Get("settings.chat.disable"));
                toggleChatDisabled.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.disable.tooltip"));
                toggleChatDisabled.AssignBinding(BasisSettingsDefaults.ChatDisabled);

                chatTextField = PanelTextField.CreateNewEntry(container);
                _chatTextField = chatTextField;
                BasisNetworkModeration.OnLocalTextMutedByModeratorChanged -= OnChatLockChanged;
                BasisNetworkModeration.OnLocalTextMutedByModeratorChanged += OnChatLockChanged;
                BasisNetworkModeration.OnGlobalTextChatLockedChanged -= OnChatLockChanged;
                BasisNetworkModeration.OnGlobalTextChatLockedChanged += OnChatLockChanged;
                BasisNetworkManagement.OnlocalPermissionsChanged -= ApplyChatComposerLock;
                BasisNetworkManagement.OnlocalPermissionsChanged += ApplyChatComposerLock;
                chatTextField.Descriptor.SetTitle(BasisLocalization.Get("settings.chat.message"));
                chatTextField.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.message.tooltip"));
                chatTextField.SetValueWithoutNotify(string.Empty);
                chatTextField._inputField.characterLimit = BasisChatSanitizer.MaxMessageCharacters;
                chatTextField._inputField.onEndEdit.AddListener(OnEndEndit);
                chatTextField._inputField.onSubmit.AddListener(OnChatSubmitted);
                chatTextField._inputField.onValueChanged.AddListener(OnChatMessageChanged);
                ApplyPendingChatComposerRequest();

                sliderChatSize = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.chat.textSize"), 0.5f, 3f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.ChatSize);
                sliderChatSize.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.textSize.tooltip"));

                sliderChatDuration = PanelSlider.CreateEntryAndBind(
                    container,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.chat.duration"),
                        BasisSettingsDefaults.CHAT_MESSAGE_DURATION_MIN, BasisSettingsDefaults.CHAT_MESSAGE_DURATION_MAX,
                        true, 0, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.ChatMessageDuration);
                sliderChatDuration.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.duration.tooltip"));

                bool chatEnabled = !BasisSettingsDefaults.ChatDisabled.RawValue;
                chatTextField.Descriptor.SetActive(chatEnabled);
                sliderChatSize.Descriptor.SetActive(chatEnabled);
                sliderChatDuration.Descriptor.SetActive(chatEnabled);
                ApplyChatComposerLock();
                toggleChatDisabled.OnValueChanged += (val) =>
                {
                    bool enabled = !val;
                    chatTextField.Descriptor.SetActive(enabled);
                    if (val)
                    {
                        BasisNetworkHandleChatTyping.SendTypingState(false);
                    }
                    sliderChatSize.Descriptor.SetActive(enabled);
                    sliderChatDuration.Descriptor.SetActive(enabled);
                    RebuildChatRows();
                };
            }, false, visible =>
            {
                // Section expand re-shows every row; re-apply the chat-disabled gate.
                if (visible && chatTextField != null)
                {
                    bool chatOn = !BasisSettingsDefaults.ChatDisabled.RawValue;
                    chatTextField.Descriptor.SetActive(chatOn);
                    sliderChatSize.Descriptor.SetActive(chatOn);
                    sliderChatDuration.Descriptor.SetActive(chatOn);
                }
                RebuildChatRows();
            });

            BuildInteractionsSection(container);
            BuildHudSection(container);
            BuildCameraSection(container);

            void OnEndEndit(string message)
            {
                BasisNetworkHandleChatTyping.SendTypingState(false);
            }

            void OnChatSubmitted(string message)
            {
                BasisNetworkHandleChatTyping.SendTypingState(false);
                if (!string.IsNullOrEmpty(message))
                {
                    BasisNetworkHandleChat.SendChatMessage(message, _chatComposerPlayNotificationSound);
                    chatTextField.SetValueWithoutNotify(string.Empty);
                    _chatComposerPlayNotificationSound = true;
                }
            }

            void OnChatMessageChanged(string message)
            {
                BasisNetworkHandleChatTyping.SendTypingState(!string.IsNullOrEmpty(message));
                if (string.IsNullOrEmpty(message))
                {
                    _chatComposerPlayNotificationSound = true;
                }
            }

            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(container,
                BasisLocalization.Get("settings.chat.notifications.title"), () =>
            {
                PanelToggle toggleJoinNotifications = PanelToggle.CreateNewEntry(container);
                toggleJoinNotifications.Descriptor.SetTitle(BasisLocalization.Get("settings.chat.joinNotifications"));
                toggleJoinNotifications.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.joinNotifications.tooltip"));
                toggleJoinNotifications.AssignBinding(BasisSettingsDefaults.JoinNotifications);

                PanelToggle toggleLeaveNotifications = PanelToggle.CreateNewEntry(container);
                toggleLeaveNotifications.Descriptor.SetTitle(BasisLocalization.Get("settings.chat.leaveNotifications"));
                toggleLeaveNotifications.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.leaveNotifications.tooltip"));
                toggleLeaveNotifications.AssignBinding(BasisSettingsDefaults.LeaveNotifications);
            }, false, _ => descriptor.ForceRebuild());

            // What gets written into a photo file used to sit here, under Chat. It belongs to the
            // camera, so it now lives in the Camera Settings panel's Advanced tab — see
            // BasisHandHeldCameraPanelProvider.BuildPhotoMetadataGroup. Its localization keys still
            // read settings.chat.camera.* because they carry sixteen translations.

            SettingsProviderNamePlate.BuildNamePlateContent(container, descriptor);
            BuildAppearanceContent(container, descriptor);
            SettingsProviderBottleneckHints.Bind(descriptor);
            descriptor.OnInstanceReleased += () => SettingsProviderBottleneckHints.Release(descriptor);

            RegisterPageReset(ChatTabKey, ResetChatDefaults);

            descriptor.ForceRebuild();
            return tab;
        }

        private static void BuildAppearanceContent(RectTransform container, PanelElementDescriptor tabDescriptor = null)
        {
            PanelSectionToggle menuStylesToggle = PanelSectionToggle.CreateNewEntry(container);
            menuStylesToggle.SetTitle(BasisLocalization.Get("settings.chat.menuStyles.title"));
            int menuStylesStart = container.childCount;
            RectTransform content = container;

            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(content,
                BasisLocalization.Get("settings.chat.raycast.title"), () =>
            {
                PanelSlider sliderRaycastSize = PanelSlider.CreateEntryAndBind(
                    content,
                    PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.chat.raycast.size"), 0.25f, 4f, false, 2, ValueDisplayMode.Raw),
                    BasisSettingsDefaults.RaycastLineWidth);
                sliderRaycastSize.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.raycast.size.tooltip"));
                sliderRaycastSize.SliderComponent.onValueChanged.AddListener(Basis.Scripts.UI.BasisRaycastLineCustomization.PreviewWidth);
            }, false, _ => tabDescriptor?.ForceRebuild());

            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(content,
                BasisLocalization.Get("settings.chat.uicolors.title"), () =>
            {
                Color raycastColorInit = Basis.Scripts.UI.BasisRaycastLineCustomization.ParseColor(BasisSettingsDefaults.RaycastLineColor.RawValue)
                    ?? new Color(0.3019608f, 0.09411766f, 0.2980392f);
                SettingsProviderUIStyle.AddBindingColorPicker(content,
                    BasisLocalization.Get("settings.chat.raycast.color"),
                    BasisSettingsDefaults.RaycastLineColor, raycastColorInit,
                    c => Basis.Scripts.UI.BasisRaycastLineCustomization.PreviewUiLineColor(c));

                Color highlightColorInit = Basis.Scripts.BasisSdk.Highlight.BasisHighlightConfigOverride.ParseColor(BasisSettingsDefaults.HighlightColor.RawValue)
                    ?? new Color(0.48365337f, 0.33490568f, 1f, 1f);
                SettingsProviderUIStyle.AddBindingColorPicker(content,
                    BasisLocalization.Get("settings.chat.pickup.highlightColor"),
                    BasisSettingsDefaults.HighlightColor, highlightColorInit,
                    c => Basis.Scripts.BasisSdk.Highlight.BasisHighlightConfigOverride.PreviewColor(c));

                Color pickupLineColorInit = Basis.Scripts.UI.BasisRaycastLineCustomization.ParseColor(BasisSettingsDefaults.PickupLineColor.RawValue)
                    ?? new Color(0.48365337f, 0.33490568f, 1f, 1f);
                SettingsProviderUIStyle.AddBindingColorPicker(content,
                    BasisLocalization.Get("settings.chat.pickup.lineColor"),
                    BasisSettingsDefaults.PickupLineColor, pickupLineColorInit,
                    c => Basis.Scripts.UI.BasisRaycastLineCustomization.PreviewInteractionLineColor(c));
            }, false, _ => tabDescriptor?.ForceRebuild());

            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(content,
                BasisLocalization.Get("settings.chat.menuEdge.title"), () =>
            {
                PanelToggle toggleWhiteEdge = PanelToggle.CreateNewEntry(content);
                toggleWhiteEdge.Descriptor.SetTitle(BasisLocalization.Get("settings.chat.menuEdge.white"));
                toggleWhiteEdge.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.menuEdge.white.tooltip"));
                toggleWhiteEdge.AssignBinding(BasisSettingsDefaults.MenuEdgeWhite);
                toggleWhiteEdge.OnValueChanged += (val) => SettingsProviderUIStyle.ApplyEdgeColor(val);
            }, false, _ => tabDescriptor?.ForceRebuild());

            BuildMenuBackgroundContent(content, tabDescriptor);

            PanelSectionToggleHelpers.FinalizeFlatSectionFromIndex(menuStylesToggle, container, menuStylesStart, false,
                _ => tabDescriptor?.ForceRebuild());
        }

        private static void BuildMenuBackgroundContent(RectTransform content, PanelElementDescriptor tabDescriptor = null)
        {
            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(content,
                BasisLocalization.Get("settings.chat.menuBackground.title"), () =>
            {
                AddMenuBackgroundSlider(content, "accentAmount", 0f, 1f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGAccentAmount, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewAccentAmount);
                AddMenuBackgroundSlider(content, "accentFeather", 0f, 1f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGAccentFeather, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewAccentFeather);
                AddMenuBackgroundSlider(content, "accentSoftness", 0.25f, 4f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGAccentSoftness, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewAccentSoftness);
                AddMenuBackgroundSlider(content, "brandGradient", 0f, 1f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGBrandGradient, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewBrandGradient);
                AddMenuBackgroundSlider(content, "gradientCycle", 2f, 60f, false, 1, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGGradientCycle, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewGradientCycle);
                AddMenuBackgroundSlider(content, "animationSpeed", 0f, 4f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGAnimationSpeed, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewAnimationSpeed);
                AddMenuBackgroundSlider(content, "sheen", 0f, 1f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGSheen, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewSheen);

                Color cursorGlowColorInit = Basis.Scripts.UI.BasisUIBackgroundCustomization.ParseColor(BasisSettingsDefaults.MenuBGCursorGlowColor.RawValue)
                    ?? Basis.Scripts.UI.BasisUIBackgroundCustomization.DefaultCursorGlowSwatch;
                SettingsProviderUIStyle.AddBindingColorPicker(content,
                    BasisLocalization.Get("settings.chat.menuBackground.cursorGlowColor"),
                    BasisSettingsDefaults.MenuBGCursorGlowColor, cursorGlowColorInit,
                    c => Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewCursorGlowColor(c));
            }, false, _ => tabDescriptor?.ForceRebuild());

            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(content,
                BasisLocalization.Get("settings.chat.menuBackground.pointer.title"), () =>
            {
                AddMenuBackgroundSlider(content, "cursorGlow", 0f, 2f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGCursorGlow, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewCursorGlow);
                AddMenuBackgroundSlider(content, "cursorGlowRadius", 0.02f, 2f, false, 2, ValueDisplayMode.Meters,
                    BasisSettingsDefaults.MenuBGCursorGlowRadius, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewCursorGlowRadius);
            }, false, _ => tabDescriptor?.ForceRebuild());

            PanelSectionToggleHelpers.CreateCollapsibleBoxedSection(content,
                BasisLocalization.Get("settings.chat.menuBackground.finish.title"), () =>
            {
                AddMenuBackgroundSlider(content, "vignette", 0f, 1f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGVignette, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewVignette);
                AddMenuBackgroundSlider(content, "exposure", 0.25f, 3f, false, 2, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGExposure, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewExposure);
                AddMenuBackgroundSlider(content, "grain", 0f, 16f, false, 1, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGGrain, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewGrain);
                AddMenuBackgroundSlider(content, "grainScale", 64f, 4096f, true, 0, ValueDisplayMode.Raw,
                    BasisSettingsDefaults.MenuBGGrainScale, Basis.Scripts.UI.BasisUIBackgroundCustomization.PreviewGrainScale);
            }, false, _ => tabDescriptor?.ForceRebuild());
        }

        private static void AddMenuBackgroundSlider(Component parent, string key, float min, float max,
            bool wholeNumbers, int decimalPlaces, ValueDisplayMode displayMode,
            BasisSettingsBinding<float> binding, UnityEngine.Events.UnityAction<float> preview)
        {
            PanelSlider slider = PanelSlider.CreateEntryAndBind(
                parent,
                PanelSlider.SliderSettings.Advanced(BasisLocalization.Get("settings.chat.menuBackground." + key),
                    min, max, wholeNumbers, decimalPlaces, displayMode),
                binding);
            slider.Descriptor.SetTooltip(BasisLocalization.Get("settings.chat.menuBackground." + key + ".tooltip"));
            slider.SliderComponent.onValueChanged.AddListener(preview);
        }

        private static void ResetChatDefaults()
        {
            BasisSettingsDefaults.JoinNotifications.ResetToDefault();
            BasisSettingsDefaults.LeaveNotifications.ResetToDefault();
            BasisSettingsDefaults.ChatDisabled.ResetToDefault();
            BasisSettingsDefaults.ChatSize.ResetToDefault();
            BasisSettingsDefaults.ChatMessageDuration.ResetToDefault();
            SettingsProviderNamePlate.ResetNamePlateDefaults();
            BasisSettingsDefaults.RaycastLineWidth.ResetToDefault();
            BasisSettingsDefaults.RaycastLineColor.ResetToDefault();
            BasisSettingsDefaults.HighlightColor.ResetToDefault();
            BasisSettingsDefaults.PickupLineColor.ResetToDefault();
            BasisSettingsDefaults.MenuBGAccentAmount.ResetToDefault();
            BasisSettingsDefaults.MenuBGAccentFeather.ResetToDefault();
            BasisSettingsDefaults.MenuBGAccentSoftness.ResetToDefault();
            BasisSettingsDefaults.MenuBGBrandGradient.ResetToDefault();
            BasisSettingsDefaults.MenuBGGradientCycle.ResetToDefault();
            BasisSettingsDefaults.MenuBGAnimationSpeed.ResetToDefault();
            BasisSettingsDefaults.MenuBGSheen.ResetToDefault();
            BasisSettingsDefaults.MenuBGCursorGlowColor.ResetToDefault();
            BasisSettingsDefaults.MenuBGCursorGlow.ResetToDefault();
            BasisSettingsDefaults.MenuBGCursorGlowRadius.ResetToDefault();
            BasisSettingsDefaults.MenuBGVignette.ResetToDefault();
            BasisSettingsDefaults.MenuBGExposure.ResetToDefault();
            BasisSettingsDefaults.MenuBGGrain.ResetToDefault();
            BasisSettingsDefaults.MenuBGGrainScale.ResetToDefault();
            SettingsProviderUIStyle.ResetUIStyleDefaults();
            BasisSettingsDefaults.AvatarPreview.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewMirror.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewFraming.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewPosition.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewRotation.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewMaxYaw.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewMaxPitch.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewSize.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewZoom.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewOffsetX.ResetToDefault();
            BasisSettingsDefaults.AvatarPreviewOffsetY.ResetToDefault();
            BasisSettingsDefaults.DisableSeats.ResetToDefault();
            BasisSettingsDefaults.DisablePropPickup.ResetToDefault();
            BasisSettingsDefaults.DisableVRAutoHold.ResetToDefault();
            BasisSettingsDefaults.JiggleGrabInteractions.ResetToDefault();
            BasisSettingsDefaults.WeatherWindMovesJiggle.ResetToDefault();
            BasisSettingsDefaults.ContactsFromOthers.ResetToDefault();
            BasisSettingsDefaults.BodyHaptics.ResetToDefault();
            BasisSettingsDefaults.BodyHapticsFromOthers.ResetToDefault();
            BasisSettingsDefaults.BodyHapticsFromSelf.ResetToDefault();
            BasisSettingsDefaults.BodyHapticsIntensity.ResetToDefault();
            BasisSettingsDefaults.UIHaptics.ResetToDefault();
            BasisSettingsDefaults.HideRemoteCameraPucks.ResetToDefault();
            BasisSettingsDefaults.ExternalLinkRequests.ResetToDefault();
            BasisSettingsDefaults.GizmoPointerRay.ResetToDefault();
            BasisSettingsDefaults.GizmoInteractionHover.ResetToDefault();
            BasisSettingsDefaults.GizmoHandGrip.ResetToDefault();
            BasisSettingsDefaults.GizmoJiggleGrab.ResetToDefault();
            BasisSettingsDefaults.DesktopReticle.ResetToDefault();
            BasisSettingsDefaults.EnableThirdPersonCamera.ResetToDefault();
            BasisSettingsDefaults.AudioListenerFollowsHead.ResetToDefault();
            BasisSettingsDefaults.RememberMenuState.ResetToDefault();
            BasisSettingsDefaults.MenuTeleport.ResetToDefault();
            BasisSettingsDefaults.MenuTeleportDistance.ResetToDefault();
        }

        private static void ApplyPendingChatComposerRequest()
        {
            if (_chatTextField == null || _chatTextField._inputField == null)
            {
                return;
            }

            if (_pendingChatComposerText != null)
            {
                _chatTextField.SetValueWithoutNotify(_pendingChatComposerText);
                _pendingChatComposerText = null;
                _chatComposerPlayNotificationSound = _pendingChatComposerPlaySound;
                BasisNetworkHandleChatTyping.SendTypingState(!string.IsNullOrEmpty(_chatTextField._inputField.text));
            }

            if (_pendingChatComposerPlaySound)
            {
                BasisNetworkHandleChat.PlayChatNotification();
                _pendingChatComposerPlaySound = false;
            }

            if (_pendingChatComposerFocus)
            {
                TMP_InputField input = _chatTextField._inputField;
                input.Select();
                input.ActivateInputField();
                _pendingChatComposerFocus = false;
            }
        }

        private static void OnChatLockChanged(bool locked)
        {
            ApplyChatComposerLock();
        }

        private static void ApplyChatComposerLock()
        {
            if (_chatTextField == null || _chatTextField._inputField == null)
            {
                return;
            }

            if (BasisNetworkModeration.LocalPlayerTextMutedByModerator)
            {
                _chatTextField.SetInteractable(false, BasisLocalization.Get("settings.chat.message.mutedByModerator"));
            }
            else if (BasisNetworkHandleChat.LockedByServer)
            {
                _chatTextField.SetInteractable(false, BasisLocalization.Get("settings.chat.message.lockedByServer"));
            }
            else
            {
                _chatTextField.SetInteractable(true);
            }
        }

        private static void ClearChatComposerReference()
        {
            BasisNetworkModeration.OnLocalTextMutedByModeratorChanged -= OnChatLockChanged;
            BasisNetworkModeration.OnGlobalTextChatLockedChanged -= OnChatLockChanged;
            BasisNetworkManagement.OnlocalPermissionsChanged -= ApplyChatComposerLock;
            BasisNetworkHandleChatTyping.SendTypingState(false);
            _chatComposerPlayNotificationSound = true;
            _chatTextField = null;
        }

        /// <summary>
        /// Logging &amp; Notifications (log filters, stat feeds, diagnostic popups), nested inside the
        /// General tab's Developer section. Flat rather than boxed so it does not paint a card
        /// inside the Developer card.
        /// </summary>
        private static void BuildLoggingSection(RectTransform container)
        {
            PanelSectionToggle loggingToggle = PanelSectionToggle.CreateNewEntry(container);
            loggingToggle.SetTitle(BasisLocalization.Get("settings.developer.group.logging"));
            int loggingStart = container.childCount;

            PanelToggle toggleStatistics = PanelToggle.CreateNewEntry(container);
            toggleStatistics.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.enableStatistics"));
            toggleStatistics.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.enableStatistics.tooltip"));
            toggleStatistics.AssignBinding(BasisSettingsDefaults.EnableStatistics);

            PanelToggle toggleDisableLogging = PanelToggle.CreateNewEntry(container);
            toggleDisableLogging.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.disableLogging"));
            toggleDisableLogging.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.disableLogging.tooltip"));
            toggleDisableLogging.AssignBinding(BasisSettingsDefaults.DisableLogging);

            PanelDropdown dropdownLogTagFilter = PanelDropdown.CreateNewEntry(container);
            dropdownLogTagFilter.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.logTagFilter"));
            dropdownLogTagFilter.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.logTagFilter.tooltip"));
            List<string> tagEntries = new List<string> { BasisSettingsDefaults.DebugLogFilterAll };
            tagEntries.AddRange(Enum.GetNames(typeof(BasisDebug.LogTag)));
            List<string> tagLabels = new List<string>(tagEntries) { [0] = BasisLocalization.Get("settings.developer.logLevel.all") };
            dropdownLogTagFilter.AssignEntries(tagEntries, tagLabels);
            dropdownLogTagFilter.AssignBinding(BasisSettingsDefaults.DebugLogTagFilter);

            PanelDropdown dropdownLogLevelFilter = PanelDropdown.CreateNewEntry(container);
            dropdownLogLevelFilter.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.logLevelFilter"));
            dropdownLogLevelFilter.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.logLevelFilter.tooltip"));
            dropdownLogLevelFilter.AssignLocalizedEntries(
                new List<string>
                {
                    BasisSettingsDefaults.DebugLogFilterAll,
                    BasisSettingsDefaults.DebugLogLevelWarningsAndErrors,
                    BasisSettingsDefaults.DebugLogLevelErrorsOnly,
                },
                new List<string> { "settings.developer.logLevel.all", "settings.developer.logLevel.warningsErrors", "settings.developer.logLevel.errorsOnly" });
            dropdownLogLevelFilter.AssignBinding(BasisSettingsDefaults.DebugLogLevelFilter);

            PanelToggle toggleContentPoliceLogging = PanelToggle.CreateNewEntry(container);
            toggleContentPoliceLogging.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.contentPoliceLogging"));
            toggleContentPoliceLogging.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.contentPoliceLogging.tooltip"));
            toggleContentPoliceLogging.AssignBinding(BasisSettingsDefaults.ContentPoliceLogging);

            PanelToggle toggleExceptionNotifications = PanelToggle.CreateNewEntry(container);
            toggleExceptionNotifications.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.exceptionNotifications"));
            toggleExceptionNotifications.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.exceptionNotifications.tooltip"));
            toggleExceptionNotifications.AssignBinding(BasisSettingsDefaults.ExceptionNotifications);

            PanelToggle toggleErrorNotifications = PanelToggle.CreateNewEntry(container);
            toggleErrorNotifications.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.errorNotifications"));
            toggleErrorNotifications.Descriptor.SetTooltip(BasisLocalization.Get("settings.developer.errorNotifications.tooltip"));
            toggleErrorNotifications.AssignBinding(BasisSettingsDefaults.ErrorNotifications);

            PanelSectionToggleHelpers.FinalizeFlatSectionFromIndex(loggingToggle, container, loggingStart, false,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(loggingToggle, container));
        }

        /// <summary>
        /// Identity (DID) sub-section inside the General tab's Developer section. Flat rather
        /// than boxed so it does not paint a card inside the Developer card.
        /// The user's DID/UUID is the long-lived id the server keys ban,
        /// permission, and content-share entries against. We render it through
        /// PanelPasswordField so the value is masked by default and the user
        /// has to tap the eye icon to reveal — same UX as a server password.
        /// Read-only because DIDs are persisted to PlayerPrefs and rotated
        /// through BasisDIDAuthIdentityClient, not edited inline.
        /// </summary>
        private static void BuildIdentitySection(RectTransform container)
        {
            PanelSectionToggle didSectionToggle = PanelSectionToggle.CreateNewEntry(container);
            didSectionToggle.SetTitle(BasisLocalization.Get("settings.developer.didKey.title"));
            int didStart = container.childCount;

            PanelPasswordField didField = PanelPasswordField.CreateNewEntry(container);
            didField.Descriptor.SetTitle(BasisLocalization.Get("settings.developer.didKey.field"));
            if (didField._inputField != null) didField._inputField.readOnly = true;
            try
            {
                didField.SetPassword(BasisDIDAuthIdentityClient.GetOrSaveDID() ?? string.Empty);
            }
            catch (Exception ex)
            {
                BasisDebug.LogWarning($"Failed to load DID for settings panel: {ex.Message}");
                didField.SetPassword(string.Empty);
            }

            PanelSectionToggleHelpers.FinalizeFlatSectionFromIndex(didSectionToggle, container, didStart, false,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(didSectionToggle, container));
        }

        /// <summary>
        /// Titled, background-free wrapper used to keep the merged diagnostic sections
        /// readable — each contributed readout keeps its own heading inside one section.
        /// </summary>
        internal static PanelElementDescriptor CreateDiagnosticSubGroup(RectTransform container, string title)
        {
            PanelElementDescriptor group = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, container);
            group.SetBackgroundVisible(false);
            group.SetTitle(title);
            return group;
        }

        public static PanelToggle AddDeveloperGizmoToggle(Component parent, string key, BasisSettingsBinding<bool> binding)
        {
            if (!BasisSettingsDefaults.ShowDeveloperTab.RawValue)
            {
                return null;
            }

            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.Descriptor.SetTitle(BasisLocalization.Get(key));
            toggle.Descriptor.SetTooltip(BasisLocalization.Get(key + ".tooltip"));
            toggle.AssignBinding(binding);
            return toggle;
        }

        private static void CreateBuildInfoSection(RectTransform parent)
        {
            PanelButton copyAll = PanelButton.CreateNew(parent);
            copyAll.Descriptor.SetTitle(BasisLocalization.Get("settings.main.title.copyBuildInfo"));
            copyAll.Descriptor.SetDescription(BasisLocalization.Get("settings.main.title.copyBuildInfo.description"));
            copyAll.OnClicked += () =>
            {
                BasisClipboard.Copy(BuildInfoString(), copyAll);
                BasisDebug.Log("Copied build info to clipboard.");
            };

            AddInfoRow(parent, BasisLocalization.Get("settings.main.buildInfo.version"), Application.version);
            AddInfoRow(parent, BasisLocalization.Get("settings.main.buildInfo.unity"), Application.unityVersion);
            AddInfoRow(parent, BasisLocalization.Get("settings.main.buildInfo.platform"), Application.platform.ToString());
            AddInfoRow(parent, BasisLocalization.Get("settings.main.buildInfo.mode"), BasisDeviceManagement.StaticCurrentMode.ToString());
            AddInfoRow(parent, BasisLocalization.Get("settings.main.buildInfo.buildGuid"), Application.buildGUID);
            AddInfoRow(parent, BasisLocalization.Get("settings.main.buildInfo.logPath"), Application.consoleLogPath, false);
            AddInfoRow(parent, BasisLocalization.Get("settings.main.buildInfo.dataPath"), Application.dataPath, false);
        }

        private static PanelPasswordField AddInfoRow(RectTransform parent, string title, string value, bool ShownByDefault = true)
        {
            PanelPasswordField Password = PanelPasswordField.CreateNew(parent);
            Password.SetPassword(value);
            Password.SetValueWithoutNotify(ShownByDefault);
            Password.Descriptor.SetTitle(title);
            Password.Descriptor.SetDescription(string.Empty);
            return Password;
        }

        public static string BuildInfoString()
        {
            return
                $"Version: {Application.version}\n" +
                $"Unity: {Application.unityVersion}\n" +
                $"Platform: {Application.platform}\n" +
                $"Mode: {BasisDeviceManagement.StaticCurrentMode}\n" +
                $"Build GUID: {Application.buildGUID}\n";
        }
    }
}
