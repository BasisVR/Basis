// The slider page (the line, the disc and its value) of the Freehand menu: snapping, dragging with the aim or the thumbstick, and drawing.
// The menu holds it as _slider.
using HVR.Vixxy;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandColorPickerWidget;
using static HVR.Freehand.Internal.FreehandNavigation;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandSliderWidget
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandSliderWidget(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Constants ----
        internal const float SliderStart = 0.22f;           // the line starts this far right of < Back
        internal const float SliderLen = 0.30f;             // its length (metres at menu scale 1)
        internal const float SliderApplySeconds = 0.05f;    // the value is applied this often while dragging, and once more at the release
        private const int Discs = 6;
        internal const int DiscGhost = 2;

        // ---- State ----
        internal GameObject[] _disc;

        // Called from Start.
        internal void InitUISlider()
        {
            _disc = new GameObject[Discs];
            _menu._colorPicker.InitUIColorPicker();
            for (int i = 0; i < Discs; i++) _disc[i] = _menu.menuDiscRoot.GetChild(i).gameObject;
        }

        // ---- sliders ----

        internal float SliderFraction(HVRVixxyMenuItem item)
        {
            float lo = FreehandVixxy.MinValue(item);
            float hi = FreehandVixxy.MaxValue(item);
            return hi > lo ? Mathf.Clamp01((item.GetValue() - lo) / (hi - lo)) : 0f;
        }

        // Snap sliders: near the snap points (a deadzone of 1.5% of the range on each side) the value is exactly the snap point; "every 1%" always rounds. A value that already exists is never
        // snapped: only the aim of a drag goes through here.
        internal float SnapFraction(float f)
        {
            if (_menu._settings._options.Snap == 0) return f;
            if (_menu._settings._options.Snap == 4) return Mathf.RoundToInt(f * 100f) / 100f;
            float dz = 0.015f;
            if (_menu._settings._options.Snap == 1) return Mathf.Abs(f - 0.5f) < dz ? 0.5f : f;
            if (_menu._settings._options.Snap == 2)
            {
                for (int q = 1; q <= 3; q++)
                {
                    if (Mathf.Abs(f - q * 0.25f) < dz) return q * 0.25f;
                }
                return f;
            }
            float t = _menu._settings._options.Snap == 5 ? Mathf.RoundToInt(f * 20f) / 20f : Mathf.RoundToInt(f * 10f) / 10f;   // every 10% or 5%, 0% and 100% included
            return Mathf.Abs(f - t) < dz ? t : f;
        }

        internal int SliderPercent(int hand)
        {
            FreehandOwnSlider own = _menu._own.SliderOf(hand);
            if (own != null) return _menu._input[hand].Drag == 1 ? Mathf.RoundToInt(_menu._input[hand].DragFrac * 100f) : own.Get();
            if (_menu._nav.PageKind(hand) == KindPropSlider)
            {
                int at = _menu._bookmarkBar.PageSliderItem(hand);
                if (at < 0) return 0;
                return Mathf.RoundToInt((_menu._input[hand].Drag == 1 ? _menu._input[hand].DragFrac : _menu._registry.SliderFraction(at)) * 100f);
            }
            HVRVixxyMenuItem item = _menu._avatarRows.PageItem(hand);
            if (item == null) return 0;
            return Mathf.RoundToInt((_menu._input[hand].Drag == 1 ? _menu._input[hand].DragFrac : SliderFraction(item)) * 100f);
        }

        private void ApplySlider(int hand)
        {
            FreehandOwnSlider own = _menu._own.SliderOf(hand);
            if (own != null)
            {
                own.Set(Mathf.RoundToInt(_menu._input[hand].DragFrac * 100f));
                return;
            }
            if (_menu._nav.PageKind(hand) == KindPropSlider)
            {
                int at = _menu._bookmarkBar.PageSliderItem(hand);
                if (at >= 0) _menu._propHost.MoveSlider(hand, at / FreehandMenuRegistry.MaxItems, at, _menu._input[hand].DragFrac);
                return;
            }
            int fa = _menu._favs.FavPageIndex(hand);
            if (fa >= 0)
            {
                try { FreehandSettingFavourites.SetNormalized(fa, _menu._input[hand].DragFrac); }
                catch (System.Exception e) { BasisDebug.Log("[FreehandMenu] The favourite could not be set: " + e.Message, BasisDebug.LogTag.Avatar); }
                return;
            }
            HVRVixxyMenuItem item = _menu._avatarRows.PageItem(hand);
            if (item == null) return;
            float lo = FreehandVixxy.MinValue(item);
            float hi = FreehandVixxy.MaxValue(item);
            item.ApplyValue(lo + _menu._input[hand].DragFrac * (hi - lo));
        }

        // Reset value (the thumbstick click of the hand in VR, the middle mouse button on the desktop): on a slider page of ours that has a default, or on a hovered row of ours that has one, it opens
        // the "Reset to default?" page (Yes / No) in place of the page; Yes does the reset and goes back. Returns true when the press was used (the thumbstick click then does not close the menu).
        internal readonly System.Action[] _resetPending = new System.Action[2];

        internal bool ResetPress(int hand)
        {
            System.Action reset = null;
            FreehandOwnSlider own = _menu._own.SliderOf(hand);
            if (own != null)
            {
                reset = own.Reset;
            }
            else
            {
                FreehandOwnItem row = _menu._menus.OwnItemAt(hand, _menu._hands[hand].Hover);
                if (row != null) reset = row.Reset;
            }
            if (reset == null) return false;
            if (_menu._input[hand].Drag == 1) return true;
            _resetPending[hand] = reset;
            _menu._own.OpenConfirmReset(hand, _menu._hands[hand].Hover >= 0 ? _menu._hands[hand].Hover : 0);
            return true;
        }

        internal void StartDrag(int hand)
        {
            FreehandOwnSlider own = _menu._own.SliderOf(hand);
            if (own != null)
            {
                _menu._input[hand].Drag = 1;
                _menu._input[hand].DragFrac = own.Get() / 100f;
                _menu._input[hand].DragAt = 0f;
                _menu._input[hand].DragSet = 0;
                return;
            }
            int fd = _menu._favs.FavPageIndex(hand);
            if (fd >= 0)
            {
                _menu._input[hand].Drag = 1;
                _menu._input[hand].DragFrac = _menu._favs.FavFraction(fd);
                _menu._input[hand].DragAt = 0f;
                _menu._input[hand].DragSet = 0;
                return;
            }
            if (_menu._nav.PageKind(hand) == KindPropSlider)
            {
                int at = _menu._bookmarkBar.PageSliderItem(hand);
                if (at < 0) return;
                _menu._input[hand].Drag = 1;
                _menu._input[hand].DragFrac = _menu._registry.SliderFraction(at);
                _menu._input[hand].DragAt = 0f;
                _menu._input[hand].DragSet = 0;
                _menu._propHost.BeginSlider(hand, at);
                return;
            }
            HVRVixxyMenuItem item = _menu._avatarRows.PageItem(hand);
            if (item == null) return;
            _menu._input[hand].Drag = 1;
            _menu._input[hand].DragFrac = SliderFraction(item);
            _menu._input[hand].DragAt = 0f;
            _menu._input[hand].DragSet = 0;
        }

        // The trigger / mouse button was released (or the page changed, or the menu closed): the value is applied one last time.
        internal void EndDrag(int hand)
        {
            FreehandOwnColor col = _menu._own.ColorOf(hand);
            if (_menu._input[hand].Drag == 1 && col != null && _menu._input[hand].DragSet == 1) col.Commit?.Invoke();
            _menu._org._edDrag[hand] = 0;   // an Avatar edit drag that is not released by the trigger (the menu closed, the page changed) is cancelled
            if (_menu._input[hand].Drag == 0) return;
            if (_menu._nav.IsSliderPage(hand) && _menu._input[hand].DragSet == 1) ApplySlider(hand);
            if (_menu._nav.PageKind(hand) == KindPropSlider)
            {
                int at = _menu._bookmarkBar.PageSliderItem(hand);
                if (at >= 0) _menu._propHost.EndSlider(hand, at, _menu._input[hand].DragSet == 1);
            }
            _menu._input[hand].Drag = 0;
            _menu._avatarRows._avRefreshAt[0] = 0f;
            _menu._avatarRows._avRefreshAt[1] = 0f;
        }

        // Where the aim is along the line, 0 (left end) to 1 (right end): in flat layout coordinates the line runs along x from ax + SliderStart.
        private float AimFraction(int hand, float anchorX, float fallback)
        {
            if (_menu._hands[hand].AimOk == 0) return fallback;
            return Mathf.Clamp01((_menu._hands[hand].AimX - (anchorX + SliderStart)) / SliderLen);
        }

        // Draws the slider of the current page (line, disc) and moves the value while it is dragged.
        internal void ShowSlider(int hand, float k)
        {
            if (_menu._nav.IsColorPage(hand))
            {
                _menu._colorPicker.ShowColorPage(hand, k);
                return;
            }
            _menu._colorPicker.HideHue(hand);
            if (!_menu._nav.IsSliderPage(hand))
            {
                HideSlider(hand);
                return;
            }
            FreehandOwnSlider own = _menu._own.SliderOf(hand);
            bool bg = own != null;   // a slider of ours (Appearance): no Avatar item, a value of its own
            int ps = _menu._bookmarkBar.PageSliderItem(hand);
            int fv = bg || ps >= 0 ? -1 : _menu._favs.FavPageIndex(hand);
            HVRVixxyMenuItem item = bg || ps >= 0 || fv >= 0 ? null : _menu._avatarRows.PageItem(hand);
            if (!bg && ps < 0 && item == null && fv < 0)
            {
                HideSlider(hand);
                return;
            }
            float anchorX = _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth];
            float anchorY = _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth];
            Vector3 pL = _menu._layout.PosAt(hand, anchorX + SliderStart, anchorY);
            Vector3 pR = _menu._layout.PosAt(hand, anchorX + SliderStart + SliderLen, anchorY);
            float cur = bg ? own.Get() / 100f : ps >= 0 ? _menu._registry.SliderFraction(ps) : (fv >= 0 ? _menu._favs.FavFraction(fv) : SliderFraction(item));
            if (_menu._input[hand].Drag == 1)
            {
                float aimed = _menu._input[hand].StickDrag == 1 ? _menu._input[hand].StickFrac : AimFraction(hand, anchorX, _menu._input[hand].DragFrac);   // (Allow thumbstick select: the angle of the thumbstick)
                // Snap sliders only concerns sliders that read 0% to 100%: a slider of metres, degrees or a range such as 0% to 150% is not snapped
                _menu._input[hand].DragFrac = (fv >= 0 && _menu._favs._favPercent[fv] == 0) || (ps >= 0 && !_menu._registry.SliderIsPercent(ps)) ? aimed : SnapFraction(aimed);
                _menu._input[hand].DragSet = 1;
                if (Time.time >= _menu._input[hand].DragAt)
                {
                    _menu._input[hand].DragAt = Time.time + SliderApplySeconds;
                    ApplySlider(hand);
                }
                cur = _menu._input[hand].DragFrac;
            }
            _menu._view.ShowCap(CapSlider + hand, true, pL, pR);
            _menu._view.ShowCap(CapSliderShadow + hand, true, pL, pR);
            GameObject disc = _disc[hand];
            if (!disc.activeSelf) disc.SetActive(true);
            Vector3 center = (pL + pR) * 0.5f;
            Quaternion rot = _menu._layout.TextRotation(hand, center);
            // the disc's middle is at the end of the line at 0% and 100%
            disc.transform.SetPositionAndRotation(Vector3.Lerp(pL, pR, cur) + (rot * Vector3.back) * (MenuLift * k), rot);
            disc.transform.localScale = new Vector3(k, k, k);
        }

        internal void HideSlider(int hand)
        {
            _menu._colorPicker.HideHue(hand);
            _menu._view.ShowCap(CapSlider + hand, false, Vector3.zero, Vector3.zero);
            _menu._view.ShowCap(CapSliderShadow + hand, false, Vector3.zero, Vector3.zero);
            if (_disc[hand].activeSelf) _disc[hand].SetActive(false);
        }

        // How far inside the slider's area the aim is (same scale as AimScore): the whole line, with some room around it.
        internal float SliderScore(int hand)
        {
            return _menu._aim.AimScore(hand, _menu._layout._offsetX[hand * Slots + 1], _menu._layout._offsetY[hand * Slots + 1], SliderLen * 0.5f + 0.03f, MenuHalfHeight);
        }
    }
}
