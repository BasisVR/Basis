// Keep menus centred: when the player navigates, the centre of mass of the page (the average place of its items) is brought to where the menu was opened, so that the menu does not walk
// away from the middle of the view. The whole menu glides there (a short ease) by moving its start point; the pages are laid out again at every step. On desktop menus are always kept
// centred; in VR the option Keep menus centred (VR) switches it ON (default) or OFF. A menu that OPENS is always centred like this, whatever the option says (on the main menu or on the
// sub-menu it reopens on): the option is about the pages navigated to afterwards.
// The menu holds it as _centering.

using UnityEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandCentering
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandCentering(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        private const float CenterSeconds = 0.12f;

        internal bool _centeringReady;    // the centring was used once (before that, the hands' Origin is not set)

        internal bool _opening;           // true while the menu that opens is laid out: centred whatever the option says

        internal void EnsureCentering()
        {
            _centeringReady = true;
        }

        // The anchor of the sphere for the layout that is about to be made (see FreehandHandState.Sph).
        internal void UpdateSphere(int hand)
        {
            EnsureCentering();
            _menu._hands[hand].Sph = _menu._hands[hand].Origin;   // where the menu opened, for as long as it is open
        }

        // How far the flat layout origin is from the sphere's anchor, in the flat layout coordinates (right, up; metres at menu scale 1).
        internal float StartShiftX(int hand)
        {
            return Vector3.Dot(_menu._hands[hand].Start - _menu._hands[hand].Sph, _menu._hands[hand].MenuRot * Vector3.right) / _menu._hands[hand].MScale;
        }

        internal float StartShiftY(int hand)
        {
            return Vector3.Dot(_menu._hands[hand].Start - _menu._hands[hand].Sph, _menu._hands[hand].MenuRot * Vector3.up) / _menu._hands[hand].MScale;
        }

        // Whether the page being laid out is centred: the menu is opening, or menus are kept centred for the way the menu is used now (desktop or VR).
        private bool CenterWanted()
        {
            return _opening || KeptCentred();
        }

        // Whether menus are kept centred for the way the menu is used now: always on desktop, in VR when the option says so. The bookmarks bar follows this alone, also while the menu opens.
        internal bool KeptCentred()
        {
            return FreehandPlatform.IsDesktop || _menu._settings._options.CenterVr == 1;
        }

        // A new page (already laid out): the menu will glide until the CENTRE OF MASS of the page, the average place of its items (and of < Back), is where the menu opened. A long list (Options)
        // is thus centred as a whole, not on its < Back. The places are offsets from the start, so the start that puts that average at the origin is the origin minus it.
        internal void RecenterPage(int hand, bool opening)
        {
            EnsureCentering();
            if ((_menu._hands[hand].Drawn == 0 && !opening) || !CenterWanted()) return;
            PageCenter(hand, out float sx, out float sy);
            float k = _menu._hands[hand].MScale;
            // no animation: the menu just appears where it belongs (only the titles and the background move to their new places, see PushPage / GoBack)
            _menu._hands[hand].Start = _menu._hands[hand].Origin - (_menu._hands[hand].MenuRot * Vector3.right) * (sx * k) - (_menu._hands[hand].MenuRot * Vector3.up) * (sy * k);
            _menu._hands[hand].CenOn = 0;
            _menu._layout.Layout(hand);
        }

        // The centre of mass of the page that is laid out: the average place of its items (and of < Back), in flat layout coordinates from Start. The main menu is a ring around its
        // start: its centre is (0, 0).
        internal void PageCenter(int hand, out float sx, out float sy)
        {
            int slotBase = hand * Slots;
            sx = 0f;
            sy = 0f;
            int n = 0;
            int items = Mathf.Min(_menu._router.ItemCount(hand), MaxRows);
            if (_menu._nav.PageKind(hand) == KindMain) items = 0;   // (the empty places of the ring keep their room)
            for (int i = 0; i < items; i++)
            {
                if (_menu._router.Label(hand, i).Length == 0) continue;
                sx += _menu._layout._offsetX[slotBase + i];
                sy += _menu._layout._offsetY[slotBase + i];
                n++;
            }
            if (_menu._hands[hand].Depth > 0 && _menu._nav.PageKind(hand) != KindMain)
            {
                sx += _menu._layout._offsetX[slotBase + SlotBack];
                sy += _menu._layout._offsetY[slotBase + SlotBack];
                n++;
            }
            if (n > 0)
            {
                sx /= n;
                sy /= n;
            }
        }

        // Every frame while it glides.
        internal void AnimateCenter(int hand)
        {
            EnsureCentering();
            if (_menu._hands[hand].CenOn == 0) return;
            float progress = Mathf.Clamp01((Time.time - _menu._hands[hand].CenT) / CenterSeconds);
            _menu._hands[hand].Start = progress >= 1f ? _menu._hands[hand].CenTo : Vector3.Lerp(_menu._hands[hand].CenFrom, _menu._hands[hand].CenTo, _menu._nav.EaseOutCubic(progress));
            if (progress >= 1f) _menu._hands[hand].CenOn = 0;
            _menu._layout.Layout(hand);
        }
    }
}
