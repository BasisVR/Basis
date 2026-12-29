using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using static SerializableBasis;

namespace Basis.BasisUI
{
    public interface IBasisMenuSharePlace
    {
        string DescribeSharePlace(PanelComponent control, out string label);
        bool OpenSharePlace(string place);
        RectTransform SharePlaceRoot(string place);
    }

    [AutoStaticsCleanup]
    public static partial class BasisMenuLocation
    {
        public const string NoTab = "-";
        public const string PathSeparator = " › ";
        private const string Step = ">";
        /// <summary>A place no share can name: a window that answers with it offers no share of its controls.</summary>
        public const string NoSharePlace = Step;
        private const char PlaceMark = '@';
        private const char TitleKeyMark = '#';
        private const char TitleTextMark = '=';
        private const char HookKeyMark = '!';
        private const float RevealViewFraction = 0.25f;
        private const float BuildPatienceSeconds = 6f;
        private const float RetrySeconds = 0.2f;

        private static readonly List<PanelSectionToggle> _sectionChain = new();

        public static string MenuKey(Type providerType)
        {
            if (providerType == null) return null;
            string name = providerType.Name;
            if (name.StartsWith("Basis", StringComparison.Ordinal)) name = name.Substring(5);
            if (name.EndsWith("PanelProvider", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 13);
            else if (name.EndsWith("Provider", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 8);
            char[] key = new char[Math.Min(name.Length, ContentShareSetting.MaxMenuLength)];
            int length = 0;
            for (int i = 0; i < name.Length && length < key.Length; i++)
            {
                char c = char.ToLowerInvariant(name[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) key[length++] = c;
            }
            return length > 0 ? new string(key, 0, length) : null;
        }

        public static BasisMenuActionProvider<BasisMainMenu> FindProvider(string menuKey)
        {
            if (string.IsNullOrEmpty(menuKey)) return null;
            List<BasisMenuActionProvider<BasisMainMenu>> providers = BasisMenuBase<BasisMainMenu>.Providers;
            for (int i = 0; i < providers.Count; i++)
            {
                if (providers[i] != null && MenuKey(providers[i].GetType()) == menuKey) return providers[i];
            }
            return null;
        }

        public static bool IsOnOpenPanel(PanelComponent control) => TryGetSite(control, out _, out _, out _);

        public static bool TryLocate(PanelComponent control, out string menu, out string tab, out string path)
        {
            menu = null;
            tab = null;
            path = null;
            if (!TryGetSite(control, out BasisMenuActionProvider<BasisMainMenu> provider, out string place, out string label)) return false;
            List<string> titles = new List<string>();
            if (!string.IsNullOrEmpty(provider.Title)) titles.Add(provider.Title);
            if (!string.IsNullOrEmpty(label)) titles.Add(label);
            menu = MenuKey(provider.GetType());
            tab = JoinPlace(place, DescribeTabs(control.transform, OpenPanel().transform, titles));
            AppendSectionTitles(control.transform, titles);
            path = string.Join(PathSeparator, titles);
            return menu != null;
        }

        private static bool TryGetSite(PanelComponent control, out BasisMenuActionProvider<BasisMainMenu> provider, out string place, out string label)
        {
            provider = null;
            place = null;
            label = null;
            if (BasisReadoutWindow.Holds(control))
            {
                provider = FindProvider(MenuKey(typeof(SettingsProvider)));
                place = BasisReadoutWindow.SharePlace;
                label = BasisLocalization.Get(BasisReadoutWindow.TitleKey);
                return provider != null;
            }
            BasisMenuPanel panel = OpenPanel();
            if (control == null || panel == null || !control.transform.IsChildOf(panel.transform)) return false;
            if (PlayerModerationTools.IsAboutOnePlayer(control)) return false;
            provider = BasisMainMenu.ActivePanelProvider;
            if (provider == null) return false;
            if (provider is IBasisMenuSharePlace places)
            {
                place = places.DescribeSharePlace(control, out label);
                if (!string.IsNullOrEmpty(place)) return place.IndexOf(Step[0]) < 0;
            }
            place = null;
            label = null;
            RectTransform content = OpenContent();
            return !provider.Hidden && content != null && control.transform.IsChildOf(content);
        }

        /// <summary>
        /// Whether the title is a text of the menu itself, so that others find the control by it in their own language.
        /// A name a person, a file or an item brought along is not, and never leaves with a share.
        /// </summary>
        public static bool IsNamedByTitle(PanelComponent control) =>
            !(BasisMainMenu.ActivePanelProvider is IBasisMenuSharePlace) && BasisLocalization.TryFindKey(TitleOf(control), out _);

        public static string ControlKey(PanelComponent control)
        {
            if (control == null) return null;
            string hooked = control.ShareHooks?.CurrentKey();
            if (hooked != null) return HookKeyMark + hooked;
            string bound = control.BoundSettingKey;
            if (!string.IsNullOrEmpty(bound)) return bound;
            string title = TitleOf(control);
            if (string.IsNullOrEmpty(title)) return null;
            if (!BasisLocalization.TryFindKey(title, out string titleKey)) return TitleTextMark + title;
            List<string> keys = new List<string> { titleKey };
            PanelSectionToggle.GetSectionChain(PanelSectionToggle.GetOwningSection(control.transform), _sectionChain);
            for (int i = _sectionChain.Count - 1; i >= 0; i--)
            {
                if (!BasisLocalization.TryFindKey(TitleOf(_sectionChain[i]), out string sectionKey)) break;
                keys.Insert(0, sectionKey);
            }
            _sectionChain.Clear();
            string key = TitleKeyMark + string.Join(Step, keys);
            while (key.Length > ContentShareSetting.MaxKeyLength && keys.Count > 1)
            {
                keys.RemoveAt(0);
                key = TitleKeyMark + string.Join(Step, keys);
            }
            return key;
        }

        /// <summary>False for a control that is only known by a name somebody or something brought along.</summary>
        internal static bool IsKeyOfTheMenu(string key) => !string.IsNullOrEmpty(key) && key[0] != TitleTextMark;

        public static Predicate<PanelComponent> Matcher(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key[0] == HookKeyMark)
            {
                string hooked = key.Substring(1);
                return control => control != null && control.ShareHooks != null && control.ShareHooks.Matches(hooked);
            }
            if (key[0] == TitleTextMark)
            {
                string text = key.Substring(1);
                return control => TitleOf(control) == text;
            }
            if (key[0] != TitleKeyMark) return control => control != null && control.BoundSettingKey == key;
            string[] keys = key.Substring(1).Split(Step[0]);
            string[] texts = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                if (!BasisLocalization.TryGet(keys[i], out texts[i])) return null;
            }
            return control => IsTitled(control, texts);
        }

        public static void Reveal(string menu, string tab, Predicate<PanelComponent> match, Action<PanelComponent, string> onShown, Action onMissing)
        {
            if (tab == SettingsProvider.ModeratorTabKey && menu == MenuKey(typeof(SettingsProvider)))
            {
                menu = MenuKey(typeof(UserListProvider));
                tab = NoTab;
            }
            BasisMenuActionProvider<BasisMainMenu> provider = match != null ? FindProvider(menu) : null;
            string place = TakePlace(tab, out tab);
            IBasisMenuSharePlace places = place != null ? provider as IBasisMenuSharePlace : null;
            bool readouts = place == BasisReadoutWindow.SharePlace && provider is SettingsProvider;
            bool opened = readouts || provider != null && (place != null ? places != null : !(provider is IBasisMenuSharePlace && provider.Hidden));
            if (places != null)
            {
                opened = places.OpenSharePlace(place);
            }
            else if (opened)
            {
                BasisMainMenu.OpenWithProvider(provider);
                opened = !readouts || BasisReadoutWindow.Open();
            }
            BasisMenuPanel panel = opened && BasisMainMenu.ActivePanelProvider == provider ? OpenPanel() : null;
            if (panel == null)
            {
                onMissing?.Invoke();
                return;
            }
            _ = RevealWhenBuilt(panel, provider, places, place, tab, match, onShown, onMissing);
        }

        private static async Task RevealWhenBuilt(BasisMenuPanel panel, BasisMenuActionProvider<BasisMainMenu> provider, IBasisMenuSharePlace places, string place, string tab, Predicate<PanelComponent> match, Action<PanelComponent, string> onShown, Action onMissing)
        {
            try
            {
                float giveUp = Time.unscaledTime + BuildPatienceSeconds;
                PanelComponent control = null;
                while (control == null)
                {
                    if (!panel || BasisMainMenu.ActivePanelProvider != provider) return;
                    if (places == null && provider.Hidden)
                    {
                        await WaitRealtime(RetrySeconds);
                        continue;
                    }
                    RectTransform page = SelectTabs(places != null ? places.SharePlaceRoot(place) : place != null ? BasisReadoutWindow.Content : OpenContent(), tab);
                    control = page != null ? BasisPanelSearch.RevealControl(page, match) : null;
                    if (control != null) break;
                    if (places == null || Time.unscaledTime >= giveUp)
                    {
                        onMissing?.Invoke();
                        return;
                    }
                    await WaitRealtime(RetrySeconds);
                }
                OpenShared(control);
                PanelComponent shown = await ShowControl(control);
                if (shown != null) onShown?.Invoke(shown, TryLocate(shown, out _, out _, out string path) ? path : null);
                else onMissing?.Invoke();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                BasisDebug.LogError($"[MenuLocation] Revealing a menu location failed: {e}");
            }
        }

        private static async Task WaitRealtime(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until) await Awaitable.NextFrameAsync();
        }

