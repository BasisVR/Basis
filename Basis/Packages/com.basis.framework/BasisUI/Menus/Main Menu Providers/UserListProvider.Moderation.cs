using Basis.BasisUI.Styling;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    public partial class UserListProvider
    {
        /// <summary>
        /// What only a moderator has in this window: a row of tools above the players, their own card to click,
        /// and announcing players marked. All of it comes and goes with the permission while the window is open.
        /// </summary>
        private sealed partial class UserListController
        {
            private const string AnnounceMark = " [ANNOUNCE]";
            private const float ToolIconSize = 32f;
            private const float ToolIconInset = 12f;

            private static Color OnTint => UiColors.Or(UiPaletteStyle.SuccessColor, new Color(0.45f, 0.85f, 0.5f, 1f));
            private static Color OffTint => UiColors.Or(UiPaletteStyle.DangerColor, new Color(0.95f, 0.4f, 0.4f, 1f));

            public BasisMenuPanel Panel;

            private bool _moderator;
            private bool _canActByUuid;
            private bool _titlesDirty;
            private string _access;
            private PlayerModerationTools.ModerationColumn _tools;
            private PanelButton _refreshTool;
            private PanelButton _autoRefreshTool;
            private DialogBox<bool> _toolDialog;

            /// <summary>With Auto Refresh off the list stands still, so somebody who has just left can still be clicked.</summary>
            private bool HoldsRoster => _moderator && !BasisSettingsDefaults.AdminAutoRefreshPlayerList.RawValue;

            private static bool IsHere(BasisNetworkPlayer player) =>
                BasisNetworkPlayers.Players.TryGetValue(player.playerId, out BasisNetworkPlayer current) && current == player;

            private void BeginModeration()
            {
                BasisNetworkManagement.OnlocalPermissionsChanged += ApplyAccess;
                BasisNetworkModeration.OnAnnounceModeChanged += OnAnnounceModeChanged;
                ApplyAccess();
            }

            private void EndModeration()
            {
                BasisNetworkManagement.OnlocalPermissionsChanged -= ApplyAccess;
                BasisNetworkModeration.OnAnnounceModeChanged -= OnAnnounceModeChanged;
                _toolDialog?.Cancel(false);
            }

            private void OnAnnounceModeChanged(ushort _, bool __) => _titlesDirty = _moderator;

            private void ApplyTitles()
            {
                _titlesDirty = false;
                foreach (var kvp in _entries)
                {
                    if (kvp.Value.Button != null && kvp.Value.NetPlayer != null) ApplyTitle(kvp.Value);
                }
            }

            private void ApplyAccess()
            {
                string access = PlayerModerationTools.AccessKey();
                if (access == _access)
                {
                    return;
                }
                bool first = _access == null;
                _access = access;
                _moderator = BasisNetworkModeration.LocalPlayerIsModerator();
                _canActByUuid = _moderator && PlayerModerationTools.CanActOnAbsentPlayers();

                _toolDialog?.Cancel(false);
                if (_tools != null)
                {
                    _tools.gameObject.SetActive(false);
                    Destroy(_tools.gameObject);
                    _tools = null;
                }
                if (_moderator)
                {
                    BuildTools();
                }
                if (first)
                {
                    return;
                }

                foreach (var kvp in _entries)
                {
                    if (kvp.Value.Button != null) ApplyInteractable(kvp.Value);
                }
                _titlesDirty = true;
                _rosterDirty = true;
                RebuildGridLayout();
            }

            // ---- The row of tools ----

            private void BuildTools()
            {
                RectTransform page = TabDescriptor.ContentParent;
                _tools = PlayerModerationTools.BuildColumn(page, page, "ModeratorTools");
                _tools.transform.SetSiblingIndex(SortDropdown.transform.GetSiblingIndex() + 1);

                RectTransform row = PanelElementDescriptor.BuildActionRow(_tools.Rect, "ModeratorActions");
                if (PlayerModerationTools.CanActOnEveryone())
                {
                    PanelButton everyone = CreateTool(row, AddressableAssets.Sprites.People, "settings.moderator.everyone");
                    everyone.Descriptor.SetTooltip(BasisLocalization.Get("settings.moderator.everyone.tooltip"));
                    everyone.OnClicked += () => _ = ShowEveryoneDialogAsync();
                }
                if (_canActByUuid)
                {
                    PanelButton byUuid = CreateTool(row, AddressableAssets.Sprites.Admin, "settings.moderator.byUuid");
                    byUuid.Descriptor.SetTooltip(BasisLocalization.Get("settings.moderator.byUuid.tooltip"));
                    byUuid.OnClicked += () => _ = ShowPlayerDialogAsync(null);
                }

                _autoRefreshTool = CreateTool(row, AddressableAssets.Sprites.Clock, "settings.moderator.autoRefresh");
                _autoRefreshTool.TooltipProvider = () => string.Format("{0}  •  {1}",
                    BasisLocalization.Get("settings.admin.autoRefresh.tooltip"),
                    BasisLocalization.Get(BasisSettingsDefaults.AdminAutoRefreshPlayerList.RawValue ? "ui.option.on" : "ui.option.off"));
                _autoRefreshTool.OnClicked += () =>
                {
                    BasisSettingsDefaults.AdminAutoRefreshPlayerList.SetValue(!BasisSettingsDefaults.AdminAutoRefreshPlayerList.RawValue);
                    ShowAutoRefresh();
                    _rosterDirty = true;
                };
                _refreshTool = CreateTool(row, AddressableAssets.Sprites.Reset, "settings.moderator.refresh");
                _refreshTool.Descriptor.SetTooltip(BasisLocalization.Get("settings.admin.refreshPlayers.tooltip"));
                _refreshTool.OnClicked += () => _rosterDirty = true;
                ShowAutoRefresh();

                SettingsProvider.BuildPackageSections(SettingsPackageSlot.Moderator, _tools.Rect, page);
                _tools.Relayout();
            }

            private void ShowAutoRefresh()
            {
                bool on = BasisSettingsDefaults.AdminAutoRefreshPlayerList.RawValue;
                if (_autoRefreshTool.Descriptor.IconImage != null)
                {
                    _autoRefreshTool.Descriptor.IconImage.color = on ? OnTint : OffTint;
                }
                _refreshTool.gameObject.SetActive(!on);
            }

            /// <summary>Icon and name on one line, as wide as the name needs.</summary>
            private static PanelButton CreateTool(RectTransform row, string icon, string titleKey)
            {
                string title = BasisLocalization.Get(titleKey);
                PanelButton button = PanelButton.CreateNew(row);
                button.SetIcon(icon);
                button.Descriptor.SetTitle(title);
                Image image = button.Descriptor.IconImage;
                if (image != null)
                {
                    image.raycastTarget = false;
                    RectTransform rect = image.rectTransform;
                    rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
                    rect.sizeDelta = new Vector2(ToolIconSize, ToolIconSize);
                    rect.anchoredPosition = new Vector2(ToolIconInset + ToolIconSize * 0.5f, 0f);
                }
                button.Layout.minWidth = button.Layout.preferredWidth = ToolIconInset * 2f + ToolIconSize;
                button.Layout.flexibleWidth = 1f;
                TextMeshProUGUI label = button.Descriptor.TitleLabel;
                if (label != null)
                {
                    label.margin = new Vector4(ToolIconInset + ToolIconSize + 6f, 0f, 8f, 0f);
                    label.textWrappingMode = TextWrappingModes.NoWrap;
                    label.overflowMode = TextOverflowModes.Ellipsis;
                    label.fontSizeMin = 15f;
                    label.fontSizeMax = 24f;
                    label.enableAutoSizing = true;
                    button.Layout.flexibleWidth = label.GetPreferredValues(title, float.PositiveInfinity, float.PositiveInfinity).x + 14f;
                }
                button.EnableIconHoverAnimation();
                return button;
            }

            // ---- Dialogs ----

            private Task ShowEveryoneDialogAsync()
            {
                return ShowToolDialogAsync(BasisLocalization.Get("settings.moderator.everyone"), AddressableAssets.Sprites.People,
                    PlayerModerationTools.BuildEveryoneRows);
            }

            /// <summary>For a UUID to type in, for the local player, and for a card whose player has left.</summary>
            private Task ShowPlayerDialogAsync(BasisNetworkPlayer player)
            {
                string title = player != null ? player.SafeDisplayName : BasisLocalization.Get("settings.admin.target");
                string uuid = player != null ? player.Player.UUID : string.Empty;
                if (uuid.Length > 0)
                {
                    SettingsProviderAdminTab.SelectedPlayerUuid = uuid;
                }
                return ShowToolDialogAsync(string.IsNullOrEmpty(title) ? BasisLocalization.Get("ui.unknown") : title,
                    AddressableAssets.Sprites.Admin, column => PlayerModerationTools.BuildPlayerRows(column, uuid, true));
            }

            private async Task ShowToolDialogAsync(string title, string icon, System.Action<PlayerModerationTools.ModerationColumn> build)
            {
                if (_toolDialog != null)
                {
                    return;
                }
                DialogBox<bool> dialog = DialogBox<bool>.Create(Panel, new Vector2(1200, 720), title, null, icon);
                if (dialog.Descriptor == null)
                {
                    return;
                }
                _toolDialog = dialog;

                PanelButton exit = PanelButton.CreateNew(PanelButton.ButtonStyles.ExitButton, dialog.Descriptor.Header);
                exit.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 125);
                exit.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 50);
                exit.OnClicked += () => dialog.Cancel(false);

                PanelTabPage page = PanelTabPage.CreateVertical(dialog.Descriptor.ContentParent);
                page.Descriptor.SetHeight(620f);
                RectTransform content = page.Descriptor.ContentParent;
                ClampScrollViewport(content);
                PlayerModerationTools.ModerationColumn column = PlayerModerationTools.BuildColumn(content, content, "ModeratorRows");
                build(column);
                column.Relayout();
                dialog.Descriptor.ForceRebuild();

                await dialog.WaitAsync();
                _toolDialog = null;
            }

            /// <summary>The scroll view comes with a viewport of no size and without a mask, so long content draws past the dialog.</summary>
            private static void ClampScrollViewport(RectTransform content)
            {
                ScrollRect scroll = content.GetComponentInParent<ScrollRect>();
                if (scroll == null || scroll.viewport == null)
                {
                    return;
                }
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
        }
    }
}
