using Basis.Scripts.BasisSdk.Players;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    public partial class UserListProvider
    {
        private static UserListProvider Registered => BasisMainMenu.FindProvider(StaticTitle) as UserListProvider;

        /// <summary>The player whose page is open in the Players window.</summary>
        internal static IBasisPlayer ChosenPlayer
        {
            get
            {
                UserListProvider provider = Registered;
                return provider != null && provider._controller != null ? provider._controller.ChosenPlayer : null;
            }
        }

        /// <summary>The Players window opens with this player chosen the next time.</summary>
        internal static void OpenNextOn(IBasisPlayer player)
        {
            UserListProvider provider = Registered;
            if (provider != null)
            {
                provider._openOn = player;
            }
        }

        /// <summary>Shows a player's page in the Players window, which opens if it is not there.</summary>
        public static void OpenPlayer(BasisRemotePlayer player)
        {
            UserListProvider provider = Registered;
            if (player == null || provider == null)
            {
                return;
            }
            if (BasisMainMenu.ActiveMenuTitle == StaticTitle && !BasisMainMenu.IsTemporarilyHidden && provider._controller != null)
            {
                provider._controller.Choose(player);
                return;
            }
            BasisMainMenu.Close();
            provider._openOn = player;
            BasisMainMenu.OpenWithProvider(provider);
        }

        /// <summary>
        /// While a player is chosen the list is one column of cards at the left, under a way back and a search field, and the
        /// player's page stands beside it. What needs the width of the window comes back with the list.
        /// </summary>
        private sealed partial class UserListController
        {
            private const float SideWidth = 372f;
            private const float SideHeaderHeight = 152f;
            private const float SideBackHeight = 60f;
            private const int SidePadding = 10;

            public RectTransform List;

            private IBasisPlayer _chosen;
            private bool _revealChosen;
            private IndividualPlayerProvider.PlayerPage _page;
            private IndividualPlayerProvider.PlayerPage _leavingPage;
            private RectTransform _side;
            private PanelTextField _sideSearch;
            private ScrollRect _scroll;
            private RectOffset _listPadding;
            private float _listScroll;

            public IBasisPlayer ChosenPlayer => _chosen;

            private bool IsChosen(PlayerEntry entry) => _chosen != null && entry.NetPlayer != null && entry.NetPlayer.Player == _chosen;

            /// <param name="left">They are not here any more, and only a moderator still has something to do with them.</param>
            public void Choose(IBasisPlayer player, bool left = false)
            {
                if (player == null || player == _chosen)
                {
                    return;
                }
                bool first = _chosen == null;
                _chosen = player;
                if (first)
                {
                    ShowSide();
                }
                ApplyChosen();
                _revealChosen = true;
                if (_entries.Count > 0)
                {
                    RevealChosenCard();
                }

                // The page in sight stays until the new one can take its place. One nobody has seen yet goes at once.
                if (_page != null)
                {
                    _page.Leave();
                    if (_page.IsShown)
                    {
                        _leavingPage = _page;
                    }
                    else
                    {
                        Remove(ref _page);
                    }
                }
                _page = IndividualPlayerProvider.PlayerPage.Create(Panel.Descriptor.ContentParent, SideWidth);
                _page.Shown = () => Remove(ref _leavingPage);
                if (player is BasisRemotePlayer remote && !left)
                {
                    IndividualPlayerProvider.BuildPage(_page, remote);
                }
                else
                {
                    IndividualPlayerProvider.BuildShortPage(_page, player);
                }
            }

            private void BackToList()
            {
                if (_chosen == null)
                {
                    return;
                }
                _chosen = null;
                _revealChosen = false;
                Remove(ref _page);
                Remove(ref _leavingPage);
                HideSide();
                ApplyChosen();
            }

            private static void Remove(ref IndividualPlayerProvider.PlayerPage page)
            {
                if (page != null)
                {
                    page.gameObject.SetActive(false);
                    Destroy(page.gameObject);
                }
                page = null;
            }

            private void ApplyChosen()
            {
                foreach (var kvp in _entries)
                {
                    if (kvp.Value.Button == null) continue;
                    ApplyChosen(kvp.Value);
                    RefreshCard(kvp.Value);
                }
                ShowWindowTitle();
            }

            private void ShowWindowTitle()
            {
                string name = _chosen != null ? ShownName(_chosen) : string.Empty;
                if (Panel.Descriptor.TitleLabel != null)
                {
                    Panel.Descriptor.TitleLabel.text = _chosen != null ? StaticTitle + BasisMenuLocation.PathSeparator + name : StaticTitle;
                }
                BasisMenuPanelBack.SetTitle(Panel, _chosen != null ? name : StaticTitle);
            }

            private static string ShownName(IBasisPlayer player)
            {
                string name = string.IsNullOrEmpty(player.SafeDisplayName) ? BasisLocalization.Get("ui.unknown") : player.SafeDisplayName;
                return player.IsLocal ? BasisLocalization.Get("menu.players.you", name) : name;
            }

            // ---- The list at the side ----

            private void ShowSide()
            {
                if (_scroll == null)
                {
                    _scroll = TabDescriptor.ContentParent.GetComponentInParent<ScrollRect>(true);
                }
                _listScroll = _scroll.content.anchoredPosition.y;
                BuildSide();
                _side.gameObject.SetActive(true);
                _sideSearch.SetValueWithoutNotify(_lastQuery);
                ShowWideRows(false);

                List.anchorMax = new Vector2(0f, 1f);
                List.offsetMin = Vector2.zero;
                List.offsetMax = new Vector2(SideWidth, -SideHeaderHeight);
                if (_scroll.content.TryGetComponent(out LayoutGroup rows))
                {
                    _listPadding = rows.padding;
                    rows.padding = new RectOffset(SidePadding, SidePadding, _listPadding.top, _listPadding.bottom);
                }
                PanelElementDescriptor.SettleLayout(_scroll);
                ScrollTo(0f);
            }

            private void HideSide()
            {
                _side.gameObject.SetActive(false);
                SearchField.SetValueWithoutNotify(_lastQuery);
                ShowWideRows(true);

                List.anchorMax = Vector2.one;
                List.offsetMin = Vector2.zero;
                List.offsetMax = Vector2.zero;
                if (_listPadding != null && _scroll.content.TryGetComponent(out LayoutGroup rows))
                {
                    rows.padding = _listPadding;
                }
                PanelElementDescriptor.SettleLayout(_scroll);
                ScrollTo(_listScroll);
            }

            private void ShowWideRows(bool show)
            {
                SearchField.gameObject.SetActive(show);
                SortDropdown.gameObject.SetActive(show);
                HeaderGroup.gameObject.SetActive(show);
                if (_tools != null)
                {
                    _tools.gameObject.SetActive(show);
                }
            }

            private void BuildSide()
            {
                if (_side != null)
                {
                    return;
                }
                RectTransform parent = Panel.Descriptor.ContentParent;
                _side = BasisWorldPanelKit.CreateRect("PlayersSide", parent, Vector2.zero, Vector2.zero);
                _side.anchorMin = new Vector2(0f, 1f);
                _side.anchorMax = new Vector2(0f, 1f);
                _side.pivot = new Vector2(0f, 1f);
                _side.anchoredPosition = Vector2.zero;
                _side.sizeDelta = new Vector2(SideWidth, SideHeaderHeight);
                VerticalLayoutGroup column = _side.gameObject.AddComponent<VerticalLayoutGroup>();
                column.padding = new RectOffset(SidePadding * 2, SidePadding * 2, 0, 0);
                column.childForceExpandWidth = true;
                column.childForceExpandHeight = false;
                column.childControlWidth = true;
                column.childControlHeight = true;

                PanelButton back = PanelButton.CreateNew(_side);
                back.Descriptor.SetTitle("\u2039  " + BasisLocalization.Get("menu.players.back"));
                back.ExcludeFromShare = true;
                back.Layout.minHeight = back.Layout.preferredHeight = SideBackHeight;
                back.OnClicked += BackToList;

                _sideSearch = PanelTextField.CreateNew(PanelTextField.TextFieldStyles.EntryWithNoTitle, _side);
                _sideSearch.ExcludeFromShare = true;
                _sideSearch._placeholderLabel.text = BasisLocalization.Get("ui.search.label");
                _sideSearch.Descriptor.SetSize(new Vector2(60f, 80f));
                _sideSearch.OnValueChanged += OnSearchChanged;
            }

            private void ScrollTo(float position)
            {
                _scroll.StopMovement();
                _scroll.content.anchoredPosition = new Vector2(_scroll.content.anchoredPosition.x, position);
            }

            private void RevealChosenCard()
            {
                foreach (var kvp in _entries)
                {
                    if (!IsChosen(kvp.Value))
                    {
                        continue;
                    }
                    _revealChosen = false;
                    PanelButton card = kvp.Value.Button;
                    if (card == null || !card.gameObject.activeInHierarchy)
                    {
                        return;
                    }
                    RectTransform content = _scroll.content;
                    Rect area = card.rectTransform.rect;
                    float top = content.rect.yMax - content.InverseTransformPoint(card.rectTransform.TransformPoint(area.max)).y;
                    float view = _scroll.viewport.rect.height;
                    float at = content.anchoredPosition.y;
                    if (top < at || top + area.height > at + view)
                    {
                        ScrollTo(Mathf.Clamp(top - (view - area.height) * 0.5f, 0f, Mathf.Max(0f, content.rect.height - view)));
                    }
                    return;
                }
            }
        }
    }
}
