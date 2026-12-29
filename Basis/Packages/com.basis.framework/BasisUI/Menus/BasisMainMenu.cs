using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.BTween;
using Basis.Scripts.Drivers;
using Basis.Scripts.UI.UI_Panels;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    [AutoStaticsCleanup]
    public partial class BasisMainMenu : BasisMenuBase<BasisMainMenu>
    {
        public static event Action<bool> OpenStateChanged;

        public const string MenuTitleKey = "menu.main.title";
        public static string MenuTitle => BasisLocalization.Get(MenuTitleKey);

        public static string ActiveMenuTitle
        {
            get
            {
                if (!Instance || !Instance.ActiveMenu)
                {
                    return string.Empty;
                }

                return Instance.ActiveMenu.Data.Title;
            }
        }

        public BasisMenuPanel HotbarMenu;
        public PanelElementDescriptor HorizontalLayout;

        private string _hoverTooltipText;
        private RectTransform _hoverAnchor;
        private float _progressPercentage;
        private bool _progressActive;

        public override Component ProviderButtonParent => HorizontalLayout ? HorizontalLayout.ContentParent : null;

        private const float WidestStretch = 1.8f, ExitWidth = 140f;
        private BasisMenuPlates _plates;
        private RectTransform _exitSpot;

        /// <summary>The bar is for what is always there, with the way out always at its right end. The rest is on plates below.</summary>
        private static BasisMenuGroup GroupOf(BasisMenuActionProvider<BasisMainMenu> provider) => provider.MenuGroup;
        private static bool IsExit(BasisMenuActionProvider<BasisMainMenu> provider) => provider is ExitProvider;

        /// <summary>The right end of the bar. The other buttons scroll beside it.</summary>
        private Component ExitSpot()
        {
            if (_exitSpot == null)
            {
                RectTransform inside = HotbarMenu.Descriptor.ContentParent;
                _exitSpot = BasisWorldPanelKit.CreateRect("Exit", inside.parent, Vector2.zero, Vector2.zero);
                _exitSpot.anchorMin = new Vector2(1f, 0f);
                _exitSpot.anchorMax = Vector2.one;
                _exitSpot.offsetMax = inside.offsetMax;
                _exitSpot.offsetMin = new Vector2(inside.offsetMax.x - ExitWidth, inside.offsetMin.y);
                inside.offsetMax -= new Vector2(ExitWidth, 0f);
            }
            return _exitSpot;
        }
        private void RemoveExitSpot()
        {
            if (_exitSpot != null)
            {
                HotbarMenu.Descriptor.ContentParent.offsetMax += new Vector2(ExitWidth, 0f);
                UnityEngine.Object.Destroy(_exitSpot.gameObject);
                _exitSpot = null;
            }
        }

        protected override Component ButtonParentOf(BasisMenuActionProvider<BasisMainMenu> provider)
        {
            if (IsExit(provider))
            {
                return ExitSpot();
            }
            BasisMenuGroup group = GroupOf(provider);
            if (group == BasisMenuGroup.Core)
            {
                return ProviderButtonParent;
            }
            _plates ??= new BasisMenuPlates(MenuObjectInstance.PanelRoot);
            return _plates.ParentOf(group);
        }
        protected override void DressButton(BasisMenuActionProvider<BasisMainMenu> provider, PanelButton button)
        {
            if (GroupOf(provider) != BasisMenuGroup.Core)
            {
                BasisMenuPlates.Dress(button);
            }
        }
        protected override void OnButtonsBound(bool changed)
        {
            if (!changed)
            {
                return;
            }
            if (!BoundButtons.Exists(bound => IsExit(bound.Provider)))
            {
                RemoveExitSpot();
            }
            FitBar();
            if (_plates == null)
            {
                return;
            }
            _plates.Clear();
            foreach (BoundButton bound in BoundButtons)
            {
                BasisMenuGroup group = GroupOf(bound.Provider);
                if (group != BasisMenuGroup.Core)
                {
                    _plates.Add(group, bound.Button);
                }
            }
            _plates.Arrange();
            _chips?.Wake();
        }

        /// <summary>The bar's own buttons share its width. They only change places when one of them comes or goes.</summary>
        internal void FitBar()
        {
            float room = HotbarMenu.Data.PanelSize.x + HotbarMenu.Descriptor.ContentParent.sizeDelta.x, needed = 0f;
            foreach (BoundButton bound in BoundButtons)
            {
                if (OnBar(bound))
                {
                    needed += bound.Width;
                }
                else if (IsExit(bound.Provider) && bound.Button)
                {
                    RectTransform exit = bound.Button.rectTransform;
                    exit.anchorMin = Vector2.zero;
                    exit.anchorMax = Vector2.one;
                    exit.offsetMin = exit.offsetMax = Vector2.zero;
                }
            }
            float stretch = needed > 0f ? Mathf.Clamp(room / needed, 1f, WidestStretch) : 1f;
            foreach (BoundButton bound in BoundButtons)
            {
                float width = bound.Width * stretch;
                if (OnBar(bound) && !Mathf.Approximately(bound.Button.Layout.minWidth, width))
                {
                    bound.Button.SetWidth(width);
                }
            }
        }
        private static bool OnBar(BoundButton bound) => GroupOf(bound.Provider) == BasisMenuGroup.Core && !IsExit(bound.Provider) && bound.Button && bound.Button.gameObject.activeSelf;

        private BasisMenuChips _chips;
        private BasisMenuChips Chips
        {
            get
            {
                if (_chips == null)
                {
                    Transform face = HotbarMenu.transform.Find("Background");
                    _chips = new BasisMenuChips(MenuObjectInstance.PanelRoot, face != null && face.TryGetComponent(out Image look) ? look.material : null, () => _plates != null && _plates.Any);
                }
                return _chips;
            }
        }

        public BasisMainMenu()
        {
            if (!MenuObjectInstance)
            {
                BasisDebug.LogError("Main menu root failed to load, menu not built.");
                return;
            }
            HotbarMenu = BasisMenuPanel.CreateNew(BasisMenuPanel.PanelData.Toolbar(MenuTitle), MenuObjectInstance.PanelRoot);
            HotbarMenu.SetLayer(BasisMenuPanel.PanelLayer.MainMenu);

            HorizontalLayout = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.ScrollViewHorizontal, HotbarMenu.Descriptor.ContentParent);
            if(HorizontalLayout.ContentParent.TryGetComponent(out BasisHorizontalLayout Layout))
            {
                Layout.spacing = 0;
            }
            else
            {
                BasisDebug.LogError("Unable to find Horizontal Spacing!");
            }
            BindProvidersToButtons();
            BasisUILoadingBar.OnDisplayChanged += OnLoadingProgressChanged;
            OnLoadingProgressChanged(BasisUILoadingBar.CurrentDisplay, BasisUILoadingBar.CurrentPercentage, BasisUILoadingBar.HasDisplay);
            AnimateMenuEntrance();
        }

        public override void Release()
        {
            BasisUILoadingBar.OnDisplayChanged -= OnLoadingProgressChanged;
            _chips?.Release();
            base.Release();
        }

        private void AnimateMenuEntrance()
        {
            UIAnimations.PanelIn(HotbarMenu);
            _plates?.Entrance();

            // Stagger the hotbar buttons with a slide up. SlideIn captures each button's
            // CURRENT anchoredPosition as its destination, and the buttons were created this
            // frame — the layout group has not placed them yet, so without settling the layout
            // first every destination is the prefab default and the bar animates into a stack.
            if (ProviderButtons.Count > 0)
            {
                PanelElementDescriptor.RebuildLayoutChain(HorizontalLayout.ContentParent, HotbarMenu.Descriptor.rectTransform);
                List<RectTransform> buttonTransforms = new List<RectTransform>(ProviderButtons.Count);
                foreach (PanelButton button in ProviderButtons)
                {
                    if (button.transform.parent == HorizontalLayout.ContentParent)
                    {
                        buttonTransforms.Add(button.rectTransform);
                    }
                }
                UIAnimations.StaggerEntrance(buttonTransforms.ToArray());
            }
        }

        /// <summary>
        /// Show a hint with the given text. Empty text takes it away.
        /// </summary>
        public static void ShowTooltip(string text) => ShowTooltip(text, null);

        /// <summary>The same for the control at <paramref name="anchor"/>, so that the text can be shown beside it.</summary>
        public static void ShowTooltip(string text, RectTransform anchor)
        {
            if (!Instance) return;
            BasisMainMenu menu = (BasisMainMenu)Instance;
            menu._hoverTooltipText = string.IsNullOrEmpty(text) ? null : text;
            menu._hoverAnchor = anchor;
            menu.ShowHoverChip();
        }

        /// <summary>
        /// Take the hint away.
        /// </summary>
        public static void HideTooltip()
        {
            if (!Instance) return;
            BasisMainMenu menu = (BasisMainMenu)Instance;
            menu._hoverTooltipText = null;
            menu._hoverAnchor = null;
            menu._chips?.Hide();
        }

        private void OnLoadingProgressChanged(string display, float percentage, bool active)
        {
            _progressPercentage = percentage;
            _progressActive = active;
            ShowLoading();
        }

        private void ShowHoverChip()
        {
            if (_chips != null || _hoverTooltipText != null)
            {
                Chips.Show(_hoverTooltipText, _hoverAnchor);
            }
        }

        private void ShowLoading()
        {
            // Only what is loading: a text that went away with its control must not come back with the next step of a load.
            if (_chips != null || _progressActive)
            {
                Chips.ShowLoading(BasisUILoadingBar.CurrentDisplay, _progressPercentage, BasisUILoadingBar.CurrentUnknown, _progressActive);
            }
        }

        public static bool Enabled => Basis.Scripts.Common.BasisAppConfig.Feature(Basis.Scripts.Common.BasisAppConfig.MainMenu);
        public static void Open()
        {
            if (!Enabled)
            {
                return;
            }
            BasisUILoadingBar.SetHudSuppressed(true);
            BasisUIManagement.CloseAllMenus();

            if (Instance)
            {
                // Re-opening rebuilds the menu, taking the active page and the virtual
                // keyboard with it. Snapshot them so an unsolicited prompt that forced the
                // menu open can put them back when it closes.
                BasisMenuPromptRestore.Capture();
                BasisPanelGhost.Rebuilding = true;
                try
                {
                    Instance.Release();
                }
                finally
                {
                    BasisPanelGhost.Rebuilding = false;
                }
            }
            IsTemporarilyHidden = false;
            _hiddenToggleRequested = null;

            Instance = new BasisMainMenu();
            if (!Instance.MenuObjectInstance)
            {
                Instance.Release();
                Instance = null;
                BasisMenuStateMemory.WasOpen = false;
                return;
            }
            BasisMenuPromptRestore.SetOwner(Instance.MenuObjectInstance);
            BasisCursorManagement.UnlockCursor(nameof(BasisMainMenu));
            SetMicrophoneIconHudVisible(false);
            BasisMenuStateMemory.WasOpen = true;
            OpenStateChanged?.Invoke(true);
        }
        public static void OpenWithProvider(string ProviderTitle) => OpenWithProvider(FindProvider(ProviderTitle));

        public static void OpenWithProvider(BasisMenuActionProvider<BasisMainMenu> provider)
        {
            Open();
            if (!Instance)
            {
                return;
            }
            // Landing on a named provider is deliberate navigation, not a prompt displacing a
            // page, so there is nothing to put back. Dropping the snapshot Open just took stops
            // the next in-menu confirmation from being restored onto the page we came from.
            BasisMenuPromptRestore.Clear();
            provider?.RunAction();
        }

        public static BasisMenuActionProvider<BasisMainMenu> FindProvider(string title)
        {
            int count = Providers.Count;
            for (int Index = 0; Index < count; Index++)
            {
                BasisMenuActionProvider<BasisMainMenu> provider = Providers[Index];
                if (provider != null && provider.Title == title)
                {
                    return provider;
                }
            }
            return null;
        }

        public static BasisMenuActionProvider<BasisMainMenu> ActivePanelProvider
        {
            get
            {
                if (!Instance || !Instance.ActiveMenu)
                {
                    return null;
                }
                return Instance.ActiveProvider ?? FindProvider(Instance.ActiveMenu.Data.Title);
            }
        }

        /// <summary>
        /// True while the open menu is hidden from view (e.g. during calibration) but still alive,
        /// so its active page and that page's state survive until it is shown again.
        /// </summary>
        public static bool IsTemporarilyHidden { get; private set; }
        private static Action _hiddenToggleRequested;

        /// <summary>
        /// Hide the whole open menu without releasing it. While hidden, the menu toggle input
        /// shows the menu again and invokes <paramref name="onToggleWhileHidden"/> instead of closing it.
        /// </summary>
        public static void HideTemporarily(Action onToggleWhileHidden)
        {
            if (!Instance || !Instance.MenuObjectInstance)
            {
                return;
            }

            HideTooltip();
            _hiddenToggleRequested = onToggleWhileHidden;
            IsTemporarilyHidden = true;
            Instance.MenuObjectInstance.gameObject.SetActive(false);
        }

        /// <summary>Show a menu hidden by <see cref="HideTemporarily"/> again.</summary>
        public static void RestoreFromHide()
        {
            if (!IsTemporarilyHidden)
            {
                return;
            }

            IsTemporarilyHidden = false;
            _hiddenToggleRequested = null;
            if (Instance && Instance.MenuObjectInstance)
            {
                Instance.MenuObjectInstance.gameObject.SetActive(true);
            }
        }

        public static void Toggle()
        {
            if (Instance && IsTemporarilyHidden)
            {
                Action onToggle = _hiddenToggleRequested;
                RestoreFromHide();
                onToggle?.Invoke();
                return;
            }

            if (Instance)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public static void Close()
        {
            if (!Instance)
            {
                return;
            }

            // Closing outright is the user's own decision — there is nothing left to put back.
            BasisMenuPromptRestore.Clear();
            Instance.Release();
            Instance = null;
            IsTemporarilyHidden = false;
            _hiddenToggleRequested = null;
            BasisMenuStateMemory.WasOpen = false;
            BasisCursorManagement.LockCursor(nameof(BasisMainMenu));
            BasisUILoadingBar.SetHudSuppressed(false);
            SetMicrophoneIconHudVisible(true);
            OpenStateChanged?.Invoke(false);
        }

        private static void SetMicrophoneIconHudVisible(bool visible)
        {
#if !BASIS_DISABLE_MICROPHONE
            if (BasisLocalCameraDriver.Instance != null)
            {
                BasisLocalCameraDriver.Instance.microphoneIconDriver.HardEnableVisuals(visible);
            }
#endif
        }

        public static BasisMenuPanel CreateActiveMenu(BasisMenuPanel.PanelData data, string style, BasisMenuActionProvider<BasisMainMenu> provider = null)
        {
            if (!Instance || !Instance.MenuObjectInstance)
            {
                return null;
            }
            if (Instance.Dialogue)
            {
                Instance.Dialogue.ReleaseInstance();
            }
            // Some providers close the page before theirs themselves, in the same frame.
            bool replaces = Instance.ActiveMenu || _pageClosedFrame == Time.frameCount;
            if (Instance.ActiveMenu)
            {
                if (Instance.ActiveMenu.Data.Title == data.Title)
                {
                    return Instance.ActiveMenu;
                }
                else
                {
                    // Notify the previous provider that its panel is being released
                    if (Instance.ActiveProvider != null)
                    {
                        Instance.ActiveProvider.OnReleaseEvent();
                    }

                    Instance.ActiveMenu.ReleaseInstance();
                }
            }

            Instance.ActiveMenu = BasisMenuPanel.CreateNew(data, Instance.MenuObjectInstance.PanelRoot, style);
            Instance.ActiveProvider = provider;
            BasisMenuStateMemory.ActiveProviderTitle = data.Title;

            // Every provider panel gets the move handle. They all open where the user last left one, so going from
            // one page to another does not move the menu.
            BasisPanelOffsetMemory.Adopt(SharedPanelOffsetKey, ResolvePanelOffsetKey(data.Title, provider));
            BasisPanelMoveHandle.Attach(Instance.ActiveMenu, SharedPanelOffsetKey);

            // A page that takes another one's place is simply there: fading it in would leave a gap between the two.
            if (!replaces)
            {
                UIAnimations.PageIn(Instance.ActiveMenu);
            }

            return Instance.ActiveMenu;
        }

        private const string SharedPanelOffsetKey = "page";
        private static int _pageClosedFrame = -1;

        /// <summary>
        /// Stable per-provider key under which placements were remembered before the pages shared one. Most providers do not hand
        /// themselves to <see cref="CreateActiveMenu"/>, so the one whose title built this panel is
        /// looked up instead — its type name survives a language change, which the localized title
        /// on <see cref="BasisMenuPanel.PanelData"/> would not.
        /// </summary>
        private static string ResolvePanelOffsetKey(string title, BasisMenuActionProvider<BasisMainMenu> provider)
        {
            provider ??= FindProvider(title);
            return provider != null ? provider.GetType().Name : title;
        }

        public static void CloseActivePanel()
        {
            if (!Instance || !Instance.ActiveMenu)
            {
                return;
            }

            if (Instance.ActiveProvider != null)
            {
                Instance.ActiveProvider.OnReleaseEvent();
            }

            _pageClosedFrame = Time.frameCount;
            Instance.ActiveMenu.ReleaseInstance();
            Instance.ActiveMenu = null;
            Instance.ActiveProvider = null;
            BasisMenuStateMemory.ActiveProviderTitle = string.Empty;
        }
    }
}
