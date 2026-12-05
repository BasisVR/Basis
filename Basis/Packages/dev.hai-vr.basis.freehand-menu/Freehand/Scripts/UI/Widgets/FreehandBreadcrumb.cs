// The breadcrumb above the title of a sub-menu: "Home > Options > Debug >" in the size of the captions, one slot (SlotCrumb0 + depth) per page the player went through. Each is a button that
// goes back to that page (Home = the main menu).
// The menu holds it as _crumbs.

using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandNavigation;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandBreadcrumb
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandBreadcrumb(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        internal bool IsCrumbSlot(int slot)
        {
            return slot >= SlotCrumb0 && slot < SlotCrumb0 + MaxCrumbs;
        }

        // The identifier of the page at depth j of this hand's way (0 = the main menu), "" when it has none.
        internal string CrumbKey(int hand, int j)
        {
            int d = _menu._hands[hand].Depth;
            _menu._hands[hand].Depth = j;
            string key = _menu._bookmarkBar.PageKey(hand);
            _menu._hands[hand].Depth = d;
            return key;
        }

        // The text of the breadcrumb item j: the name of the page at depth j and the ">" icon; "" when there is no such crumb (the page is the main menu, or j is the page itself).
        internal string CrumbLabel(int hand, int j)
        {
            if (j < 0 || j >= MaxCrumbs || _menu._nav.PageKind(hand) == KindMain || j >= _menu._hands[hand].Depth) return "";
            string key = CrumbKey(hand, j);
            return _menu._strings.Join(key.Length == 0 ? "..." : _menu._bookmarkBar.BookmarkName(key), SubIcon);
        }

        // Goes back, page by page, to depth j.
        internal void GoBackTo(int hand, int j)
        {
            while (_menu._hands[hand].Depth > j && _menu._hands[hand].Depth > 0) _menu._nav.GoBack(hand);
        }
    }
}
