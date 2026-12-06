// Draws the menu of the local hands each frame (after the avatar was animated, before the camera renders): the text of every slot with its hover, flash and slide animations, the pointer,
// the cursor and the line to a prop's anchor. The Unity objects are in FreehandMenuView.
// The menu holds it as _drawer.

using TMPro;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandColorPickerWidget;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPlates;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSettings;
using static HVR.Freehand.Internal.FreehandSliderWidget;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandMenuDrawer
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandMenuDrawer(FreehandMenuCore menu)
        {
            _menu = menu;
        }



        // ---- drawing and hovering (OnBeforeRender: after the animation, so the cursor follows the real hand) ----

        internal void OnBeforeRender()
        {
            if (!_menu._started) return;
            if (_menu._controls._anim == null) return;
            _menu._view.CheckRootMoved();
            for (int hand = 0; hand < 2; hand++)
            {
                if (_menu._hands[hand].Open == 1 || _menu._hands[hand].Drawn == 1) DrawMenu(hand);
                if (_closing[hand]) StepClose(hand);
            }
            _menu._propEvents.UpdateInteractions();   // HoverStart / HoverEnd of the props' items, now that the hover is known (Props/FreehandPropEvents.cs)
            _menu._ghostView.DrawGhosts();
        }

        internal void DrawMenu(int hand)
        {
            Camera cam = FreehandCamera.Main;
            if (_menu._hands[hand].Open == 0 || cam == null || _menu._input[hand].Hand == null)
            {
                if (_menu._hands[hand].Drawn == 1) HideMenu(hand);
                return;
            }
            _menu._controls.SetHandBlock(hand, true);
            if (_menu._registry.Dirty == 1) _menu._registry.Sort();
            bool desk = FreehandPlatform.IsDesktop;
            cam.transform.GetPositionAndRotation(out Vector3 eye, out Quaternion eyeRotation);   // read once: nothing below moves the camera
            Vector3 ahead = eyeRotation * Vector3.forward;
            Vector3 now = desk ? eye + ahead * (DesktopMenuDistance * _menu._controls._scale) : _menu._controls.PointerPosition(hand);
            Vector3 probe = desk ? eye + ahead : now;
            if (desk && _menu._controls._tabHeld == 1)
            {
                // TAB held: the pointing comes from the mouse cursor (a ray through it from the camera); only the probe changes, the texts stay where they are
                Ray cursorRay = cam.ScreenPointToRay(new Vector3(Vector2.Dot(_menu._controls._mouseScreen, Vector2.right), Vector2.Dot(_menu._controls._mouseScreen, Vector2.up), 0f));
                probe = eye + cursorRay.direction;
            }
            bool ptr = desk && _menu._controls._tabHeld == 0 && _menu._controls._lookLocked == 1;   // the camera is frozen: the pointer (moved by the mouse) does the aiming
            if (ptr)
            {
                Ray pr = cam.ScreenPointToRay(new Vector3(cam.pixelWidth * 0.5f + Vector2.Dot(_menu._controls._pointer, Vector2.right), cam.pixelHeight * 0.5f + Vector2.Dot(_menu._controls._pointer, Vector2.up), 0f));
                probe = eye + pr.direction;
            }
            float fovScale = desk ? FreehandLayoutEngine.DesktopFovScale(cam.fieldOfView) : 1f;
            if (_menu._hands[hand].Drawn == 0)
            {
                FinishClose(hand);   // (opened again while it was still fading out)
                _fadeAt[hand] = Time.time;
                _menu._layout.OpenLayout(hand, eye, eyeRotation, now, desk, fovScale);
            }
            else if (desk)
            {
                // desktop: the menu follows the player's locomotion, so it stays where it is on the screen (the camera rotation is frozen while it is open)
                Vector3 moved = eye - _menu._hands[hand].CamLast;
                if (moved.sqrMagnitude > 0f)
                {
                    _menu._hands[hand].Start = _menu._hands[hand].Start + moved;
                    if (_menu._centering._centeringReady) _menu._hands[hand].Origin = _menu._hands[hand].Origin + moved;   // (Keep menus centred: the place the menu is centred on moves with it, or the bookmarks bar, which is centred on it, would stay behind)
                    _menu._layout.Layout(hand);
                }
                if (!Mathf.Approximately(fovScale, _menu._hands[hand].FovScale))
                {
                    // the field of view changed while the menu is open: sized for the new one, and centred again with that size
                    _menu._layout.SetMenuScale(hand, true, fovScale);
                    _menu._centering.RecenterPage(hand, false);
                }
            }
            _menu._hands[hand].CamLast = eye;
            _menu._hands[hand].Drawn = 1;
            // props come and go: a page whose prop is gone goes back
            bool popped = false;
            while (_menu._hands[hand].Depth > 0 && !_menu._nav.PageValid(hand))
            {
                _menu._hands[hand].Depth--;
                popped = true;
            }
            if (popped) _menu._nav.NewPage(hand);
            if (_menu._hands[hand].BookmarkMask != _menu._bookmarkBar.BookmarkMaskNow()) _menu._layout.Layout(hand);
            if (IsPropKind(_menu._nav.PageKind(hand)) && _menu._registry.Version[_menu._nav.PageArg(hand)] != _menu._hands[hand].PageVerSeen)
            {
                _menu._hands[hand].PageVerSeen = _menu._registry.Version[_menu._nav.PageArg(hand)];   // the prop changed what the page shows (register, submenu, a label or flags with "set", the player's language): laid out again, the page, hover and animations stay
                _menu._layout.Layout(hand);
            }
            if (Time.time >= _menu._avatarRows._avRefreshAt[hand])
            {
                int pk = _menu._nav.PageKind(hand);
                if (pk == KindAvatar || pk == KindGroup || pk == KindFolder || pk == KindFavourites) _menu._avatarRows.RefreshRows(hand);
                else if (pk == KindChoice || pk == KindSlider)
                {
                    _menu._avatarRows._avRefreshAt[hand] = Time.time + 0.25f;
                    if (_menu._favs.FavPageIndex(hand) >= 0) _menu._favs.RefreshFavValues();
                }
                else
                {
                    _menu._avatarRows.LoadItems();   // the bookmarks of Avatar sub-menus need the avatar's items even when that page is not open
                    _menu._avatarRows._avRefreshAt[hand] = Time.time + 2f;
                }
            }
            float k = _menu._hands[hand].MScale;
            int b = hand * Slots;
            for (int i = 0; i < Slots; i++) _menu._label[b + i] = _menu._router.Label(hand, i);   // nothing below changes what a slot shows before ShowSlot has drawn it

            // the aim: the ray from the eye through the fingertip / pointer / cursor, on the sphere the items lie on (FreehandAim.ComputeAim)
            _menu._aim.ComputeAim(hand, eye, probe);

            // one item is hovered at a time: the lowest score wins (0 = the aim is at its centre, 1000 = not on it)
            int pick = -1;
            float best = 999f;
            bool sliderPage = _menu._nav.IsSliderPage(hand);
            FreehandOwnColor colorPage = _menu._own.ColorOf(hand);
            for (int i = 0; i < Slots; i++)
            {
                if (i == SlotReserved || i == SlotTitleOut) continue;
                if (i == SlotTitle && !(_menu._nav.PageKind(hand) == KindProp && _menu._registry.Prop[_menu._nav.PageArg(hand)] != null && _menu._registry.Anchor[_menu._nav.PageArg(hand)] != null)) continue;   // the title is only a target when it can show the line
                if (sliderPage && i == 1)
                {
                    float ss = _menu._slider.SliderScore(hand);
                    if (ss < best) { best = ss; pick = i; }
                    continue;
                }
                if (sliderPage && i == 0) continue;   // the percentage is not a target
                if (colorPage != null && i < 3)
                {
                    // the hue ring (a round area) and the chroma line; the text is no target
                    if (i == 0 && _menu._hands[hand].AimOk == 1)
                    {
                        float ddx = _menu._hands[hand].AimX - _menu._layout._offsetX[b];
                        float ddy = _menu._hands[hand].AimY - _menu._layout._offsetY[b];
                        float dd = Mathf.Sqrt(ddx * ddx + ddy * ddy) / (ColorDiscR * 1.12f);
                        // the ring, with room on both sides of it since it is thin; the square inside it is a target only when it is the lightness / chroma plane (it only shows the colour otherwise)
                        if (dd <= 1f && (dd >= 0.6f || colorPage.Mode == 1) && dd * dd < best) { best = dd * dd; pick = i; }
                    }
                    else if (i == 2 && colorPage.Mode == 0)
                    {
                        float cs = _menu._aim.AimScore(hand, _menu._layout._offsetX[b + 2], _menu._layout._offsetY[b + 2], SliderLen * 0.5f + 0.03f, MenuHalfHeight);
                        if (cs < best) { best = cs; pick = i; }
                    }
                    continue;
                }
                if (_menu._label[b + i].Length == 0) continue;
                float tsc = i == SlotTitle ? TitleScale : (_menu._crumbs.IsCrumbSlot(i) ? CrumbScale : 1f);   // the title is drawn bigger, the breadcrumb smaller
                float hw = MenuHalfWidth * SubScale * tsc * WidthMul(hand, i);
                float hh = MenuHalfHeight * SubScale * tsc;
                float hx = _menu._layout._offsetX[b + i];
                int sa = i < SlotBack ? _menu._layout.SideAlign(hand, i) : 0;
                if (sa != 0)
                {
                    // an aligned text lies on one side of the item's place: its hover area is centred on the text
                    float textWidth = _menu._layout.TextWidth(_menu._label[b + i]) * 0.5f + 0.03f * SubScale;
                    hx += sa == 1 ? textWidth : -textWidth;
                    hw = Mathf.Max(hw, textWidth);
                }
                if (_menu._layout.ColumnArea(hand, i, out float from, out float to))
                {
                    // several columns: the hover area of a row is its column's part, so that the rows next to it are not picked instead
                    hx += (from + to) * 0.5f;
                    hw = (to - from) * 0.5f;
                }
                float s = _menu._aim.AimScore(hand, hx, _menu._layout._offsetY[b + i], hw, hh);
                if (s < best) { best = s; pick = i; }
            }
            if (!desk && sliderPage) _menu._stick.StickSlider(hand);
            if (!desk && _menu._hands[hand].Flash < 0 && _menu._stick.StickPicks(hand)) pick = _menu._stick.StickPick(hand);   // Allow thumbstick select: the direction of the thumbstick picks the item
            _menu._hands[hand].Hover = _menu._hands[hand].Flash >= 0 ? _menu._hands[hand].Flash : pick;
            _menu._org.UpdateEditDrag(hand);

            if (!desk) _menu._dots.UpdateDot(hand);

            _menu._centering.AnimateCenter(hand);
            _menu._bookmarkBar.AnimateBar(hand);
            _menu._view.Fade = FadeIn(hand);   // the texts, their rectangles and the faint background
            _menu._view.BeginPlate(hand);
            _menu._bigIcons._iqUsed[hand] = 0;
            for (int i = 0; i < Slots; i++) ShowSlot(hand, i, k);
            _menu._bigIcons.HideBigIcons(hand, _menu._bigIcons._iqUsed[hand]);
            _menu._view.EndPlate(hand);
            _menu._slider.ShowSlider(hand, k);
            _menu._org.ShowEditDrag(hand);
            ShowAnchor(hand);
            if (desk) ShowPointer(hand, eye, k, ptr && _menu._hands[hand].Flash < 0);   // (in VR the dot is the hand's, set above)
            ShowGlow(hand);   // after the cursor of this frame is placed: the shade follows it
            _menu._view.Fade = 1f;
            _menu._mirror.NetTick(hand);
        }

        // How much wider than MenuHalfWidth the hover area of a slot is.
        private float WidthMul(int hand, int slot)
        {
            if (slot == SlotStar || slot == SlotLeft || slot == SlotRight || slot == SlotClose) return 0.03f / (MenuHalfWidth * SubScale);
            if (_menu._crumbs.IsCrumbSlot(slot)) return (_menu._layout.TextWidth(_menu._label[hand * Slots + slot]) * 0.5f + 0.01f / CrumbScale) / (MenuHalfWidth * SubScale);   // (the hover area is scaled by CrumbScale too)
            if (slot >= SlotBookmark0) return (_menu._layout.TextWidth(_menu._label[hand * Slots + slot]) * 0.5f + 0.015f) / (MenuHalfWidth * SubScale);
            if (slot == SlotBack) return 1f;
            int lay = _menu._layout.PageLayout(hand);
            if (lay == LaySettings) return 3.2f;
            if (lay == LayVertical) return 2f;
            if (lay == LayHorizontal) return 1.1f;
            if (lay == LayUpDown) return 1f;
            return 1.5f;
        }

        // A hovered item eases from white to the hover colour and from its size to HoverScale times it, and rises a little towards the viewer. After a thumbstick release it is the
        // only item shown, turning to a vivid version of its hover colour (FlashHighlight) and growing until the menu closes. A trigger activation pulses it in that colour for a moment.
        // The font is picked per item from its language (font set); a settings row shows its label right-aligned left of the item's place and its value left-aligned right of it.
        private void ShowSlot(int hand, int slot, float k)
        {
            int slotIndex = hand * Slots + slot;
            string label = _menu._label[slotIndex];
            if (label.Length == 0 || (_menu._hands[hand].Flash >= 0 && _menu._hands[hand].Flash != slot))
            {
                _menu._view.ApplyMask(hand, slot, 0);
                return;
            }
            bool isItem = slot < SlotBack;
            int flags = isItem ? _menu._router.ItemFlags(hand, slot) : 0;
            bool settings = _menu._router.IsSettingsRow(hand, slot, flags);
            bool leftEdit = isItem && _menu._org.AvatarLeftRow(hand, slot);   // edit mode: handle and text, left-aligned
            bool still = leftEdit || (flags & FlagNoClick) != 0 || slot == SlotTitle || slot == SlotTitleOut || ((slot == SlotLeft || slot == SlotRight) && _menu._bookmarkBar.ArrowTarget(hand, slot) < 0);   // not clickable: changes colour when hovered but does not grow
            bool big = isItem && (flags & FlagBig) != 0;   // a large icon: always centred on its place
            int sideAlign = isItem && !big ? _menu._layout.SideAlign(hand, slot) : 0;   // "Center and sides": the side columns are aligned texts
            bool choiceRow = isItem && !big && (_menu._nav.PageKind(hand) == KindChoice || leftEdit || sideAlign == 1);   // the values of a choice: left-aligned, right of the item's place, no state
            string value = settings ? _menu._router.ItemValue(hand, slot) : "";
            string caption = isItem && !settings && (flags & FlagCaption) != 0 ? _menu._router.ItemValue(hand, slot) : "";   // IK Grab's tiny italic line under a label
            int lang = isItem ? _menu._router.ItemLang(hand, slot) : _menu._translations.Lang;
            if (slot == SlotStar || slot == SlotLeft || slot == SlotRight || slot == SlotClose) lang = LangEn;
            else if (_menu._bookmarkBar.IsBookmarkSlot(slot)) lang = _menu._bookmarkBar.BookmarkLang(_menu._bookmarkBar._bookmarks.Keys[_menu._bookmarkBar.BookmarkAt(slot - SlotBookmark0)]);
            else if (slot == SlotTitle) lang = _menu._bookmarkBar.BookmarkLang(_menu._bookmarkBar.PageKey(hand));
            else if (_menu._crumbs.IsCrumbSlot(slot)) lang = _menu._bookmarkBar.BookmarkLang(_menu._crumbs.CrumbKey(hand, slot - SlotCrumb0));
            else if (slot == SlotTitleOut) lang = _menu._hands[hand].OutLang;
            int set = LangSet(lang);
            int vset = isItem ? LangSet(_menu._router.ItemValueLang(hand, slot)) : set;   // the value (or the caption) may be in another language than the label
            int want;
            int textIndex;
            int valueIndex = -1;
            if (choiceRow)
            {
                textIndex = FreehandMenuView.TextIndex(set, hand, 1, slot);
                want = 1 << (Sets + set);
                if (caption.Length > 0)
                {
                    valueIndex = FreehandMenuView.TextIndex(vset, hand, 0, slot);   // the caption: the (unused here) centred text, put by hand under the left-aligned label
                    want = want | (1 << vset);
                }
            }
            else if (sideAlign == 2)
            {
                textIndex = FreehandMenuView.TextIndex(set, hand, 2, slot);   // right-aligned, no value
                want = 1 << (2 * Sets + set);
                if (caption.Length > 0)
                {
                    valueIndex = FreehandMenuView.TextIndex(vset, hand, 0, slot);
                    want = want | (1 << vset);
                }
            }
            else if (settings)
            {
                textIndex = FreehandMenuView.TextIndex(set, hand, 2, slot);
                want = 1 << (2 * Sets + set);
                if (value.Length > 0)
                {
                    valueIndex = FreehandMenuView.TextIndex(vset, hand, 1, slot);
                    want = want | (1 << (Sets + vset));
                }
            }
            else
            {
                textIndex = FreehandMenuView.TextIndex(set, hand, 0, slot);
                want = 1 << set;
                if (caption.Length > 0)
                {
                    valueIndex = FreehandMenuView.TextIndex(vset, hand, 1, slot);   // the second line is its own text (the box of a "value" text is centred on the object: <align=center> centres the caption under the label)
                    want = want | (1 << (Sets + vset));
                }
            }
            _menu._view.ApplyMask(hand, slot, want);
            TextMeshPro text = _menu._view.TextAt(textIndex);
            TextMeshPro valueText = valueIndex >= 0 ? _menu._view.TextAt(valueIndex) : null;
            if (text == null) return;
            float baseK = k * SubScale;
            float e = _menu._nav.HoverEase(_menu._nav._anim01, slotIndex, _menu._hands[hand].Hover == slot);
            int tp = MainTheme;
            // inside a prop's own menu the hover colour is the prop's thematic colour (not on the item that opens the menu: that one is on the list of props)
            if (IsPropKind(_menu._nav.PageKind(hand)) && _menu._registry.HasTheme[_menu._nav.PageArg(hand)] == 1) tp = _menu._nav.PageArg(hand);
            // the bookmarks bar (the star, the triangles, the bookmarks) and the breadcrumb always have the colour of the player's own options, whatever menu is open
            if (_menu._bookmarkBar.IsBookmarkSlot(slot) || slot == SlotStar || slot == SlotLeft || slot == SlotRight || _menu._crumbs.IsCrumbSlot(slot)) tp = MainTheme;
            Color hoverCol = new Color(_menu._registry.ThemeR[tp], _menu._registry.ThemeG[tp], _menu._registry.ThemeB[tp], 1f);
            Color flashCol = _menu._nav.FlashHighlight(hoverCol);   // the vivid version of this item's hover colour
            Color col;
            float scale;
            if (_menu._hands[hand].Flash == slot)
            {
                float f = _menu._nav.EaseOutCubic(Mathf.Clamp01((Time.time - _menu._hands[hand].FlashT) / MenuAfterSeconds));
                col = Color.Lerp(hoverCol, flashCol, f);
                scale = baseK * (HoverScale + (FlashScale - HoverScale) * f);
            }
            else
            {
                float pulse = Mathf.Clamp01(1f - (Time.time - _menu._nav._pulseT[slotIndex]) / PulseSeconds);
                col = Color.Lerp(Color.Lerp(Color.white, hoverCol, e), flashCol, pulse);
                scale = baseK * (1f + (HoverScale - 1f) * e + 0.3f * pulse);
            }
            if (still) scale = baseK;
            if (_menu._crumbs.IsCrumbSlot(slot)) scale *= CrumbScale;
            if ((flags & FlagDim) != 0) col = new Color(col.r * 0.5f, col.g * 0.5f, col.b * 0.5f, col.a);   // grayed out
            if (leftEdit && _menu._org._edDrag[hand] != 0) col = _menu._org.EditDragColor(hand, slot, col);
            Vector3 pos = _menu._layout._pos[slotIndex];
            if (slot == SlotTitle)
            {
                float progress = _menu._nav.TitleEnterProgress(hand);
                if (progress >= 0f)
                {
                    // the title eases from the item that opened the sub-menu to its place
                    pos = _menu._layout.PosAt(hand, Mathf.Lerp(_menu._hands[hand].EnterFx, _menu._layout._offsetX[slotIndex], progress), Mathf.Lerp(_menu._hands[hand].EnterFy, _menu._layout._offsetY[slotIndex], progress));
                    scale = baseK * (1f + (TitleScale - 1f) * progress);   // and it grows on its way
                }
                else scale = baseK * TitleScale;
            }
            else if (slot == SlotTitleOut)
            {
                float progress = _menu._nav.TitleOutProgress(hand);
                pos = _menu._layout.PosAt(hand, Mathf.Lerp(_menu._hands[hand].OutFx, _menu._hands[hand].OutTx, progress), Mathf.Lerp(_menu._hands[hand].OutFy, _menu._hands[hand].OutTy, progress));
                scale = baseK * (TitleScale + (1f - TitleScale) * progress);   // and it shrinks back
            }
            Quaternion rot = _menu._layout.TextRotation(hand, pos);
            _menu._view.CurveRadius = _menu._hands[hand].Radius;
            float lift = MenuLift * baseK * Mathf.Max(0f, scale / baseK - 1f) / (HoverScale - 1f);
            if (still) lift = 0f;
            bool knock = _menu._bookmarkBar.IsBookmarkSlot(slot) && _menu._plates.IsCurrentBookmarkSlot(hand, slot);
            if (_menu._bookmarkBar.IsBookmarkSlot(slot)) _menu._view.SetKnock(FreehandMenuView.TextIndex(set, hand, 0, slot), text, set, knock);
            if (isItem && (flags & FlagDesc) != 0)
            {
                _menu._view.Place(textIndex, text, label, col, baseK * DescScale, pos, rot, lift);   // a description: smaller, never grows
                if (_menu._settings._options.Background > 0)
                {
                    float dw, dh;
                    _menu._view.Measure(text, slotIndex * 2, label, out dw, out dh);
                    float ds = baseK * DescScale;
                    _menu._plates.RectLocal(hand, slot, pos, (dw + 2f * RectPad) * ds, (dh + 2f * RectPadV) * ds, ds, lift);
                }
                return;
            }
            if (!settings && sideAlign != 2 && !choiceRow)
            {
                if (big && _menu._bigIcons.ShowBigIcon(hand, slot, scale, pos, rot, lift)) col = new Color(col.r, col.g, col.b, 0f);   // the picture is there: the stand-in text is not seen
                _menu._view.Place(textIndex, text, label, col, scale, pos, rot, lift);
                if (knock) _menu._view.ShowPlate(hand, text, slotIndex * 2, label, col, scale, pos, rot, lift, _menu._hands[hand].Radius);
                if (valueText != null)
                {
                    Vector3 cp = pos + (rot * Vector3.down) * (0.035f * scale);
                    PlaceOnSphere(hand, valueIndex, valueText, _menu._strings.Join("<align=center><i>", caption, "</i></align>"), col, scale * 0.5f, cp, lift);   // half size, italic, 0.035 below (as in IK Grab)
                }
                if (!knock && _menu._settings._options.Background > 0)
                {
                    // one rectangle for the label and, when there is one, the caption under it
                    float labelWidth, labelHeight;
                    _menu._view.Measure(text, slotIndex * 2, label, out labelWidth, out labelHeight);
                    float width = (labelWidth + 2f * RectPad) * scale;
                    float top = (labelHeight * 0.5f + RectPadV) * scale;
                    float bottom = -top;
                    if (valueText != null)
                    {
                        float cw, ch;
                        _menu._view.Measure(valueText, slotIndex * 2 + 1, caption, out cw, out ch);
                        width = (Mathf.Max(labelWidth, cw * 0.5f) + 2f * RectPad) * scale;
                        bottom = -(0.035f * scale + (ch * 0.25f + RectPadV) * scale);
                    }
                    _menu._plates.RectLocal(hand, slot, pos + (rot * Vector3.up) * ((top + bottom) * 0.5f), width, top - bottom, scale, lift);
                }
                return;
            }
            Vector3 right = rot * Vector3.right;
            if (choiceRow)
            {
                Vector3 cpos = pos + right * (0.03f * baseK + 0.1f * scale);
                PlaceOnSphere(hand, textIndex, text, label, col, scale, cpos, lift);
                float cpw = 0f;
                float cph = 0f;
                if (valueText != null)
                {
                    _menu._view.Measure(valueText, slotIndex * 2 + 1, caption, out cpw, out cph);
                    PlaceOnSphere(hand, valueIndex, valueText, _menu._strings.Join("<i>", caption, "</i>"), col, scale * 0.5f, pos + right * (0.03f * baseK + 0.25f * cpw * scale) + (rot * Vector3.down) * (0.035f * scale), lift);   // left-aligned under the label
                }
                if (_menu._settings._options.Background > 0)
                {
                    float cw, ch;
                    _menu._view.Measure(text, slotIndex * 2, label, out cw, out ch);
                    float rw2 = Mathf.Max(cw, cpw * 0.5f);
                    float dn = valueText != null ? 0.035f * scale + (cph * 0.25f + RectPadV) * scale - (ch * 0.5f + RectPadV) * scale : 0f;   // how much lower the bottom edge goes for the caption
                    _menu._plates.RectLocal(hand, slot, pos + right * (0.03f * baseK + 0.5f * rw2 * scale) - (rot * Vector3.up) * (dn * 0.5f), (rw2 + 2f * RectPad) * scale, (ch + 2f * RectPadV) * scale + dn, scale, lift);   // left-aligned: from the box's left edge
                }
                return;
            }
            if (sideAlign == 2)
            {
                Vector3 rpos = pos - right * (0.03f * baseK + 0.1f * scale);
                PlaceOnSphere(hand, textIndex, text, label, col, scale, rpos, lift);
                float rcw = 0f;
                float rch = 0f;
                if (valueText != null)
                {
                    _menu._view.Measure(valueText, slotIndex * 2 + 1, caption, out rcw, out rch);
                    PlaceOnSphere(hand, valueIndex, valueText, _menu._strings.Join("<i>", caption, "</i>"), col, scale * 0.5f, pos - right * (0.03f * baseK + 0.25f * rcw * scale) + (rot * Vector3.down) * (0.035f * scale), lift);   // right-aligned under the label
                }
                if (_menu._settings._options.Background > 0)
                {
                    float rw, rh;
                    _menu._view.Measure(text, slotIndex * 2, label, out rw, out rh);
                    float rw2 = Mathf.Max(rw, rcw * 0.5f);
                    float dn = valueText != null ? 0.035f * scale + (rch * 0.25f + RectPadV) * scale - (rh * 0.5f + RectPadV) * scale : 0f;
                    _menu._plates.RectLocal(hand, slot, pos - right * (0.03f * baseK + 0.5f * rw2 * scale) - (rot * Vector3.up) * (dn * 0.5f), (rw2 + 2f * RectPad) * scale, (rh + 2f * RectPadV) * scale + dn, scale, lift);   // right-aligned: up to the box's right edge
                }
                return;
            }
            float off = 0.03f * baseK + 0.1f * scale;   // the text boxes are 0.2 wide at scale 1: their inner edge sits 0.03 from the item's place
            PlaceOnSphere(hand, textIndex, text, label, col, scale, pos - right * off, lift);
            if (valueText != null) PlaceOnSphere(hand, valueIndex, valueText, value, col, scale, pos + right * off, lift);
            if (_menu._settings._options.Background > 0)
            {
                // a settings row: the label (right-aligned, ending 0.03 left of the place) and the value (left-aligned, starting 0.03 right of it) share ONE rectangle
                float labelWidth, labelHeight;
                _menu._view.Measure(text, slotIndex * 2, label, out labelWidth, out labelHeight);
                float valueWidth = 0f;
                float vh = labelHeight;
                if (valueText != null) _menu._view.Measure(valueText, slotIndex * 2 + 1, value, out valueWidth, out vh);
                float gap = valueText != null ? 0.06f * baseK : 0.03f * baseK;   // (without a value the rectangle ends 0.03 right of the label)
                float width = gap + (labelWidth + valueWidth) * scale + 2f * RectPad * scale;
                float cx = valueText != null ? (valueWidth - labelWidth) * 0.5f * scale : (-0.03f * baseK - labelWidth * scale) * 0.5f + 0.015f * baseK;
                _menu._plates.RectLocal(hand, slot, pos + right * cx, width, (Mathf.Max(labelHeight, vh) + 2f * RectPadV) * scale, scale, lift);
            }
        }

        // The desktop pointer: the cursor of the hand (as in VR) where the aim ray from the eye meets the sphere the menu lies on, moved a little towards the eye along that ray.
        private const float DesktopDotScale = 0.5f;   // the desktop cursor is half the size of the VR cursor

        internal void ShowPointer(int hand, Vector3 eye, float k, bool on)
        {
            if (!on || _menu._hands[hand].AimOk == 0)
            {
                _menu._dots.ShowDot(hand, false, Vector3.zero, 1f);
                return;
            }
            Vector3 hit = _menu._hands[hand].AimHit;
            Vector3 toEye = eye - hit;
            float dist = toEye.magnitude;
            Vector3 pos = dist > 0.0001f ? hit + (toEye / dist) * (MenuLift * k) : hit;
            _menu._dots.ShowDot(hand, true, pos, DesktopDotScale);
        }


        // The faint background of the menu: a soft radial shade centred on the page that is open (its centre of mass), and a smaller one that follows the cursor; where they overlap their
        // opacities add up, no higher than the background's peak. Under everything the menu draws.
        private const float GlowRadius = 0.5f;         // metres at menu scale 1
        private const float CursorGlowRadius = 0.15f;  // metres at menu scale 1

        internal void ShowGlow(int hand)
        {
            _menu._centering.PageCenter(hand, out float x, out float y);
            // counted from the sphere's anchor, which stays when the page changes (the start of the layout does not, with Keep menus centred)
            float shiftX = _menu._centering.StartShiftX(hand), shiftY = _menu._centering.StartShiftY(hand);
            float u = x + shiftX, v = y + shiftY;
            float since = Time.time - _menu._hands[hand].GlowAt;
            if (since >= 0f && since < _menu._hands[hand].GlowSeconds)
            {
                // the page just changed: it eases from where it was, like the title
                float progress = _menu._nav.Smoothstep(since / _menu._hands[hand].GlowSeconds);
                u = Mathf.Lerp(_menu._hands[hand].GlowFromU, u, progress);
                v = Mathf.Lerp(_menu._hands[hand].GlowFromV, v, progress);
            }
            _menu._hands[hand].ShownShiftX = shiftX;
            _menu._hands[hand].ShownShiftY = shiftY;
            _menu._hands[hand].GlowU = u;
            _menu._hands[hand].GlowV = v;
            Vector3 pos = _menu._layout.PosAt(hand, u - shiftX, v - shiftY);
            float k = _menu._hands[hand].MScale;
            float strength = _menu._settings._options.MenuBackground / 100f;   // Background opacity; at 0 it is not drawn
            _menu._view.ShowGlow(hand, strength > 0f, pos, _menu._layout.TextRotation(hand, pos), 2f * GlowRadius * k, _menu._hands[hand].Radius, CursorGlowRadius * k, strength);
        }

        // The line from the hovered prop sub-menu (in the list of props) or from its title (when it is open) to the world position of the transform the prop gave to AddRoot (read now, every frame it is shown).
        // It respects the depth buffer. It hides when the aim leaves, and after entering the sub-menu until the aim has left the title.
        private void ShowAnchor(int hand)
        {
            int slot = _menu._hands[hand].Hover;
            int kind = _menu._nav.PageKind(hand);
            if (slot != SlotTitle) _menu._hands[hand].AnchorHold = 0;
            int propIndex = -1;
            if (_menu._hands[hand].Flash < 0 && slot >= 0)
            {
                if (kind == KindProps && slot < _menu._registry.OrderCount) propIndex = _menu._registry.Order[slot];
                else if (kind == KindProp && slot == SlotTitle && _menu._hands[hand].AnchorHold == 0) propIndex = _menu._nav.PageArg(hand);
            }
            bool on = false;
            Vector3 a = Vector3.zero;
            Vector3 b = Vector3.zero;
            if (propIndex >= 0 && _menu._registry.Prop[propIndex] != null && _menu._registry.Anchor[propIndex] != null)
            {
                b = _menu._registry.Anchor[propIndex].position;
                a = _menu._layout._pos[hand * Slots + slot];
                on = true;
            }
            _menu._view.ShowCap(CapAnchor + hand, on, a, b);
            _menu._view.ShowCap(CapAnchorShadow + hand, on, a, b);
        }

        // A text whose box is moved sideways from the item's place (left / right aligned, captions) would leave the sphere along the tangent: its place is put back on the sphere and it faces
        // the player from THERE, so that the curve of its glyphs (FreehandMenuText.shader bends them around the text's own origin) follows the sphere.
        internal void PlaceOnSphere(int hand, int index, TextMeshPro textMesh, string text, Color col, float scale, Vector3 pos, float lift)
        {
            Vector3 q = _menu._layout.OnSphere(hand, pos);
            _menu._view.Place(index, textMesh, text, col, scale, q, _menu._layout.TextRotation(hand, q), lift);
        }

        private void HideMenu(int hand)
        {
            if (_menu._hands[hand].NetSent == 1)
            {
                _menu._mirror.SendMenu(hand, false);
                _menu._hands[hand].NetSent = 0;
            }
            _menu._controls.SetHandBlock(hand, false);
            // closed from here on; only what it showed stays a moment longer, fading out (StepClose)
            _menu._view.BeginFadeOut(hand, FadeIn(hand));
            _closing[hand] = true;
            _fadeAt[hand] = Time.time;
            _menu._hands[hand].Drawn = 0;
            _menu._avatarRows._avRefreshAt[hand] = 0f;   // its rows are read again as soon as the menu opens
            _menu._hands[hand].Hover = -1;
            _menu._hands[hand].Flash = -1;
            _menu._hands[hand].CloseAt = -1f;
            _menu._nav.ResetTitleAnimation(hand);
            for (int i = 0; i < Slots; i++) _menu._nav._anim01[hand * Slots + i] = 0f;
            _menu._slider.EndDrag(hand);
            _menu._slider.HideSlider(hand);
            _menu._bigIcons.HideBigIcons(hand, 0);
            _menu._view.ShowCap(CapAnchor + hand, false, Vector3.zero, Vector3.zero);
            _menu._view.ShowCap(CapAnchorShadow + hand, false, Vector3.zero, Vector3.zero);
            _menu._dots.ShowDot(hand, false, Vector3.zero, 1f);
        }

        // A menu fades in when it opens and out when it closes.
        private const float FadeSeconds = 0.07f;
        private readonly float[] _fadeAt = new float[2];     // when the fade of the hand's menu began: it opened, or (while _closing) it closed
        private readonly bool[] _closing = new bool[2];      // closed, still fading out

        private float FadeIn(int hand) => Mathf.Clamp01((Time.time - _fadeAt[hand]) / FadeSeconds);

        private void StepClose(int hand)
        {
            float left = 1f - (Time.time - _fadeAt[hand]) / FadeSeconds;
            if (left > 0f) _menu._view.FadeOut(hand, left);
            else FinishClose(hand);
        }

        private void FinishClose(int hand)
        {
            if (!_closing[hand]) return;
            _closing[hand] = false;
            _menu._view.BeginPlate(hand);
            _menu._view.EndPlate(hand);
            for (int i = 0; i < Slots; i++) _menu._view.ApplyMask(hand, i, 0);
            _menu._view.ShowGlow(hand, false, Vector3.zero, Quaternion.identity, 0f, 0f, 0f, 0f);
        }
    }
}
