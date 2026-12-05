// Text background opacity (Options > Appearance): a rounded black rectangle behind each text, and Text shadow (the strength of the font materials' shadow).
// A rectangle is a text object of its own (a pool, MenuRects) of 24 dots which FreehandMenuRect*.shader turns into a rounded rectangle bent onto the menu's sphere: its size is the object's
// scale (width, height, sphere radius), its opacity and corner radius are in its colour. The size comes from the texts themselves (TextMeshPro's preferred width / height), so a label and its
// value, or a label and its caption, or a description's lines, share ONE rectangle. Knocked-out bookmarks have none.
// The negative-image style of the current bookmark (the bookmark of the page the player is on, in the bookmarks bar): its label is knocked out of a sharp-cornered rectangle of the text colour.
// Two objects do it, both with the stencil buffer (bit 128): the TEXT of the label, whose face is invisible and whose glyph writes the stencil (FreehandMenuKnock.shader; the shadow of the font
// material still shows inside the letters), and the PLATE, drawn where the stencil was not written (FreehandMenuPlateRect.shader). The plate is made like the rectangles above (a text of 24 dots
// that the shader turns into a strip of cells), so it is bent onto the menu's sphere exactly like the label; it is as big as the label plus the same padding, and centred on it.
// The menu holds it as _plates.

using UnityEngine;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandPlates
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandPlates(FreehandMenuCore menu)
        {
            _menu = menu;
        }



        internal const float RectPad = 0.024f;    // padding left and right of a rectangle (text units: 0.6 em)
        internal const float RectPadV = 0.006f;   // and above and below

        // Local menu: the rectangle's centre is `flat` (a place in the plane of the item, like the texts' places).
        internal void RectLocal(int hand, int slot, Vector3 flat, float width, float height, float scale, float lift)
        {
            Vector3 q = _menu._layout.OnSphere(hand, flat);
            _menu._view.PlaceRect(hand, slot, q, _menu._layout.TextRotation(hand, q), width, height, scale, lift, _menu._hands[hand].Radius, _menu._settings._options.Background / 100f);
        }

        // Another player's menu.
        internal void RectGhost(int ghost, int slot, Vector3 flat, Quaternion rot, float width, float height, float scale, float lift)
        {
            Vector3 q = _menu._ghostView.GhostOnSphere(ghost, flat);
            Quaternion r = _menu._layout.FacingRotation(_menu._ghostView._ghosts.State[ghost].Start + _menu._ghostView._ghosts.State[ghost].Normal * _menu._ghostView._ghosts.State[ghost].Radius, _menu._ghostView._ghosts.State[ghost].Normal, q, rot * Vector3.up);
            _menu._view.PlaceRect(2 + ghost, slot, q, r, width, height, scale, lift, _menu._ghostView._ghosts.State[ghost].Radius, _menu._settings._options.Background / 100f);
        }

        // ---- Text shadow ----

        private int ShadowStep()
        {
            return Mathf.RoundToInt(_menu._settings._options.Shadow * 20f / 100f);
        }

        // The shadow of every menu text takes the material of the chosen strength (21 steps of 5%, set on the material when the option changes; the bookmark that is knocked out keeps its own).
        internal void CheckShadow()
        {
            if (_menu._view == null) return;
            int st = ShadowStep();
            _menu._view.ApplyShadow(st);
            if (_menu._ghostView._setMat != null)
            {
                if (!_menu._ghostView._shadowMade)
                {
                    _menu._ghostView._shadowMade = true;   // the other players' texts take the shadow material (made from the depth-tested one of each font set) the first time
                    for (int s = 0; s < Sets; s++) _menu._ghostView._setMat[s] = _menu._view.GhostShadowMaterial(s, _menu._ghostView._setMat[s]);
                    for (int i = 0, iEnd = _menu._ghostView._ghostText.Length; i < iEnd; i++)
                    {
                        if (_menu._ghostView._ghostTextSet[i] < 0 || _gknock[i] == 1 || _menu._ghostView._ghostText[i] == null) continue;
                        _menu._ghostView._ghostText[i].fontSharedMaterial = _menu._ghostView._setMat[_menu._ghostView._ghostTextSet[i]];
                    }
                }
            }
        }

        internal byte[] _gknock;                  // per ghost text: 1 while it has the knock material (allocated with the ghost texts)
        internal byte _ghostKnock;                // set by the ghost drawing before PlaceGhostText: the text about to be placed is knocked out
        internal Vector3 _gpPos;                  // the place PlaceGhostText gave the text it placed
        internal Quaternion _gpRot;

        // Whether the bookmark in this slot is the page the player is on (and the bookmarks bar is shown). The drawing (knock material, plates) is in FreehandMenuView.
        internal bool IsCurrentBookmarkSlot(int hand, int slot)
        {
            if (!_menu._bookmarkBar.IsBookmarkSlot(slot) || _menu._settings._options.LockBookmarks == 2) return false;
            int e = _menu._bookmarkBar.BookmarkAt(slot - SlotBookmark0);
            return e >= 0 && _menu._bookmarkBar._bookmarks.Keys[e] == _menu._bookmarkBar.PageKey(hand);
        }
    }
}
