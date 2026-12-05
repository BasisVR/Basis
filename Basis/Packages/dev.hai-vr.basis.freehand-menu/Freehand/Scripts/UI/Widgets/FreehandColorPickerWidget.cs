// UI colour picker: a page that picks an OKLch colour (FreehandMenuHue.shader draws it).
//
// (The "ch" square and the swatch of the Text colour row show the colour times the Text brightness factor, as the hovered texts are drawn.)
// Two forms, chosen by the page's colour (FreehandOwnColor.Mode):
//   0 "ch":  the lightness is fixed. A thin hue ring (dragging sets the hue), inside it a square of the final colour, and under it a chroma line with its disc. Text colour uses this one,
//            with the lightness the menu always uses.
//   1 "lch": all three components. The same hue ring, and the square inside it is the lightness / chroma plane of the chosen hue (chroma 0 to ColorSquareC from left to right, lightness
//            0 to 1 from bottom to top; the colours sRGB cannot show are drawn dark), dragged like the ring. Under it the three values and the sRGB colour.
//
// A page that wants a colour ("a consumer") is a menu of ours with a FreehandOwnColor (Menus/FreehandOwnMenu.cs): its form (Mode), its values (L / C / H), Set (called on every
// frame of a drag) and Commit (called now and then during a drag and at its end: saving, sending). The units are ints: lightness in steps of 0.005 (0-200, or -1 = the lightness the
// menu uses for its own colours, FreehandMenuRegistry.ThemeL), chroma in steps of 0.002 (0-200, i.e. up to 0.4), hue in degrees (0-359). OklchToSrgb gives the sRGB colour of such a colour.
// Consumers today (Menus/FreehandOwnMenus.cs): Text colour ("ch") and Debug > Colour picker ("lch", which changes nothing: it is there to try the picker). A prop has no way to ask
// for a colour yet: that would be a new item type of the shim that builds such a menu.
// The menu holds it as _colorPicker.

