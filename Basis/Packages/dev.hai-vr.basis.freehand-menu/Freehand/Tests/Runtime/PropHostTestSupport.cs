// Helpers for the tests that read what the prop host shows and what other players' ghosts would draw: the text of an item, a menu's title or items as another player's ghost reads them
// through the network packet (in that player's language), the display language as the Language page sets it, and the state of a prop's pictures. They live here, not in the menu.

using Basis.Network.Core;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPacket;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandMirroring;

namespace HVR.Freehand.Internal
{
    internal static class PropHostTestSupport
    {
        // Delivers a packet to the menu as if another player had sent it.
        internal static void OnNetMessageTest(this FreehandMirroring mirror, ushort playerID, byte[] buffer)
        {
            mirror.OnNetMessage(playerID, buffer, default(DeliveryMethod));
        }

        // the text the menu shows now for the label of an item of the prop's own menu (menuId "") or of its sub-menu menuId; null when there is no such item.
        internal static string ShownLabel(this FreehandPropHost host, BasisFreehandMenuShim prop, string menuId, string itemId)
        {
            int reg, j;
            return host.FindItemPlace(prop, menuId, itemId, out reg, out j) ? host._registry.Label[reg * MaxItems + j] : null;
        }

        // opens the prop's menu on hand 0 and gives its title as the ghost packet would carry it for that language (index of LangTagOf), null when it carries none.
        private static string GhostTitleIn(FreehandPropHost host, BasisFreehandMenuShim prop, string menuId, string langTag)
        {
            for (int i = 0; i < MaxProps; i++)
            {
                if (host._registry.Prop[i] != prop) continue;
                int reg = string.IsNullOrEmpty(menuId) ? i : host._registry.FindSub(i, FreehandMenuRegistry.SubIdOf(menuId));
                if (reg < 0) return null;
                host._menu._nav.OpenPageAt(0, KindProp, reg, 0f, 0f);
                return host._menu._propText.PropSlotLabelIn(0, SlotTitle, LangIndex(langTag), out _);
            }
            return null;
        }

        // sends the open prop menu of hand 0 through the packet and reads it back as the player with language viewerTag would draw the title of the ghost.
        internal static string GhostTitleSeenIn(this FreehandPropHost host, BasisFreehandMenuShim prop, string menuId, string senderTag, string viewerTag)
        {
            int saved = host._menu._translations.Lang;
            host._menu._translations.Lang = LangIndex(senderTag);
            GhostTitleIn(host, prop, menuId, senderTag);   // (opens the page, which also makes the arrays below)
            host._menu._hands[0].MenuRot = Quaternion.identity;
            host._menu._hands[0].MScale = 1f;
            host._menu._hands[0].Radius = 0.3f;
            host._menu._hands[0].Normal = Vector3.back;
            host._menu._hands[0].Sph = Vector3.zero;
            byte[] packet = host._menu._mirror.BuildMenuPacket(0, true);
            host._menu._translations.Lang = LangIndex(viewerTag);
            host._menu._mirror.OnNetMessageTest(99, packet);
            string seen = null;
            for (int ghost = 0; ghost < Ghosts; ghost++)
            {
                if (host._menu._ghostView._ghosts.State[ghost].Id != 99 * 2) continue;
                int ghostSlot = ghost * FreehandNetSlots.Slots + FreehandNetSlots.SlotTitle;
                if (host._menu._ghostView._ghosts.On[ghostSlot] == 0) seen = "(title not in the packet)";
                else seen = host._menu._ghostView.GhostLabel(ghostSlot, out _);
                host._menu._ghostView.FreeGhost(ghost);
            }
            host._menu._translations.Lang = saved;
            return seen;
        }

        // the display language, as the Language page sets it (every prop text is picked again, asked for in that language).
        internal static void SetLanguageForTest(this FreehandPropHost host, string langTag)
        {
            int lang = LangIndex(langTag);
            global::Basis.BasisUI.BasisLocalization.LoadLanguage(lang == LangZhHk ? "zh-Hant" : LangCodes[lang]);   // (the menu's own texts follow the framework's language; the event makes the menu read them)
            host._menu._translations.Lang = lang;
            host._menu._menus.OnLanguageChanged();
        }

        internal static int LastGhostPacketLength;   // for tests: the size of the packet GhostTextSeenIn sent

        // hand 0 goes Main > Props > the prop's menu (> its sub-menu menuId), the way a player opens it, in the current language; that menu goes through the packet and is read back by
        // a player with the language viewerTag (and the "User-content language" viewerOrder; -1: the sender's own, as one menu plays both); returns the text that player's ghost draws in the slot
        // (SlotTitle when slot < 0), null when the slot is not in the packet.
        internal static string GhostTextSeenIn(this FreehandPropHost host, BasisFreehandMenuShim prop, string menuId, int slot, string viewerTag, int viewerOrder = -1)
        {
            int i = host._registry.FindProp(prop);
            if (i < 0) return null;
            int reg = string.IsNullOrEmpty(menuId) ? i : host._registry.FindSub(i, FreehandMenuRegistry.SubIdOf(menuId));
            if (reg < 0) return null;
            host._menu._hands[0].Depth = 0;
            host._menu._nav.OpenPageAt(0, KindProps, 0, 0f, 0f);
            host._menu._nav.OpenPageAt(0, KindProp, i, 0f, 0f);
            if (reg != i) host._menu._nav.OpenPageAt(0, KindProp, reg, 0f, 0f);
            host._menu._hands[0].MenuRot = Quaternion.identity;
            host._menu._hands[0].MScale = 1f;
            host._menu._hands[0].Radius = 0.3f;
            host._menu._hands[0].Normal = Vector3.back;
            host._menu._hands[0].Sph = Vector3.zero;
            byte[] packet = host._menu._mirror.BuildMenuPacket(0, true);
            LastGhostPacketLength = packet.Length;
            int saved = host._menu._translations.Lang;
            byte savedOrder = host._menu._settings._options.ContentLanguage;
            if (viewerOrder >= 0) host._menu._settings._options.ContentLanguage = (byte)viewerOrder;
            host._menu._translations.Lang = LangIndex(viewerTag);
            host._menu._mirror.OnNetMessageTest(98, packet);
            string seen = null;
            int shownSlot = slot < 0 ? FreehandNetSlots.SlotTitle : slot;
            for (int ghost = 0; ghost < Ghosts; ghost++)
            {
                if (host._menu._ghostView._ghosts.State[ghost].Id != 98 * 2) continue;
                int ghostSlot = ghost * FreehandNetSlots.Slots + shownSlot;
                if (host._menu._ghostView._ghosts.On[ghostSlot] == 1) seen = host._menu._ghostView.GhostLabel(ghostSlot, out _);   // as DrawGhost picks it
                host._menu._ghostView.FreeGhost(ghost);
            }
            host._menu._translations.Lang = saved;
            host._menu._settings._options.ContentLanguage = savedOrder;
            host._menu._hands[0].Depth = 0;
            return seen;
        }

        // the state of the picture of that name (1 asked, 2 there, 3 skipped, 4 wanted), -1 when the menu knows nothing about it.
        internal static int IconStateForTest(this FreehandPropHost host, BasisFreehandMenuShim prop, string name)
        {
            int i = host._registry.FindProp(prop);
            int icon = i < 0 ? -1 : host._menu._bigIcons.FindIcon(i, name);
            return icon < 0 ? -1 : host._menu._bigIcons._icState[icon];
        }
    }
}
