using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.Rendering;
using UnityEngine;
using UnityEngine.UI;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Basis.Framework.UI.Tests")]

namespace Basis.BasisUI.Mirrors
{
    [AutoStaticsCleanup]
    public partial class BasisMirrorPanelProvider : BasisMenuActionProvider<BasisMainMenu>
    {
        public const string StaticTitleKey = "menu.provider.mirror";
        public static string StaticTitle => BasisLocalization.Get(StaticTitleKey);

        [NoAutoStaticsCleanup] private static readonly int[] ResolutionPresets = { 256, 512, 1024, 2048, 4096, 8192 };
        [NoAutoStaticsCleanup] private static readonly int[] MsaaSampleCounts = { 1, 2, 4, 8 };
        [NoAutoStaticsCleanup] private static readonly int[] DepthBitOptions = { 16, 24 };

        private static BasisMirrorPanelProvider _instance;
        private static bool _quitting;

        public override string Title => StaticTitle;
        public override string IconAddress => AddressableAssets.Sprites.Mirror;
        public override int Order => 9;
        public override BasisMenuGroup MenuGroup => BasisMenuGroup.World;
        public override bool Hidden => BasisMirrorRegistry.Count == 0;

        private BasisMenuPanel _panel;
        private PanelTabGroup _tabGroup;
        private RectTransform _navColumn;
        private RectTransform _tabColumn;
        private RectTransform _page;
        private PanelSectionToggle _layersSection;
        private PanelSectionToggle _backgroundSection;
        private PanelSectionToggle _performanceSection;

        private PanelDropdown _selector;
        private PanelElementDescriptor _emptyState;
        private PanelElementDescriptor _statusGroup;

        private PanelDropdown _presetDropdown;
        private PanelSlider _widthSlider;
        private PanelSlider _heightSlider;
        private PanelToggle _grabbableToggle;
        private PanelToggle _moveWithPlayspaceToggle;
        private PanelDropdown _msaaDropdown;
        private PanelDropdown _depthDropdown;
        private PanelSlider _viewerCapSlider;

        private PanelSlider _nearClipSlider;
        private PanelSlider _farClipSlider;
        private PanelSlider _clipOffsetSlider;

        private readonly Dictionary<int, PanelToggle> _layerToggles = new Dictionary<int, PanelToggle>();

        private PanelToggle _cutoutToggle;
        private bool _cutoutUnavailable;
        private PanelDropdown _clearFlagsDropdown;
        private PanelImage _clearColorPreview;
        private PanelTextField _clearColorHex;
        private PanelSlider _clearColorRed;
        private PanelSlider _clearColorGreen;
        private PanelSlider _clearColorBlue;

        private PanelSlider _updateIntervalSlider;
        private PanelSlider _fullRateSlider;
        private PanelSlider _halfRateSlider;
        private PanelSlider _cullDistanceSlider;
        // private PanelToggle _postProcessingToggle;
        private PanelToggle _occlusionToggle;
        private PanelToggle _shadowsToggle;
        private PanelToggle _fogToggle;
        private PanelToggle _aoToggle;
        private PanelToggle _reflectionsToggle;
        private PanelToggle _rayTracingToggle;

        private BasisSDKMirror _activeMirror;
        private readonly List<BasisSDKMirror> _entries = new List<BasisSDKMirror>();

        [RuntimeInitializeOnLoadMethod]
        public static void AddToMenu()
        {
            _quitting = false;
            _instance = new BasisMirrorPanelProvider();
            BasisMenuBase<BasisMainMenu>.AddProvider(_instance);

            BasisMirrorRegistry.OnChanged -= RefreshMainMenu;
            BasisMirrorRegistry.OnChanged += RefreshMainMenu;
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;

            BasisSettingFavourites.RegisterLive(GrabbableFavourite,
                () => FavouriteMirror(out BasisSDKMirror mirror) ? BasisMirrorSettingsStore.PersonalMirrorGrabbable(mirror) : null,
                v =>
                {
                    if (!FavouriteMirror(out BasisSDKMirror mirror)) return;
                    BasisMirrorSettingsStore.SetPersonalMirrorGrabbable(mirror, v);
                    BasisMirrorSettingsStore.CaptureFrom(mirror);
                });
            BasisSettingFavourites.RegisterLive(MoveWithPlayspaceFavourite,
                () => FavouriteMirror(out BasisSDKMirror mirror) ? BasisMirrorSettingsStore.PersonalMirrorMovesWithPlayspace(mirror) : null,
                v =>
                {
                    if (!FavouriteMirror(out BasisSDKMirror mirror)) return;
                    BasisMirrorSettingsStore.SetPersonalMirrorMovesWithPlayspace(mirror, v);
                    BasisMirrorSettingsStore.CaptureFrom(mirror);
                });
        }

        private const string GrabbableFavourite = "mirror.grabbable", MoveWithPlayspaceFavourite = "mirror.moveWithPlayspace";

