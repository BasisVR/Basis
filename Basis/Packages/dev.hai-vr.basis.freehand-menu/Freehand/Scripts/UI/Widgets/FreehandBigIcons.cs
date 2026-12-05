// Large icons: menu items of a root that are a picture and nothing else (FreehandItem.CustomIcon).
//
// The item is a square, centred on its place, three times as high as the icons of the icon font, with no text. NAME is never shown: it is the identifier the menu asks the picture by.
// The first time a large icon has to be drawn the menu asks the owner's shim for the picture by name (PushIconRequest, raised to the owner's OnIconRequested by PumpEvents), once per name for as long as the root stays
// registered; the requests to one root are IconAskGap apart, so the pictures of a page come one after the other, and the request is repeated every IconAskAgain seconds while the item is shown and
// the picture is not there. The owner answers with a Texture (BasisFreehandMenuShim.SetIconTexture); the menu keeps it (FreehandSharedTexture) and uses it while the item is on screen.
// Until the picture is there the item shows a stand-in glyph of the same size, which also is what the other players see in their copy of the menu (pictures are not sent over the network).
// The menu holds it as _bigIcons.

using UnityEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandBigIcons
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandBigIcons(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Constants ----
        internal const string BigIconText = "<size=300%><voffset=-0.14em></voffset></size>";   // the stand-in: the "image" glyph, three times the size
        internal const float BigIconSide = 0.15f;           // the width a large icon takes in a layout (as TextWidth counts: three ems, see EmWidth)
        private const float BigIconWorld = 0.12f;          // the side of the square at text scale 1: three ems of the menu's font (font size 0.4 = 0.04 per em)
        private const float IconAskGap = 0.02f;            // a prop is asked for one picture at a time, this far apart (50 a second)
        private const float IconAskAgain = 2f;             // a picture that is still not there this long after it was asked for is asked for again (while its item is shown)
        internal const int IconQuads = 16;                  // squares per hand (a page has at most MaxItems items)

        // ---- State ----
        private int _icCap;                        // places for pictures (the arrays below): no limit, they grow when all are taken (GrowIcons)
        private int[] _icOwner;                    // per picture: the root of the prop it belongs to, -1 = the place is free
        private string[] _icName;
        internal byte[] _icState;                   // 1 asked for, 2 there, 3 could not be made, 4 wanted but not asked for yet (its turn comes, see IconAskGap)
        private float[] _icNextAsk;                // per prop (root): the earliest time of the next request to it
        private float[] _icAskAt;                  // when the prop was last asked for it
        private Texture[] _icTex;                  // the picture on screen: the copy of the shared texture
        private FreehandSharedTexture[] _icShared; // the texture the owner gave with SetIconTexture
        private float[] _icUsedAt;                 // when a square last showed it (a copy of a shared texture is released when it has not been for a while)
        private float _icReleaseAt;
        private int[] _icStamp;                    // changes every time the picture changes (a square knows which one it shows)
        private int _icNext = 1;
        private GameObject[] _iconQuad;            // the squares
        private MeshRenderer[] _iconQuadRenderer;
        private int[] _iqStamp;                    // the stamp of the picture the square's material has (0 none)
        internal int[] _iqUsed;                     // per hand: squares used this frame

        // Called from Start.
        internal void InitBigIcons()
        {
            GrowIcons(32);
            _icNextAsk = new float[MaxProps];
            _iconQuad = new GameObject[2 * IconQuads];
            _iconQuadRenderer = new MeshRenderer[2 * IconQuads];
            _iqStamp = new int[2 * IconQuads];
            _iqUsed = new int[2];
            for (int i = 0; i < 2 * IconQuads; i++)
            {
                _iconQuad[i] = _menu.menuIconRoot.GetChild(i).gameObject;
                _iconQuad[i].TryGetComponent(out _iconQuadRenderer[i]);
            }
        }

        // Makes room for `cap` pictures (more than now): the arrays are made again, what they held is kept.
        private void GrowIcons(int cap)
        {
            int[] owner = new int[cap];
            string[] name = new string[cap];
            byte[] state = new byte[cap];
            float[] askAt = new float[cap];
            Texture[] tex = new Texture[cap];
            FreehandSharedTexture[] shared = new FreehandSharedTexture[cap];
            float[] usedAt = new float[cap];
            int[] stamp = new int[cap];
            for (int i = 0; i < cap; i++)
            {
                if (i < _icCap)
                {
                    owner[i] = _icOwner[i]; name[i] = _icName[i]; state[i] = _icState[i]; askAt[i] = _icAskAt[i]; tex[i] = _icTex[i]; shared[i] = _icShared[i]; usedAt[i] = _icUsedAt[i]; stamp[i] = _icStamp[i];
                }
                else { owner[i] = -1; name[i] = ""; }
            }
            _icOwner = owner; _icName = name; _icState = state; _icAskAt = askAt; _icTex = tex; _icShared = shared; _icUsedAt = usedAt; _icStamp = stamp;
            _icCap = cap;
        }

        internal int FindIcon(int owner, string name)
        {
            for (int i = 0; i < _icCap; i++)
            {
                if (_icOwner[i] == owner && _icName[i] == name) return i;
            }
            return -1;
        }

        // A free place for a picture (there always is one: when all are taken, more are made).
        internal int NewIcon(int owner, string name)
        {
            int at = -1;
            for (int i = 0; i < _icCap; i++)
            {
                if (_icOwner[i] < 0) { at = i; break; }
            }
            if (at < 0)
            {
                at = _icCap;
                GrowIcons(_icCap * 2);
            }
            _icOwner[at] = owner;
            _icName[at] = name;
            _icState[at] = 1;
            _icAskAt[at] = Time.time;
            return at;
        }

        // The prop is gone: its pictures too (it is asked again if it comes back).
        internal void FreeIcons(int owner)
        {
            if (_icOwner == null) return;
            for (int i = 0; i < _icCap; i++)
            {
                if (_icOwner[i] != owner) continue;
                _icOwner[i] = -1;
                _icName[i] = "";
                _icState[i] = 0;
                _icStamp[i] = 0;
                DropPicture(i);
                _icShared[i] = null;
            }
        }

        // Lets go of what picture i shows (the texture belongs to the prop: it is never destroyed here).
        internal void DropPicture(int i)
        {
            _icTex[i] = null;
        }

        // The owner gave a texture for NAME. The copy used for drawing is taken when an item shows it (ShowBigIcon).
        internal void OnIconTexture(int owner, string name, FreehandSharedTexture shared)
        {
            if (shared == null || name.Length == 0) return;
            int icon = FindIcon(owner, name);
            if (icon < 0) icon = NewIcon(owner, name);
            DropPicture(icon);
            _icShared[icon] = shared;
            _icState[icon] = 2;
            _icStamp[icon] = _icNext++;
        }

        // Every half second: the copies of shared textures that no square has shown for a second are given back.
        private void ReleaseIdleIcons(float age)
        {
            if (_icShared == null) return;
            for (int i = 0; i < _icCap; i++)
            {
                if (_icShared[i] == null || _icTex[i] == null || Time.time - _icUsedAt[i] < age) continue;
                _icTex[i] = null;
            }
        }

        internal void PumpIcons()
        {
            if (Time.time < _icReleaseAt) return;
            _icReleaseAt = Time.time + 0.5f;
            ReleaseIdleIcons(1f);
        }

        // Draws the large icon of the item at `slot` of the open prop page (same place, turn and size rules as its stand-in text). Asks the prop for the picture the first time.
        // Returns false while there is no picture to show (the stand-in text is drawn then).
        internal bool ShowBigIcon(int hand, int slot, float scale, Vector3 pos, Quaternion rot, float lift)
        {
            if (_menu._nav.PageKind(hand) != KindProp) return false;
            int propIndex = _menu._nav.PageArg(hand);
            if (_menu._registry.Prop[propIndex] == null) return false;
            string name = _menu._registry.BigIcon[propIndex * MaxItems + _menu._menus.RealItem(hand, slot)];
            if (name.Length == 0) return false;
            int owner = _menu._registry.Owner[propIndex];
            int icon = FindIcon(owner, name);
            if (icon < 0)
            {
                icon = NewIcon(owner, name);
                _icState[icon] = 4;   // wanted: asked for below, when it is the turn of this one
            }
            // Asking: the first time, and again when the picture is still not (all) there IconAskAgain seconds after it was asked for (an answer can be lost). A root gets one request every IconAskGap seconds, so the pictures of a page
            // arrive one after the other.
            if ((_icState[icon] == 4 || (_icState[icon] == 1 && Time.time - _icAskAt[icon] >= IconAskAgain)) && Time.time >= _icNextAsk[owner])
            {
                _icNextAsk[owner] = Time.time + IconAskGap;
                _icState[icon] = 1;
                _icAskAt[icon] = Time.time;
                _menu._registry.Prop[owner].PushIconRequest(name);
            }
            if (_icState[icon] == 2 && _icShared[icon] != null)
            {
                if (!_icShared[icon].IsValid)
                {
                    _icTex[icon] = null;
                    _icShared[icon] = null;   // the prop's texture is gone: it is asked for again
                    _icState[icon] = 4;
                    return false;
                }
                _icUsedAt[icon] = Time.time;
                if (_icTex[icon] == null)
                {
                    _icTex[icon] = _icShared[icon].Texture;   // (not null: IsValid was checked above)
                    _icStamp[icon] = _icNext++;
                }
            }
            if (_icState[icon] != 2 || _iqUsed[hand] >= IconQuads) return false;
            int q = hand * IconQuads + _iqUsed[hand];
            _iqUsed[hand]++;
            if (_iqStamp[q] != _icStamp[icon])
            {
                _iqStamp[q] = _icStamp[icon];
                _iconQuadRenderer[q].material.SetTexture("_MainTex", _icTex[icon]);
            }
            GameObject g = _iconQuad[q];
            if (!g.activeSelf) g.SetActive(true);
            float side = BigIconWorld * scale;
            g.transform.SetPositionAndRotation(pos + (rot * Vector3.back) * lift, rot);
            g.transform.localScale = new Vector3(side, side, side);
            return true;
        }

        // Hides the squares of a hand from number `from` on (the ones no item used this frame; 0 = all of them).
        internal void HideBigIcons(int hand, int from)
        {
            if (_iconQuad == null) return;
            for (int n = from; n < IconQuads; n++)
            {
                GameObject g = _iconQuad[hand * IconQuads + n];
                if (g.activeSelf) g.SetActive(false);
            }
        }
    }
}
