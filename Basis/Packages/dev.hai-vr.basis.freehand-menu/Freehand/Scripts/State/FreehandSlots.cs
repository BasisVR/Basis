// The slots of a menu page: the places a text can have. The menu of a hand (FreehandSlots) has room for every row of the longest page; the copies of other players' menus, the packets
// and the prebuilt text objects (FreehandNetSlots) have 16 item places. Both are used by simple name through "using static".
namespace HVR.Freehand.Internal
{
    internal static class FreehandSlots
    {
        // The places of a menu page (first the items, then < Back, one unused, the star, the bookmarks, the triangles, the titles, the breadcrumb and the close button) ----
        // The Avatar page, a group and Favourites show all their rows: every arranged item, every group header, the Edit mode row and the Reset values row. A prop's menu has up to 16 items.
        internal const int MaxRows = FreehandAvatarOrganisation.OrgMax + FreehandAvatarOrganisation.MaxGroups + 2;
        internal const int Slots = MaxRows + FreehandNetSlots.Slots - FreehandNetSlots.Items;
        internal const int SlotBack = MaxRows;
        internal const int SlotReserved = SlotBack + 1;     // never shown (it held a "Last:" test line); kept so that the slot numbers sent to other players do not change
        internal const int SlotStar = SlotBack + 2;         // the star of a submenu: click to bookmark / unbookmark that submenu
        internal const int SlotBookmark0 = SlotBack + 3;         // the bookmarks bar above the menu (MaxBookmarks places), in the order they were bookmarked
        internal const int SlotLeft = SlotBack + 35;        // the triangles around the star of a bookmarked submenu: move that bookmark left / right in the bar
        internal const int SlotRight = SlotBack + 36;
        internal const int SlotTitle = SlotBack + 37;       // the name of the sub-menu, right of the star (not clickable)
        internal const int SlotTitleOut = SlotBack + 38;    // the name of the sub-menu that was just left with < Back, on its way back to the item that opened it
        internal const int SlotCrumb0 = SlotBack + 39;      // MaxCrumbs places: the breadcrumb above the title of a sub-menu: Home > Options > Debug >, each one a button that goes back there
        internal const int SlotClose = SlotBack + 47;       // the close button (x) right of the title: closes the menu, which reopens on the same page; not triggered by hold-and-release, not shown to other players
        internal const int MaxCrumbs = 8;
        internal const float CrumbScale = 0.5f;             // the breadcrumb is written at the size of the captions
    }

    // The slot numbers in the packets, in the other players' menus and in the prefab's text objects: the same as FreehandSlots with 16 item places instead of MaxRows.
    internal static class FreehandNetSlots
    {
        internal const int Items = FreehandMenuRegistry.MaxItems;
        internal const int Slots = 64;
        internal const int SlotBack = Items;
        internal const int SlotTitle = SlotBack + FreehandSlots.SlotTitle - FreehandSlots.SlotBack;
        internal const int SlotTitleOut = SlotBack + FreehandSlots.SlotTitleOut - FreehandSlots.SlotBack;
        internal const int SlotCrumb0 = SlotBack + FreehandSlots.SlotCrumb0 - FreehandSlots.SlotBack;

        // The number of a slot of the menu of a hand, -1 for an item beyond the first Items.
        internal static int Of(int slot)
        {
            if (slot >= FreehandSlots.SlotBack) return slot - FreehandSlots.SlotBack + SlotBack;
            return slot < Items ? slot : -1;
        }

        internal static bool IsCrumbSlot(int slot)
        {
            return slot >= SlotCrumb0 && slot < SlotCrumb0 + FreehandSlots.MaxCrumbs;
        }
    }
}