        internal static string JoinPlace(string place, string tab)
        {
            if (string.IsNullOrEmpty(place)) return tab;
            return string.IsNullOrEmpty(tab) || tab == NoTab ? PlaceMark + place : PlaceMark + place + Step + tab;
        }

        internal static string TakePlace(string route, out string tab)
        {
            tab = route;
            if (string.IsNullOrEmpty(route) || route[0] != PlaceMark) return null;
            int end = route.IndexOf(Step[0]);
            tab = end < 0 ? NoTab : route.Substring(end + 1);
            return end < 0 ? route.Substring(1) : route.Substring(1, end - 1);
        }

        internal static string DescribeTabs(Transform node, Transform root, List<string> titles)
        {
            List<string> keys = new List<string>();
            int insertAt = titles.Count;
            for (Transform current = node; current != null && current != root; current = current.parent)
            {
                if (!current.TryGetComponent(out PanelTabPage page) || !TryGetTab(page, out PanelTabGroup group, out int index)) continue;
                string title = TitleOf(group.SelectionButtons[index]);
                keys.Insert(0, BasisLocalization.TryFindKey(title, out string key) ? key : index.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(title)) titles.Insert(insertAt, title);
            }
            return keys.Count > 0 ? string.Join(Step, keys) : NoTab;
        }