        /// <summary>The personal mirror a favourite acts on: the one open in the panel, else the first one spawned.</summary>
        private static bool FavouriteMirror(out BasisSDKMirror mirror)
        {
            mirror = _instance != null ? _instance._activeMirror : null;
            if (mirror != null && BasisMirrorSettingsStore.IsPersonalMirror(mirror)) return true;
            IReadOnlyList<BasisSDKMirror> mirrors = BasisMirrorRegistry.Mirrors;
            for (int Index = 0; Index < mirrors.Count; Index++)
            {
                mirror = mirrors[Index];
                if (mirror != null && BasisMirrorSettingsStore.IsPersonalMirror(mirror)) return true;
            }
            mirror = null;
            return false;
        }

        private static void OnQuitting()
        {
            _quitting = true;
            BasisMirrorRegistry.OnChanged -= RefreshMainMenu;
        }

        private static void RefreshMainMenu()
        {
            if (_quitting) return;
            BasisSettingFavourites.LiveChanged(GrabbableFavourite);
            BasisSettingFavourites.LiveChanged(MoveWithPlayspaceFavourite);
            if (BasisMenuBase<BasisMainMenu>.Instance) BasisMenuBase<BasisMainMenu>.Instance.BindProvidersToButtons();
            if (BasisMainMenu.ActiveMenuTitle != StaticTitle || _instance == null) return;
            if (BasisMirrorRegistry.Count == 0)
            {
                BasisMainMenu.CloseActivePanel();
                return;
            }
            _instance.RebuildSelector();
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
                BasisMenuPanel.PanelStyles.Page);
            BoundButton?.BindActiveStateToAddressablesInstance(panel);
            _panel = panel;

            panel.OnInstanceReleased += OnPanelClosed;

            _tabGroup = PanelTabGroup.CreateNew(panel.Descriptor.ContentParent, LayoutDirection.Vertical);
            _navColumn = _tabGroup.ExtrasContainer;
            _tabColumn = _navColumn.parent as RectTransform;

            _selector = PanelDropdown.CreateNew(PanelDropdown.DropdownStyles.EntryNoLabel, PickerColumn);
            _selector.ShareTitleKey = "mirror.selector";
            _selector.Descriptor.SetSize(new Vector2(60, 80));
            // The column is as tall as the page and would hand the picker all the height that is left over.
            _selector.Descriptor.Layout.flexibleHeight = 0f;
            _selector.transform.SetSiblingIndex(0);
            FitToNavColumn(_selector.Descriptor, releaseControlSlot: false);
            _selector.OnValueChanged = _ => OnSelectionChanged();

            _emptyState = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, PickerColumn);
            _emptyState.transform.SetSiblingIndex(1);
            _emptyState.SetTitle(BasisLocalization.Get("mirror.noMirrors"));
            _emptyState.SetDescription(BasisLocalization.Get("mirror.noMirrors.description"));
            FitToNavColumn(_emptyState, releaseControlSlot: true);

            _statusGroup = PanelElementDescriptor.CreateNew(
                PanelElementDescriptor.ElementStyles.Group, _navColumn);
            _statusGroup.SetTitle(BasisLocalization.Get("mirror.status"));
            FitToNavColumn(_statusGroup, releaseControlSlot: true);

            PanelButton reset = PanelButton.CreateNew(_navColumn);
            Basis.Scripts.UI.BasisExactClick.Mark(reset);
            reset.Descriptor.SetTitle(BasisLocalization.Get("mirror.reset"));
            // The column is narrow and this is a long line in some languages.
            if (reset.Descriptor.TitleLabel != null)
            {
                reset.Descriptor.TitleLabel.fontSizeMax = reset.Descriptor.TitleLabel.fontSize;
                reset.Descriptor.TitleLabel.fontSizeMin = 16f;
                reset.Descriptor.TitleLabel.enableAutoSizing = true;
            }
            reset.OnClicked += () =>
            {
                if (_activeMirror == null)
                {
                    return;
                }
                BasisMirrorSettingsStore.ResetToDefaults(_activeMirror);
                ApplyActiveMirrorToControls();
            };

