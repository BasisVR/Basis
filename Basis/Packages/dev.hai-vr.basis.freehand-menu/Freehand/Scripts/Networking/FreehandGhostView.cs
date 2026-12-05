// The other players' menus as this client sees them ("Show menu to other users"): what their slots say (FreehandGhosts) and their text objects, drawn each frame as read-only copies in this player's language.
using TMPro;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandMirroring;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPacket;
using static HVR.Freehand.Internal.FreehandPlates;
using static HVR.Freehand.Internal.FreehandSettings;
using static HVR.Freehand.Internal.FreehandSliderWidget;
using static HVR.Freehand.Internal.FreehandNetSlots;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandGhostView
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandGhostView(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        internal FreehandGhosts _ghosts;        // the other players' menus drawn here (null until the network starts): their state and what their slots say
        internal TextMeshPro[] _ghostText;
        private TMP_FontAsset[] _setFont;
        internal Material[] _setMat;
        internal bool _shadowMade;              // _setMat holds the shadow materials (CheckShadow)
        internal int[] _ghostTextSet;           // per ghost text object: the font set it uses now, and its alignment
        private int[] _ghostTextAlign;

        // A ghost whose packets and the local settings it is drawn with have not changed for GhostSettleSeconds (longer than any of its animations) is not drawn again: it stays as it is.
        internal const float GhostSettleSeconds = 1f;
        private readonly float[] _drawnAt = new float[Ghosts];      // per ghost: when it was last drawn (-1: never, since it was taken)
        private readonly float[] _changeSeen = new float[Ghosts];   // per ghost: the ChangedAt its drawing started from, and when that drawing started (its animations run from then)
        private readonly float[] _drawingSince = new float[Ghosts];
        private int _drawnSettings = -1;                            // the local settings the ghosts were last drawn with (see DrawGhosts)
        private int _drawnLang = -1;
        private float _drawnBright = -1f;
        private int _drawnBackground = -1;
        private readonly string[] _radioOf = new string[Ghosts * Slots];     // per ghost slot: a label with its radio icon in front, and what it was made from
        private readonly string[] _radioLabel = new string[Ghosts * Slots];
        private readonly int[] _radioFlags = new int[Ghosts * Slots];

        // Finds the text objects of the copies in the prefab (menuGhostRoot) and starts with no copy at all.
        internal void InitGhosts()
        {
            for (int ghost = 0; ghost < Ghosts; ghost++) _drawnAt[ghost] = -1f;
            _setFont = new TMP_FontAsset[Sets];
            _setMat = new Material[Sets];
            for (int i = 0; i < Sets; i++)
            {
                _menu.menuGhostRoot.GetChild(Ghosts * Slots * 2 + i).TryGetComponent(out TextMeshPro tmpl);   // the font and the depth-tested material of this set (other players' menus respect Z)
                _setFont[i] = tmpl.font;
                _setMat[i] = tmpl.fontSharedMaterial;
            }
            int ghostSlots = Ghosts * Slots;
            _ghostText = new TextMeshPro[ghostSlots * 2];
            _menu._plates._gknock = new byte[ghostSlots * 2];
            for (int i = 0; i < ghostSlots * 2; i++) _menu.menuGhostRoot.GetChild(i).TryGetComponent(out _ghostText[i]);
            _ghosts = new FreehandGhosts();
            _ghostTextSet = new int[ghostSlots * 2];
            _ghostTextAlign = new int[ghostSlots * 2];
            for (int i = 0; i < ghostSlots * 2; i++)
            {
                _ghostTextSet[i] = -1;
                _ghostTextAlign[i] = -1;
            }
        }

        internal void FreeAllGhosts()
        {
            if (_ghosts == null) return;
            for (int ghost = 0; ghost < Ghosts; ghost++) if (_ghosts.State[ghost].Id >= 0) FreeGhost(ghost);
        }

        internal void FreeGhost(int ghost)
        {
            _ghosts.Release(ghost);
            _drawnAt[ghost] = -1f;
            _menu._view.BeginPlate(2 + ghost);
            _menu._view.EndPlate(2 + ghost);
            HideGhostSlider(ghost);
            HideGhostCursor(ghost);
            for (int slot = 0; slot < Slots; slot++) HideGhostSlot(ghost, slot);
        }

        private void HideGhostSlot(int ghost, int slot)
        {
            HideGhostPart(ghost, slot, 0);
            HideGhostPart(ghost, slot, 1);
        }

        private void HideGhostPart(int ghost, int slot, int part)
        {
            TextMeshPro text = _ghostText[(ghost * Slots + slot) * 2 + part];
            if (text != null && text.gameObject.activeSelf) text.gameObject.SetActive(false);
        }

        // A font set loaded from Addressables arrived: the texts of that set take it, and every ghost is drawn again (also for the widths of what the English set draws).
        internal void UseFontSet(int set)
        {
            _drawnSettings = -1;
            FreehandFontSets.Set loaded = _menu._view.FontSet(set);
            if (loaded == null || _setFont == null) return;
            _setFont[set] = loaded.Font;
            _setMat[set] = _menu._view.GhostMaterialArrived(set, loaded.Ghost, _shadowMade);
            for (int i = 0, iEnd = _ghostText.Length; i < iEnd; i++)
            {
                TextMeshPro text = _ghostText[i];
                if (_ghostTextSet[i] != set || text == null) continue;
                text.font = _setFont[set];
                text.fontSharedMaterial = _menu._plates._gknock[i] == 1 ? _menu._view.KnockGhostMaterial(set) : _setMat[set];
            }
        }

        // Something these texts depend on changed that the checks of DrawGhosts do not see: they are laid out again.
        internal void Redraw()
        {
            _drawnSettings = -1;
        }

        // The English set's texts that are shown are made again: the fonts that draw what the English font cannot have changed their order.
        internal void RedrawEnglishTexts()
        {
            _drawnSettings = -1;   // (and laid out again)
            for (int i = 0, iEnd = _ghostText.Length; i < iEnd; i++)
            {
                TextMeshPro text = _ghostText[i];
                if (_ghostTextSet[i] == FreehandTranslations.SetLatin && text != null) _menu._view.RedrawEnglishText(text);
            }
        }

        // ---- drawing the other players' menus ----

        internal void DrawGhosts()
        {
            // the local settings the ghosts are drawn with: when one changes, every ghost is drawn again
            bool settingsSame = _drawnSettings == _menu._settingsFile.Version && _drawnLang == _menu._translations.Lang && _drawnBright == _menu._settings.BrightFactor() && _drawnBackground == _menu._settings._options.Background;
            _drawnSettings = _menu._settingsFile.Version;
            _drawnLang = _menu._translations.Lang;
            _drawnBright = _menu._settings.BrightFactor();
            _drawnBackground = _menu._settings._options.Background;
            for (int ghost = 0; ghost < Ghosts; ghost++)
            {
                if (_ghosts.State[ghost].Id < 0) continue;
                if (Time.time - _ghosts.State[ghost].HeardAt > GhostExpire)
                {
                    FreeGhost(ghost);
                    continue;
                }
                DrawGhostCursor(ghost);   // (every frame: it moves while the rest of the menu is settled)
                if (_drawnAt[ghost] < 0f || _changeSeen[ghost] != _ghosts.ChangedAt[ghost])
                {
                    _changeSeen[ghost] = _ghosts.ChangedAt[ghost];
                    _drawingSince[ghost] = Time.time;
                }
                else if (settingsSame && Time.time - _drawingSince[ghost] > GhostSettleSeconds) continue;   // drawn every frame for longer than its animations last since it changed: it stays as it is
                _drawnAt[ghost] = Time.time;
                _menu._view.BeginPlate(2 + ghost);
                DrawGhost(ghost);
                _menu._view.EndPlate(2 + ghost);
                DrawGhostSlider(ghost);
            }
        }

        private void HideGhostCursor(int ghost)
        {
            _ghosts.State[ghost].CursorSize = 0f;
            _ghosts.State[ghost].CursorTrailing = false;
            _menu._view.ShowGhostCursor(ghost, false, Vector3.zero, Vector3.zero, Vector3.up, 0f, Vector3.zero);
        }

        // The sender's cursor, like this player's own (the ring and its trail) but hidden by what is in front of it, as the rest of that menu is.
        private void DrawGhostCursor(int ghost)
        {
            FreehandGhostState state = _ghosts.State[ghost];
            if (state.CursorSize <= 0f || state.Flash >= 0)
            {
                state.CursorTrailing = false;
                _menu._view.ShowGhostCursor(ghost, false, Vector3.zero, Vector3.zero, Vector3.up, 0f, Vector3.zero);
                return;
            }
            Vector3 p = GhostOnSphere(ghost, state.Start + state.MenuRot * state.CursorNow(Time.time) * state.MScale);
            float scale = state.CursorSize * state.MScale;
            Vector3 at = p - state.Start;
            state.CursorTrail = FreehandDots.Trail(state.CursorTrailing, state.CursorTrail, at, scale);
            state.CursorTrailing = true;
            _menu._view.ShowGhostCursor(ghost, true, p, state.Start + state.Normal * state.Radius, state.MenuRot * Vector3.up, scale, state.CursorTrail - at);
        }

        internal Vector3 GhostOnSphere(int ghost, Vector3 p)
        {
            return _menu._layout.ProjectOnSphere(_ghosts.State[ghost].Start, _ghosts.State[ghost].Normal, _ghosts.State[ghost].Radius, p);
        }

        // Texts and the disc of a ghost face away from the centre of its sphere, rolled to its up.
        private Quaternion GhostRotation(int ghost, Vector3 pos, Vector3 up)
        {
            return _menu._layout.FacingRotation(_ghosts.State[ghost].Start + _ghosts.State[ghost].Normal * _ghosts.State[ghost].Radius, _ghosts.State[ghost].Normal, pos, up);
        }

        internal void PlaceGhostText(int ghost, int slot, int part, string text, int set, int align, Color col, float scale, Vector3 pos, Quaternion rot, float lift)
        {
            int idx = (ghost * Slots + slot) * 2 + part;
            TextMeshPro textMesh = _ghostText[idx];
            if (textMesh == null) return;
            if (_ghostTextSet[idx] != set || _menu._plates._gknock[idx] != _menu._plates._ghostKnock)
            {
                _ghostTextSet[idx] = set;
                _menu._plates._gknock[idx] = _menu._plates._ghostKnock;
                _menu._view.NeedFontSet(set);
                textMesh.text = string.Empty;   // (given again below: the view looks at a text when it changes)
                textMesh.font = _setFont[set];
                textMesh.fontSharedMaterial = _menu._plates._ghostKnock == 1 ? _menu._view.KnockGhostMaterial(set) : _setMat[set];
            }
            if (_ghostTextAlign[idx] != align)
            {
                _ghostTextAlign[idx] = align;
                textMesh.alignment = align == 1 ? TextAlignmentOptions.Left : (align == 2 ? TextAlignmentOptions.Right : TextAlignmentOptions.Center);
            }
            if (!textMesh.gameObject.activeSelf) textMesh.gameObject.SetActive(true);
            _menu._view.CurveRadius = _ghosts.State[ghost].Radius;
            pos = GhostOnSphere(ghost, pos);   // a text moved sideways from the item's place goes back on the sphere and faces the player from there (see PlaceOnSphere)
            rot = _menu._layout.FacingRotation(_ghosts.State[ghost].Start + _ghosts.State[ghost].Normal * _ghosts.State[ghost].Radius, _ghosts.State[ghost].Normal, pos, rot * Vector3.up);
            _menu._plates._gpPos = pos;
            _menu._plates._gpRot = rot;
            _menu._view.GhostSet = set;
            _menu._view.Place(FreehandMenuView.GhostTextBase + idx, textMesh, text, col, scale, pos, rot, lift);
        }

        // A read-only copy of another player's open menu, written by THIS player's settings, never the sender's: the menu's own texts in this player's language, a prop's texts in the language
        // this player's "User-content language" picks among those the sender gave.
        private bool PickPropText(string[] tr, int defaultLang, out string text, out int lang)
        {
            text = null;
            lang = _menu._translations.Lang;
            if (tr == null) return false;
            int order = _menu._settings._options.ContentLanguage;
            if (FreehandContentLanguage.TriesCurrent(order)) text = tr[lang];
            if (text == null && FreehandContentLanguage.TriesEnglish(order))
            {
                lang = FreehandTranslations.LangEn;
                text = tr[lang];
            }
            if (text == null)
            {
                lang = defaultLang;
                text = tr[FreehandTranslations.Langs];
            }
            return text != null;
        }

        // The label of a ghost slot as this player reads it, and its font set: one of the menu's own keys, a prop's text as picked above, else the sender's text.
        internal string GhostLabel(int ghostSlot, out int set)
        {
            int key = _ghosts.Key[ghostSlot];
            if (key != NoKey)
            {
                set = LangSet(_menu._translations.Lang);
                return _menu._settings.IsDescKey(key) ? _menu._settings.DescriptionText(key) : _menu._translations.T(key);   // (a description is wrapped into lines here)
            }
            if (PickPropText(_ghosts.Tr[ghostSlot], _ghosts.DefLang[ghostSlot], out string text, out int lang))
            {
                set = LangSet(lang);
                return text;
            }
            set = LangSet(_ghosts.Lang[ghostSlot] & 127);
            return _ghosts.Text[ghostSlot];
        }

        // The same for its value.
        private string GhostValue(int ghostSlot, out int set)
        {
            if (_ghosts.VKey[ghostSlot] != NoKey)
            {
                set = LangSet(_menu._translations.Lang);
                return _menu._translations.T(_ghosts.VKey[ghostSlot]);
            }
            if (PickPropText(_ghosts.VTr[ghostSlot], _ghosts.VDefLang[ghostSlot], out string text, out int lang))
            {
                set = LangSet(lang);
                return text;
            }
            set = LangSet(_ghosts.VLang[ghostSlot]);
            return _ghosts.VText[ghostSlot];
        }

        internal void DrawGhost(int ghost)
        {
            _menu._plates.CheckShadow();
            float k = _ghosts.State[ghost].MScale;
            float baseK = k * SubScale;
            Vector3 right = _ghosts.State[ghost].MenuRot * Vector3.right;
            Vector3 up = _ghosts.State[ghost].MenuRot * Vector3.up;
            Color hoverCol = new Color(_ghosts.State[ghost].HoverR, _ghosts.State[ghost].HoverG, _ghosts.State[ghost].HoverB, 1f);
            int flashSlot = _ghosts.State[ghost].Flash;
            if (flashSlot >= 0 && Time.time - _ghosts.State[ghost].FlashT > MenuAfterSeconds + 0.3f) { flashSlot = -1; _ghosts.State[ghost].Flash = -1; }
            Color flashCol = _menu._nav.FlashHighlight(hoverCol);
            // a description (item 0) is written in this player's language: how many more lines it has here than in the sender's language, whose layout the places come from
            int descMore = 0;
            if (_ghosts.On[ghost * Slots] == 1 && (_ghosts.Lang[ghost * Slots] & 128) != 0 && _menu._settings.IsDescKey(_ghosts.Key[ghost * Slots])) descMore = _menu._settings.DescriptionLines(_ghosts.Key[ghost * Slots]) - _menu._settings.DescriptionLinesIn(_ghosts.Key[ghost * Slots], _ghosts.Lang[ghost * Slots] & 127);
            for (int slot = 0; slot < Slots; slot++)
            {
                int ghostSlot = ghost * Slots + slot;
                if (slot == SlotTitleOut && _ghosts.On[ghostSlot] == 1 && Time.time - _ghosts.State[ghost].OutT >= OutSeconds) _ghosts.On[ghostSlot] = 0;   // the title arrived
                if (_ghosts.On[ghostSlot] == 0 || (flashSlot >= 0 && slot != flashSlot))
                {
                    if (_ghosts.On[ghostSlot] == 0) _ghosts.Anim[ghostSlot] = 0f;
                    HideGhostSlot(ghost, slot);
                    continue;
                }
                int flags = _ghosts.Flags[ghostSlot];
                _menu._plates._ghostKnock = (flags & NetCurrent) != 0 ? (byte)1 : (byte)0;
                bool settings = (flags & NetSettings) != 0;
                bool still = (flags & NetStill) != 0;
                bool choiceRow = (flags & NetChoice) != 0;
                string label = GhostLabel(ghostSlot, out int lset);
                if ((flags & (NetBullet | NetRadioOff)) != 0) label = RadioLabel(ghostSlot, flags, label);
                float gx = _ghosts.X[ghostSlot];
                float gy = _ghosts.Y[ghostSlot];
                if (descMore != 0 && slot < SlotBack)
                {
                    // the description has more or fewer lines here than where the sender laid the page out: its top stays, the items under it move
                    gy -= slot == 0 ? descMore * DescLine * 0.5f : descMore * DescLine;
                }
                float tmul = 1f;
                if (slot == SlotTitle)
                {
                    tmul = TitleScale;
                    float d = Time.time - _ghosts.State[ghost].EnterT;
                    if (d >= 0f && d < EnterSeconds)
                    {
                        float progress = _menu._nav.Smoothstep(d / EnterSeconds);
                        gx = Mathf.Lerp(_ghosts.X[ghost * Slots + SlotBack], gx, progress);   // from the item that opened the sub-menu (where its < Back is)
                        gy = Mathf.Lerp(_ghosts.Y[ghost * Slots + SlotBack], gy, progress);
                        tmul = 1f + (TitleScale - 1f) * progress;
                    }
                }
                else if (slot == SlotTitleOut)
                {
                    float progress = _menu._nav.Smoothstep(Mathf.Clamp01((Time.time - _ghosts.State[ghost].OutT) / OutSeconds));
                    gx = Mathf.Lerp(gx, _ghosts.State[ghost].OutTitleX, progress);
                    gy = Mathf.Lerp(gy, _ghosts.State[ghost].OutTitleY, progress);
                    tmul = TitleScale + (1f - TitleScale) * progress;
                }
                else if (IsCrumbSlot(slot)) tmul = FreehandSlots.CrumbScale;
                Vector3 flat = _ghosts.State[ghost].Start + right * (gx * k) + up * (gy * k);
                Vector3 pos = GhostOnSphere(ghost, flat);
                Quaternion rot = GhostRotation(ghost, pos, up);
                // the same easing as the local menu: the hover grows / fades in over HoverAnimSeconds, and back out
                float e = _menu._nav.HoverEase(_ghosts.Anim, ghostSlot, _ghosts.State[ghost].Hover == slot);
                float scale = (still ? baseK : baseK * (1f + (HoverScale - 1f) * e)) * tmul;
                float lift = still ? 0f : MenuLift * baseK * e;
                Color col = Color.Lerp(Color.white, hoverCol, e);
                if (!still)
                {
                    // the same click animations as the local menu: a trigger pulse, or the release flash (FlashHighlight, growing)
                    float pu = Mathf.Clamp01(1f - (Time.time - _ghosts.PulseT[ghostSlot]) / PulseSeconds);
                    if (pu > 0f)
                    {
                        col = Color.Lerp(col, flashCol, pu);
                        scale = baseK * (1f + (HoverScale - 1f) * e + 0.3f * pu);
                    }
                    if (flashSlot == slot)
                    {
                        float ff = _menu._nav.EaseOutCubic(Mathf.Clamp01((Time.time - _ghosts.State[ghost].FlashT) / MenuAfterSeconds));
                        col = Color.Lerp(hoverCol, flashCol, ff);
                        scale = baseK * (HoverScale + (FlashScale - HoverScale) * ff);
                        lift = MenuLift * baseK;
                    }
                }
                Vector3 tr = rot * Vector3.right;
                if ((_ghosts.Lang[ghostSlot] & 128) != 0)
                {
                    PlaceGhostText(ghost, slot, 0, label, lset, 0, col, baseK * DescScale, pos, rot, lift);
                    if (_menu._settings._options.Background > 0)
                    {
                        float dw, dh;
                        float ds = baseK * DescScale;
                        _menu._view.Measure(_ghostText[(ghost * Slots + slot) * 2], FreehandMenuView.GhostMeasureBase + (ghost * Slots + slot) * 2, label, out dw, out dh);
                        _menu._plates.RectGhost(ghost, slot, _menu._plates._gpPos, _menu._plates._gpRot, (dw + 2f * RectPad) * ds, (dh + 2f * RectPadV) * ds, ds, lift);
                    }
                    HideGhostPart(ghost, slot, 1);
                }
                else if (choiceRow)
                {
                    PlaceGhostText(ghost, slot, 0, label, lset, 1, col, scale, pos + tr * (0.03f * baseK + 0.1f * scale), rot, lift);
                    if (_menu._settings._options.Background > 0)
                    {
                        float cw, ch;
                        _menu._view.Measure(_ghostText[(ghost * Slots + slot) * 2], FreehandMenuView.GhostMeasureBase + (ghost * Slots + slot) * 2, label, out cw, out ch);
                        _menu._plates.RectGhost(ghost, slot, pos + tr * (0.03f * baseK + 0.5f * cw * scale), rot, (cw + 2f * RectPad) * scale, (ch + 2f * RectPadV) * scale, scale, lift);
                    }
                    HideGhostPart(ghost, slot, 1);
                }
                else if ((flags & NetRight) != 0)
                {
                    PlaceGhostText(ghost, slot, 0, label, lset, 2, col, scale, pos - tr * (0.03f * baseK + 0.1f * scale), rot, lift);
                    if (_menu._settings._options.Background > 0)
                    {
                        float rw, rh;
                        _menu._view.Measure(_ghostText[(ghost * Slots + slot) * 2], FreehandMenuView.GhostMeasureBase + (ghost * Slots + slot) * 2, label, out rw, out rh);
                        _menu._plates.RectGhost(ghost, slot, pos - tr * (0.03f * baseK + 0.5f * rw * scale), rot, (rw + 2f * RectPad) * scale, (rh + 2f * RectPadV) * scale, scale, lift);
                    }
                    HideGhostPart(ghost, slot, 1);
                }
                else if (settings)
                {
                    float off = 0.03f * baseK + 0.1f * scale;
                    PlaceGhostText(ghost, slot, 0, label, lset, 2, col, scale, pos - tr * off, rot, lift);
                    if ((flags & NetValue) != 0)
                    {
                        string value = GhostValue(ghostSlot, out int vset);
                        PlaceGhostText(ghost, slot, 1, value, vset, 1, col, scale, pos + tr * off, rot, lift);
                    }
                    else HideGhostPart(ghost, slot, 1);
                    if (_menu._settings._options.Background > 0)
                    {
                        // the label and the value of the row share one rectangle
                        float lw, lh;
                        _menu._view.Measure(_ghostText[(ghost * Slots + slot) * 2], FreehandMenuView.GhostMeasureBase + (ghost * Slots + slot) * 2, label, out lw, out lh);
                        float vw = 0f;
                        float vh = lh;
                        bool hasV = (flags & NetValue) != 0;
                        if (hasV)
                        {
                            string vtxt = GhostValue(ghostSlot, out _);
                            _menu._view.Measure(_ghostText[(ghost * Slots + slot) * 2 + 1], FreehandMenuView.GhostMeasureBase + (ghost * Slots + slot) * 2 + 1, vtxt, out vw, out vh);
                        }
                        float gap = hasV ? 0.06f * baseK : 0.03f * baseK;
                        float cx = hasV ? (vw - lw) * 0.5f * scale : (-0.03f * baseK - lw * scale) * 0.5f + 0.015f * baseK;
                        _menu._plates.RectGhost(ghost, slot, pos + tr * cx, rot, gap + (lw + vw) * scale + 2f * RectPad * scale, (Mathf.Max(lh, vh) + 2f * RectPadV) * scale, scale, lift);
                    }
                }
                else
                {
                    PlaceGhostText(ghost, slot, 0, label, lset, 0, col, scale, pos, rot, lift);
                    if (_menu._plates._ghostKnock == 0 && _menu._settings._options.Background > 0)
                    {
                        float nw, nh;
                        _menu._view.Measure(_ghostText[(ghost * Slots + slot) * 2], FreehandMenuView.GhostMeasureBase + (ghost * Slots + slot) * 2, label, out nw, out nh);
                        _menu._plates.RectGhost(ghost, slot, pos, rot, (nw + 2f * RectPad) * scale, (nh + 2f * RectPadV) * scale, scale, lift);
                    }
                    if (_menu._plates._ghostKnock == 1) _menu._view.ShowPlate(2 + ghost, _ghostText[(ghost * Slots + slot) * 2], FreehandMenuView.GhostMeasureBase + (ghost * Slots + slot) * 2, label, col, scale, _menu._plates._gpPos, _menu._plates._gpRot, lift, _ghosts.State[ghost].Radius);
                    HideGhostPart(ghost, slot, 1);
                }
            }
        }

        // The label with its radio icon in front (made once, not every frame).
        private string RadioLabel(int ghostSlot, int flags, string label)
        {
            int radio = flags & (NetBullet | NetRadioOff);
            if (!ReferenceEquals(_radioOf[ghostSlot], label) || _radioFlags[ghostSlot] != radio)
            {
                _radioOf[ghostSlot] = label;
                _radioFlags[ghostSlot] = radio;
                _radioLabel[ghostSlot] = ((radio & NetBullet) != 0 ? RadioOn : RadioOff) + label;
            }
            return _radioLabel[ghostSlot];
        }

        // The line and the disc of a slider page of another player's menu.
        private void DrawGhostSlider(int ghost)
        {
            if (_ghosts.State[ghost].Slider == 0)
            {
                HideGhostSlider(ghost);
                return;
            }
            float k = _ghosts.State[ghost].MScale;
            Vector3 right = _ghosts.State[ghost].MenuRot * Vector3.right;
            Vector3 up = _ghosts.State[ghost].MenuRot * Vector3.up;
            float anchorX = _ghosts.State[ghost].SliderX;
            float anchorY = _ghosts.State[ghost].SliderY;
            Vector3 pL = GhostOnSphere(ghost, _ghosts.State[ghost].Start + right * ((anchorX + SliderStart) * k) + up * (anchorY * k));
            Vector3 pR = GhostOnSphere(ghost, _ghosts.State[ghost].Start + right * ((anchorX + SliderStart + SliderLen) * k) + up * (anchorY * k));
            _menu._view.ShowCap(CapGhostSlider + ghost, true, pL, pR);
            _menu._view.ShowCap(CapGhostSliderShadow + ghost, true, pL, pR);
            GameObject disc = _menu._slider._disc[DiscGhost + ghost];
            if (!disc.activeSelf) disc.SetActive(true);
            Quaternion rot = GhostRotation(ghost, (pL + pR) * 0.5f, up);
            disc.transform.SetPositionAndRotation(Vector3.Lerp(pL, pR, _ghosts.State[ghost].SliderFraction) + (rot * Vector3.back) * (MenuLift * k), rot);
            disc.transform.localScale = new Vector3(k, k, k);
        }

        private void HideGhostSlider(int ghost)
        {
            _menu._view.ShowCap(CapGhostSlider + ghost, false, Vector3.zero, Vector3.zero);
            _menu._view.ShowCap(CapGhostSliderShadow + ghost, false, Vector3.zero, Vector3.zero);
            if (_menu._slider._disc[DiscGhost + ghost].activeSelf) _menu._slider._disc[DiscGhost + ghost].SetActive(false);
        }
    }
}