        internal static RectTransform SelectTabs(RectTransform root, string tab)
        {
            if (root == null || string.IsNullOrEmpty(tab) || tab == NoTab) return root;
            string[] steps = tab.Split(Step[0]);
            for (int i = 0; i < steps.Length && root != null; i++)
            {
                root = SelectTab(root, steps[i]);
            }
            return root;
        }

        private static RectTransform SelectTab(RectTransform root, string tab)
        {
            PanelTabGroup[] groups = root.GetComponentsInChildren<PanelTabGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                int index = FindTab(groups[i], tab);
                if (index < 0) continue;
                PanelButton button = groups[i].SelectionButtons[index];
                if (!button.gameObject.activeSelf) return null;
                if (groups[i].Value != index) button.OnClicked?.Invoke();
                PanelTabPage page = index < groups[i].Pages.Count ? groups[i].Pages[index] : null;
                return page != null ? page.Descriptor.ContentParent : null;
            }
            return null;
        }

        private static int FindTab(PanelTabGroup group, string tab)
        {
            List<PanelButton> buttons = group.SelectionButtons;
            if (int.TryParse(tab, NumberStyles.None, CultureInfo.InvariantCulture, out int index)) return index < buttons.Count && buttons[index] != null ? index : -1;
            if (!BasisLocalization.TryGet(tab, out string title)) return -1;
            for (int i = 0; i < buttons.Count; i++)
            {
                if (buttons[i] != null && TitleOf(buttons[i]) == title) return i;
            }
            // A link from when this page still had tabs. Its rows are all on the one that is left.
            return buttons.Count == 1 && string.IsNullOrEmpty(TitleOf(buttons[0])) ? 0 : -1;
        }

