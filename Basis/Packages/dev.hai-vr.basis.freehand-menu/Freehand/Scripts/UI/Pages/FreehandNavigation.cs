// Navigation: the stack of pages of each hand (main menu, sub-menus, their validity), opening a page, going back, and the animations that go with it: the title moving in and out,
// the hover animation and its easing.
// The menu holds it as _nav.

using HVR.Vixxy;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandFavouritesRows;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandNavigation
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandNavigation(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Page kinds ----
        internal const int MaxDepth = 8;                    // page stack: 0 main, 1 the props, 2 a prop, 3-7 nested sub-menus of the prop
        internal const int KindMain = 0;                    // the main menu, the root of the page stack (drawn from FreehandOwnMenus.Main, a menu of ours)
        internal const int KindProps = 1;                   // the list of the registered props
        internal const int KindProp = 2;                    // a prop's sub-menu (page argument: its registry slot)
        internal const int KindAvatar = 5;                  // "Avatar": the Vixxy menu items of the local avatar
        internal const int KindChoice = 6;                  // the values of one Avatar item that has three or more (page argument: its row)
        internal const int KindSlider = 8;                  // a slider of Avatar: < Back, the percentage, and a horizontal line with a disc (page argument: its row)
        internal const int KindFavourites = 13;              // "Favourites": the ON / OFF setting favourites of Basis
        internal const int KindPropSlider = 29;             // the slider of a prop's item (page argument: the registry place of its menu; page key: FreehandBookmarkBar.PropSliderKey)
        internal const int KindFolder = 30;                 // a folder of the avatar: a menu item with no control (page argument: its index in _avAll; page key: its identifier)
        internal const int KindGroup = 12;                  // a group of the Avatar page: its items (page argument: the group's place, checked against its identifier in _pageArgSeq)
        internal const int KindOwn = 31;                    // one of the menu's own menus built through the private API (Menus/FreehandOwnMenus.cs: Options, Appearance, Debug, Language...; page argument: its registry place)
        internal const int Kinds = 32;                      // (the page kinds are numbered below this; the numbers of the pages that became KindOwn are free)

        // ---- Animation timings and scales ----
        internal const float TitleScale = 1.5f;             // the title of a sub-menu is drawn this much bigger than the items (animated from 1 on entering, back to 1 on leaving)
        internal const float EnterSeconds = 0.075f;         // entering a sub-menu: its name moves from its item to the title
        internal const float OutSeconds = 0.05f;            // leaving it: the title moves back to the item
        internal const float HoverAnimSeconds = 0.1f;
        internal const float HoverScale = 1.2f;
        internal const float FlashScale = 1.7f;
        internal const float MenuAfterSeconds = 0.15f;      // the menu closes this long after an item was activated by releasing the thumbstick
        internal const float PulseSeconds = 0.25f;
        internal const float MenuLift = 0.01f;

        // ---- The page stack (per hand) ----
        internal int[] _kind;                       // hand * MaxDepth + depth: page kind
        // The pages that show one of our own menus (Menus/FreehandOwnMenus.cs): KindOwn, and the main menu, which is the root of the page stack (its menu: FreehandOwnMenus.Main).
        internal static bool IsOwnKind(int kind)
        {
            return kind == KindOwn || kind == KindMain;
        }

        // The slider pages made by hand (of an Avatar item or a setting favourite, of a prop's item); IsSliderPage also counts the slider pages of ours (Appearance).
        private static bool IsSliderKind(int kind)
        {
            return kind == KindSlider || kind == KindPropSlider;
        }

        // The page of the hand is a slider: item 0 is its value, item 1 the line and its disc (UI/Widgets/FreehandSliderWidget.cs).
        internal bool IsSliderPage(int hand)
        {
            return IsSliderKind(PageKind(hand)) || _menu._own.SliderOf(hand) != null;
        }

        // The page of the hand is a colour picker (UI/Widgets/FreehandColorPickerWidget.cs).
        internal bool IsColorPage(int hand)
        {
            return _menu._own.ColorOf(hand) != null;
        }

        // Pages of a prop: their page argument is the registry place of the prop's menu.
        internal static bool IsPropKind(int kind)
        {
            return kind == KindProp || kind == KindPropSlider;
        }

        internal string CurrentPageKey(int hand)
        {
            return _pageKey[hand * MaxDepth + _menu._hands[hand].Depth];
        }

        internal int[] _pageArg;                    // hand * MaxDepth + depth: the registry slot of a KindProp page, the place of the group of a KindGroup page, the index in _avAll of the item of a KindSlider / KindChoice page, -1 for the other sub-menus
        internal string[] _pageKey;                 // the identifier of the item of a KindSlider / KindChoice page (the index above is found again by it when the items move), "" otherwise
        private int[] _pageArgSeq;                 // the registration number of that prop (detects a registry slot that was reused)
        internal float[] _backX;                    // where the page was opened from (its < Back), metres at scale 1 from the start
        internal float[] _backY;

        // ---- Animation state ----
        internal float[] _anim01;                   // hover animation, hand * Slots + slot
        internal float[] _pulseT;                   // when the item was activated by the trigger, hand * Slots + slot

        // Called from Start.
        internal void InitNavigation()
        {
            _kind = new int[2 * MaxDepth];
            _pageArg = new int[2 * MaxDepth];
            _pageArgSeq = new int[2 * MaxDepth];
            _pageKey = new string[2 * MaxDepth];
            for (int i = 0; i < 2 * MaxDepth; i++) _pageKey[i] = "";
            _backX = new float[2 * MaxDepth];
            _backY = new float[2 * MaxDepth];
            _anim01 = new float[2 * Slots];
            _pulseT = new float[2 * Slots];
            for (int i = 0; i < 2 * Slots; i++) _pulseT[i] = -100f;
        }

        // ---- the page stack ----

        internal int PageKind(int hand)
        {
            return _kind[hand * MaxDepth + _menu._hands[hand].Depth];
        }

        internal int PageArg(int hand)
        {
            return _pageArg[hand * MaxDepth + _menu._hands[hand].Depth];
        }

        // Whether the page of this hand is still valid (a prop page needs its prop, the list needs at least one prop, an Avatar value page needs its item).
        internal bool PageValid(int hand)
        {
            int d = _menu._hands[hand].Depth;
            int kind = _kind[hand * MaxDepth + d];
            if (kind == KindProps) return _menu._registry.OrderCount > 0;
            if (kind == KindSlider || kind == KindChoice)
            {
                int fv = _menu._favs.FavPageIndex(hand);
                if (fv >= 0) return kind == KindSlider ? _menu._favs._favKind[fv] == FavSlider : (_menu._favs._favKind[fv] == FavChoice && _menu._favs._favOptionCount[fv] >= 3);
                HVRVixxyMenuItem item = _menu._avatarRows.PageItem(hand);
                if (item == null || !FreehandVixxy.HasControl(item)) return false;
                return kind == KindSlider ? FreehandVixxy.IsSlider(item) : FreehandVixxy.ChoiceCount(item) >= 3;
            }
            if (kind == KindFolder) return FreehandVixxy.IsFolder(_menu._avatarRows.PageItem(hand));
            if (kind == KindGroup)
            {
                int group = _pageArg[hand * MaxDepth + d];
                if (_menu._org._avByHierarchy && group >= 0 && group < MaxGroups && _menu._org._groupColl[group] == CollAvatar) return false;
                return group >= 0 && group < MaxGroups && _menu._org._groupUsed[group] == 1 && _menu._org._groupId[group] == _pageArgSeq[hand * MaxDepth + d];
            }
            if (kind == KindPropSlider)
            {
                int propIndex = _pageArg[hand * MaxDepth + d];
                int at = _menu._bookmarkBar.FindPropSlider(_pageKey[hand * MaxDepth + d]);
                return at >= 0 && at / FreehandMenuRegistry.MaxItems == propIndex && _menu._registry.Seq[propIndex] == _pageArgSeq[hand * MaxDepth + d];
            }
            if (kind == KindProp)
            {
                int propIndex = _pageArg[hand * MaxDepth + d];
                return propIndex >= 0 && _menu._registry.Prop[propIndex] != null && _menu._registry.Seq[propIndex] == _pageArgSeq[hand * MaxDepth + d];
            }
            return true;
        }

        // Opens a page from the item in `slot`: its < Back goes where that item is.
        internal void OpenPage(int hand, int kind, int arg, int slot)
        {
            OpenPageAt(hand, kind, arg, _menu._layout._offsetX[hand * Slots + slot], _menu._layout._offsetY[hand * Slots + slot]);
        }

        internal void OpenPageAt(int hand, int kind, int arg, float anchorX, float anchorY)
        {
            PushPage(hand, kind, arg, "", anchorX, anchorY);
        }

        // Opens the page of one Avatar item (a slider, or the values of a choice) from the item in `slot`: avatarIndex = its index in _avAll, key = its identifier.
        internal void OpenItemPage(int hand, int kind, int avatarIndex, string key, int slot)
        {
            PushPage(hand, kind, avatarIndex, key, _menu._layout._offsetX[hand * Slots + slot], _menu._layout._offsetY[hand * Slots + slot]);
        }

        internal void PushPage(int hand, int kind, int arg, string key, float anchorX, float anchorY)
        {
            int d = _menu._hands[hand].Depth + 1;
            if (d >= MaxDepth) return;
            if ((IsPropKind(kind) || kind == KindOwn) && arg < 0) return;   // a prop page needs its prop, one of our own menus its place
            int at = hand * MaxDepth + d;
            _kind[at] = kind;
            _pageArg[at] = arg;
            _pageKey[at] = key;
            _pageArgSeq[at] = 0;
            if (arg >= 0 && IsPropKind(kind)) _pageArgSeq[at] = _menu._registry.Seq[arg];
            else if (arg >= 0 && kind == KindGroup) _pageArgSeq[at] = _menu._org._groupId[arg];
            _backX[at] = anchorX;
            _backY[at] = anchorY;
            _menu._hands[hand].Depth = d;
            NewPage(hand);
            // the title of the new page moves in from the item that opened it: from where that item was seen, also when Keep menus centred has moved the layout since
            bool drawn = _menu._hands[hand].Drawn == 1;
            _menu._hands[hand].EnterFx = anchorX + (drawn ? _menu._hands[hand].ShownShiftX - _menu._centering.StartShiftX(hand) : 0f);
            _menu._hands[hand].EnterFy = anchorY + (drawn ? _menu._hands[hand].ShownShiftY - _menu._centering.StartShiftY(hand) : 0f);
            _menu._hands[hand].EnterAt = Time.time;
            _menu._hands[hand].AnchorHold = 1;        // and no line to the prop until the aim has left the title
            _menu._hands[hand].OutAt = -100f;
        }

        internal void GoBack(int hand)
        {
            string pk = _menu._bookmarkBar.PageKey(hand);
            _menu._hands[hand].EnterAt = -100f;
            bool leaving = _menu._hands[hand].Depth > 0 && PageKind(hand) != KindMain && pk.Length > 0;
            float shiftX = 0f, shiftY = 0f;
            if (leaving)
            {
                // the title of the page we leave moves back to the item that opened it (where this page's < Back is)
                int at = hand * MaxDepth + _menu._hands[hand].Depth;
                _menu._hands[hand].OutText = _menu._bookmarkBar.BookmarkName(pk);
                _menu._hands[hand].OutLang = _menu._bookmarkBar.BookmarkLang(pk);
                _menu._hands[hand].OutFx = _menu._layout._offsetX[hand * Slots + SlotTitle];
                _menu._hands[hand].OutFy = _menu._layout._offsetY[hand * Slots + SlotTitle];
                _menu._hands[hand].OutTx = _backX[at];
                _menu._hands[hand].OutTy = _backY[at];
                _menu._hands[hand].OutAt = Time.time;
                shiftX = _menu._centering.StartShiftX(hand);
                shiftY = _menu._centering.StartShiftY(hand);
            }
            else _menu._hands[hand].OutAt = -100f;
            if (_menu._hands[hand].Depth > 0) _menu._hands[hand].Depth--;
            NewPage(hand);
            if (leaving)
            {
                // it starts from where it was seen, also when Keep menus centred has just moved the layout
                _menu._hands[hand].OutFx += shiftX - _menu._centering.StartShiftX(hand);
                _menu._hands[hand].OutFy += shiftY - _menu._centering.StartShiftY(hand);
            }
            _menu._hands[hand].GlowSeconds = OutSeconds;   // the background goes back as fast as the title does
        }

        internal void NewPage(int hand)
        {
            // edit mode lives in the Avatar page, the Favourites page and their groups: it turns itself OFF when the player leaves them (or goes from one of the two to the other)
            if (_menu._org._avEdit == 1)
            {
                int pk = PageKind(hand);
                if ((pk != KindAvatar && pk != KindGroup && pk != KindFolder && pk != KindFavourites) || _menu._org.PageColl(hand) != _menu._org._editColl) _menu._org._avEdit = 0;
            }
            _menu._hands[hand].NetDirty = 1;
            if (_menu._settings._resetHand == hand) _menu._settings._resetHand = -1;   // "Are you sure?" is gone once the page changes
            _menu._favs.FavDisarm(hand);
            _menu._stick.StickRearm(hand);
            _menu._slider.EndDrag(hand);
            _menu._hands[hand].Hover = -1;
            _menu._hands[hand].Flash = -1;
            _menu._hands[hand].CloseAt = -1f;
            _menu._hands[hand].PageVerSeen = IsPropKind(PageKind(hand)) ? _menu._registry.Version[PageArg(hand)] : 0;
            if (PageKind(hand) == KindFavourites) _menu._favs.ReadFavourites(true);
            _menu._avatarRows.RefreshRows(hand);   // the rows of an Avatar or group page, before the layout
            _menu._layout.Layout(hand);
            _menu._centering.RecenterPage(hand, false);   // (needs the places of the items: the centre of mass of the page is what is kept at the origin)
            for (int i = 0; i < Slots; i++) _anim01[hand * Slots + i] = 0f;
            if (_menu._hands[hand].Drawn == 1)
            {
                // the faint background moves from where it is to the centre of the new page
                _menu._hands[hand].GlowFromU = _menu._hands[hand].GlowU;
                _menu._hands[hand].GlowFromV = _menu._hands[hand].GlowV;
                _menu._hands[hand].GlowAt = Time.time;
                _menu._hands[hand].GlowSeconds = EnterSeconds;
            }
        }

        // ---- animations and easing ----

        internal float Smoothstep(float u)
        {
            return u * u * (3f - 2f * u);
        }

        internal float EaseOutCubic(float x)
        {
            return 1f - (1f - x) * (1f - x) * (1f - x);
        }

        // The colour of an activated item (trigger pulse, thumbstick release flash, the row an Avatar edit drag would group into): a vivid version of the colour the item
        // already uses. Same hue (OKLch), lightness raised to at least FlashMinL, and the most chroma sRGB allows there. A grey / white colour has no hue: it only gets brighter.
        private const float FlashMinL = 0.78f;
        private Color _flashIn = new Color(-1f, -1f, -1f, -1f);   // the last colour asked for and its answer (asked for every item, every frame)
        private Color _flashOut;

        internal Color FlashHighlight(Color baseCol)
        {
            if (baseCol == _flashIn) return _flashOut;
            float lr = SrgbToLinear(baseCol.r), lg = SrgbToLinear(baseCol.g), lb = SrgbToLinear(baseCol.b);
            float l = Mathf.Pow(Mathf.Max(0f, 0.4122214708f * lr + 0.5363325363f * lg + 0.0514459929f * lb), 1f / 3f);
            float m = Mathf.Pow(Mathf.Max(0f, 0.2119034982f * lr + 0.6806995451f * lg + 0.1073969566f * lb), 1f / 3f);
            float s = Mathf.Pow(Mathf.Max(0f, 0.0883024619f * lr + 0.2817188376f * lg + 0.6299787005f * lb), 1f / 3f);
            float L = 0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s;
            float a = 1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s;
            float b = 0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s;
            float c = Mathf.Sqrt(a * a + b * b);
            Color outCol;
            if (c < 0.02f) outCol = Color.Lerp(baseCol, Color.white, 0.6f);   // no hue to intensify
            else
            {
                float vl = Mathf.Max(L, FlashMinL);
                float ua = a / c, ub = b / c;
                float lo = 0f, hi = 0.4f;
                for (int it = 0; it < 14; it++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (FreehandMenuRegistry.OklabInGamut(vl, ua * mid, ub * mid)) lo = mid; else hi = mid;
                }
                float ca = Mathf.Max(lo, c);   // never less vivid than the colour it comes from
                if (!FreehandMenuRegistry.OklabInGamut(vl, ua * ca, ub * ca)) ca = lo;
                outCol = new Color(FreehandMenuRegistry.LinearToSrgb(FreehandMenuRegistry.OklabToLinear(vl, ua * ca, ub * ca, 0)), FreehandMenuRegistry.LinearToSrgb(FreehandMenuRegistry.OklabToLinear(vl, ua * ca, ub * ca, 1)), FreehandMenuRegistry.LinearToSrgb(FreehandMenuRegistry.OklabToLinear(vl, ua * ca, ub * ca, 2)), 1f);
            }
            _flashIn = baseCol;
            _flashOut = outCol;
            return outCol;
        }

        // sRGB-encoded to linear (the inverse of LinearToSrgb).
        internal static float SrgbToLinear(float v)
        {
            v = Mathf.Clamp01(v);
            return v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        }

        // The hover animation of one slot (anim: _anim01 for the local menus, _ghosts.Anim for the other players'): it goes towards 1 while the aim is on it and back to 0 otherwise,
        // and is returned eased (smoothstep).
        internal float HoverEase(float[] anim, int i, bool hovered)
        {
            float a = anim[i];
            if (hovered) a = Mathf.Min(1f, a + Time.deltaTime / HoverAnimSeconds);
            else a = Mathf.Max(0f, a - Time.deltaTime / HoverAnimSeconds);
            anim[i] = a;
            return Smoothstep(a);
        }

        // The title of the sub-menu that was just entered moves from the item that opened it to its place: 0-1 (eased) while it moves, -1 when there is no animation.
        internal float TitleEnterProgress(int hand)
        {
            float d = Time.time - _menu._hands[hand].EnterAt;
            if (d >= 0f && d < EnterSeconds) return Smoothstep(d / EnterSeconds);
            return -1f;
        }

        // The title of the sub-menu that was just left moves back to its item: 0-1 (eased).
        internal float TitleOutProgress(int hand)
        {
            return Smoothstep(Mathf.Clamp01((Time.time - _menu._hands[hand].OutAt) / OutSeconds));
        }

        internal void ResetTitleAnimation(int hand)
        {
            _menu._hands[hand].EnterAt = -100f;
            _menu._hands[hand].OutAt = -100f;
        }
    }
}