            BuildPage();
            RebuildSelector();
        }

        /// <summary>
        /// One page beside the column with the picker. It is the only tab of its group and has no name, therefore the tab
        /// buttons stay away and a link to one of the tabs there were before still leads here.
        /// </summary>
        private void BuildPage()
        {
            PanelTabPage tab = PanelTabPage.CreateVertical(_tabGroup.Descriptor.ContentParent);
            _page = tab.Descriptor.ContentParent;
            ClampScrollViewport(_page);
            PanelScrollMemory.Attach(_page, "mirror");
            _tabGroup.AddTab(string.Empty, () => { }, tab);
            _tabGroup.TabButtonParent.gameObject.SetActive(false);

            BuildMainRows(_page);
            _layersSection = AddSection("mirror.layers", BuildLayerRows);
            _backgroundSection = AddSection("mirror.background", BuildBackgroundRows);
            _performanceSection = AddSection("mirror.performance", BuildPerformanceRows);
            PanelSectionToggle advanced = SettingsProviderGraphicsRows.AddGroup(_page, _page, "ui.advanced", BuildAdvancedRows);
            advanced.Descriptor.SetTooltip(BasisLocalization.Get("mirror.clipping.description"));
            advanced.Descriptor.AddOldTitles("mirror.clipping");
        }

        private PanelSectionToggle AddSection(string titleKey, System.Action<RectTransform> rows)
        {
            PanelSectionToggle section = SettingsProviderGraphicsRows.AddGroup(_page, _page, titleKey, rows);
            section.Descriptor.SetTooltip(BasisLocalization.Get(titleKey + ".description"));
            return section;
        }

        /// <summary>A named row. What it does is told when it is pointed at.</summary>
        private static void Name(PanelComponent row, string titleKey, bool explained)
        {
            row.Descriptor.SetTitle(BasisLocalization.Get(titleKey));
            if (explained)
            {
                row.Descriptor.SetTooltip(BasisLocalization.Get(titleKey + ".description"));
            }
        }

        private static PanelSlider AddSlider(RectTransform parent, string titleKey, float min, float max, bool whole, int decimals, ValueDisplayMode mode, float fallback, bool explained)
        {
            PanelSlider slider = PanelSlider.CreateNew(PanelSlider.SliderStyles.Entry, parent);
            slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(titleKey), min, max, whole, decimals, mode));
            SettingsProviderGraphicsRows.WidenTitle(slider);
            slider.SetResetDefault(fallback);
            Name(slider, titleKey, explained);
            return slider;
        }

        private static void ClampScrollViewport(RectTransform content)
        {
            if (content == null) return;

            ScrollRect scroll = content.GetComponentInParent<ScrollRect>();
            if (scroll == null || scroll.viewport == null) return;

            RectTransform viewport = scroll.viewport;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = new Vector2(-25f, 0f);
            if (!viewport.TryGetComponent(out RectMask2D _))
            {
                viewport.gameObject.AddComponent<RectMask2D>();
            }
        }

        private static void FitToNavColumn(PanelElementDescriptor element, bool releaseControlSlot)
        {
            if (element == null) return;

            if (element.IconBackground != null) element.IconBackground.SetActive(false);
            if (!releaseControlSlot || element.Header == null) return;

            Transform slot = element.Header.Find("Title/Element");
            if (slot != null) slot.gameObject.SetActive(false);
        }

        private RectTransform PickerColumn => _tabColumn != null ? _tabColumn : _navColumn;

        private void RebuildNavColumn()
        {
            if (_navColumn == null) return;

            RectTransform from = _statusGroup != null && _statusGroup.Header != null
                ? _statusGroup.Header
                : _navColumn;
            PanelElementDescriptor.RebuildLayoutChain(from, PickerColumn);
        }

        private void OnPanelClosed()
        {
            _panel = null;
            _tabGroup = null;
            _navColumn = null;
            _tabColumn = null;
            _page = null;
            _layersSection = null;
            _backgroundSection = null;
            _performanceSection = null;
            _selector = null;
            _emptyState = null;
            _statusGroup = null;
            _presetDropdown = null;
            _widthSlider = null;
            _heightSlider = null;
            _grabbableToggle = null;
            _moveWithPlayspaceToggle = null;
            _msaaDropdown = null;
            _depthDropdown = null;
            _viewerCapSlider = null;
            _nearClipSlider = null;
            _farClipSlider = null;
            _clipOffsetSlider = null;
            _layerToggles.Clear();
            _cutoutToggle = null;
            _cutoutUnavailable = false;
            _clearFlagsDropdown = null;
            _clearColorPreview = null;
            _clearColorHex = null;
            _clearColorRed = null;
            _clearColorGreen = null;
            _clearColorBlue = null;
            _updateIntervalSlider = null;
            _fullRateSlider = null;
            _halfRateSlider = null;
            _cullDistanceSlider = null;
            // _postProcessingToggle = null;
            _occlusionToggle = null;
            _shadowsToggle = null;
            _fogToggle = null;
            _aoToggle = null;
            _reflectionsToggle = null;
            _rayTracingToggle = null;
            _activeMirror = null;
            _entries.Clear();
        }

        public override void OnReleaseEvent() => OnPanelClosed();

        private void BuildMainRows(RectTransform page)
        {
            PanelElementDescriptor card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, page);
            if (card.Header != null)
            {
                card.Header.gameObject.SetActive(false);
            }
            RectTransform parent = card.ContentParent;

            _widthSlider = AddSlider(parent, "mirror.width", BasisSDKMirror.MinSurfaceSize, BasisSDKMirror.MaxSurfaceSize, false, 2, ValueDisplayMode.Meters, 1f, false);
            _widthSlider.Descriptor.SetTooltip(BasisLocalization.Get("mirror.size.description"));
            _widthSlider.Descriptor.AddOldTitles("mirror.size");
            _widthSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.SurfaceWidth = v;
                Persist();
                RefreshSizeReadouts();
            };

            _heightSlider = AddSlider(parent, "mirror.height", BasisSDKMirror.MinSurfaceSize, BasisSDKMirror.MaxSurfaceSize, false, 2, ValueDisplayMode.Meters, 1f, false);
            _heightSlider.Descriptor.SetTooltip(BasisLocalization.Get("mirror.size.description"));
            _heightSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.SurfaceHeight = v;
                Persist();
                RefreshSizeReadouts();
            };

            _presetDropdown = PanelDropdown.CreateNewEntry(parent);
            Name(_presetDropdown, "mirror.resolution", true);
            _presetDropdown.AssignEntries(BuildPresetLabels());
            _presetDropdown.Descriptor.AddOldTitles("mirror.preset");
            _presetDropdown.OnValueChanged = _ =>
            {
                if (_activeMirror == null || _presetDropdown == null) return;
                int index = _presetDropdown.Index;
                if (index < 0 || index >= ResolutionPresets.Length) return;

                int size = ResolutionPresets[index];
                _activeMirror.ReflectionWidth = size;
                _activeMirror.ReflectionHeight = size;
                Persist();
                ApplyActiveMirrorToControls();
            };

            _grabbableToggle = PanelToggle.CreateNewEntry(parent);
            Name(_grabbableToggle, "mirror.grabbable", true);
            _grabbableToggle.LiveFavouriteKey = GrabbableFavourite;
            _grabbableToggle.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                BasisMirrorSettingsStore.SetPersonalMirrorGrabbable(_activeMirror, v);
                Persist();
            };

            _moveWithPlayspaceToggle = PanelToggle.CreateNewEntry(parent);
            Name(_moveWithPlayspaceToggle, "mirror.moveWithPlayspace", true);
            _moveWithPlayspaceToggle.LiveFavouriteKey = MoveWithPlayspaceFavourite;
            _moveWithPlayspaceToggle.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                BasisMirrorSettingsStore.SetPersonalMirrorMovesWithPlayspace(_activeMirror, v);
                Persist();
            };
        }

        private void BuildAdvancedRows(RectTransform parent)
        {
            _msaaDropdown = PanelDropdown.CreateNewEntry(parent);
            Name(_msaaDropdown, "mirror.msaa", true);
            _msaaDropdown.AssignEntries(BuildMsaaLabels());
            _msaaDropdown.OnValueChanged = _ =>
            {
                if (_activeMirror == null || _msaaDropdown == null) return;
                int index = _msaaDropdown.Index;
                if (index < 0 || index >= MsaaSampleCounts.Length) return;
                _activeMirror.MsaaSamples = MsaaSampleCounts[index];
                Persist();
                RefreshStatus();
            };

            _depthDropdown = PanelDropdown.CreateNewEntry(parent);
            Name(_depthDropdown, "mirror.depthBits", true);
            _depthDropdown.AssignEntries(BuildDepthLabels());
            _depthDropdown.OnValueChanged = _ =>
            {
                if (_activeMirror == null || _depthDropdown == null) return;
                int index = _depthDropdown.Index;
                if (index < 0 || index >= DepthBitOptions.Length) return;
                _activeMirror.DepthBits = DepthBitOptions[index];
                Persist();
            };

            _viewerCapSlider = AddSlider(parent, "mirror.secondaryViewerCap", BasisSDKMirror.MinResolution, BasisSDKMirror.MaxResolution, true, 0, ValueDisplayMode.Raw, 1024f, true);
            _viewerCapSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.SecondaryViewerResolutionCap = Mathf.RoundToInt(v);
                Persist();
            };

            _nearClipSlider = AddSlider(parent, "mirror.nearClip", BasisSDKMirror.MinNearClip, BasisSDKMirror.MaxNearClip, false, 3, ValueDisplayMode.Meters, 0.01f, false);
            _nearClipSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.NearClip = v;
                Persist();
            };

            _farClipSlider = AddSlider(parent, "mirror.farClip", BasisSDKMirror.MinFarClip, BasisSDKMirror.MaxFarClip, false, 1, ValueDisplayMode.Meters, 25f, false);
            _farClipSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.FarClip = v;
                Persist();
            };

            _clipOffsetSlider = AddSlider(parent, "mirror.clipPlaneOffset", BasisSDKMirror.MinClipPlaneOffset, BasisSDKMirror.MaxClipPlaneOffset, false, 3, ValueDisplayMode.Meters, 0.05f, true);
            _clipOffsetSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.SurfaceClipOffset = v;
                Persist();
            };

            ApplyActiveMirrorToControls();
        }

        private void BuildLayerRows(RectTransform parent)
        {
            _layerToggles.Clear();
            for (int Layer = 0; Layer < 32; Layer++)
            {
                string layerName = LayerMask.LayerToName(Layer);
                if (string.IsNullOrEmpty(layerName)) continue;

                int captured = Layer;
                PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
                toggle.Descriptor.SetTitle(BasisLocalization.GetLayerName(Layer));
                toggle.OnValueChanged = v =>
                {
                    if (_activeMirror == null) return;
                    int mask = _activeMirror.ReflectionLayers.value;
                    mask = v ? (mask | (1 << captured)) : (mask & ~(1 << captured));
                    _activeMirror.ReflectionLayers = mask;
                    Persist();
                };
                _layerToggles.Add(captured, toggle);
            }

            ApplyActiveMirrorToControls();
        }

        private void BuildBackgroundRows(RectTransform parent)
        {
            _cutoutToggle = PanelToggle.CreateNewEntry(parent);
            Name(_cutoutToggle, "mirror.cutout", true);
            _cutoutToggle.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;

                bool applied = _activeMirror.SetCutout(v);
                _cutoutUnavailable = v && !applied;
                if (_cutoutUnavailable) _cutoutToggle?.SetValueWithoutNotify(false);

                Persist();
                ApplyClearControlsVisibility();
                RefreshClearColorControls();
                RefreshStatus();
            };

            _clearFlagsDropdown = PanelDropdown.CreateNewEntry(parent);
            Name(_clearFlagsDropdown, "mirror.clearFlags", false);
            _clearFlagsDropdown.AssignLocalizedEntries(ClearFlagEntries(), ClearFlagKeys());
            _clearFlagsDropdown.OnValueChanged = _ =>
            {
                if (_activeMirror == null || _clearFlagsDropdown == null) return;
                int index = _clearFlagsDropdown.Index;
                if (index < 0) return;
                _activeMirror.ClearFlags = (BasisSDKMirror.MirrorClearFlags)index;
                Persist();
                ApplyClearControlsVisibility();
            };

            _clearColorHex = PanelTextField.CreateNewEntry(parent);
            Name(_clearColorHex, "mirror.clearColor.hex", false);
            _clearColorHex.Descriptor.AddOldTitles("mirror.clearColor");
            _clearColorHex.Descriptor.SearchStandIn = _clearFlagsDropdown.Descriptor;
            _clearColorHex.OnValueChanged = hex =>
            {
                if (_activeMirror == null) return;
                if (!TryParseColor(hex, out Color parsed)) return;
                _activeMirror.ClearColor = parsed;
                Persist();
                RefreshClearColorControls();
            };

            Transform slot = _clearColorHex.Descriptor.Header != null ? _clearColorHex.Descriptor.Header.Find("Title/Element") : null;
            _clearColorPreview = PanelImage.CreateNew(slot != null ? slot.parent : parent);
            _clearColorPreview.SetSize(new Vector2(58, 58));
            if (slot != null)
            {
                _clearColorPreview.transform.SetSiblingIndex(slot.GetSiblingIndex());
                if (slot.parent.TryGetComponent(out HorizontalOrVerticalLayoutGroup line))
                {
                    line.spacing = 12f;
                }
            }

            _clearColorRed = CreateChannelSlider(parent, "mirror.clearColor.red", 0);
            _clearColorGreen = CreateChannelSlider(parent, "mirror.clearColor.green", 1);
            _clearColorBlue = CreateChannelSlider(parent, "mirror.clearColor.blue", 2);

            ApplyActiveMirrorToControls();
        }

        private PanelSlider CreateChannelSlider(RectTransform parent, string titleKey, int channel)
        {
            PanelSlider slider = AddSlider(parent, titleKey, 0f, 255f, true, 0, ValueDisplayMode.Raw, 0f, false);
            slider.Descriptor.SearchStandIn = _clearFlagsDropdown.Descriptor;
            slider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                Color color = _activeMirror.ConfiguredClearColor;
                color[channel] = Mathf.Clamp01(v / 255f);
                _activeMirror.ClearColor = color;
                Persist();
                RefreshClearColorControls();
            };
            return slider;
        }

        private void BuildPerformanceRows(RectTransform parent)
        {
            _updateIntervalSlider = AddSlider(parent, "mirror.updateInterval", BasisSDKMirror.MinUpdateInterval, BasisSDKMirror.MaxUpdateInterval, true, 0, ValueDisplayMode.Raw, 1f, true);
            _updateIntervalSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.UpdateInterval = Mathf.RoundToInt(v);
                Persist();
            };

            _cullDistanceSlider = AddSlider(parent, "mirror.cullDistance", 0f, BasisSDKMirror.MaxRateDistance, false, 1, ValueDisplayMode.Meters, 25f, true);
            _cullDistanceSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.CullRange = v;
                Persist();
            };

            _fullRateSlider = AddSlider(parent, "mirror.fullRateDistance", 0f, BasisSDKMirror.MaxRateDistance, false, 1, ValueDisplayMode.Meters, 4f, true);
            _fullRateSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.FullRateRange = v;
                Persist();
            };

            _halfRateSlider = AddSlider(parent, "mirror.halfRateDistance", 0f, BasisSDKMirror.MaxRateDistance, false, 1, ValueDisplayMode.Meters, 10f, false);
            _halfRateSlider.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.HalfRateRange = v;
                Persist();
            };

            // Post processing is deliberately not offered: the mirror camera running it stacks a
            // second pass on top of the one the player camera already applied.
            // _postProcessingToggle = PanelToggle.CreateNewEntry(content);
            // _postProcessingToggle.Descriptor.SetTitle(BasisLocalization.Get("mirror.postProcessing"));
            // _postProcessingToggle.OnValueChanged = v =>
            // {
            //     if (_activeMirror == null) return;
            //     _activeMirror.UsePostProcessing = v;
            //     Persist();
            // };

            _shadowsToggle = PanelToggle.CreateNewEntry(parent);
            Name(_shadowsToggle, "mirror.shadows", false);
            _shadowsToggle.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.RenderShadows = v;
                Persist();
            };