using TMPro;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandSliderWidget;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandNavigation;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandColorPickerWidget
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandColorPickerWidget(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Constants ----
        internal const float ColorDiscR = 0.12f;           // the radius of the hue ring (metres at menu scale 1) and, under < Back, the rows
        internal const float ColorDiscDY = 0.17f;
        internal const float ColorRowDY = 0.37f;
        internal const float ColorResetDY = 0.47f;
        internal const float ColorLineDY = 0.06f;          // "lch": the sRGB colour is this far under the three values
        private const float ColorSquare = 0.52f;          // half the side of the square inside the ring, as a part of the ring's radius (the same number is in the shader)
        private const int ColorSquareC = 160;             // "lch": the chroma at the right edge of the square, in steps of 0.002 (0.32: about the most sRGB can show; the same number is in the shader)
        private const int DragHue = 0;                    // what is dragged (DragSlot): the hue ring, the chroma line, the lightness / chroma square
        private const int DragChroma = 2;
        private const int DragSquare = 4;
        private TextMeshPro[] _hue;

        // ---- State ----
        internal int _debugL = 140;                    // Debug > Colour picker: its colour (not saved, used by nothing)
        internal int _debugC = 63;
        internal int _debugH = 280;
        private float _lastR;                         // what OklchToSrgb last computed (sRGB-encoded, 0-1)
        private float _lastG;
        private float _lastB;
        private int _hexFor = -1;                     // the colour the text below was made for
        private string _hexText = "";

        // Called from InitUISlider.
        internal void InitUIColorPicker()
        {
            _hue = new TextMeshPro[2];
            for (int i = 0; i < 2; i++) _menu.menuHueRoot.GetChild(i).TryGetComponent(out _hue[i]);
        }

        // ---- the consumers ----

        // The colour of the page of the hand, null when it is not a colour page (a menu of ours with a colour, FreehandOwnMenu.Color).
        internal FreehandOwnColor ColorOf(int hand)
        {
            return _menu._own.ColorOf(hand);
        }

        // ---- the colour itself ----

        // The sRGB colour (into _lastR, _lastG, _lastB) of an OKLch colour: lightness 0-1, chroma, hue in degrees. A colour sRGB cannot show keeps its lightness and hue, and its chroma is lowered
        // until it fits (as the shader does).
        private void OklchToSrgb(float l, float c, float hueDegrees)
        {
            float rad = hueDegrees * 0.017453292f;
            float a = c * Mathf.Cos(rad);
            float b = c * Mathf.Sin(rad);
            if (!FreehandMenuRegistry.OklabInGamut(l, a, b))
            {
                float lo = 0f;
                float hi = 1f;
                for (int it = 0; it < 14; it++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (FreehandMenuRegistry.OklabInGamut(l, a * mid, b * mid)) lo = mid; else hi = mid;
                }
                a = a * lo;
                b = b * lo;
            }
            _lastR = FreehandMenuRegistry.LinearToSrgb(FreehandMenuRegistry.OklabToLinear(l, a, b, 0));
            _lastG = FreehandMenuRegistry.LinearToSrgb(FreehandMenuRegistry.OklabToLinear(l, a, b, 1));
            _lastB = FreehandMenuRegistry.LinearToSrgb(FreehandMenuRegistry.OklabToLinear(l, a, b, 2));
        }

        // A number of thousandths as text: 705 = "0.705".
        private static string Thousandths(int m)
        {
            if (m >= 1000) return "1.000";
            if (m < 0) m = 0;
            return "0." + (m < 10 ? "00" : (m < 100 ? "0" : "")) + m;
        }

        // The texts of a colour page: item 1 and item 3 (items 0 and 2 are the ring and the line: no text).
        internal string ColorLabel(FreehandOwnColor col, int i)
        {
            if (col.Mode == 0)
            {
                if (i == 1) return _menu._strings.Percent(col.C() * 100 / 200);
                return "";   // (Reset to defaults is an item of its own: Menus/FreehandOwnMenus.cs)
            }
            int l = col.L();
            int c = col.C();
            int hue = col.H();
            if (i == 1) return "L " + Thousandths(l * 5) + "   C " + Thousandths(c * 2) + "   h " + hue + "°";
            if (i != 3) return "";
            int key = (l * 201 + c) * 360 + hue;
            if (_hexFor != key)
            {
                _hexFor = key;
                OklchToSrgb(l * 0.005f, c * 0.002f, hue);
                _hexText = "#" + FreehandMenuView.Hex2(_lastR) + FreehandMenuView.Hex2(_lastG) + FreehandMenuView.Hex2(_lastB);
            }
            return _hexText;
        }

        // ---- dragging and drawing ----

        // The trigger went down on the picker (slot 0 = the ring's round area, 2 = the chroma line): what is dragged. In the "lch" form the middle of the round area is the square.
        internal int ColorDragPart(int hand, int slot)
        {
            if (slot != 0) return DragChroma;
            FreehandOwnColor col = ColorOf(hand);
            if (col == null || col.Mode == 0 || _menu._hands[hand].AimOk == 0) return DragHue;
            float dx = Mathf.Abs(_menu._hands[hand].AimX - _menu._layout._offsetX[hand * Slots]);
            float dy = Mathf.Abs(_menu._hands[hand].AimY - _menu._layout._offsetY[hand * Slots]);
            float half = ColorDiscR * (ColorSquare + 0.06f);   // (a little room around the square: its edges are the ends of the ranges)
            return dx <= half && dy <= half ? DragSquare : DragHue;
        }

        // The colour page: the picker (see the top of this file), the chroma line of the "ch" form, and the drag that changes the colour.
        internal void ShowColorPage(int hand, float k)
        {
            FreehandOwnColor col = ColorOf(hand);
            int mode = col.Mode;
            float anchorX = _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth];
            float anchorY = _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth];
            float cy = anchorY - ColorDiscDY;
            float ly = anchorY - ColorRowDY;
            float lx0 = anchorX - SliderLen * 0.5f;
            int l = col.L();
            int c = col.C();
            int hue = col.H();
            if (_menu._input[hand].Drag == 1 && _menu._hands[hand].AimOk == 1)
            {
                float dx = _menu._hands[hand].AimX - anchorX;
                float dy = _menu._hands[hand].AimY - cy;
                bool set = false;
                if (_menu._input[hand].DragSlot == DragHue)
                {
                    // the angle of the aim around the centre, wherever the aim went since (not too near the centre, where the angle jumps)
                    if (dx * dx + dy * dy > 0.0004f)
                    {
                        float deg = Mathf.Atan2(dy, dx) * 57.29578f;
                        if (deg < 0f) deg += 360f;
                        hue = Mathf.RoundToInt(deg) % 360;
                        set = true;
                    }
                }
                else if (_menu._input[hand].DragSlot == DragSquare)
                {
                    float half = ColorDiscR * ColorSquare;
                    c = Mathf.RoundToInt(Mathf.Clamp01((dx / half + 1f) * 0.5f) * ColorSquareC);
                    l = Mathf.RoundToInt(Mathf.Clamp01((dy / half + 1f) * 0.5f) * 200f);
                    set = true;
                }
                else
                {
                    float f = _menu._slider.SnapFraction(Mathf.Clamp01((_menu._hands[hand].AimX - lx0) / SliderLen));
                    c = Mathf.RoundToInt(f * 200f);
                    set = true;
                }
                if (set)
                {
                    _menu._input[hand].DragSet = 1;
                    col.Set(l, c, hue);
                }
                if (_menu._input[hand].DragSet == 1 && Time.time >= _menu._input[hand].DragAt)
                {
                    _menu._input[hand].DragAt = Time.time + SliderApplySeconds;
                    col.Commit?.Invoke();
                }
            }
            // the picker: an object of its own, centre on the sphere, as big as the ring
            Vector3 q = _menu._layout.OnSphere(hand, _menu._layout.PosAt(hand, anchorX, cy));
            Quaternion rot = _menu._layout.TextRotation(hand, q);
            TextMeshPro hp = _hue[hand];
            if (!hp.gameObject.activeSelf) hp.gameObject.SetActive(true);
            // Its vertex colour carries the colour and the form (decoded in FreehandMenuHue.shader, which says why it is done this way): red, green and blue are the three base-58 digits
            // of hue + 360 * (chroma + 201 * form), each as the byte 140 + 2 * digit; alpha is the byte 55 + lightness, or 54 for the menu's own lightness.
            int cc = c < 0 ? 0 : (c > 200 ? 200 : c);
            int ch = hue < 0 ? 0 : (hue > 359 ? 359 : hue);
            int n = ch + 360 * (cc + 201 * mode);
            int ab = l < 0 ? 54 : 55 + (l > 200 ? 200 : l);
            hp.color = new Color((140 + 2 * (n % 58)) / 255f, (140 + 2 * ((n / 58) % 58)) / 255f, (140 + 2 * (n / 3364)) / 255f, ab / 255f);
            hp.fontMaterial.SetFloat("_Bright", _menu._settings.BrightFactor());   // the "ch" square shows the colour as the hovered texts are drawn (they are multiplied by the Text brightness too)
            hp.transform.SetPositionAndRotation(q, rot);
            hp.transform.localScale = new Vector3(2f * ColorDiscR * k, 2f * ColorDiscR * k, _menu._hands[hand].Radius);
            GameObject disc = _menu._slider._disc[hand];
            if (mode == 1)
            {
                // no chroma line: the square has the chroma
                _menu._view.ShowCap(CapSlider + hand, false, Vector3.zero, Vector3.zero);
                _menu._view.ShowCap(CapSliderShadow + hand, false, Vector3.zero, Vector3.zero);
                if (disc.activeSelf) disc.SetActive(false);
                return;
            }
            // the chroma line and its disc
            Vector3 pL = _menu._layout.PosAt(hand, lx0, ly);
            Vector3 pR = _menu._layout.PosAt(hand, lx0 + SliderLen, ly);
            _menu._view.ShowCap(CapSlider + hand, true, pL, pR);
            _menu._view.ShowCap(CapSliderShadow + hand, true, pL, pR);
            if (!disc.activeSelf) disc.SetActive(true);
            Quaternion lrot = _menu._layout.TextRotation(hand, (pL + pR) * 0.5f);
            disc.transform.SetPositionAndRotation(Vector3.Lerp(pL, pR, cc / 200f) + (lrot * Vector3.back) * (MenuLift * k), lrot);
            disc.transform.localScale = new Vector3(k, k, k);
        }

        internal void HideHue(int hand)
        {
            if (_hue != null && _hue[hand].gameObject.activeSelf) _hue[hand].gameObject.SetActive(false);
        }
    }
}
