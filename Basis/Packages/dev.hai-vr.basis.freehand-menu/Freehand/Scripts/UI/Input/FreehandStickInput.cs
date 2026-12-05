// The thumbsticks in VR.
// While the menu of a hand is visible, that hand's thumbstick does not do what it normally does (walking, strafing, turning, as bound: Basis/FreehandThumbsticks.cs); the other stick
// keeps working. After the menu closes this lasts until the stick is back at rest.
// Allow thumbstick select (Options, default OFF): while it is ON, the direction of the thumbstick of a hand picks the item of that hand's menu, instead of where the palm is aimed. The picking
// starts once the thumbstick has been moved (in a direction other than
// the one it was held in when the menu opened or the page changed); from then on, a thumbstick at rest hovers < Back (nothing on the main page, which has none). The trigger and the
// hold-and-release of the thumbstick click activate the hovered item as usual.
//  - Radial pages (the main menu, "radial", "cardinal", "updown"): the item whose place, seen from the middle of the menu (< Back), is closest in angle to the thumbstick.
//  - "Center and sides": the direction picks the list (up: the Top row, down: the Bottom row, left / right: the column on that side, as drawn) and the tilt within that quarter picks the item in
//    it (the row: tilted to the left = its leftmost item; a column: tilted up = its top item). A quarter with an empty list falls back to the angle rule above.
//  - A slider page (sliders only): at rest the thumbstick hovers < Back; pushed, it hovers the slider and sets it by its angle, 0 degrees (up) = the minimum, clockwise up to the maximum (one turn).
//    Going on clockwise past the maximum keeps the maximum, going counter-clockwise past up keeps the minimum (the angle is followed as a turn that does not wrap). A push shorter than
//    StickHoldSeconds changes nothing: the value only follows the thumbstick once it has been pushed that long. Release applies the value, as releasing the trigger does.
//  - Every other page: < Back and the items are spread evenly around the thumbstick, clockwise, starting upwards: up is < Back, then the items in their order.
// Pages that are dragged (sliders, the colour pickers) keep the aim.
// The menu holds it as _stick.

