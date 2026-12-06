// Layout: where the menu opens, and the dynamic layout of every page (vertical, settings, horizontal, radial, cardinal, "updown" ring), the positions of the items on the virtual
// sphere, and the estimated width of texts.
// The menu holds it as _layout.

using UnityEngine;
using static HVR.Freehand.Internal.FreehandBigIcons;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandColorPickerWidget;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSliderWidget;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandSettings;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandLayoutEngine
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandLayoutEngine(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Layout kinds ----
        internal const int LayVertical = 0;
        internal const int LaySettings = 1;
        internal const int LayHorizontal = 2;
        internal const int LayRadial = 3;
        internal const int LayCardinal = 4;
        internal const int LaySides = 6;                    // "Center and sides": < Back in the middle, a Top row above, a Bottom row below, a Left column (right-aligned texts) and a Right column (left-aligned texts)
        internal const int LayUpDown = 5;                   // "Non-balanced Up-to-Down Radial": an Up row, a Down row, a Left column and a Right column

        // ---- Distances and scales of the menu ----
        private const float MenuDistance = 0.15f;          // metres at avatar scale 1, from where the menu opened
        private const float MenuMinEyeDistance = 0.35f;    // the menu never opens closer than this to the eyes
        private const float VrMenuScale = 0.5f;            // the menu is half size in VR
        // Everything on the menu (texts, spacing, hover areas) is drawn at a fraction of the full size, chosen in Options (Text size): 25% = 0.5 (the size before the option existed),
        // 100% = 1.0 (twice that), 50% = 0.667 (the default), 75% = 0.833. The virtual sphere keeps its size.
        private const float SphereRadius = 1.5f;           // the items lie on the inside of a virtual sphere of this radius (times the menu scale)
        internal const float SubScale = 0.6f;               // every text of the menu is drawn at this fraction of the menu scale

        // ---- Spacing ----
        private const float RowFirst = 0.06f;              // first row under < Back (metres at menu scale 1)
        internal const float RowStep = 0.055f;
        private const float CrumbRise = 0.035f;            // the breadcrumb line is this far above the title line
        private const float ColGap = 0.03f;                // horizontal layout: space between two items
        internal const float EmWidth = 0.05f;               // estimated width of one em of menu text
        private const float RadialMin = 0.12f;
        private const float SliderPct = 0.12f;             // slider page: the percentage is this far right of < Back
        internal const float BarStartY = 0.29f;                  // height of the bookmarks bar (metres at menu scale 1, from where the menu opened)

        // ---- Where each slot is (where the menu is: FreehandHandState) ----
        internal float[] _offsetX;                       // hand * Slots + slot: flat offset from the start (right, up), metres at scale 1
        internal float[] _offsetY;
        internal Vector3[] _pos;                         // hand * Slots + slot: on the sphere

        // Called from Start.
        internal void InitLayout()
        {
            _offsetX = new float[2 * Slots];
            _areaLeft = new float[2 * MaxRows];
            _areaRight = new float[2 * MaxRows];
            _columns = new int[2];
            _offsetY = new float[2 * Slots];
            _pos = new Vector3[2 * Slots];
        }

        // ---- Which layout a page uses ----

        // The layout of the current page's items.
        internal int PageLayout(int hand)
        {
            return _menu._router._pages[_menu._nav.PageKind(hand)].Layout(hand);   // UI/Pages/FreehandPage.cs
        }

        // The Up position hint of a Vertical or Settings layout (a prop's, or one of our own menus: Language): the column of items goes up from < Back, the title and the star are on top of it.
        internal bool Above(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            return (kind == KindProp || kind == KindOwn) && _menu._registry.Above[_menu._nav.PageArg(hand)] == 1 && (PageLayout(hand) == LayVertical || PageLayout(hand) == LaySettings);
        }

        // ---- Desktop: the same size on the screen at every field of view ----

        // Basis' default "field of view" (BasisSettingsDefaults.FieldOfView, vertical degrees), baked in: the desktop sizes of the menu are what they look like at this value.
        internal const float ReferenceFieldOfView = 75f;

        // How much larger than at the reference the desktop menu is made, so that it covers the same part of the screen. Its distance from the camera does not change.
        internal static float DesktopFovScale(float fieldOfView)
        {
            return Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(ReferenceFieldOfView * 0.5f * Mathf.Deg2Rad);
        }

        // Sets the sizes of the menu of the hand: the sphere it lies on, and the menu on it (Text size). fovScale is 1 in VR.
        internal void SetMenuScale(int hand, bool desk, float fovScale)
        {
            float sphereScale = _menu._controls._scale * (desk ? fovScale : VrMenuScale);   // the sphere keeps the size it had before the Text size option
            _menu._hands[hand].FovScale = fovScale;
            _menu._hands[hand].SphereScale = sphereScale;
            _menu._hands[hand].MScale = sphereScale * _menu._settings.SizeFactor();
            _menu._hands[hand].Radius = SphereRadius * sphereScale;
        }

        // ---- Laying the menu out ----

        // The menu is laid out when it opens: the baseline (where the fingertip was) and the camera give the axis of a virtual sphere, the items are placed around the
        // baseline in the plane of the camera and then moved onto the inside of the sphere. It reopens on the last page that was open.
        internal void OpenLayout(int hand, Vector3 eye, Quaternion cr, Vector3 now, bool desk, float fovScale)
        {
            _menu._hands[hand].Start = now;
            SetMenuScale(hand, desk, fovScale);
            float minD = MenuMinEyeDistance * _menu._controls._scale;
            Vector3 fromEye = now - eye;
            float d = fromEye.magnitude;
            if (d < minD)
            {
                Vector3 dir = d > 0.0001f ? fromEye / d : cr * Vector3.forward;
                _menu._hands[hand].Start = eye + dir * minD;
            }
            Vector3 toEye = eye - _menu._hands[hand].Start;
            _menu._centering.EnsureCentering();
            _menu._hands[hand].Origin = _menu._hands[hand].Start;   // where Keep menus centred brings the centre of each page
            _menu._hands[hand].CenOn = 0;
            _menu._hands[hand].Normal = toEye.sqrMagnitude > 0.0001f ? toEye.normalized : cr * Vector3.back;
            // the camera's rotation swung until its back points along the axis: the flat layout lies in the plane perpendicular to the axis and keeps the camera's roll
            _menu._hands[hand].MenuRot = Quaternion.FromToRotation(cr * Vector3.back, _menu._hands[hand].Normal) * cr;
            if (ShouldStandUp(cr))
            {
                // a head that is nearly upright: the menu stands up as if the camera had no roll (its up is the world's up, seen along the axis)
                Vector3 axis = _menu._hands[hand].Normal;
                Vector3 levelUp = Vector3.up - axis * Vector3.Dot(Vector3.up, axis);
                if (levelUp.sqrMagnitude > 0.0001f) _menu._hands[hand].MenuRot = Quaternion.LookRotation(-axis, levelUp.normalized);
            }
            _menu._hands[hand].Up = _menu._hands[hand].MenuRot * Vector3.up;
            while (_menu._hands[hand].Depth > 0 && !_menu._nav.PageValid(hand)) _menu._hands[hand].Depth--;
            _menu._nav._kind[hand * MaxDepth] = KindMain;
            _menu._hands[hand].BarY = BarStartY;
            _menu._hands[hand].BarYShown = BarStartY;
            _menu._hands[hand].Hover = -1;
            if (_menu._settings._resetHand == hand) _menu._settings._resetHand = -1;
            _menu._hands[hand].EnterAt = -100f;
            _menu._hands[hand].OutAt = -100f;
            _menu._hands[hand].GlowAt = -100f;   // a menu that opens has its background in place at once
            _menu._hands[hand].ActSlot = -1;
            _menu._centering._opening = true;
            Layout(hand);
            _menu._centering.RecenterPage(hand, true);   // a menu that opens is always centred: the centre of mass of its page (of the main menu: its centre) is where it was opened
            _menu._centering._opening = false;
            for (int i = 0; i < Slots; i++) _menu._nav._anim01[hand * Slots + i] = 0f;
        }

        private const float StandUpMaxTilt = 60f;   // the camera's up must be within this many degrees of the world's up...
        private const float StandUpMaxRoll = 30f;   // ...and its roll around its forward direction (against the level horizon) under this, in either direction

        // Whether the menu opens levelled (roll 0) instead of inheriting the camera's roll.
        private static bool ShouldStandUp(Quaternion cameraRotation)
        {
            Vector3 up = cameraRotation * Vector3.up;
            Vector3 forward = cameraRotation * Vector3.forward;
            if (Vector3.Angle(up, Vector3.up) >= StandUpMaxTilt) return false;
            Vector3 level = Vector3.up - forward * Vector3.Dot(Vector3.up, forward);   // the up of a camera with the same forward and no roll
            if (level.sqrMagnitude < 0.0001f) return false;
            return Mathf.Abs(Vector3.SignedAngle(level, up, forward)) < StandUpMaxRoll;
        }

        // Flat offsets (right, up; metres at menu scale 1 from the start) of the slots of the current page, then their places on the sphere.
        //  Main page: the "updown" ring around the start. Every other page: < Back where its opener was and the items relative to it, by the layout of the page
        //  (vertical / settings: a column under it (above it for the "-above" variants), horizontal: a row under it, radial: a ring around it, cardinal: four around it, updown: a ring).
        //  Then the title line (star, triangles, title) above the items and the bookmarks bar above the menu.
        internal void Layout(int hand)
        {
            _menu._centering.UpdateSphere(hand);
            _columns[hand] = 1;
            int slotBase = hand * Slots;
            for (int i = 0; i < Slots; i++)
            {
                _offsetX[slotBase + i] = 0f;
                _offsetY[slotBase + i] = 0f;
            }
            float mainTop = MenuDistance;
            float ringTop = 0f;   // the radius of a ring (radial / cardinal / updown) around < Back: the star goes above it
            if (_menu._nav.PageKind(hand) == KindMain) mainTop = LayoutSides(hand, slotBase, 0f, 0f);
            else
            {
                float anchorX = _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth];
                float anchorY = _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth];
                SetOffset(slotBase + SlotBack, anchorX, anchorY);
                int n = _menu._router.ItemCount(hand);
                int lay = PageLayout(hand);
                float rr = Mathf.Max(RadialMin, 0.1f * n / 6.2831855f);
                float[] radialX = null;
                if (lay == LayRadial)
                {
                    radialX = SpreadRadial(hand, n, rr);   // (items only move sideways: the ring keeps its height)
                    ringTop = rr;
                }
                else if (lay == LayCardinal) ringTop = 0.1f;
                if (lay == LayUpDown)
                {
                    ringTop = LayoutUpDown(hand, slotBase, anchorX, anchorY);
                    n = 0;
                }
                if (lay == LaySides)
                {
                    ringTop = LayoutSides(hand, slotBase, anchorX, anchorY);
                    n = 0;
                }
                if (_menu._nav.IsColorPage(hand))
                {
                    bool lch = _menu._own.ColorOf(hand).Mode == 1;
                    SetOffset(slotBase, anchorX, anchorY - ColorDiscDY);                                                   // the hue ring (its centre)
                    SetOffset(slotBase + 1, lch ? anchorX : anchorX + SliderLen * 0.5f + 0.07f, anchorY - ColorRowDY);          // the chroma percentage; with the lightness: the three values, centred
                    SetOffset(slotBase + 2, anchorX, anchorY - ColorRowDY);                                                // the chroma line (its middle); none with the lightness
                    SetOffset(slotBase + 3, anchorX, lch ? anchorY - ColorRowDY - ColorLineDY : anchorY - ColorResetDY);        // Reset to defaults; with the lightness: the sRGB colour
                    n = 0;
                }
                if (_menu._nav.IsSliderPage(hand))
                {
                    SetOffset(slotBase, anchorX + SliderPct, anchorY);                                    // the percentage
                    SetOffset(slotBase + 1, anchorX + SliderStart + SliderLen * 0.5f, anchorY);          // the middle of the line (hover area)
                    n = 0;
                }
                float hx = 0f;   // horizontal layout: items on ONE line below < Back, centred on it, each as wide as its text plus a small gap
                if (lay == LayHorizontal && n > 0)
                {
                    float total = 0f;
                    for (int r = 0; r < n && r < MaxRows; r++) total += TextWidth(_menu._router.Label(hand, r)) + (r > 0 ? ColGap : 0f);
                    hx = -total * 0.5f;
                }
                if (lay == LaySettings && n > ColumnRows)
                {
                    LayoutColumns(hand, slotBase, anchorX, anchorY, Mathf.Min(n, MaxRows));
                    n = 0;
                }
                for (int r = 0; r < n && r < MaxRows; r++)
                {
                    if (lay == LayHorizontal)
                    {
                        float w = TextWidth(_menu._router.Label(hand, r));
                        SetOffset(slotBase + r, anchorX + (hx + w * 0.5f), anchorY - RowFirst);
                        hx += w + ColGap;
                    }
                    else if (lay == LayRadial)
                    {
                        float a = 6.2831855f * r / n;
                        SetOffset(slotBase + r, anchorX + (radialX != null ? radialX[r] : Mathf.Sin(a) * rr), anchorY + Mathf.Cos(a) * rr);
                    }
                    else if (lay == LayCardinal)
                    {
                        float cx = r == 1 ? 0.1f : (r == 3 ? -0.1f : 0f);
                        float cy = r == 0 ? 0.1f : (r == 2 ? -0.1f : 0f);
                        SetOffset(slotBase + r, anchorX + cx, anchorY + cy);
                    }
                    else if (_menu._settings.PageDescKey(hand) >= 0)
                    {
                        // the description (item 0) is several lines high: it takes that room, the choices follow under it
                        float dh = _menu._settings.DescriptionLines(_menu._settings.PageDescKey(hand)) * DescLine + 0.012f;
                        float top = anchorY - (RowFirst - RowStep * 0.5f);
                        SetOffset(slotBase + r, anchorX, r == 0 ? top - dh * 0.5f : top - dh - RowStep * (r - 0.5f));
                    }
                    else if (Above(hand)) SetOffset(slotBase + r, anchorX, anchorY + RowFirst + (n - 1 - r) * RowStep);   // the items still read top-down, above < Back
                    else SetOffset(slotBase + r, anchorX, anchorY - (RowFirst + r * RowStep));
                }
            }
            // the star: above the Up row on the main page, just above < Back (or above the ring, or above the column of an "-above" page) on a submenu
            float starX = 0f;
            float starY = mainTop + 0.08f;
            if (_menu._nav.PageKind(hand) != KindMain)
            {
                starX = _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth];
                starY = _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth] + (ringTop > 0f ? ringTop + 0.06f : 0.055f);
                if (Above(hand)) starY = _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth] + RowFirst + (Mathf.Max(1, _menu._router.ItemCount(hand)) - 1) * RowStep + 0.075f;   // the title line at the top, over the first item
            }
            float contentTop = starY + 0.08f;   // the highest text of the star / title / breadcrumb line (plus the room the bookmarks bar needs above it)
            {
                // one line, centred as a whole: [< star >] and the name of the sub-menu to the right of it (locked bookmarks: the name alone; the main menu has no name: the star is centred)
                string pk = _menu._bookmarkBar.PageKey(hand);
                bool titled = _menu._nav.PageKind(hand) == KindMain ? _menu._settings._options.RootTitle == 1 : pk.Length > 0;
                float titleWidth = titled ? TextWidth(_menu._nav.PageKind(hand) == KindMain ? _menu._translations.T(T_FreehandMenu) : _menu._bookmarkBar.BookmarkName(pk)) * TitleScale : 0f;
                bool icon = _menu._settings._options.LockBookmarks == 0 && pk.Length > 0;
                bool arrows = icon && _menu._bookmarkBar.BookmarkIndex(pk) >= 0 && _menu._bookmarkBar.BookmarkShownCount() >= 2;
                float iw = icon ? (arrows ? 0.15f : 0.05f) : 0f;
                float gap = icon && titled ? 0.02f : 0f;
                // the title is centred; the star group is to the left of it (without a title, the star is centred)
                float iconX = titled ? starX - titleWidth * 0.5f - gap - iw * 0.5f : starX;
                SetOffset(slotBase + SlotStar, iconX, starY);
                SetOffset(slotBase + SlotLeft, iconX - 0.05f, starY);    // the triangles on both sides of the star (on the screen, not mirrored)
                SetOffset(slotBase + SlotRight, iconX + 0.05f, starY);
                if (titled) SetOffset(slotBase + SlotTitle, starX, starY);
                SetOffset(slotBase + SlotClose, starX + (titled ? titleWidth * 0.5f : iw * 0.5f) + 0.045f, starY);   // the close button, right of the title (of the star when there is no title)
                // the breadcrumb above the title: one line centred on it, read left to right whatever the flip
                int nc = _menu._nav.PageKind(hand) == KindMain ? 0 : Mathf.Min(_menu._hands[hand].Depth, MaxCrumbs);
                float ctot = 0f;
                for (int j = 0; j < nc; j++) ctot += TextWidth(_menu._crumbs.CrumbLabel(hand, j)) * CrumbScale + (j > 0 ? ColGap * CrumbScale : 0f);
                if (nc > 0) contentTop = starY + CrumbRise + 0.05f;
                float cx0 = -ctot * 0.5f;
                for (int j = 0; j < nc; j++)
                {
                    float crumbWidth = TextWidth(_menu._crumbs.CrumbLabel(hand, j)) * CrumbScale;
                    SetOffset(slotBase + SlotCrumb0 + j, starX + cx0 + crumbWidth * 0.5f, starY + CrumbRise);
                    cx0 += crumbWidth + ColGap * CrumbScale;
                }
            }
            // the bookmarks bar is always above the title (and the breadcrumb). Not kept centred: it moves as little as possible, it only goes up when the page needs it, never back down while the menu stays open
            if (_menu._centering.KeptCentred())
            {
                // kept centred: the bar is always at the same distance above the title / breadcrumb of the page, going down as well as up, and never animated
                _menu._hands[hand].BarFrom = contentTop;
                _menu._hands[hand].BarY = contentTop;
                _menu._hands[hand].BarYShown = contentTop;
            }
            else if (_menu._hands[hand].BarY < contentTop)
            {
                // the bar goes up to this height, animated (AnimateBar): it is laid out at the height it is shown at
                _menu._hands[hand].BarFrom = _menu._hands[hand].BarYShown;
                _menu._hands[hand].BarY = contentTop;
                _menu._hands[hand].BarT = Time.time;
            }
            // the bookmarks bar: one line centred above the menu, each as wide as its text plus a small gap
            {
                int fn = _menu._settings._options.LockBookmarks == 2 ? 0 : _menu._bookmarkBar.BookmarkShownCount();   // Bookmarks: Hidden
                // the bar stays centred on the place the menu opened at, whatever page (and so whatever start) the menu is on
                float barDX = 0f;
                if (_menu._centering._centeringReady) barDX = Vector3.Dot(_menu._hands[hand].Origin - _menu._hands[hand].Start, _menu._hands[hand].MenuRot * Vector3.right) / _menu._hands[hand].MScale;
                // up to 8 bookmarks per line, more lines above the first one
                for (int r0 = 0; r0 < fn && r0 < MaxBookmarks; r0 += 8)
                {
                    float rowW = 0f;
                    for (int j = r0; j < fn && j < r0 + 8 && j < MaxBookmarks; j++) rowW += TextWidth(_menu._bookmarkBar.BookmarkLabelAt(hand, j)) + (j > r0 ? ColGap : 0f);
                    float fx = -rowW * 0.5f;
                    for (int j = r0; j < fn && j < r0 + 8 && j < MaxBookmarks; j++)
                    {
                        float w = TextWidth(_menu._bookmarkBar.BookmarkLabelAt(hand, j));
                        SetOffset(slotBase + SlotBookmark0 + j, barDX + (fx + w * 0.5f), _menu._hands[hand].BarYShown + (r0 / 8) * 0.07f);
                        fx += w + ColGap;
                    }
                }
            }
            _menu._hands[hand].BookmarkMask = _menu._bookmarkBar.BookmarkMaskNow();
            _menu._hands[hand].NetDirty = 1;
            for (int i = 0; i < Slots; i++) _pos[slotBase + i] = PosAt(hand, _offsetX[slotBase + i], _offsetY[slotBase + i]);
        }

        // ---- long settings pages: columns ----
        private const int ColumnRows = 16;         // a page with more rows than this goes on in further columns, read left to right...
        private const int MaxColumns = 4;          // ...up to this many; after that the columns grow longer
        private const float ColumnGap = 0.06f;      // between the widest text of a column and the widest of the next one
        private const float ColumnPad = 0.012f;     // the room between a label / value and the place of its row
        private const float ColumnValueMin = 0.1f;  // (values change while the page is open: this much room is kept for them)

        internal int[] _columns;                    // per hand: the columns of the page that is laid out (1 = the usual single column)
        private float[] _areaLeft;                  // per row (hand * MaxRows + row), in a page of several columns: how far the room of the row's column reaches left and right of its place
        private float[] _areaRight;

        // The rows under < Back in several columns, the whole block centred on it. Every row of a column has the same place across (as in a single column).
        private void LayoutColumns(int hand, int slotBase, float anchorX, float anchorY, int n)
        {
            int columns = Mathf.Min(MaxColumns, (n + ColumnRows - 1) / ColumnRows);
            int rows = Mathf.Max(ColumnRows, (n + columns - 1) / columns);
            _columns[hand] = columns;
            float[] left = new float[columns];
            float[] right = new float[columns];
            for (int r = 0; r < n; r++)
            {
                int c = r / rows;
                float label = TextWidth(_menu._router.Label(hand, r));
                int flags = _menu._router.ItemFlags(hand, r);
                float l, rt;
                if (_menu._org.AvatarLeftRow(hand, r)) { l = 0f; rt = label + ColumnPad; }             // edit mode: starts at the place
                else if ((flags & FlagCenter) != 0) { l = rt = label * 0.5f + ColumnPad; }
                else                                                                                    // a settings row: the label ends at the place, the value starts there
                {
                    l = label + ColumnPad;
                    rt = Mathf.Max(ColumnValueMin, TextWidth(_menu._router.ItemValue(hand, r)) + ColumnPad);
                }
                left[c] = Mathf.Max(left[c], l);
                right[c] = Mathf.Max(right[c], rt);
            }
            float total = 0f;
            for (int c = 0; c < columns; c++) total += left[c] + right[c] + (c > 0 ? ColumnGap : 0f);
            float x = anchorX - total * 0.5f;
            for (int c = 0; c < columns; c++)
            {
                x += left[c];
                for (int r = c * rows; r < n && r < (c + 1) * rows; r++)
                {
                    SetOffset(slotBase + r, x, anchorY - (RowFirst + (r - c * rows) * RowStep));
                    _areaLeft[hand * MaxRows + r] = left[c];
                    _areaRight[hand * MaxRows + r] = right[c];
                }
                x += right[c] + ColumnGap;
            }
        }

        // In a page of several columns: the part across that belongs to a row, as offsets from its place (its column, and half the gap to the next one). False on every other page.
        internal bool ColumnArea(int hand, int slot, out float from, out float to)
        {
            from = 0f;
            to = 0f;
            if (_columns[hand] < 2 || slot < 0 || slot >= SlotBack) return false;
            from = -_areaLeft[hand * MaxRows + slot] - ColumnGap * 0.5f;
            to = _areaRight[hand * MaxRows + slot] + ColumnGap * 0.5f;
            return true;
        }

        // Radial pages: the horizontal place of each item, from < Back. They start on the ring of radius rr; whenever the text rectangles of two items (or of an item and
        // < Back) would overlap, even if nothing is drawn behind them, an item is pushed SIDEWAYS, away from the vertical line through < Back (the items of the right half go right, those of
        // the left half go left), until nothing overlaps. Items never move up or down: each keeps the height the ring gave it, and the items exactly above and below < Back do not move at
        // all. It only depends on the labels, so places stay the same from one opening to the next. The centre of mass used by Keep menus centred is taken from the places after this.
        private float[] SpreadRadial(int hand, int n, float rr)
        {
            int m = Mathf.Min(n, MaxItems);
            float[] xs = new float[m + 1];
            float[] ys = new float[m + 1];
            int[] dir = new int[m + 1];
            float[] hw = new float[m + 1];
            float[] top = new float[m + 1];
            float[] bot = new float[m + 1];
            const float Pad = 0.008f;
            for (int r = 0; r < m; r++)
            {
                float sn = Mathf.Sin(6.2831855f * r / n);
                xs[r] = sn * rr;
                ys[r] = Mathf.Cos(6.2831855f * r / n) * rr;
                dir[r] = sn > 0.001f ? 1 : (sn < -0.001f ? -1 : 0);
                hw[r] = TextWidth(_menu._router.Label(hand, r)) * 0.5f + Pad;
                top[r] = 0.0275f + Pad;
                bot[r] = 0.0275f + Pad;
                if (_menu._nav.PageKind(hand) == KindProp && (_menu._registry.Flags[_menu._nav.PageArg(hand) * MaxItems + _menu._menus.RealItem(hand, r)] & FlagCaption) != 0) bot[r] = 0.06f;   // room for the caption line
            }
            hw[m] = TextWidth(hand >= 0 && _menu._hands[hand].Depth > 0 ? _menu._translations.T(T_Back) : "") * 0.5f + Pad;   // < Back, at the centre: it never moves
            top[m] = 0.0275f + Pad;
            bot[m] = 0.0275f + Pad;
            for (int iter = 0; iter < 400; iter++)
            {
                bool moved = false;
                for (int i = 0; i <= m; i++)
                {
                    for (int j = i + 1; j <= m; j++)
                    {
                        bool ox = Mathf.Abs(xs[i] - xs[j]) < hw[i] + hw[j];
                        bool oy = ys[i] >= ys[j] ? (ys[i] - bot[i] < ys[j] + top[j]) && (ys[j] - bot[j] < ys[i] + top[i]) : (ys[j] - bot[j] < ys[i] + top[i]) && (ys[i] - bot[i] < ys[j] + top[j]);
                        if (!ox || !oy) continue;
                        // push the one that is further from the middle line (the later one on a tie); one that sits on the line stays
                        int mv = Mathf.Abs(xs[j]) >= Mathf.Abs(xs[i]) ? j : i;
                        if (dir[mv] == 0) mv = mv == j ? i : j;
                        if (dir[mv] == 0) continue;   // both on the line (or < Back): nothing to do sideways
                        xs[mv] += 0.005f * dir[mv];
                        moved = true;
                    }
                }
                if (!moved) break;
            }
            return xs;
        }

        // Estimated width of a label (metres at menu scale 1): Latin about half an em, CJK a full em.
        internal float TextWidth(string text)
        {
            if (text == BigIconText) return BigIconSide * SubScale;   // a large icon: a square
            float w = 0f;
            bool tag = false;
            for (int i = 0, iEnd = text.Length; i < iEnd; i++)
            {
                if (text[i] == '<') tag = true;
                if (!tag) w += text[i] >= 0x2E80 ? EmWidth : EmWidth * 0.52f;
                if (text[i] == '>') tag = false;
            }
            return w * SubScale;
        }

        // The "Non-balanced Up-to-Down Radial" around (cx, cy): the items sit on a circle, all the same angle apart. The Up list is centred at the top (left to right: an odd count puts
        // its middle item exactly at the top, an even count leaves the top between two items), the Down list is centred at the bottom (left to right), the Right list fills the right
        // side and the Left list the left side, both from top to bottom. When the Left and Right lists are not equally long, virtual empty places are added at the bottom of the
        // shorter one. Places do not depend on which items are visible (a hidden item, or an empty one, keeps its room), so the player keeps the muscle memory.
        // Returns the radius of the circle.
        private float LayoutUpDown(int hand, int slotBase, float cx, float cy)
        {
            float unit = SubScale;   // the main menu has the same text size as every other menu
            int n = _menu._router.ItemCount(hand);
            int[] upSlots = new int[n + 1];
            int[] downSlots = new int[n + 1];
            int[] leftSlots = new int[n + 1];
            int[] rightSlots = new int[n + 1];
            int upCount = 0;
            int downCount = 0;
            int leftCount = 0;
            int rightCount = 0;
            float maxW = 0f;
            for (int i = 0; i < n; i++)
            {
                int list = (_menu._router.ItemFlags(hand, i) & FlagListMask) >> FlagListShift;
                if (list == 0) upSlots[upCount++] = i;
                else if (list == 1) downSlots[downCount++] = i;
                else if (list == 2) leftSlots[leftCount++] = i;
                else rightSlots[rightCount++] = i;
                string wl = _menu._router.ItemLabel(hand, i);
                float w = TextWidth(wl) / SubScale * unit;
                if (w > maxW) maxW = w;
            }
            int hh = leftCount > rightCount ? leftCount : rightCount;
            int total = upCount + downCount + 2 * hh;
            float rmin = RadialMin;   // the same spacing as the Radial layout: 0.1 between neighbours, at least RadialMin from the middle
            if (total == 0) return rmin;
            float step = 6.2831855f / total;
            float r = 0.1f * total / 6.2831855f;
            if (r < rmin) r = rmin;
            for (int k = 0; k < total; k++)
            {
                int item;
                if (k < upCount) item = upSlots[k];
                else if (k < upCount + hh)
                {
                    int m = k - upCount;
                    item = m < rightCount ? rightSlots[m] : -1;
                }
                else if (k < upCount + hh + downCount) item = downSlots[downCount - 1 - (k - upCount - hh)];
                else
                {
                    int t = hh - 1 - (k - upCount - hh - downCount);
                    item = t < leftCount ? leftSlots[t] : -1;
                }
                if (item < 0 || item >= MaxItems) continue;
                float a = (k - (upCount - 1) * 0.5f) * step;
                SetOffset(slotBase + item, cx + r * Mathf.Sin(a), cy + r * Mathf.Cos(a));
            }
            return r;
        }

        private const float SideGap = 0.1f;   // from the middle of < Back to the inner edge of the texts of the side columns

        // "Center and sides" around (cx, cy): the item flags "up" (default), "down", "left" and "right" pick the list, as in "updown". The Top row is centred above < Back and the Bottom row below it
        // (both read left to right, each item as wide as its text plus a gap). The Left column is right of its edge at x = -SideGap: its texts are RIGHT-aligned (they end at that edge); the Right column's
        // texts are LEFT-aligned (they start at +SideGap). Both columns read top to bottom and are centred on < Back's height; the rows are kept clear of them.
        // Returns the height of the Top row above < Back (the star goes above it).
        private float LayoutSides(int hand, int slotBase, float cx, float cy)
        {
            int n = _menu._router.ItemCount(hand);
            int[] upSlots = new int[n + 1];
            int[] downSlots = new int[n + 1];
            int[] leftSlots = new int[n + 1];
            int[] rightSlots = new int[n + 1];
            int upCount = 0;
            int downCount = 0;
            int leftCount = 0;
            int rightCount = 0;
            for (int i = 0; i < n; i++)
            {
                int side = (_menu._router.ItemFlags(hand, i) & FlagListMask) >> FlagListShift;
                if (side == 0) upSlots[upCount++] = i;
                else if (side == 1) downSlots[downCount++] = i;
                else if (side == 2) leftSlots[leftCount++] = i;
                else rightSlots[rightCount++] = i;
            }
            float hL = SideColumnHeight(hand, leftSlots, leftCount);
            float hR = SideColumnHeight(hand, rightSlots, rightCount);
            float half = (hL > hR ? hL : hR) * 0.5f;   // (a row with a caption is taller: the columns are centred as a whole)
            float topY = half + RowFirst;
            for (int pass = 0; pass < 2; pass++)
            {
                int[] list = pass == 0 ? upSlots : downSlots;
                int cnt = pass == 0 ? upCount : downCount;
                float total = 0f;
                for (int q = 0; q < cnt; q++) total += TextWidth(_menu._router.ItemLabel(hand, list[q])) + (q > 0 ? ColGap : 0f);
                float x = -total * 0.5f;
                for (int q = 0; q < cnt; q++)
                {
                    float w = TextWidth(_menu._router.ItemLabel(hand, list[q]));
                    if (list[q] < MaxItems) SetOffset(slotBase + list[q], cx + (x + w * 0.5f), cy + (pass == 0 ? topY : -topY));
                    x += w + ColGap;
                }
            }
            float yl = cy + half;
            for (int q = 0; q < leftCount; q++)
            {
                if (leftSlots[q] < MaxItems) SetOffset(slotBase + leftSlots[q], cx - SideGap, yl);
                yl -= RowStep + SideCaptionExtra(hand, leftSlots[q]);
            }
            float yr = cy + half;
            for (int q = 0; q < rightCount; q++)
            {
                if (rightSlots[q] < MaxItems) SetOffset(slotBase + rightSlots[q], cx + SideGap, yr);
                yr -= RowStep + SideCaptionExtra(hand, rightSlots[q]);
            }
            return topY;
        }

        private const float CaptionExtra = 0.03f;   // the room a caption line (small italic under a label) takes in a column of rows

        private float SideCaptionExtra(int hand, int item)
        {
            return item >= 0 && item < MaxItems && (_menu._router.ItemFlags(hand, item) & FlagCaption) != 0 ? CaptionExtra : 0f;
        }

        // The height between the first and the last row of a side column, plus the caption lines.
        private float SideColumnHeight(int hand, int[] list, int cnt)
        {
            if (cnt == 0) return 0f;
            float t = (cnt - 1) * RowStep;
            for (int q = 0; q < cnt; q++) t += SideCaptionExtra(hand, list[q]);
            return t;
        }

        // The alignment of the text of an item of a "Center and sides" menu: 1 = left-aligned (it starts at the item's place), 2 = right-aligned (it ends there), 0 = centred / not such a menu.
        internal int SideAlign(int hand, int slot)
        {
            if (slot >= SlotBack || (_menu._nav.PageKind(hand) != KindProp && _menu._nav.PageKind(hand) != KindMain) || PageLayout(hand) != LaySides) return 0;
            int list = (_menu._router.ItemFlags(hand, slot) & FlagListMask) >> FlagListShift;
            if (list < 2) return 0;
            return list == 2 ? 2 : 1;
        }

        // Whether the icon of item slot of a prop page goes on the right of its label (flags: its Flag* bits). FlagIconRight / FlagIconLeft decide when set. Otherwise
        // on the right for the items on the left of < Back in Cardinal, Radial and the Up-to-Down Radial (an item right above or below < Back keeps it on the
        // left), and for the Left column of "Center and sides"; on the left everywhere else. Reads the offsets of the last Layout: the side does not change the width of the text.
        internal bool IconOnRight(int hand, int slot, int flags)
        {
            if ((flags & FreehandMenuRegistry.FlagIconRight) != 0) return true;
            if ((flags & FreehandMenuRegistry.FlagIconLeft) != 0) return false;
            if (slot < 0 || slot >= SlotBack) return false;
            int lay = PageLayout(hand);
            if (lay == LaySides) return SideAlign(hand, slot) == 2;
            if (lay != LayRadial && lay != LayUpDown && lay != LayCardinal) return false;
            int b = hand * Slots;
            return _offsetX[b + slot] - _offsetX[b + SlotBack] < -IconSideEpsilon;
        }

        private const float IconSideEpsilon = 0.0005f;   // (an item right above or below < Back is not on its left)

        // A flat offset (right, up; metres at menu scale 1 from the start) of the hand's menu, on the sphere.
        internal Vector3 PosAt(int hand, float x, float y)
        {
            float k = _menu._hands[hand].MScale;
            Vector3 flat = _menu._hands[hand].Start + (_menu._hands[hand].MenuRot * Vector3.right) * (x * k) + (_menu._hands[hand].MenuRot * Vector3.up) * (y * k);
            return OnSphere(hand, flat);
        }

        private void SetOffset(int i, float x, float y)
        {
            _offsetX[i] = x;
            _offsetY[i] = y;
        }

        internal Vector3 OnSphere(int hand, Vector3 p)
        {
            return ProjectOnSphere(_menu._hands[hand].Sph, _menu._hands[hand].Normal, _menu._hands[hand].Radius, p);
        }

        // Parallel projection onto the inside of the sphere that touches `start` with its axis `normal`: the part along the axis is dropped, then the point goes
        // t = R - sqrt(R^2 - d^2) closer to the viewer. Also used for the other players' menus.
        internal Vector3 ProjectOnSphere(Vector3 start, Vector3 n, float r, Vector3 p)
        {
            Vector3 v = p - start;
            Vector3 perp = v - n * Vector3.Dot(v, n);
            float d = Mathf.Min(perp.magnitude, r * 0.95f);
            if (perp.magnitude > d) perp = perp.normalized * d;
            return start + perp + n * (r - Mathf.Sqrt(r * r - d * d));
        }

        // Texts face along the sphere's normal (away from its centre), rolled to the camera's up of the moment the menu opened.
        internal Quaternion TextRotation(int hand, Vector3 pos)
        {
            return FacingRotation(_menu._hands[hand].Sph + _menu._hands[hand].Normal * _menu._hands[hand].Radius, _menu._hands[hand].Normal, pos, _menu._hands[hand].Up);
        }

        // Facing away from the centre of a sphere (along -normal when pos is at the centre), rolled to `up`.
        internal Quaternion FacingRotation(Vector3 centre, Vector3 normal, Vector3 pos, Vector3 up)
        {
            Vector3 away = pos - centre;
            if (away.sqrMagnitude <= 0.000001f) away = -normal;
            return Quaternion.LookRotation(away, up);
        }
    }
}