        private static bool TryGetTab(PanelTabPage page, out PanelTabGroup group, out int index)
        {
            Transform parent = page.transform.parent;
            group = parent != null ? parent.GetComponentInParent<PanelTabGroup>(true) : null;
            index = group != null ? group.Pages.IndexOf(page) : -1;
            return index >= 0 && index < group.SelectionButtons.Count && group.SelectionButtons[index] != null;
        }

        private static void AppendSectionTitles(Transform node, List<string> titles)
        {
            PanelSectionToggle.GetSectionChain(PanelSectionToggle.GetOwningSection(node), _sectionChain);
            for (int i = 0; i < _sectionChain.Count; i++)
            {
                string title = TitleOf(_sectionChain[i]);
                if (!string.IsNullOrEmpty(title)) titles.Add(title);
            }
            _sectionChain.Clear();
        }

        private static bool IsTitled(PanelComponent control, string[] texts)
        {
            int last = texts.Length - 1;
            if (TitleOf(control) != texts[last] && !WasTitled(control, texts)) return false;
            Transform node = control.transform;
            for (int i = last - 1; i >= 0; i--)
            {
                PanelSectionToggle section = PanelSectionToggle.GetOwningSection(node);
                if (TitleOf(section) != texts[i] && (section == null || section.Descriptor == null || !section.Descriptor.WasTitled(texts[i]))) return false;
                node = section.transform;
            }
            return true;
        }

        /// <summary>
        /// A link from before a row or a section got a new name. The old name of a nested section, which may be as plain as
        /// Advanced, only counts together with the section it was in.
        /// </summary>
        private static bool WasTitled(PanelComponent control, string[] texts)
        {
            return control != null && control.Descriptor != null && control.Descriptor.WasTitled(texts[texts.Length - 1])
                && (texts.Length > 1 || !(control is PanelSectionToggle) || PanelSectionToggle.GetOwningSection(control.transform) == null);
        }

        internal static string TitleOf(PanelComponent component)
        {
            if (component == null) return null;
            string hooked = component.ShareHooks?.Title?.Invoke();
            if (!string.IsNullOrEmpty(hooked)) return hooked;
            string title = component.Descriptor != null ? component.Descriptor.Title : null;
            return string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(component.ShareTitleKey) ? BasisLocalization.Get(component.ShareTitleKey) : title;
        }

        private static BasisMenuPanel OpenPanel()
        {
            BasisMenuBase<BasisMainMenu> menu = BasisMenuBase<BasisMainMenu>.Instance;
            return menu ? menu.ActiveMenu : null;
        }

        private static RectTransform OpenContent()
        {
            BasisMenuPanel panel = OpenPanel();
            return panel != null && panel.Descriptor != null ? panel.Descriptor.ContentParent : null;
        }

        /// <summary>A shared section or tab is opened, not only shown.</summary>
        private static void OpenShared(PanelComponent control)
        {
            if (control is PanelSectionToggle section)
            {
                if (!section.Expanded) section.SetExpanded(true);
            }
            else if (control is PanelButton button)
            {
                PanelTabGroup group = button.GetComponentInParent<PanelTabGroup>(true);
                int index = group != null ? group.SelectionButtons.IndexOf(button) : -1;
                if (index >= 0 && group.Value != index) button.OnClicked?.Invoke();
            }
        }

        public static async Task<PanelComponent> ShowControl(PanelComponent control)
        {
            if (control == null) return null;
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            if (control == null) return null;
            RectTransform row = control.rectTransform;
            PanelElementDescriptor standIn = control.Descriptor != null && !control.gameObject.activeSelf ? control.Descriptor.SearchStandIn : null;
            if (standIn != null) row = standIn.rectTransform;
            ScrollRect scroll = row.GetComponentInParent<ScrollRect>(true);
            BasisPanelSearch.ScrollToRow(scroll != null && scroll.content != null ? scroll.content : row, row, RevealViewFraction);
            return control;
        }
    }
}
