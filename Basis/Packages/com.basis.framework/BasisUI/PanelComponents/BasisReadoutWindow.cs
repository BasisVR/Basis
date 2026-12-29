using System;
using System.Collections.Generic;
using Basis.BasisUI.Styling;
using Basis.BTween;
using Basis.Scripts.Networking;
using Basis.Scripts.UI;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The small window behind the line beside the settings title: one switch for everything that line can show, and its style. Close or a
    /// press beside it shuts it.
    /// </summary>
    [AutoStaticsCleanup]
    public partial class BasisReadoutWindow : MonoBehaviour
    {
        public const string TitleKey = "settings.readouts.title";
        public const string OpenTooltipKey = "settings.readouts.open.tooltip";
        private const string NeedsServerKey = "settings.readouts.needsServer";

        /// <summary>Where a shared switch says it is, see <see cref="BasisMenuLocation"/>.</summary>
        internal const string SharePlace = "readouts";

        private readonly struct Row
        {
            public readonly BasisReadout Readout;
            public readonly string TitleKey;
            public readonly BasisSettingsBinding<bool> Binding;

            public Row(BasisReadout readout, string titleKey, BasisSettingsBinding<bool> binding)
            {
                Readout = readout;
                TitleKey = titleKey;
                Binding = binding;
            }

            public string TooltipKey => TitleKey + ".tooltip";
        }

        [NoAutoStaticsCleanup]
        private static readonly Row[] Rows =
        {
            new Row(BasisReadout.Time, "settings.readouts.time", BasisSettingsDefaults.ReadoutTime),
            new Row(BasisReadout.HalfDayClock, "settings.readouts.halfDay", BasisSettingsDefaults.ReadoutHalfDay),
            new Row(BasisReadout.Seconds, "settings.readouts.seconds", BasisSettingsDefaults.ReadoutSeconds),
            new Row(BasisReadout.Session, "settings.readouts.session", BasisSettingsDefaults.ReadoutSession),
            new Row(BasisReadout.RoundTrip, "settings.readouts.roundTrip", BasisSettingsDefaults.ReadoutRoundTrip),
            new Row(BasisReadout.OneWay, "settings.readouts.oneWay", BasisSettingsDefaults.ReadoutOneWay),
            new Row(BasisReadout.Players, "settings.readouts.players", BasisSettingsDefaults.ReadoutPlayers),
            new Row(BasisReadout.FrameRate, "settings.readouts.frameRate", BasisSettingsDefaults.ReadoutFrameRate),
            new Row(BasisReadout.LowHigh, "settings.readouts.lowHigh", BasisSettingsDefaults.ReadoutLowHigh),
            new Row(BasisReadout.FrameTime, "settings.readouts.frameTime", BasisSettingsDefaults.ShowFrameTimeMs),
        };

        private const string StyleKey = "settings.readouts.style", SpeedKey = "settings.readouts.speed";

        /// <summary>The saved values, in the order of <see cref="BasisReadoutStyle"/>.</summary>
        [NoAutoStaticsCleanup]
        internal static readonly string[] Styles = { "plain", "rainbow", "trafficlight", "pulse", "wave", "sparkle", "retrogreen", "retroamber" };

        /// <summary>Every switch in the window.</summary>
        [NoAutoStaticsCleanup]
        internal static readonly BasisSettingsBinding<bool>[] Switches = Array.ConvertAll(Rows, row => row.Binding);

        /// <summary>In front of the page and behind the questions, which are at -5.</summary>
        private const float Depth = -3f;
        private const float Gap = 8f;
        private const string PlaceKey = "ReadoutsUnderTitle";
        [NoAutoStaticsCleanup]
        private static readonly Vector2 WindowSize = new Vector2(860f, 800f);

        private static BasisReadoutWindow _instance;

        private BasisMenuPanel _panel;
        private PanelTabPage _page;
        private PanelSlider _speed;
        private GameObject _beside;

        /// <summary>What the player wants to see in the line.</summary>
        internal static BasisReadout Picked()
        {
            BasisReadout picked = BasisReadout.None;
            for (int Index = 0; Index < Rows.Length; Index++)
            {
                if (Rows[Index].Binding.RawValue)
                {
                    picked |= Rows[Index].Readout;
                }
            }
            return picked;
        }

        internal static BasisReadoutStyle PickedStyle() => (BasisReadoutStyle)Math.Max(0, Array.IndexOf(Styles, BasisSettingsDefaults.ReadoutStyle.RawValue));

        internal static RectTransform Content => _instance != null && _instance._page != null ? _instance._page.Descriptor.ContentParent : null;

        internal static bool Holds(PanelComponent control) => control != null && _instance != null && _instance._panel != null && control.transform.IsChildOf(_instance._panel.transform);

        internal static bool Has(string bindingKey) => bindingKey == BasisSettingsDefaults.ReadoutStyle.BindingKey || bindingKey == BasisSettingsDefaults.ReadoutSpeed.BindingKey || Array.Exists(Switches, binding => binding.BindingKey == bindingKey);

        /// <summary>Opens the window over the menu. False when there is no menu to open it in.</summary>
        public static bool Open()
        {
            BasisMenuInstance menu = BasisMainMenu.Instance != null ? BasisMainMenu.Instance.MenuObjectInstance : null;
            if (menu == null || menu.PanelRoot == null)
            {
                return false;
            }
            if (_instance != null)
            {
                return true;
            }

            BasisMenuPanel.PanelData data = new BasisMenuPanel.PanelData
            {
                Title = BasisLocalization.Get(TitleKey),
                PanelSize = WindowSize,
                PanelPosition = PlaceUnderTitle(BasisMainMenu.Instance.ActiveMenu, menu.PanelRoot),
            };
            BasisMenuPanel panel = BasisMenuPanel.CreateNew(data, menu.PanelRoot, BasisMenuPanel.PanelStyles.Page);
            if (panel == null)
            {
                return false;
            }
            panel.SetLayer(BasisMenuPanel.PanelLayer.Window);

            BasisReadoutWindow window = panel.gameObject.AddComponent<BasisReadoutWindow>();
            window._panel = panel;
            window.CreateBeside(menu.PanelRoot);
            window.Build();
            panel.transform.SetAsLastSibling();
            panel.OnInstanceReleased += window.OnPanelReleased;
            _instance = window;

            BasisPanelMoveHandle.Attach(panel, PlaceKey);
            string name = data.Title;
            BasisPanelMoveHandle.SetPanelReset(panel, BasisLocalization.Get("ui.resetPage.title", name), BasisLocalization.Get("menu.panel.reset.choose", name), window.ResetAll, () => SettingsProvider.CollectChangedSettings(window._page));
            UIAnimations.PopIn(panel);
            return true;
        }

        /// <summary>Right under the header of the page, its left edge where the title begins.</summary>
        private static Vector3 PlaceUnderTitle(BasisMenuPanel page, Transform root)
        {
            Vector3 place = new Vector3(-220f, 30f, Depth);
            if (page != null && page.Descriptor.TitleLabel != null && page.Descriptor.Header != null)
            {
                RectTransform title = page.Descriptor.TitleLabel.rectTransform, header = page.Descriptor.Header;
                place.x = root.InverseTransformPoint(title.TransformPoint(new Vector3(title.rect.xMin, 0f, 0f))).x + WindowSize.x * 0.5f;
                place.y = root.InverseTransformPoint(header.TransformPoint(new Vector3(0f, header.rect.yMin, 0f))).y - Gap - WindowSize.y * 0.5f;
            }
            return place;
        }

        public static void Close()
        {
            BasisReadoutWindow window = _instance;
            if (window != null && window._panel != null && !window._panel.IsReleased)
            {
                window._panel.ReleaseInstance();
            }
        }

        /// <summary>Opens the window at the row of a setting, null when it has none here.</summary>
        internal static PanelComponent OpenAt(string bindingKey) => Has(bindingKey) && Open() ? BasisPanelSearch.RevealControl(Content, control => control.BoundSettingKey == bindingKey) : null;

        /// <summary>Everything in the window that has the words of a search.</summary>
        internal static void CollectSearchResults(string query, List<BasisPanelSearchResult> results)
        {
            for (int Index = 0; Index < Rows.Length; Index++)
            {
                Collect(query, Rows[Index].TitleKey, Rows[Index].Binding.BindingKey, results);
            }
            Collect(query, StyleKey, BasisSettingsDefaults.ReadoutStyle.BindingKey, results);
        }

        private static void Collect(string query, string titleKey, string bindingKey, List<BasisPanelSearchResult> results)
        {
            string window = BasisLocalization.Get(TitleKey), title = BasisLocalization.Get(titleKey);
            if ((title + "\n" + BasisLocalization.Get(titleKey + ".tooltip") + "\n" + window).ToLowerInvariant().Contains(query))
            {
                results.Add(new BasisPanelSearchResult(title, window, () => _ = BasisMenuLocation.ShowControl(OpenAt(bindingKey))));
            }
        }

        private void Build()
        {
            _page = PanelTabPage.CreateVertical(_panel.Descriptor.ContentParent);
            RectTransform content = _page.Descriptor.ContentParent;
            for (int Index = 0; Index < Rows.Length; Index++)
            {
                Row row = Rows[Index];
                PanelToggle toggle = PanelToggle.CreateNewEntry(content);
                toggle.Descriptor.SetTitle(BasisLocalization.Get(row.TitleKey));
                string tooltip = BasisLocalization.Get(row.TooltipKey);
                toggle.Descriptor.SetTooltip(tooltip);
                if ((row.Readout & BasisReadout.NeedsServer) != 0)
                {
                    string offline = tooltip + " " + BasisLocalization.Get(NeedsServerKey);
                    toggle.TooltipProvider = () => BasisNetworkConnection.LocalPlayerPeer == null ? offline : null;
                }
                toggle.AssignBinding(row.Binding);
            }

            PanelDropdown style = PanelDropdown.CreateNewEntry(content);
            style.Descriptor.SetTitle(BasisLocalization.Get(StyleKey));
            style.Descriptor.SetTooltip(BasisLocalization.Get(StyleKey + ".tooltip"));
            style.AssignLocalizedEntries(new List<string>(Styles), new List<string>(Array.ConvertAll(Styles, name => StyleKey + "." + name)));
            style.AssignBinding(BasisSettingsDefaults.ReadoutStyle);
            style.OnValueChanged += _ => ShowSpeed();

            _speed = PanelSlider.CreateEntryAndBind(content, PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(SpeedKey), 0.25f, 2f, false, 2, ValueDisplayMode.Raw), BasisSettingsDefaults.ReadoutSpeed);
            string still = BasisLocalization.Get("settings.readouts.reducedMotion");
            _speed.Descriptor.SetTooltip(BasisLocalization.Get(SpeedKey + ".tooltip"));
            _speed.TooltipProvider = () => UiLook.ReducedMotion ? still : null;
            _speed.Descriptor.SearchStandIn = style.Descriptor;
            ShowSpeed();
        }

        private void ShowSpeed()
        {
            _speed.Descriptor.SetActive(BasisHeaderPaint.HasSpeed(PickedStyle()));
            _panel.Descriptor.ForceRebuild();
        }

        private void ResetAll()
        {
            if (_page == null)
            {
                return;
            }
            PanelComponent[] controls = _page.GetComponentsInChildren<PanelComponent>(true);
            for (int Index = 0; Index < controls.Length; Index++)
            {
                controls[Index].ApplyResetToDefault();
            }
        }

        /// <summary>An unseen canvas under the window and over the page, which takes every press that misses the window.</summary>
        private void CreateBeside(Transform root)
        {
            BasisMenuPanel.PanelData page = BasisMenuPanel.PanelData.Standard(null);
            _beside = new GameObject("Beside Readouts", typeof(RectTransform));
            _beside.SetActive(false);
            _beside.layer = _panel.gameObject.layer;
            RectTransform rect = (RectTransform)_beside.transform;
            rect.SetParent(root, false);
            rect.sizeDelta = page.PanelSize;
            rect.localPosition = page.PanelPosition + new Vector3(0f, 0f, _panel.Data.PanelPosition.z * 0.5f);
            Canvas canvas = _beside.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = (int)BasisMenuPanel.PanelLayer.Window - 1;
            _beside.AddComponent<BasisGraphicUIRayCaster>().Canvas = canvas;
            Image image = _beside.AddComponent<Image>();
            image.color = Color.clear;
            _beside.AddComponent<BasisReadoutBeside>();
            _beside.SetActive(true);
            // The second half of a double press must not shut what the first one opened.
            BasisPanelInputDelay.Arm(_beside);
        }

        private void OnPanelReleased()
        {
            if (_beside != null)
            {
                Destroy(_beside);
                _beside = null;
            }
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private void OnDestroy() => OnPanelReleased();
    }

    internal sealed class BasisReadoutBeside : MonoBehaviour, IPointerClickHandler
    {
        public void OnPointerClick(PointerEventData eventData)
        {
            // A question of the window is answered first.
            if (BasisMainMenu.Instance != null && BasisMainMenu.Instance.Dialogue != null)
            {
                return;
            }
            BasisReadoutWindow.Close();
        }
    }
}