using System;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandColorPickerWidget;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandStickInput
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandStickInput(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        private const float StickPush = 0.55f;     // the thumbstick counts as pushed above this, and as at rest again below StickRest
        private const float StickRest = 0.35f;
        private const float StickHoldSeconds = 0.2f; // a slider only follows the thumbstick once it has been pushed this long
        private const float StickIdleSeconds = 2f; // thumbstick mode ends after this long without a direction pushed
        private const float StickRearmAngle = 30f; // a thumbstick held in some direction when the page opens must turn this much before it picks

        private byte _stickDenied;
        private readonly bool[] _quiet = new bool[2];   // the hand's thumbstick does not do what it normally does
        private int[] _stickCand;                  // the items that can be picked on the current page
        private int[] _stickSide;

        internal void InitStick()
        {
            _stickCand = new int[MaxRows + 1];
            _stickSide = new int[MaxRows + 1];
        }

        // Clockwise angle of a thumbstick direction from "up", 0 to 360 degrees.
        private float StickAngle(float x, float y)
        {
            float a = Mathf.Atan2(x, y) * Mathf.Rad2Deg;
            return a < 0f ? a + 360f : a;
        }

        // Called every frame for the hand (VR): reads its thumbstick and decides whether it has started to pick.
        internal void ReadStick(int hand, FreehandControllerHand ch)
        {
            Vector2 s = Vector2.zero;
            if (_menu._settings._options.StickSelect == 1 && _stickDenied == 0 && (_menu._hands[hand].Open == 1 || _menu._hands[hand].Drawn == 1))
            {
                try { s = FreehandControllerInput.GetStick(ch); }
                catch (Exception e)
                {
                    _stickDenied = 1;
                    BasisDebug.LogWarning("[FreehandMenu] The thumbstick cannot be read (permission refused?): " + e.Message, BasisDebug.LogTag.Input);
                }
            }
            _menu._input[hand].StickV = s;
            float mag = s.magnitude;
            if (mag >= StickPush) _menu._input[hand].StickOut = 1;
            else if (mag < StickRest) _menu._input[hand].StickOut = 0;
            if (_menu._settings._options.StickSelect == 0 || (_menu._hands[hand].Open == 0 && _menu._hands[hand].Drawn == 0))
            {
                _menu._input[hand].StickUsed = 0;
                return;
            }
            if (_menu._input[hand].StickUsed == 1)
            {
                // thumbstick mode ends after StickIdleSeconds without the thumbstick being pushed: back to the aim (the cursor of the hand)
                if (_menu._input[hand].StickOut == 1) _menu._input[hand].StickIdleSince = -1f;
                else if (_menu._input[hand].StickIdleSince < 0f) _menu._input[hand].StickIdleSince = Time.time;
                else if (Time.time - _menu._input[hand].StickIdleSince > StickIdleSeconds) StickRearm(hand);
                return;
            }
            if (_menu._input[hand].StickOut == 0)
            {
                _menu._input[hand].StickHeld = 0;   // at rest: any later push counts
                return;
            }
            if (_menu._input[hand].StickHeld == 0 || Mathf.Abs(Mathf.DeltaAngle(StickAngle(s.x, s.y), _menu._input[hand].StickHeldAng)) > StickRearmAngle) _menu._input[hand].StickUsed = 1;
        }

        // Slider pages, every frame while the menu of the hand is drawn: the thumbstick drags the slider (see the top of this file). The value itself is set by ShowSlider from StickFrac.
        internal void StickSlider(int hand)
        {
            bool on = _menu._settings._options.StickSelect == 1 && _menu._input[hand].StickUsed == 1 && _menu._input[hand].StickOut == 1 && _menu._hands[hand].Flash < 0;
            if (!on)
            {
                _menu._input[hand].StickWasOut = 0;
                if (_menu._input[hand].StickDrag == 1)
                {
                    _menu._input[hand].StickDrag = 0;
                    _menu._slider.EndDrag(hand);   // released: the value is applied one last time
                }
                return;
            }
            float ang = StickAngle(_menu._input[hand].StickV.x, _menu._input[hand].StickV.y);
            if (_menu._input[hand].StickWasOut == 0)
            {
                _menu._input[hand].StickWasOut = 1;
                _menu._input[hand].StickPushAt = Time.time;
                _menu._input[hand].StickAcc = ang > 300f ? 0f : ang;   // (a start just left of up is the minimum, not the maximum)
            }
            else _menu._input[hand].StickAcc = Mathf.Clamp(_menu._input[hand].StickAcc + Mathf.DeltaAngle(_menu._input[hand].StickPrevAng, ang), 0f, 360f);
            _menu._input[hand].StickPrevAng = ang;
            _menu._input[hand].StickFrac = _menu._input[hand].StickAcc / 360f;
            if (_menu._input[hand].StickDrag == 0 && Time.time - _menu._input[hand].StickPushAt > StickHoldSeconds && _menu._input[hand].Drag == 0)
            {
                _menu._slider.StartDrag(hand);   // pushed long enough: from now on the value follows
                if (_menu._input[hand].Drag == 1) _menu._input[hand].StickDrag = 1;
            }
        }

        // The menu of the hand opened or changed page: the thumbstick has to move again before it picks.
        internal void StickRearm(int hand)
        {
            _menu._input[hand].StickUsed = 0;
            _menu._input[hand].StickIdleSince = -1f;
            _menu._input[hand].StickDrag = 0;
            _menu._input[hand].StickWasOut = 0;
            _menu._input[hand].StickHeld = _menu._input[hand].StickOut;
            _menu._input[hand].StickHeldAng = StickAngle(_menu._input[hand].StickV.x, _menu._input[hand].StickV.y);
        }

        // Whether the thumbstick of the hand picks the hovered item on its current page.
        internal bool StickPicks(int hand)
        {
            if (_menu._settings._options.StickSelect == 0 || _menu._input[hand].StickUsed == 0) return false;
            return !_menu._nav.IsColorPage(hand);
        }

        // The slot of the item the thumbstick of the hand points at: -1 for none.
        internal int StickPick(int hand)
        {
            int b = hand * Slots;
            int kind = _menu._nav.PageKind(hand);
            bool main = kind == KindMain;
            bool hasBack = !main && _menu._label[b + SlotBack].Length > 0;
            if (_menu._input[hand].StickOut == 0) return hasBack ? SlotBack : -1;   // at rest: < Back
            if (_menu._nav.IsSliderPage(hand)) return 1;                         // pushed: the slider (item 1 of a slider page)
            int n = _menu._router.ItemCount(hand);
            if (n > MaxRows) n = MaxRows;
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                if (_menu._label[b + i].Length == 0 || (_menu._router.ItemFlags(hand, i) & FlagNoClick) != 0) continue;
                _stickCand[count++] = i;
            }
            Vector2 s = _menu._input[hand].StickV;
            float mag = s.magnitude;
            if (mag < 0.001f) return hasBack ? SlotBack : -1;
            float ang = StickAngle(s.x, s.y);
            int lay = _menu._layout.PageLayout(hand);
            float cx = main ? 0f : _menu._layout._offsetX[b + SlotBack];
            float cy = main ? 0f : _menu._layout._offsetY[b + SlotBack];
            if ((main && lay != LaySides) || lay == LayRadial || lay == LayCardinal || lay == LayUpDown) return StickByAngle(hand, count, cx, cy, ang, hasBack);
            if (lay == LaySides)
            {
                int picked = StickInSides(hand, count, s, mag, ang);
                return picked >= 0 ? picked : StickByAngle(hand, count, cx, cy, ang, hasBack);
            }
            // a list: < Back first, then the items, evenly around the thumbstick, clockwise from up
            int total = count + (hasBack ? 1 : 0);
            if (total == 0) return -1;
            int idx = Mathf.RoundToInt(ang / (360f / total)) % total;
            if (hasBack) return idx == 0 ? SlotBack : _stickCand[idx - 1];
            return _stickCand[idx];
        }

        // The item whose place, seen from (cx, cy), is closest in angle to the thumbstick; < Back when it is the only thing on the page.
        private int StickByAngle(int hand, int count, float cx, float cy, float ang, bool hasBack)
        {
            int b = hand * Slots;
            int best = -1;
            float bestD = 361f;
            for (int q = 0; q < count; q++)
            {
                int i = _stickCand[q];
                float dx = _menu._layout._offsetX[b + i] - cx;
                float dy = _menu._layout._offsetY[b + i] - cy;
                if (dx * dx + dy * dy < 0.000001f) continue;
                float d = Mathf.Abs(Mathf.DeltaAngle(ang, StickAngle(dx, dy)));
                if (d < bestD) { bestD = d; best = i; }
            }
            return best >= 0 ? best : (hasBack ? SlotBack : -1);
        }

        // "Center and sides": the quarter of the thumbstick picks the list (as drawn), the tilt within the quarter picks the item. -1 when that list is empty.
        private int StickInSides(int hand, int count, Vector2 s, float mag, float ang)
        {
            int b = hand * Slots;
            int want;
            if (ang >= 315f || ang < 45f) want = 0;
            else if (ang < 135f) want = 3;
            else if (ang < 225f) want = 1;
            else want = 2;
            bool row = want < 2;
            int cnt = 0;
            for (int q = 0; q < count; q++)
            {
                int i = _stickCand[q];
                if (((_menu._router.ItemFlags(hand, i) & FlagListMask) >> FlagListShift) != want) continue;
                cnt++;
            }
            if (cnt == 0) return -1;
            int[] list = _stickSide;   // the items of this quarter, in the order they are drawn (reused every frame; the first cnt are valid)
            int c2 = 0;
            for (int q = 0; q < count; q++)
            {
                int i = _stickCand[q];
                if (((_menu._router.ItemFlags(hand, i) & FlagListMask) >> FlagListShift) != want) continue;
                int at = c2;
                while (at > 0 && (row ? _menu._layout._offsetX[b + list[at - 1]] > _menu._layout._offsetX[b + i] : _menu._layout._offsetY[b + list[at - 1]] < _menu._layout._offsetY[b + i]))
                {
                    list[at] = list[at - 1];
                    at--;
                }
                list[at] = i;
                c2++;
            }
            // the tilt along the list, about 45 degrees to each side of the quarter's middle spans the whole list
            float t = row ? s.x / mag : -s.y / mag;   // -1 .. 1: a row from its leftmost item to its rightmost, a column from its top item (thumbstick up) to its bottom item
            t = Mathf.Clamp(t / 0.7071f, -1f, 1f);
            float along = (t + 1f) * 0.5f;   // 0 = first item (the leftmost / the top one)
            int idx = Mathf.RoundToInt(along * (cnt - 1));
            return list[idx];
        }

        // Every frame (VR), for each hand: its stick is quiet while its menu is visible, and after that until it is back at rest (a stick still held when the menu closes, as after
        // picking an item with it, must not turn or walk the player at once).
        internal void UpdateQuiet(int hand, FreehandControllerHand ch)
        {
            if (_menu._hands[hand].Open == 1 || _menu._hands[hand].Drawn == 1) _quiet[hand] = true;
            else if (_quiet[hand])
            {
                Vector2 s = Vector2.zero;
                try { s = FreehandControllerInput.GetStick(ch); }
                catch (Exception) { }   // (cannot be read: given back)
                if (s.magnitude < StickRest) _quiet[hand] = false;
            }
        }

        // Gives the stick of the hand back at once.
        internal void ClearQuiet(int hand) => _quiet[hand] = false;

        // What the player's sticks may not do right now.
        internal void QuietFunctions(out bool movement, out bool turning)
        {
            movement = false;
            turning = false;
            for (int hand = 0; hand < 2; hand++)
            {
                if (!_quiet[hand]) continue;
                FreehandThumbsticks.Functions(hand, out bool moves, out bool turns);
                movement |= moves;
                turning |= turns;
            }
        }

        // Every frame, after the hands' input was applied and before the character moves.
        internal void QuietSticks()
        {
            if (!_quiet[0] && !_quiet[1]) return;
            QuietFunctions(out bool movement, out bool turning);
            if (movement || turning) FreehandThumbsticks.Stop(movement, turning);
        }
    }
}
