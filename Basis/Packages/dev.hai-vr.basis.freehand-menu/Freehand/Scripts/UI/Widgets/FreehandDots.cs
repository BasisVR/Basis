// The cursor of a hand's menu: a white ring with a soft black shadow, lying on the sphere of the menu and drawn on top of everything. A smaller ring trails it, where the cursor was a moment ago, and the outline is stretched
// around both like an elastic band. The trailing ring never lags further than TrailMax, so it catches up with a fast cursor. FreehandMenuDot.shader draws it.
//  - Not in thumbstick mode (VR): it shows where the hand is aimed, the hit of the ray from the eye through the fingertip on the inside of the sphere the items lie on (AimHit).
//  - In thumbstick mode (Allow thumbstick select ON, and the thumbstick has been moved on this page; see UI/Input/FreehandStickInput.cs): the cursor marks the hovered item instead, just
//    left of its text, a little bigger. (Experimental.) A slider page shows its own disc, so no cursor there.
//
// The menu holds it as _dots.

using UnityEngine;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandNavigation;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandDots
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandDots(FreehandMenuCore menu)
        {
            _menu = menu;
        }



        // True when the menu of the hand is in thumbstick mode (VR, Allow thumbstick select ON, the thumbstick has been moved on this page).
        private bool StickMode(int hand)
        {
            return _menu._settings._options.StickSelect == 1 && _menu._input[hand].StickUsed == 1;
        }

        private const float TrailSeconds = 0.07f;   // the time constant of the trailing ring's approach to the cursor
        private const float TrailMax = 4f;          // how far it may lag at most, in radii of the cursor's ring

        private readonly bool[] _trailing = new bool[2];      // the cursor was shown last frame
        private readonly Vector3[] _trail = new Vector3[2];   // the trailing ring, from the place the menu opened (so that it moves along with a menu that follows the player)

        // Shows (or hides) the cursor of the hand at p; size 1 = the VR size (the ring's radius is FreehandMenuView.CursorRadius at avatar scale 1; the VR menu is half the avatar's size).
        internal void ShowDot(int hand, bool on, Vector3 p, float size)
        {
            float scale = _menu._hands[hand].SphereScale * size;
            if (!on)
            {
                _trailing[hand] = false;
                _menu._view.ShowDot(hand, false, p, Vector3.zero, Vector3.up, scale, Vector3.zero);
                return;
            }
            Vector3 anchor = _menu._hands[hand].Origin;
            Vector3 at = p - anchor;
            Vector3 trail = Trail(_trailing[hand], _trail[hand], at, scale);
            _trail[hand] = trail;
            _trailing[hand] = true;
            Vector3 centre = _menu._hands[hand].Sph + _menu._hands[hand].Normal * _menu._hands[hand].Radius;
            _menu._view.ShowDot(hand, true, p, centre, _menu._hands[hand].Up, scale, trail - at);
        }

        // Where the trailing ring of a cursor at `at` is this frame, from where it was (`trail`) when the cursor was shown last frame (`trailing`). Also for the other players' cursors.
        internal static Vector3 Trail(bool trailing, Vector3 trail, Vector3 at, float scale)
        {
            if (!trailing) return at;   // a cursor that appears has no tail
            trail = Vector3.Lerp(trail, at, 1f - Mathf.Exp(-Time.deltaTime / TrailSeconds));
            return at + Vector3.ClampMagnitude(trail - at, TrailMax * FreehandMenuView.CursorRadius * scale);
        }

        // The dot of the hand for this frame (VR; on the desktop the dot is the pointer, see FreehandMenuDrawer.ShowPointer).
        internal void UpdateDot(int hand)
        {
            if (!StickMode(hand))
            {
                ShowDot(hand, _menu._hands[hand].AimOk == 1, _menu._hands[hand].AimHit, 1f);
                return;
            }
            int slot = _menu._hands[hand].Hover;
            if (slot < 0 || _menu._nav.IsSliderPage(hand) || _menu._label[hand * Slots + slot].Length == 0)
            {
                ShowDot(hand, false, Vector3.zero, 1f);
                return;
            }
            int b = hand * Slots;
            bool isItem = slot < SlotBack;
            float textWidth = _menu._layout.TextWidth(_menu._label[b + slot]);
            float edge;   // the left end of the text, in flat layout coordinates
            int sa = isItem ? _menu._layout.SideAlign(hand, slot) : 0;
            if (isItem && _menu._router.IsSettingsRow(hand, slot, _menu._router.ItemFlags(hand, slot))) edge = _menu._layout._offsetX[b + slot] - textWidth;   // a settings row: its label ends at the place
            else if (sa == 1) edge = _menu._layout._offsetX[b + slot];                                                  // left-aligned: starts at the place
            else if (sa == 2) edge = _menu._layout._offsetX[b + slot] - textWidth;                                             // right-aligned: ends at the place
            else edge = _menu._layout._offsetX[b + slot] - textWidth * 0.5f;                                                    // centred
            Vector3 p = _menu._layout.PosAt(hand, edge - 0.025f, _menu._layout._offsetY[b + slot]);
            ShowDot(hand, true, p, 1.4f);
        }
    }
}
