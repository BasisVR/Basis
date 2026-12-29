using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking;
using Basis.Scripts.Networking.NetworkedAvatar;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.BasisUI
{
    public static partial class IndividualPlayerProvider
    {
        /// <summary>
        /// The page of the local player, and of somebody who has left, whom only a moderator still finds in the list.
        /// It says who they are, and a moderator has the rows that can be used on them.
        /// </summary>
        internal static async void BuildShortPage(PlayerPage owner, IBasisPlayer player)
        {
            // The list beside it changes its shape in the frame of the click.
            await Awaitable.NextFrameAsync();
            if (IsGone(owner))
            {
                return;
            }

            PanelTabGroup tabs = PanelTabGroup.CreateNew(owner.transform, LayoutDirection.Vertical);
            NarrowTabs(tabs);
            PanelTabPage page = AddPage(tabs, "menu.individualPlayer.player", AddressableAssets.Sprites.Information);
            ModerationTab moderation = new ModerationTab(tabs, player.UUID,
                player.IsLocal ? PlayerModerationTools.PlayerRows.Own : PlayerModerationTools.PlayerRows.Left,
                () => AddPage(tabs, "settings.tab.moderator", AddressableAssets.Sprites.Admin));

            RectTransform root = page.Descriptor.ContentParent;
            if (!player.IsLocal)
            {
                InfoRow(root, "menu.individualPlayer.avatarStatus.gone", BasisLocalization.Get("menu.individualPlayer.avatarStatus.gone.body"));
            }
            InfoRow(root, "menu.individualPlayer.platform", player.PlayerPlatform);
            if (player.IsLocal)
            {
                BuildOwnRows(owner, root, player);
            }

            PanelTextField uuid = PanelTextField.CreateNewEntry(root);
            uuid.Descriptor.SetTitle(BasisLocalization.Get("menu.individualPlayer.uuid"));
            uuid.SetValueWithoutNotify(player.UUID);
            uuid._inputField.readOnly = true;

            tabs.Descriptor.ForceRebuild();
            PanelElementDescriptor.SettleLayout(page.GetComponentInChildren<ScrollRect>(true));
            if (player.IsLocal)
            {
                owner.Show();
                await Awaitable.NextFrameAsync();
                if (IsGone(owner))
                {
                    return;
                }
                moderation.Follow(owner, () => { });
                return;
            }
            moderation.Follow(owner, () => { });
            moderation.Open();
            owner.Show();
        }

        private static void BuildOwnRows(PlayerPage owner, RectTransform root, IBasisPlayer player)
        {
            PanelElementDescriptor avatar = InfoRow(root, "menu.individualPlayer.avatar", string.Empty);
            void PaintAvatar()
            {
                string cost = UserListProvider.AvatarCostText(player);
                avatar.SetDescription(cost.Length > 0 ? cost : BasisLocalization.Get("ui.unknown"));
            }
            PaintAvatar();
            BasisLocalPlayer.OnLocalAvatarChanged += PaintAvatar;
            owner.Closed += () => BasisLocalPlayer.OnLocalAvatarChanged -= PaintAvatar;

            if (BasisNetworkPlayers.TryGetPlayerByUUID(player.UUID, out BasisNetworkPlayer connected))
            {
                InfoRow(root, "menu.individualPlayer.playerId", connected.playerId.ToString());
            }
        }

        private static PanelElementDescriptor InfoRow(RectTransform root, string titleKey, string text)
        {
            PanelElementDescriptor row = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, root);
            row.SetTitle(BasisLocalization.Get(titleKey));
            row.SetDescription(text);
            return row;
        }
    }
}
