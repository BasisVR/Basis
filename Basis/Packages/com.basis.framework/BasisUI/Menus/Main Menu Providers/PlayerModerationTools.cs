using Basis.Scripts.BasisCharacterController;
using Basis.Scripts.Device_Management;
using Basis.Scripts.Drivers;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using Basis.Scripts.Networking.Receivers;
using BasisPermissions;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    /// <summary>
    /// The rows a moderator acts on players with, in the Players window and on a player's own page.
    /// A row is only made for somebody who has the permission the server asks for with it.
    /// </summary>
    public static class PlayerModerationTools
    {
        /// <summary>Bitrate the per-player override slider starts on before a moderator moves it.</summary>
        private const int DefaultPlayerOpusBitrate = 32000;

        /// <summary>Values the locomotion sliders start on before a moderator moves them.</summary>
        private const float DefaultLocomotionJumpHeight = 1.0f;
        private const float DefaultLocomotionWalkSpeed = 2.5f;
        private const float DefaultLocomotionRunSpeed = 4.0f;
        /// <summary>Shown as a downward pull, so the slider is positive and the payload negates it.</summary>
        private const float DefaultLocomotionGravity = 9.81f;

        private static readonly string[] s_playerNodes =
        {
            PermNodes.ModerationTeleport, PermNodes.ModerationKick, PermNodes.ModerationBan, PermNodes.ModerationIpBan,
            PermNodes.ModerationMessage, PermNodes.ModerationAnnounce, PermNodes.ModerationFullQualityBroadcast,
            PermNodes.ModerationMute, PermNodes.ModerationRename, PermNodes.ModerationOpusBitrate,
            PermNodes.ModerationForceAvatar, PermNodes.ModerationLocomotion,
        };

        private static readonly string[] s_unbanNodes = { PermNodes.ModerationUnban, PermNodes.ModerationUnbanIp };

        private static readonly string[] s_everyoneNodes =
        {
            PermNodes.ModerationMessageAll, PermNodes.ModerationForceAvatar, PermNodes.ModerationLocomotion,
        };

        /// <summary>What makes sense for the local player too. The rest is there for them under By UUID.</summary>
        private static readonly string[] s_ownNodes =
        {
            PermNodes.ModerationTeleport, PermNodes.ModerationAnnounce, PermNodes.ModerationFullQualityBroadcast,
            PermNodes.ModerationMute, PermNodes.ModerationRename, PermNodes.ModerationOpusBitrate,
            PermNodes.ModerationForceAvatar, PermNodes.ModerationLocomotion,
        };

        /// <summary>Whom the rows for one player are about.</summary>
        internal enum PlayerRows
        {
            Here,
            Own,
            Left,
            Typed,
        }

        // ---- Who may do what ----

        private static bool Has(string node) => BasisNetworkModeration.LocalPlayerHasNode(node);

        private static bool HasAny(string[] nodes)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                if (Has(nodes[i]))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool CanActOnPlayers() => HasAny(s_playerNodes);
        public static bool CanActOnAbsentPlayers() => CanActOnPlayers() || HasAny(s_unbanNodes);
        internal static bool HasRowsFor(PlayerRows rows)
        {
            if (CanEditPermissions())
            {
                return true;
            }
            return rows switch
            {
                PlayerRows.Here => CanActOnPlayers(),
                PlayerRows.Own => HasAny(s_ownNodes),
                _ => CanActOnAbsentPlayers(),
            };
        }

        public static bool CanActOnEveryone() => HasAny(s_everyoneNodes);
        public static bool CanEditPermissions() => Has(PermNodes.PermissionsView) && Has(PermNodes.PermissionsEdit);

        /// <summary>Differs whenever another set of rows is due, so an open window knows when to make them again.</summary>
        public static string AccessKey()
        {
            string key = BasisNetworkModeration.LocalPlayerIsModerator() ? "m" : "-";
            key = AppendAccess(key, s_playerNodes);
            key = AppendAccess(key, s_unbanNodes);
            key = AppendAccess(key, s_everyoneNodes);
            return CanEditPermissions() ? key + "p" : key;
        }

        private static string AppendAccess(string key, string[] nodes)
        {
            for (int i = 0; i < nodes.Length; i++)
            {
                key += Has(nodes[i]) ? '1' : '0';
            }
            return key;
        }

        public static bool IsAnnouncing(BasisNetworkPlayer player)
        {
            return player.Player != null && player.Player.IsLocal
                ? BasisNetworkModeration.LocalPlayerInAnnounceMode
                : BasisAnnounceAudioDriver.IsInAnnounceMode(player.playerId);
        }

        /// <summary>Whether the control stands on a player's page or among the rows for one player, which are never shared.</summary>
        internal static bool IsAboutOnePlayer(PanelComponent control)
        {
            if (control.GetComponentInParent<IndividualPlayerProvider.PlayerPage>(true) != null)
            {
                return true;
            }
            ModerationColumn column = control.GetComponentInParent<ModerationColumn>(true);
            return column != null && column.HasTarget;
        }

        // ---- Locomotion values, also used by the server's own policy on the Admin tab ----

        /// <summary>
        /// Movement-mode picker entries. Index 0 leaves the mode alone; the rest map onto
        /// <see cref="BasisLocalCharacterDriver.Mode"/> in declaration order.
        /// </summary>
        internal static List<string> BuildLocomotionModeEntries()
        {
            return new List<string>
            {
                BasisLocalization.Get("settings.admin.locomotion.mode.none"),
                BasisLocalization.Get("settings.admin.locomotion.mode.walk"),
                BasisLocalization.Get("settings.admin.locomotion.mode.fly"),
                BasisLocalization.Get("settings.admin.locomotion.mode.noclip"),
            };
        }

        /// <summary>
        /// Folds the toggle/slider state into a payload. <paramref name="modeIndex"/> is the picker index:
        /// 0 or below leaves the mode unclaimed.
        /// </summary>
        internal static BasisLocomotionValues ComposeLocomotionValues(
            bool overrideJump, float jumpHeight,
            bool overrideWalk, float walkSpeed,
            bool overrideRun, float runSpeed,
            int modeIndex,
            bool overrideGravity, float gravity)
        {
            BasisLocomotionValues values = default;

            if (overrideJump)
            {
                values.Fields |= BasisLocomotionField.JumpHeight;
                values.JumpHeight = jumpHeight;
            }
            if (overrideWalk)
            {
                values.Fields |= BasisLocomotionField.WalkSpeed;
                values.WalkSpeed = walkSpeed;
            }
            if (overrideRun)
            {
                values.Fields |= BasisLocomotionField.RunSpeed;
                values.RunSpeed = runSpeed;
            }
            if (overrideGravity)
            {
                values.Fields |= BasisLocomotionField.Gravity;
                // The slider reads as a downward pull, so it is positive on screen and negated here.
                // A positive gravity would make the client's sqrt(-2gh) jump imaginary.
                values.Gravity = -Mathf.Abs(gravity);
            }
            if (modeIndex > 0)
            {
                values.Fields |= BasisLocomotionField.Mode;
                values.Mode = (BasisLocalCharacterDriver.Mode)(modeIndex - 1);
            }

            return values;
        }

        // ---- Building blocks ----

        /// <summary>
        /// Everything of this class stands in such a column: clicks in it have to be aimed, and popups go to the
        /// notification list while it is on show. It lays its rows out the way the page around it does.
        /// </summary>
        internal static ModerationColumn BuildColumn(RectTransform parent, RectTransform page, string name)
        {
            GameObject columnGO = new GameObject(name, typeof(RectTransform));
            columnGO.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)columnGO.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);

            VerticalLayoutGroup rows = columnGO.AddComponent<VerticalLayoutGroup>();
            rows.childForceExpandWidth = true;
            rows.childForceExpandHeight = false;
            rows.childControlWidth = true;
            rows.childControlHeight = true;
            rows.spacing = 8f;
            if (page.TryGetComponent(out VerticalLayoutGroup around))
            {
                rows.childForceExpandWidth = around.childForceExpandWidth;
                rows.childForceExpandHeight = around.childForceExpandHeight;
                rows.childControlWidth = around.childControlWidth;
                rows.childControlHeight = around.childControlHeight;
                rows.childAlignment = around.childAlignment;
                rows.spacing = around.spacing;
            }

            ContentSizeFitter fitter = columnGO.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            LayoutElement layout = columnGO.AddComponent<LayoutElement>();
            layout.flexibleWidth = 1f;

            ModerationColumn column = columnGO.AddComponent<ModerationColumn>();
            column.Rect = rect;
            column.Page = page;
            Basis.Scripts.UI.BasisExactClick.Mark(column);
            return column;
        }

        private static void Confirm(string title, string body, string confirmText, Action onConfirm)
        {
            if (BasisMainMenu.Instance == null)
            {
                BasisDebug.LogError("BasisMainMenu.Instance was null; cannot show confirmation dialog.");
                return;
            }
            BasisMainMenu.Instance.OpenDialogue(title, body, confirmText, BasisLocalization.Get("ui.cancel"), confirmed =>
            {
                if (confirmed)
                {
                    onConfirm();
                }
            }, category: BasisNotificationCategory.Player);
        }

        private static void Confirm(string keyBase, Action onConfirm)
        {
            Confirm(BasisLocalization.Get(keyBase + ".title"), BasisLocalization.Get(keyBase + ".body"),
                BasisLocalization.Get(keyBase + ".confirm"), onConfirm);
        }

        internal static PanelButton RowButton(RectTransform row, string titleKey, string tooltipKey, Action onClicked)
        {
            PanelButton button = PanelButton.CreateNew(row);
            button.Descriptor.SetTitle(BasisLocalization.Get(titleKey));
            button.Descriptor.SetTooltip(BasisLocalization.Get(tooltipKey));
            button.Layout.minWidth = 0f;
            button.Layout.preferredWidth = 0f;
            button.Layout.flexibleWidth = 1f;
            button.OnClicked += onClicked;
            return button;
        }

        internal static PanelTextField TextField(RectTransform parent, string titleKey, string tooltipKey)
        {
            PanelTextField field = PanelTextField.CreateNewEntry(parent);
            field.Descriptor.SetTitle(BasisLocalization.Get(titleKey));
            field.Descriptor.SetTooltip(BasisLocalization.Get(tooltipKey));
            return field;
        }

        private static PanelTextField ReasonField(RectTransform parent)
        {
            PanelTextField field = TextField(parent, "settings.admin.reason", "settings.admin.reason.tooltip");
            if (field._inputField != null)
            {
                field._inputField.lineType = TMP_InputField.LineType.MultiLineNewline;
                field._inputField.scrollSensitivity = 2f;
            }
            return field;
        }

        private static PanelToggle Toggle(RectTransform parent, string titleKey, string tooltipKey)
        {
            PanelToggle toggle = PanelToggle.CreateNewEntry(parent);
            toggle.Descriptor.SetTitle(BasisLocalization.Get(titleKey));
            toggle.Descriptor.SetDescription(string.Empty);
            toggle.Descriptor.SetTooltip(BasisLocalization.Get(tooltipKey));
            return toggle;
        }

        internal static void Section(ModerationColumn column, RectTransform parent, string titleKey, Action<RectTransform> rows)
        {
            PanelSectionToggle section = null;
            section = PanelSectionToggleHelpers.CreateDeferredBoxedSection(parent, BasisLocalization.Get(titleKey), rows,
                _ => PanelSectionToggleHelpers.RebuildSectionLayout(section, column.Page));
        }

        // ---- One player ----

        private static readonly string[] s_reasonNodes =
        {
            PermNodes.ModerationMessage, PermNodes.ModerationKick, PermNodes.ModerationBan, PermNodes.ModerationIpBan,
        };

        /// <summary>
        /// The rows for one player. What only works on a connected player shows while the UUID belongs to one.
        /// </summary>
        internal static void BuildPlayerRows(ModerationColumn column, string uuid, PlayerRows kind)
        {
            bool typed = kind == PlayerRows.Typed;
            bool own = kind == PlayerRows.Own;
            PanelTextField uuidField = null;
            if (typed)
            {
                uuidField = TextField(column.Rect, "settings.admin.uuidTarget", "settings.admin.uuidTarget.tooltip");
                uuidField.SetValueWithoutNotify(uuid ?? string.Empty);
            }
            PanelTextField reason = !own && HasAny(s_reasonNodes) ? ReasonField(column.Rect) : null;
            if (!own)
            {
                BuildRemovalRow(column, reason);
            }
            if (typed || kind == PlayerRows.Left)
            {
                BuildUnbanRow(column);
            }

            RectTransform here = column.Here = PlainColumn(column);
            column.OnlyHere.Add(here.gameObject);
            BuildHereRows(column, here, reason, own);
            if (CanEditPermissions())
            {
                Section(column, column.Rect, "menu.individualPlayer.permissions", rows => BuildPermissionRows(column, rows));
                Section(column, column.Rect, "menu.individualPlayer.groups", rows => BuildGroupRows(column, rows));
            }

            if (typed)
            {
                uuidField._inputField.onValueChanged.AddListener(column.SetTarget);
            }
            column.SetTarget(uuid);
        }

        /// <summary>
        /// An IP ban is stored against the banned UUID's recorded address, so lifting it needs its own command:
        /// a plain unban leaves the address blocked.
        /// </summary>
        private static void BuildUnbanRow(ModerationColumn column)
        {
            if (!HasAny(s_unbanNodes))
            {
                return;
            }
            RectTransform row = PanelElementDescriptor.BuildActionRow(column.Rect, "UnbanRow");
            if (Has(PermNodes.ModerationUnban))
            {
                RowButton(row, "settings.admin.unbanUuid", "settings.admin.unbanUuid.tooltip", () =>
                    column.WithUuid(target => Confirm("settings.admin.confirm.unban", () => BasisNetworkModeration.UnBan(target))));
            }
            if (Has(PermNodes.ModerationUnbanIp))
            {
                RowButton(row, "settings.admin.unIpBanUuid", "settings.admin.unIpBanUuid.tooltip", () =>
                    column.WithUuid(target => Confirm("settings.admin.confirm.unIpBan", () => BasisNetworkModeration.UnIpBan(target))));
            }
        }

        private static RectTransform PlainColumn(ModerationColumn column)
        {
            GameObject rowsGO = new GameObject("OnlyHere", typeof(RectTransform));
            rowsGO.layer = column.gameObject.layer;
            RectTransform rect = (RectTransform)rowsGO.transform;
            rect.SetParent(column.Rect, false);
            VerticalLayoutGroup outer = column.GetComponent<VerticalLayoutGroup>();
            VerticalLayoutGroup rows = rowsGO.AddComponent<VerticalLayoutGroup>();
            rows.childForceExpandWidth = outer.childForceExpandWidth;
            rows.childForceExpandHeight = outer.childForceExpandHeight;
            rows.childControlWidth = outer.childControlWidth;
            rows.childControlHeight = outer.childControlHeight;
            rows.childAlignment = outer.childAlignment;
            rows.spacing = outer.spacing;
            rowsGO.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            rowsGO.AddComponent<LayoutElement>().flexibleWidth = 1f;
            return rect;
        }

        private static void BuildRemovalRow(ModerationColumn column, PanelTextField reason)
        {
            bool kick = Has(PermNodes.ModerationKick), ban = Has(PermNodes.ModerationBan), ipBan = Has(PermNodes.ModerationIpBan);
            if (!kick && !ban && !ipBan)
            {
                return;
            }

            void Remove(string dialogKey, string absentKey, Action<string, string> send)
            {
                column.WithUuid(target =>
                {
                    void Send() => send(target, reason.Value ?? string.Empty);
                    BasisNetworkPlayer player = column.Player;
                    if (player == null)
                    {
                        if (absentKey != null)
                        {
                            Confirm(absentKey, Send);
                        }
                        else
                        {
                            LogNotHere();
                        }
                        return;
                    }
                    Confirm(BasisLocalization.Get(dialogKey + ".dialog.title"),
                        BasisLocalization.Get(dialogKey + ".dialog.body", player.SafeDisplayName),
                        BasisLocalization.Get(dialogKey), Send);
                });
            }

            RectTransform row = PanelElementDescriptor.BuildActionRow(column.Rect, "RemovalRow");
            if (kick)
            {
                PanelButton kickButton = RowButton(row, "menu.individualPlayer.kick", "menu.individualPlayer.kick.description", () =>
                    Remove("menu.individualPlayer.kick", null, BasisNetworkModeration.SendKick));
                column.OnlyHere.Add(kickButton.gameObject);
            }
            if (ban)
            {
                RowButton(row, "menu.individualPlayer.ban", "menu.individualPlayer.ban.description", () =>
                    Remove("menu.individualPlayer.ban", "settings.admin.confirm.ban", BasisNetworkModeration.SendBan));
            }
            if (ipBan)
            {
                RowButton(row, "menu.individualPlayer.ipBan", "menu.individualPlayer.ipBan.description", () =>
                    Remove("menu.individualPlayer.ipBan", "settings.admin.confirm.ipBan", BasisNetworkModeration.SendIPBan));
            }
        }

        /// <summary>Everything that is sent to the runtime player id and so needs the player to be connected.</summary>
        private static void BuildHereRows(ModerationColumn column, RectTransform parent, PanelTextField reason, bool own)
        {
            if (!own && Has(PermNodes.ModerationMessage))
            {
                RectTransform messageRow = PanelElementDescriptor.BuildActionRow(parent, "MessageRow");
                RowButton(messageRow, "menu.individualPlayer.sendMessage", "menu.individualPlayer.sendMessage.description", () =>
                {
                    if (string.IsNullOrWhiteSpace(reason.Value))
                    {
                        BasisDebug.LogError("Message is empty.");
                        return;
                    }
                    column.WithPlayer("settings.admin.confirm.sendMessage", player =>
                    {
                        BasisNetworkModeration.SendMessage(player.playerId, reason.Value);
                        reason.SetValueWithoutNotify(string.Empty);
                    });
                });
            }

            if (Has(PermNodes.ModerationTeleport))
            {
                RectTransform teleportRow = PanelElementDescriptor.BuildActionRow(parent, "TeleportRow");
                if (!own)
                {
                    RowButton(teleportRow, "menu.individualPlayer.teleportTo", "menu.individualPlayer.teleportTo.description", () =>
                        column.WithPlayer("settings.admin.confirm.teleportTo", player => BasisNetworkModeration.TryTeleportToPlayer(player.playerId)));
                    RowButton(teleportRow, "menu.individualPlayer.teleportHere", "menu.individualPlayer.teleportHere.description", () =>
                        column.WithPlayer("settings.admin.confirm.teleportHere", player => BasisNetworkModeration.TeleportHere(player.playerId)));
                }
                RowButton(teleportRow, "settings.admin.teleportAll", "settings.admin.teleportAll.tooltip", () =>
                    column.WithPlayer("settings.admin.confirm.teleportAll", player => BasisNetworkModeration.TeleportAll(player.playerId)));
            }

            if (Has(PermNodes.ModerationAnnounce))
            {
                BuildVoiceModeToggle(column, parent, "menu.individualPlayer.announce", "settings.admin.confirm.announce", IsAnnouncing,
                    BasisNetworkModeration.EnableAnnounceMode, BasisNetworkModeration.DisableAnnounceMode);
                BuildVoiceModeToggle(column, parent, "menu.individualPlayer.shout", "settings.admin.confirm.shout", player => BasisNetworkModeration.IsInShoutMode(player.playerId),
                    BasisNetworkModeration.EnableShoutMode, BasisNetworkModeration.DisableShoutMode);
            }

            if (Has(PermNodes.ModerationMute))
            {
                BuildMuteToggles(column, parent);
            }

            if (Has(PermNodes.ModerationRename))
            {
                PanelTextField nameField = TextField(parent, "menu.individualPlayer.rename", "menu.individualPlayer.rename.description");
                column.Retarget += player => nameField.SetValueWithoutNotify(player != null ? player.displayName : string.Empty);
                RectTransform renameRow = PanelElementDescriptor.BuildActionRow(parent, "RenameRow");
                RowButton(renameRow, "menu.individualPlayer.applyRename", "menu.individualPlayer.applyRename.description", () =>
                {
                    string newName = nameField.Value;
                    if (string.IsNullOrWhiteSpace(newName))
                    {
                        BasisDebug.LogError("Name is empty.");
                        return;
                    }
                    column.WithPlayer("settings.admin.confirm.rename", player => BasisNetworkModeration.RenamePlayer(player.playerId, newName));
                });
            }

            if (Has(PermNodes.ModerationFullQualityBroadcast))
            {
                RectTransform qualityRow = PanelElementDescriptor.BuildActionRow(parent, "QualityRow");
                RowButton(qualityRow, "menu.individualPlayer.fullquality.enable", "menu.individualPlayer.fullquality.enable.tooltip", () =>
                    column.WithPlayer("settings.admin.confirm.fullQualityEnable", player => BasisNetworkModeration.SetFullQualityBroadcast(player.playerId, true)));
                RowButton(qualityRow, "menu.individualPlayer.fullquality.disable", "menu.individualPlayer.fullquality.disable.tooltip", () =>
                    column.WithPlayer("settings.admin.confirm.fullQualityDisable", player => BasisNetworkModeration.SetFullQualityBroadcast(player.playerId, false)));
            }

            if (Has(PermNodes.ModerationOpusBitrate))
            {
                Section(column, parent, "settings.admin.playerVoice", rows => BuildBitrateRows(column, rows));
            }
            if (Has(PermNodes.ModerationForceAvatar))
            {
                Section(column, parent, "settings.admin.forceAvatar", rows =>
                    BuildAvatarRows(rows, "menu.individualPlayer.forceAvatar", "menu.individualPlayer.forceAvatar.description", entry =>
                    {
                        BasisNetworkPlayer player = column.Player;
                        if (player == null)
                        {
                            LogNotHere();
                            return;
                        }
                        Confirm(BasisLocalization.Get("menu.individualPlayer.forceAvatar.dialog.title"),
                            BasisLocalization.Get("menu.individualPlayer.forceAvatar.dialog.body", player.SafeDisplayName, entry.Label),
                            BasisLocalization.Get("menu.individualPlayer.forceAvatar"),
                            () => BasisNetworkModeration.ForceAvatar(player.playerId, entry.Item));
                    }));
            }
            if (Has(PermNodes.ModerationLocomotion))
            {
                Section(column, parent, "settings.admin.locomotion", rows =>
                    BuildLocomotionRows(column, rows,
                        "settings.admin.locomotion.apply",
                        values => column.WithPlayer("settings.admin.confirm.locomotionApply", player => BasisNetworkModeration.SetLocomotionOverride(player.playerId, values)),
                        "settings.admin.locomotion.clear",
                        () => column.WithPlayer("settings.admin.confirm.locomotionClear", player => BasisNetworkModeration.ClearLocomotionOverride(player.playerId))));
            }
        }

        /// <summary>The switch shows what the server last said: a change comes back as an event, one that is refused never does.</summary>
        private static void BuildVoiceModeToggle(ModerationColumn column, RectTransform parent, string keyBase, string confirmKey,
            Func<BasisNetworkPlayer, bool> state, Action<ushort> enable, Action<ushort> disable)
        {
            PanelToggle toggle = Toggle(parent, keyBase + ".enable", keyBase + ".description");
            void Paint()
            {
                BasisNetworkPlayer player = column.Player;
                toggle.SetValueWithoutNotify(player != null && state(player));
            }
            column.Retarget += _ => Paint();
            column.VoiceModesChanged += Paint;
            toggle.OnValueChanged += on =>
            {
                Paint();
                BasisNetworkPlayer player = column.Player;
                if (player == null || state(player) != on)
                {
                    column.WithPlayer(confirmKey + (on ? "Enable" : "Disable"), target => (on ? enable : disable)(target.playerId));
                }
            };
        }

        /// <summary>
        /// Mutes the server enforces, shown the way the server reports them: asked for when the player is known
        /// and sent back after every change, so a refused change puts the switch back.
        /// </summary>
        private static void BuildMuteToggles(ModerationColumn column, RectTransform parent)
        {
            PanelToggle voice = Toggle(parent, "menu.individualPlayer.muteVoice", "menu.individualPlayer.muteVoice.tooltip");
            voice.OnValueChanged += muted => BasisNetworkModeration.SetVoiceMute(column.Uuid, muted);
            PanelToggle text = Toggle(parent, "menu.individualPlayer.muteText", "menu.individualPlayer.muteText.tooltip");
            text.OnValueChanged += muted => BasisNetworkModeration.SetTextMute(column.Uuid, muted);
            column.MuteStateReceived += result =>
            {
                voice.SetValueWithoutNotify(result.VoiceMuted);
                text.SetValueWithoutNotify(result.TextMuted);
            };
            column.Retarget += player =>
            {
                voice.SetValueWithoutNotify(false);
                text.SetValueWithoutNotify(false);
                if (player != null)
                {
                    BasisNetworkModeration.QueryMuteState(column.Uuid);
                }
            };
        }

        /// <summary>The override wins over the server-wide bitrate until the player leaves.</summary>
        private static void BuildBitrateRows(ModerationColumn column, RectTransform rows)
        {
            PanelSlider slider = PanelSlider.CreateNew(PanelSlider.SliderStyles.Entry, rows);
            slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(
                BasisLocalization.Get("settings.admin.playerOpusBitrate"), 6000f, 128000f, true, 0, ValueDisplayMode.Compact));
            slider.Descriptor.SetTooltip(BasisLocalization.Get("settings.admin.playerOpusBitrate.tooltip"));
            slider.SetValueWithoutNotify(DefaultPlayerOpusBitrate);

            RectTransform row = PanelElementDescriptor.BuildActionRow(rows, "BitrateRow");
            RowButton(row, "settings.admin.playerOpusBitrate.apply", "settings.admin.playerOpusBitrate.apply.tooltip", () =>
                column.WithPlayer("settings.admin.confirm.bitrateApply", player => BasisNetworkModeration.SetUserOpusBitrate(player.playerId, Mathf.RoundToInt(slider.Value))));
            RowButton(row, "settings.admin.playerOpusBitrate.clear", "settings.admin.playerOpusBitrate.clear.tooltip", () =>
                column.WithPlayer("settings.admin.confirm.bitrateClear", player => BasisNetworkModeration.SetUserOpusBitrate(player.playerId, 0)));
        }

        internal static readonly List<string> GrantableNodes = new List<string>
        {
            PermNodes.All,
            PermNodes.protection,
            PermNodes.ModerationKick,
            PermNodes.ModerationBan,
            PermNodes.ModerationIpBan,
            PermNodes.ModerationUnban,
            PermNodes.ModerationUnbanIp,
            PermNodes.ModerationMessage,
            PermNodes.ModerationMessageAll,
            PermNodes.ModerationTeleport,
            PermNodes.ModerationAnnounce,
            PermNodes.ModerationForceAvatar,
            PermNodes.ModerationLocomotion,
            PermNodes.PlayerModeration,
            PermNodes.PermissionsView,
            PermNodes.PermissionsEdit,
            PermNodes.ResourceLoadWorld,
            PermNodes.ResourceUnloadWorld,
            PermNodes.ResourceLoadProp,
            PermNodes.ResourceUnloadProp,
            PermNodes.ResourceLoadAvatar,
            PermNodes.ResourceUnloadAvatar,
            PermNodes.ResourceSaveToDisk,
            PermNodes.OwnershipTransfer,
            PermNodes.OwnershipRemove,
            PermNodes.OwnershipGet,
            PermNodes.ContentShareCreate,
            PermNodes.ContentShareDelete,
            PermNodes.ConfigurationEditor,
            PermNodes.ServerStats,
        };

        private static void BuildPermissionRows(ModerationColumn column, RectTransform rows)
        {
            PanelDropdown known = PanelDropdown.CreateNewEntry(rows);
            known.Descriptor.SetTitle(BasisLocalization.Get("menu.individualPlayer.permissionNode"));
            known.AssignEntries(new List<string>(GrantableNodes));
            PanelTextField custom = TextField(rows, "menu.individualPlayer.customNode", "menu.individualPlayer.customNode.description");

            void Send(bool add)
            {
                string node = !string.IsNullOrWhiteSpace(custom.Value) ? custom.Value : known.SelectedString;
                if (!string.IsNullOrWhiteSpace(node))
                {
                    column.WithUuid(target => BasisNetworkModeration.SetUserNode(target, node, add));
                }
            }

            RectTransform row = PanelElementDescriptor.BuildActionRow(rows, "PermissionRow");
            RowButton(row, "menu.individualPlayer.grantPermission", "menu.individualPlayer.grantPermission.description", () => Send(true));
            RowButton(row, "menu.individualPlayer.revokePermission", "menu.individualPlayer.revokePermission.description", () => Send(false));
        }

        private static void BuildGroupRows(ModerationColumn column, RectTransform rows)
        {
            PanelTextField name = TextField(rows, "menu.individualPlayer.groupName", "menu.individualPlayer.groupName.description");

            void Send(bool add)
            {
                string group = name.Value;
                if (!string.IsNullOrWhiteSpace(group))
                {
                    column.WithUuid(target => BasisNetworkModeration.SetUserGroup(target, group, add));
                }
            }

            RectTransform row = PanelElementDescriptor.BuildActionRow(rows, "GroupRow");
            RowButton(row, "menu.individualPlayer.addToGroup", "menu.individualPlayer.groups.description", () => Send(true));
            RowButton(row, "menu.individualPlayer.removeFromGroup", "menu.individualPlayer.groups.description", () => Send(false));
        }

        // ---- Everyone ----

        internal static void BuildEveryoneRows(ModerationColumn column)
        {
            if (Has(PermNodes.ModerationMessageAll))
            {
                PanelTextField message = ReasonField(column.Rect);
                RectTransform messageRow = PanelElementDescriptor.BuildActionRow(column.Rect, "MessageRow");
                RowButton(messageRow, "settings.admin.sendAll", "settings.admin.sendAll.tooltip", () =>
                {
                    string text = message.Value;
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        BasisDebug.LogError("Message is empty.");
                        return;
                    }
                    Confirm("settings.admin.confirm.sendAll", () => BasisNetworkModeration.SendMessageAll(text));
                });
            }
            if (Has(PermNodes.ModerationForceAvatar))
            {
                Section(column, column.Rect, "settings.admin.forceAvatar", rows =>
                    BuildAvatarRows(rows, "settings.admin.forceAvatar.applyAll", "settings.admin.forceAvatar.applyAll.tooltip", entry =>
                        Confirm("settings.admin.confirm.forceAvatarAll", () => BasisNetworkModeration.ForceAvatarAll(entry.Item))));
            }
            if (Has(PermNodes.ModerationLocomotion))
            {
                Section(column, column.Rect, "settings.admin.locomotion", rows =>
                    BuildLocomotionRows(column, rows,
                        "settings.admin.locomotion.applyAll",
                        values => Confirm("settings.admin.confirm.locomotionApplyAll", () => BasisNetworkModeration.SetLocomotionOverrideAll(values)),
                        "settings.admin.locomotion.clearAll",
                        () => Confirm("settings.admin.confirm.locomotionClearAll", BasisNetworkModeration.ClearLocomotionOverrideAll)));
            }
        }

        // ---- Rows both share ----

        /// <summary>
        /// Offers this server's handed-out avatars plus the moderator's own saved ones. Only the url and password
        /// travel; the target loads the bundle itself, so it can only be sent an avatar it is able to fetch on its own.
        /// </summary>
        private static void BuildAvatarRows(RectTransform rows, string applyKey, string applyTooltipKey, Action<ForceAvatarCatalog.Entry> apply)
        {
            List<ForceAvatarCatalog.Entry> entries = new List<ForceAvatarCatalog.Entry>();
            PanelDropdown dropdown = PanelDropdown.CreateNewEntry(rows);
            dropdown.Descriptor.SetTitle(BasisLocalization.Get("settings.admin.forceAvatar.pick"));
            dropdown.Descriptor.SetTooltip(BasisLocalization.Get("settings.admin.forceAvatar.pick.tooltip"));

            void Refresh()
            {
                entries.Clear();
                entries.AddRange(ForceAvatarCatalog.Build());
                ForceAvatarCatalog.Apply(dropdown, entries);
            }
            Refresh();

            RectTransform row = PanelElementDescriptor.BuildActionRow(rows, "AvatarRow");
            RowButton(row, "settings.admin.forceAvatar.refresh", "settings.admin.forceAvatar.refresh.tooltip", Refresh);
            RowButton(row, applyKey, applyTooltipKey, () =>
            {
                if (!ForceAvatarCatalog.TryResolve(entries, dropdown.Value, out ForceAvatarCatalog.Entry entry))
                {
                    BasisDebug.LogError("No avatar selected.");
                    return;
                }
                apply(entry);
            });
        }

        private static void BuildLocomotionRows(ModerationColumn column, RectTransform rows,
            string applyKey, Action<BasisLocomotionValues> apply, string clearKey, Action clear)
        {
            (PanelToggle, PanelSlider) Field(string key, float min, float max, ValueDisplayMode display, float start)
            {
                PanelToggle toggle = PanelToggle.CreateNew(rows);
                toggle.Descriptor.SetTitle(BasisLocalization.Get(key + ".override"));
                PanelSlider slider = PanelSlider.CreateNew(PanelSlider.SliderStyles.Entry, rows);
                slider.SetSliderSettings(PanelSlider.SliderSettings.Advanced(BasisLocalization.Get(key), min, max, false, 2, display));
                slider.SetValueWithoutNotify(start);
                slider.Descriptor.SetActive(false);
                toggle.OnValueChanged += on =>
                {
                    slider.Descriptor.SetActive(on);
                    PanelElementDescriptor.RebuildLayoutChain(rows, column.Page);
                };
                return (toggle, slider);
            }

            (PanelToggle jumpOn, PanelSlider jump) = Field("settings.admin.locomotion.jumpHeight", 0.1f, 5f, ValueDisplayMode.Meters, DefaultLocomotionJumpHeight);
            (PanelToggle walkOn, PanelSlider walk) = Field("settings.admin.locomotion.walkSpeed", 0f, 15f, ValueDisplayMode.Raw, DefaultLocomotionWalkSpeed);
            (PanelToggle runOn, PanelSlider run) = Field("settings.admin.locomotion.runSpeed", 0f, 20f, ValueDisplayMode.Raw, DefaultLocomotionRunSpeed);
            (PanelToggle gravityOn, PanelSlider gravity) = Field("settings.admin.locomotion.gravity", 0f, 50f, ValueDisplayMode.Raw, DefaultLocomotionGravity);

            List<string> modes = BuildLocomotionModeEntries();
            PanelDropdown mode = PanelDropdown.CreateNewEntry(rows);
            mode.Descriptor.SetTitle(BasisLocalization.Get("settings.admin.locomotion.mode"));
            mode.AssignEntries(modes);
            mode.SetValueWithoutNotify(modes[0]);

            RectTransform row = PanelElementDescriptor.BuildActionRow(rows, "LocomotionRow");
            RowButton(row, applyKey, applyKey + ".tooltip", () =>
            {
                BasisLocomotionValues values = ComposeLocomotionValues(jumpOn.Value, jump.Value, walkOn.Value, walk.Value,
                    runOn.Value, run.Value, modes.IndexOf(mode.Value), gravityOn.Value, gravity.Value);
                if (values.Fields == BasisLocomotionField.None)
                {
                    BasisDebug.LogError("No locomotion fields selected to override.");
                    return;
                }
                apply(values);
            });
            RowButton(row, clearKey, clearKey + ".tooltip", clear);
        }

        private static void LogNotHere() => BasisDebug.LogError("The selected player is not connected.");

        /// <summary>Whom the rows in a column act on, and what the server reports about that player.</summary>
        internal sealed class ModerationColumn : MonoBehaviour
        {
            public RectTransform Rect;
            /// <summary>The scrolling content around it, where a relayout ends.</summary>
            public RectTransform Page;
            /// <summary>Shown while the target is connected.</summary>
            public readonly List<GameObject> OnlyHere = new();
            /// <summary>The rows within that only show then, or null.</summary>
            public RectTransform Here;
            /// <summary>Another player, or none, belongs to the UUID now.</summary>
            public Action<BasisNetworkPlayer> Retarget;
            public Action VoiceModesChanged;
            public Action<BasisNetworkModeration.MuteStateResult> MuteStateReceived;

            public string Uuid { get; private set; } = string.Empty;
            public bool HasTarget => _targeted;

            private BasisNetworkPlayer _shown;
            private bool _targeted;

            public BasisNetworkPlayer Player => BasisNetworkPlayers.TryGetPlayerByUUID(Uuid, out BasisNetworkPlayer player) ? player : null;

            public void SetTarget(string uuid)
            {
                Uuid = uuid != null ? uuid.Trim() : string.Empty;
                RefreshTarget();
            }

            private void RefreshTarget()
            {
                BasisNetworkPlayer player = Player;
                if (_targeted && player == _shown)
                {
                    return;
                }
                bool moved = !_targeted || (player == null) != (_shown == null);
                _targeted = true;
                _shown = player;
                Retarget?.Invoke(player);
                if (!moved)
                {
                    return;
                }
                for (int i = 0; i < OnlyHere.Count; i++)
                {
                    OnlyHere[i].SetActive(player != null);
                }
                Relayout();
            }

            /// <summary>From the inside out, so that nothing is measured before its own rows have their height.</summary>
            public void Relayout()
            {
                if (Here != null && Here.gameObject.activeSelf)
                {
                    RebuildRows(Here);
                }
                RebuildRows(Rect);
                PanelElementDescriptor.RebuildLayoutChain(Rect, Page);
            }

            private static void RebuildRows(RectTransform rows)
            {
                for (int i = 0; i < rows.childCount; i++)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)rows.GetChild(i));
                }
            }

            public void WithUuid(Action<string> action)
            {
                if (Uuid.Length == 0)
                {
                    BasisDebug.LogError("UUID is empty.");
                    return;
                }
                action(Uuid);
            }

            /// <summary>Asks first and acts on the player who was the target when the question came up.</summary>
            public void WithPlayer(string confirmKey, Action<BasisNetworkPlayer> action)
            {
                BasisNetworkPlayer player = Player;
                if (player == null)
                {
                    LogNotHere();
                    return;
                }
                Confirm(confirmKey, () =>
                {
                    if (BasisNetworkPlayers.Players.TryGetValue(player.playerId, out BasisNetworkPlayer current) && current == player)
                    {
                        action(player);
                    }
                    else
                    {
                        LogNotHere();
                    }
                });
            }

            private void OnEnable()
            {
                BasisNotificationCenter.BeginForcedScope();
            }

            private void OnDisable()
            {
                BasisNotificationCenter.EndForcedScope();
            }

            private void Awake()
            {
                BasisNetworkPlayer.OnPlayerJoined += OnRosterChanged;
                BasisNetworkPlayer.OnPlayerLeft += OnRosterChanged;
                BasisNetworkModeration.OnAnnounceModeChanged += OnVoiceModeChanged;
                BasisNetworkModeration.OnShoutModeChanged += OnVoiceModeChanged;
                BasisNetworkModeration.OnMuteStateResult += OnMuteState;
            }

            private void OnDestroy()
            {
                BasisNetworkPlayer.OnPlayerJoined -= OnRosterChanged;
                BasisNetworkPlayer.OnPlayerLeft -= OnRosterChanged;
                BasisNetworkModeration.OnAnnounceModeChanged -= OnVoiceModeChanged;
                BasisNetworkModeration.OnShoutModeChanged -= OnVoiceModeChanged;
                BasisNetworkModeration.OnMuteStateResult -= OnMuteState;
            }

            private void OnRosterChanged(BasisNetworkPlayer _)
            {
                if (_targeted)
                {
                    BasisDeviceManagement.EnqueueOnMainThread(() =>
                    {
                        if (this != null)
                        {
                            RefreshTarget();
                        }
                    });
                }
            }

            private void OnVoiceModeChanged(ushort _, bool __)
            {
                if (VoiceModesChanged != null)
                {
                    BasisDeviceManagement.EnqueueOnMainThread(() =>
                    {
                        if (this != null)
                        {
                            VoiceModesChanged();
                        }
                    });
                }
            }

            private void OnMuteState(BasisNetworkModeration.MuteStateResult result)
            {
                if (string.Equals(result.Uuid, Uuid, StringComparison.Ordinal))
                {
                    MuteStateReceived?.Invoke(result);
                }
            }
        }
    }
}