#if BASIS_HAS_VOLUMETRIC_FOG
            _fogToggle = PanelToggle.CreateNewEntry(parent);
            Name(_fogToggle, "settings.graphics.fog.title", false);
            _fogToggle.Descriptor.SetTooltip(BasisLocalization.Get("mirror.fog.description"));
            _fogToggle.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.RenderVolumetricFog = v;
                Persist();
            };
#endif

            if (BasisLightingSolutions.CanDrawAmbientOcclusion)
            {
                _aoToggle = PanelToggle.CreateNewEntry(parent);
                Name(_aoToggle, "settings.graphics.rtao.title", false);
                _aoToggle.Descriptor.SetTooltip(BasisLocalization.Get("mirror.ambientOcclusion.description"));
                _aoToggle.OnValueChanged = v =>
                {
                    if (_activeMirror == null) return;
                    _activeMirror.RenderAmbientOcclusion = v;
                    Persist();
                };
            }

            if (BasisLightingSolutions.CanDrawReflections)
            {
                _reflectionsToggle = PanelToggle.CreateNewEntry(parent);
                Name(_reflectionsToggle, "settings.graphics.reflections.title", false);
                _reflectionsToggle.Descriptor.SetTooltip(BasisLocalization.Get("mirror.reflections.description"));
                _reflectionsToggle.OnValueChanged = v =>
                {
                    if (_activeMirror == null) return;
                    _activeMirror.RenderReflections = v;
                    Persist();
                };
            }

            if (BasisLightingSolutions.CanTraceRays)
            {
                _rayTracingToggle = PanelToggle.CreateNewEntry(parent);
                Name(_rayTracingToggle, "settings.graphics.gi.mode.rayTraced", false);
                _rayTracingToggle.Descriptor.SetTooltip(BasisLocalization.Get("mirror.rayTracing.description"));
                _rayTracingToggle.OnValueChanged = v =>
                {
                    if (_activeMirror == null) return;
                    _activeMirror.RenderRayTracing = v;
                    Persist();
                };
            }

            _occlusionToggle = PanelToggle.CreateNewEntry(parent);
            Name(_occlusionToggle, "mirror.occlusionCulling", false);
            _occlusionToggle.OnValueChanged = v =>
            {
                if (_activeMirror == null) return;
                _activeMirror.UseOcclusionCulling = v;
                Persist();
            };

            ApplyActiveMirrorToControls();
        }

        private void RebuildSelector()
        {
            if (_selector == null) return;

            _entries.Clear();
            List<string> labels = new List<string>();
            for (int Index = 0; Index < BasisMirrorRegistry.Mirrors.Count; Index++)
            {
                BasisSDKMirror mirror = BasisMirrorRegistry.Mirrors[Index];
                if (mirror == null) continue;
                _entries.Add(mirror);
                labels.Add($"{_entries.Count}. {mirror.DisplayName}");
            }

            _selector.AssignEntries(labels);

            if (_entries.Count == 0)
            {
                _selector.gameObject.SetActive(false);
                _emptyState?.SetActive(true);
                _statusGroup?.SetActive(false);
                _activeMirror = null;
                RebuildNavColumn();
                return;
            }

            _selector.gameObject.SetActive(true);
            _emptyState?.SetActive(false);
            _statusGroup?.SetActive(true);

            int index = _activeMirror != null ? _entries.IndexOf(_activeMirror) : 0;
            if (index < 0) index = 0;
            _activeMirror = _entries[index];
            _selector.SetValueWithoutNotify(labels[index]);

            ApplyActiveMirrorToControls();
            RebuildNavColumn();
        }

        private void OnSelectionChanged()
        {
            if (_selector == null) return;
            int index = _selector.Index;
            if (index < 0 || index >= _entries.Count) return;

            _activeMirror = _entries[index];
            ApplyActiveMirrorToControls();
        }

        private void ApplyActiveMirrorToControls()
        {
            if (_activeMirror == null) return;

            _cutoutUnavailable = false;

            if (_activeMirror.HasSurfaceSize)
            {
                Vector2 surface = _activeMirror.SurfaceSize;
                _widthSlider?.SetValueWithoutNotify(surface.x);
                _heightSlider?.SetValueWithoutNotify(surface.y);
            }

            bool personalMirror = BasisMirrorSettingsStore.IsPersonalMirror(_activeMirror);
            bool moved = ShowRow(_grabbableToggle, personalMirror);
            moved |= ShowRow(_moveWithPlayspaceToggle, personalMirror);
            if (moved)
            {
                SettingsProviderGraphicsRows.Relayout(_grabbableToggle.transform.parent, _page);
            }
            if (personalMirror)
            {
                _grabbableToggle?.SetValueWithoutNotify(BasisMirrorSettingsStore.PersonalMirrorGrabbable(_activeMirror));
                _moveWithPlayspaceToggle?.SetValueWithoutNotify(BasisMirrorSettingsStore.PersonalMirrorMovesWithPlayspace(_activeMirror));
            }

            _viewerCapSlider?.SetValueWithoutNotify(_activeMirror.SecondaryViewerResolutionCap);
            string presetLabel = CurrentPresetLabel();
            if (presetLabel != null) _presetDropdown?.SetValueWithoutNotify(presetLabel);
            _msaaDropdown?.SetValueWithoutNotify(MsaaLabel(_activeMirror.MsaaSamples));
            _depthDropdown?.SetValueWithoutNotify(DepthLabel(_activeMirror.DepthBits));

            _nearClipSlider?.SetValueWithoutNotify(_activeMirror.NearClip);
            _farClipSlider?.SetValueWithoutNotify(_activeMirror.FarClip);
            _clipOffsetSlider?.SetValueWithoutNotify(_activeMirror.SurfaceClipOffset);

            int mask = _activeMirror.ReflectionLayers.value;
            foreach (KeyValuePair<int, PanelToggle> pair in _layerToggles)
            {
                pair.Value?.SetValueWithoutNotify((mask & (1 << pair.Key)) != 0);
            }

            _cutoutToggle?.SetValueWithoutNotify(_activeMirror.CutoutEnabled);
            _clearFlagsDropdown?.SetValueWithoutNotify(((int)_activeMirror.ConfiguredClearFlags).ToString());
            RefreshClearColorControls();
            ApplyClearControlsVisibility();

            _updateIntervalSlider?.SetValueWithoutNotify(_activeMirror.UpdateInterval);
            _fullRateSlider?.SetValueWithoutNotify(_activeMirror.FullRateRange);
            _halfRateSlider?.SetValueWithoutNotify(_activeMirror.HalfRateRange);
            _cullDistanceSlider?.SetValueWithoutNotify(_activeMirror.CullRange);

            // _postProcessingToggle?.SetValueWithoutNotify(_activeMirror.UsePostProcessing);
            _occlusionToggle?.SetValueWithoutNotify(_activeMirror.UseOcclusionCulling);
            _shadowsToggle?.SetValueWithoutNotify(_activeMirror.RenderShadows);
            _fogToggle?.SetValueWithoutNotify(_activeMirror.RenderVolumetricFog);
            _aoToggle?.SetValueWithoutNotify(_activeMirror.RenderAmbientOcclusion);
            _reflectionsToggle?.SetValueWithoutNotify(_activeMirror.RenderReflections);
            _rayTracingToggle?.SetValueWithoutNotify(_activeMirror.RenderRayTracing);

            RefreshHeadings();
            RefreshStatus();
        }

        private void RefreshResolutionReadouts()
        {
            string preset = CurrentPresetLabel();
            if (preset != null) _presetDropdown?.SetValueWithoutNotify(preset);
            RefreshStatus();
        }

        /// <summary>
        /// Width and height are clamped and applied through the transform, so a rejected or adjusted
        /// value has to be reflected back rather than leaving the handle where the user dropped it.
        /// </summary>
        private void RefreshSizeReadouts()
        {
            if (_activeMirror == null || !_activeMirror.HasSurfaceSize) return;

            Vector2 surface = _activeMirror.SurfaceSize;
            _widthSlider?.SetValueWithoutNotify(surface.x);
            _heightSlider?.SetValueWithoutNotify(surface.y);
            RefreshStatus();
        }

        private void RefreshClearColorControls()
        {
            if (_activeMirror == null) return;

            Color color = _activeMirror.ConfiguredClearColor;
            if (_clearColorPreview != null && _clearColorPreview.Image != null)
            {
                _clearColorPreview.Image.color = color;
            }
            _clearColorRed?.SetValueWithoutNotify(Mathf.Round(Mathf.Clamp01(color.r) * 255f));
            _clearColorGreen?.SetValueWithoutNotify(Mathf.Round(Mathf.Clamp01(color.g) * 255f));
            _clearColorBlue?.SetValueWithoutNotify(Mathf.Round(Mathf.Clamp01(color.b) * 255f));
            _clearColorHex?.SetValueWithoutNotify(ColorUtility.ToHtmlStringRGBA(color));
        }

        /// <summary>
        /// The cutout owns the clear while it is on — it forces a fully transparent Solid Color —
        /// so the manual clear controls are taken away rather than left showing a value the mirror
        /// is not using.
        /// </summary>
        private void ApplyClearControlsVisibility()
        {
            if (_activeMirror == null) return;

            bool cutout = _activeMirror.CutoutEnabled;
            bool showColor = !cutout &&
                _activeMirror.ConfiguredClearFlags == BasisSDKMirror.MirrorClearFlags.Color;

            bool changed = ShowRow(_clearFlagsDropdown, !cutout);
            changed |= ShowRow(_clearColorHex, showColor);
            changed |= ShowRow(_clearColorRed, showColor);
            changed |= ShowRow(_clearColorGreen, showColor);
            changed |= ShowRow(_clearColorBlue, showColor);
            if (changed)
            {
                SettingsProviderGraphicsRows.Relayout(_clearColorHex.transform.parent, _page);
            }
        }

        private static bool ShowRow(PanelComponent row, bool value)
        {
            if (row == null || row.gameObject.activeSelf == value)
            {
                return false;
            }
            row.gameObject.SetActive(value);
            return true;
        }

        // ---- Headings ------------------------------------------------------------------------------

        private void RefreshHeadings()
        {
            if (_activeMirror == null || _page == null)
            {
                return;
            }
            CountLayers(_activeMirror.ReflectionLayers.value, out int on, out int all);
            _layersSection.SetState(BasisLocalization.Get("settings.graphics.state.of", on, all));
            _backgroundSection.SetState(BasisLocalization.Get(_activeMirror.CutoutEnabled
                ? "mirror.cutout"
                : ClearFlagKeys()[Mathf.Clamp((int)_activeMirror.ConfiguredClearFlags, 0, ClearFlagKeys().Count - 1)]));
            _performanceSection.SetState(PerformanceState(_activeMirror.UpdateInterval, _activeMirror.CullRange));
        }

        /// <summary>How many of the layers that have a name, and therefore a row, are set in <paramref name="mask"/>.</summary>
        internal static void CountLayers(int mask, out int on, out int all)
        {
            on = 0;
            all = 0;
            for (int Layer = 0; Layer < 32; Layer++)
            {
                if (string.IsNullOrEmpty(LayerMask.LayerToName(Layer)))
                {
                    continue;
                }
                all++;
                on += (mask & (1 << Layer)) != 0 ? 1 : 0;
            }
        }

        internal static string PerformanceState(int interval, float range)
        {
            string rate = interval <= 1 ? BasisLocalization.Get("mirror.state.everyFrame") : BasisLocalization.Get("mirror.state.everyNth", interval);
            return BasisLocalization.Get("mirror.state.upTo", rate, range.ToString("0.#"));
        }

        private void RefreshStatus()
        {
            if (_statusGroup == null || _activeMirror == null) return;

            Vector2Int effective = _activeMirror.EffectiveResolution;
            string body = string.Format(
                BasisLocalization.Get("mirror.status.effectiveResolution"), effective.x, effective.y);

            if (_activeMirror.HasSurfaceSize)
            {
                Vector2 surface = _activeMirror.SurfaceSize;
                body += "\n" + string.Format(
                    BasisLocalization.Get("mirror.status.surfaceSize"),
                    surface.x.ToString("0.##"), surface.y.ToString("0.##"));
            }

            if (BasisSDKMirror.ResolutionIsOverriddenGlobally)
            {
                body += "\n" + BasisLocalization.Get("mirror.status.globalOverride");
            }
            if (!BasisMirrorSettingsStore.IsPersisted(_activeMirror))
            {
                body += "\n" + BasisLocalization.Get("mirror.status.notPersisted");
            }
            if (_cutoutUnavailable)
            {
                body += "\n" + BasisLocalization.Get("mirror.cutout.unavailable");
            }

            _statusGroup.SetDescription(body);
            RebuildNavColumn();
        }

        private void Persist()
        {
            BasisMirrorSettingsStore.CaptureFrom(_activeMirror);
            RefreshHeadings();
        }

        private static bool TryParseColor(string hex, out Color color)
        {
            if (string.IsNullOrEmpty(hex))
            {
                color = default;
                return false;
            }
            if (!hex.StartsWith("#")) hex = "#" + hex;
            return ColorUtility.TryParseHtmlString(hex, out color);
        }

        private static List<string> BuildPresetLabels()
        {
            List<string> labels = new List<string>(ResolutionPresets.Length);
            for (int Index = 0; Index < ResolutionPresets.Length; Index++)
            {
                labels.Add(PresetLabel(ResolutionPresets[Index]));
            }
            return labels;
        }

        private static string PresetLabel(int size) => $"{size} x {size}";

        private string CurrentPresetLabel()
        {
            if (_activeMirror == null) return null;

            int width = _activeMirror.ReflectionWidth;
            if (width != _activeMirror.ReflectionHeight) return null;

            for (int Index = 0; Index < ResolutionPresets.Length; Index++)
            {
                if (ResolutionPresets[Index] == width) return PresetLabel(width);
            }
            return null;
        }

        private static List<string> BuildMsaaLabels()
        {
            List<string> labels = new List<string>(MsaaSampleCounts.Length);
            for (int Index = 0; Index < MsaaSampleCounts.Length; Index++)
            {
                labels.Add(MsaaLabel(MsaaSampleCounts[Index]));
            }
            return labels;
        }

        private static string MsaaLabel(int samples)
        {
            return samples <= 1 ? BasisLocalization.Get("mirror.msaa.off") : $"{samples}x";
        }

        private static List<string> BuildDepthLabels()
        {
            List<string> labels = new List<string>(DepthBitOptions.Length);
            for (int Index = 0; Index < DepthBitOptions.Length; Index++)
            {
                labels.Add(DepthLabel(DepthBitOptions[Index]));
            }
            return labels;
        }

        private static string DepthLabel(int bits)
        {
            return bits >= 24 ? "24" : "16";
        }

        private static List<string> ClearFlagEntries()
        {
            return new List<string> { "0", "1", "2", "3", "4" };
        }

        private static List<string> ClearFlagKeys()
        {
            return new List<string>
            {
                "mirror.clearFlags.fromReferenceCamera",
                "mirror.clearFlags.skybox",
                "mirror.clearFlags.color",
                "mirror.clearFlags.depth",
                "mirror.clearFlags.nothing",
            };
        }
    }
}
