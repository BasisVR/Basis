using Basis.Scripts.Networking;
using System;
using UnityEngine;

namespace Basis.BasisUI
{
    public partial class IndividualPlayerProvider
    {
        /// <summary>
        /// The tab a moderator acts on this player with. It is only there for somebody with a permission for one
        /// of its rows, and comes, goes and changes with the permissions while the page is open.
        /// </summary>
        private sealed class ModerationTab
        {
            private readonly PanelTabGroup _tabs;
            private readonly string _uuid;
            private readonly Func<PanelTabPage> _add;
            private PanelTabPage _page;
            private PlayerModerationTools.ModerationColumn _rows;
            private string _access;

            private static bool Wanted => PlayerModerationTools.CanActOnPlayers() || PlayerModerationTools.CanEditPermissions();

            public ModerationTab(PanelTabGroup tabs, string uuid, Func<PanelTabPage> add)
            {
                _tabs = tabs;
                _uuid = uuid;
                _add = add;
                if (Wanted)
                {
                    _page = _add();
                }
            }

            public void Follow(BasisMenuPanel panel, Action changed)
            {
                Apply();
                Action follow = () =>
                {
                    Apply();
                    changed();
                };
                BasisNetworkManagement.OnlocalPermissionsChanged += follow;
                panel.OnInstanceReleased += () => BasisNetworkManagement.OnlocalPermissionsChanged -= follow;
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
                    // It belongs in front of the last tab, where it also is when it is there from the start.
                    Transform last = _tabs.SelectionButtons[_tabs.SelectionButtons.Count - 1].transform;
                    _page = _add();
                    _tabs.SelectionButtons[_tabs.SelectionButtons.Count - 1].transform.SetSiblingIndex(last.GetSiblingIndex());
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
                PlayerModerationTools.BuildPlayerRows(_rows, _uuid, false);
                if (_tabs.Value != index)
                {
                    _page.gameObject.SetActive(false);
                }
            }
        }
    }
}
