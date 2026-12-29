using Basis.Scripts.Networking;
using System;
using UnityEngine;

namespace Basis.BasisUI
{
    public static partial class IndividualPlayerProvider
    {
        /// <summary>
        /// The part of the Players window that is about one player. It is out of sight until its first tab stands, and
        /// nothing on it can be shared: where a control is would say who it is about.
        /// </summary>
        internal sealed class PlayerPage : MonoBehaviour
        {
            public Action Shown;
            public Action Closed;
            private CanvasGroup _group;

            public bool IsShown { get; private set; }

            /// <summary>Another player was chosen. The page only stays in sight until theirs is there.</summary>
            public bool Left { get; private set; }

            public static PlayerPage Create(RectTransform parent, float left)
            {
                RectTransform rect = BasisWorldPanelKit.CreateRect("PlayerPage", parent, Vector2.zero, Vector2.zero);
                BasisWorldPanelKit.Stretch(rect);
                rect.offsetMin = new Vector2(left, 0f);
                rect.offsetMax = Vector2.zero;
                PlayerPage page = rect.gameObject.AddComponent<PlayerPage>();
                page._group = rect.gameObject.AddComponent<CanvasGroup>();
                page._group.alpha = 0f;
                page.SetUsable(false);
                return page;
            }

            public void Show()
            {
                _group.alpha = 1f;
                SetUsable(true);
                IsShown = true;
                Shown?.Invoke();
            }

            public void Leave()
            {
                Left = true;
                SetUsable(false);
            }

            private void SetUsable(bool usable) => _group.interactable = _group.blocksRaycasts = usable;

            private void OnDestroy() => Closed?.Invoke();
        }

        /// <summary>
        /// The tab a moderator acts on this player with. It is only there for somebody with a permission for one
        /// of its rows, and comes, goes and changes with the permissions while the page is open.
        /// </summary>
        private sealed class ModerationTab
        {
            private readonly PanelTabGroup _tabs;
            private readonly string _uuid;
            private readonly PlayerModerationTools.PlayerRows _kind;
            private readonly Func<PanelTabPage> _add;
            private PanelTabPage _page;
            private PlayerModerationTools.ModerationColumn _rows;
            private string _access;

            private bool Wanted => PlayerModerationTools.HasRowsFor(_kind);

            public ModerationTab(PanelTabGroup tabs, string uuid, PlayerModerationTools.PlayerRows kind, Func<PanelTabPage> add)
            {
                _tabs = tabs;
                _uuid = uuid;
                _kind = kind;
                _add = add;
                if (Wanted)
                {
                    _page = _add();
                }
            }

            /// <summary>Brings the tab to the front if it is there.</summary>
            public void Open()
            {
                if (_page != null && Wanted)
                {
                    _tabs.SelectionButtons[_tabs.Pages.IndexOf(_page)].OnClicked?.Invoke();
                }
            }

            public void Follow(PlayerPage owner, Action changed)
            {
                Apply();
                Action follow = () =>
                {
                    Apply();
                    changed();
                };
                BasisNetworkManagement.OnlocalPermissionsChanged += follow;
                owner.Closed += () => BasisNetworkManagement.OnlocalPermissionsChanged -= follow;
            }

            private void Apply()
            {
                string access = PlayerModerationTools.AccessKey();
                if (access == _access)
                {
                    return;
                }
                _access = access;
                if (_rows != null)
                {
                    _rows.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(_rows.gameObject);
                    _rows = null;
                }

                bool wanted = Wanted;
                if (wanted && _page == null)
                {
                    // It belongs behind the first tab, where it also is when it is there from the start.
                    _page = _add();
                    _tabs.SelectionButtons[_tabs.SelectionButtons.Count - 1].transform.SetSiblingIndex(_tabs.SelectionButtons[0].transform.GetSiblingIndex() + 1);
                }
                if (_page == null)
                {
                    return;
                }

                int index = _tabs.Pages.IndexOf(_page);
                _tabs.SelectionButtons[index].gameObject.SetActive(wanted);
                if (!wanted)
                {
                    if (_tabs.Value == index)
                    {
                        _tabs.SelectionButtons[0].OnClicked?.Invoke();
                    }
                    return;
                }

                _page.gameObject.SetActive(true);
                RectTransform content = _page.Descriptor.ContentParent;
                _rows = PlayerModerationTools.BuildColumn(content, content, "ModeratorRows");
                PlayerModerationTools.BuildPlayerRows(_rows, _uuid, _kind);
                if (_tabs.Value != index)
                {
                    _page.gameObject.SetActive(false);
                }
            }
        }
    }
}
