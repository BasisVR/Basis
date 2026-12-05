// Favourites: the page that lists the settings the player put among the Basis "setting favourites" (Basis/FreehandSettingFavourites.cs) and
// changes them. Four kinds: a toggle (ON / OFF, flips in place), a slider (its value text, which Basis formats with its unit; the row opens the slider page), a choice (two options: flips like a
// toggle and shows the chosen one; three or more: opens a page of the options with the empty / filled circle, like the other choice pages) and a button (centred; a button that looks like a reset
// button, by its setting key or title, needs two clicks: the first one shows "Are you sure?"). Not to be confused with Bookmarks (Bookmarks/FreehandBookmarkBar.cs), the menu's own starred sub-menus.
// With no favourites the page shows "None". The rows, the edit mode (reordering) and the groups are the ones of the Avatar page (Auxiliary/FreehandAvatarRows.cs, Auxiliary/FreehandAvatarOrganisation.cs).
//
// The menu holds it as _favs.

using System;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandFavouritesRows
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandFavouritesRows(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        private const int MaxFavourites = 32;                  // BasisSettingFavourites.MaxFavourites
        internal const int FavToggle = 0;               // FreehandSettingFavourites.Toggle, Slider, Choice, Button
        internal const int FavSlider = 1;
        internal const int FavChoice = 2;
        internal const int FavButton = 3;

        // ---- State (a copy of the favourites in the order of Basis, read again when Basis' version of the list changes) ----
        internal int _favCount;                      // how many favourites there are
        private int _favVersion;                    // Basis' version of the list when they were read
        internal string[] _favKey;                   // the identifier of each ("fav|" + setting key); the index is Basis' index
        internal string[] _favTitle;
        internal byte[] _favOn;
        internal byte[] _favKind;                    // FavToggle / FavSlider / FavChoice / FavButton
        internal string[] _favValue;                 // a slider: its value text; a choice: the label of the chosen option
        internal int[] _favSelected;                 // a choice: the chosen option (-1 none)
        internal int[] _favOptionCount;              // a choice: how many options
        internal byte[] _favPercent;                 // a slider whose range is shown as 0% to 100% (only those get the Snap sliders setting)
        private byte[] _favReset;                   // a button that looks like a reset button: it asks "Are you sure?" first
        private int _favArmHand = -1;              // the hand whose click armed a reset button (the next click on the same one presses it), -1 none
        private string _favArmKey = "";

        // Called from Start.
        internal void InitFavourites()
        {
            _favKey = new string[MaxFavourites];
            _favTitle = new string[MaxFavourites];
            _favOn = new byte[MaxFavourites];
            _favKind = new byte[MaxFavourites];
            _favValue = new string[MaxFavourites];
            _favSelected = new int[MaxFavourites];
            _favOptionCount = new int[MaxFavourites];
            _favPercent = new byte[MaxFavourites];
            _favReset = new byte[MaxFavourites];
            _favVersion = -1;
            for (int i = 0; i < MaxFavourites; i++)
            {
                _favKey[i] = "";
                _favTitle[i] = "";
                _favValue[i] = "";
                _favSelected[i] = -1;
            }
        }

        // The index of a favourite by its identifier, -1 when Basis does not have it (any more).
        internal int FavIndexOf(string key)
        {
            for (int i = 0; i < _favCount; i++) if (_favKey[i] == key) return i;
            return -1;
        }

        private float _favCheckAt;

        // The favourites read and up to date (every half second at most), for what needs them before the Favourites page was ever opened: the bookmarks bar, which shows a bookmark of a favourite
        // or of a group of favourites only when it exists.
        internal void EnsureFresh()
        {
            if (_favVersion != -1 && Time.time < _favCheckAt) return;
            _favCheckAt = Time.time + 0.5f;
            int ver;
            try { ver = FreehandSettingFavourites.GetVersion(); }
            catch (Exception) { return; }
            if (ver != _favVersion) ReadFavourites(true);
        }

        // True when the favourite opens a page of its own (a slider, or a choice of three or more values); a toggle flips in place.
        internal bool FavOpensPage(int favIndex)
        {
            return favIndex >= 0 && (_favKind[favIndex] == FavSlider || (_favKind[favIndex] == FavChoice && _favOptionCount[favIndex] >= 3));
        }

        // Reads the favourites (when Basis says they changed, or when `force`) and brings the arrangement in line with them.
        internal void ReadFavourites(bool force)
        {
            int count;
            int ver = 0;
            try
            {
                ver = FreehandSettingFavourites.GetVersion();
                if (!force && ver == _favVersion)
                {
                    RefreshFavValues();   // (the values of sliders and choices change without the list changing)
                    return;
                }
                count = FreehandSettingFavourites.GetCount();
                if (count > MaxFavourites) count = MaxFavourites;
                for (int i = 0; i < count; i++)
                {
                    _favKey[i] = FavItemPrefix + FreehandSettingFavourites.GetKey(i);
                    _favTitle[i] = Clean(FreehandSettingFavourites.GetTitle(i), MaxChars);
                    ReadFavStatic(i);
                    ReadFavState(i);
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogOnce("[FreehandMenu] The setting favourites could not be read: " + e.Message, BasisDebug.LogTag.Avatar);
                count = 0;
            }
            _favVersion = ver;
            _favCount = count;
            _menu._org.SyncOrg(CollFavourites);
        }

        // What does not change while the list stays the same: the kind, whether a slider is a 0% to 100% one, whether a button is a reset button.
        private void ReadFavStatic(int i)
        {
            int kind = FreehandSettingFavourites.GetKind(i);
            _favKind[i] = (byte)(kind < 0 ? 0 : kind);
            _favPercent[i] = 0;
            _favReset[i] = 0;
            if (kind == FavSlider)
            {
                // Basis writes a percentage slider as "NN%" and the others with their unit ("12.5 m", "90°"): the snap points mean something only for a range that reads 0% to 100%
                string lo = FreehandSettingFavourites.FormatValue(i, FreehandSettingFavourites.GetMin(i));
                string hi = FreehandSettingFavourites.FormatValue(i, FreehandSettingFavourites.GetMax(i));
                _favPercent[i] = lo == "0%" && hi == "100%" ? (byte)1 : (byte)0;
            }
            else if (kind == FavButton)
            {
                string k = _favKey[i].ToLower();
                string t = _favTitle[i].ToLower();
                _favReset[i] = k.IndexOf("reset") >= 0 || t.IndexOf("reset") >= 0 ? (byte)1 : (byte)0;
            }
        }

        // What changes: ON / OFF, the value text of a slider, the chosen option of a choice.
        private void ReadFavState(int i)
        {
            int kind = _favKind[i];
            _favOn[i] = 0;
            _favValue[i] = "";
            _favSelected[i] = -1;
            _favOptionCount[i] = 0;
            if (kind == FavSlider) _favValue[i] = Clean(FreehandSettingFavourites.GetValueText(i), MaxChars);
            else if (kind == FavChoice)
            {
                int n = FreehandSettingFavourites.GetOptionCount(i);
                int sel = FreehandSettingFavourites.GetSelected(i);
                _favOptionCount[i] = n;
                _favSelected[i] = sel;
                if (sel >= 0 && sel < n) _favValue[i] = Clean(FreehandSettingFavourites.GetOptionLabel(i, sel), MaxChars);
            }
            else if (kind == FavToggle) _favOn[i] = FreehandSettingFavourites.IsOn(i) ? (byte)1 : (byte)0;
        }

        internal void RefreshFavValues()
        {
            try
            {
                for (int i = 0; i < _favCount; i++) ReadFavState(i);
            }
            catch (Exception e) { BasisDebug.LogOnce("[FreehandMenu] The setting favourites could not be read: " + e.Message, BasisDebug.LogTag.Avatar); }
        }

        // The favourite shown by the slider / choice page of the hand, -1 when the page is not one of a favourite.
        internal int FavPageIndex(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            if (kind != KindSlider && kind != KindChoice) return -1;
            string key = _menu._nav._pageKey[hand * MaxDepth + _menu._hands[hand].Depth];
            if (key.Length < 5 || _menu._org.KeyColl(key) != CollFavourites) return -1;
            if (_favVersion == -1) ReadFavourites(true);
            return FavIndexOf(key);
        }

        internal float FavFraction(int favIndex)
        {
            return Mathf.Clamp01(FreehandSettingFavourites.GetNormalized(favIndex));
        }

        // The text of the slider page of a favourite: its value as Basis formats it (with its unit), or, while dragging, the value under the aim.
        internal string FavSliderText(int hand, int favIndex)
        {
            if (_menu._input[hand].Drag != 1) return _favValue[favIndex];
            float lo = FreehandSettingFavourites.GetMin(favIndex);
            float hi = FreehandSettingFavourites.GetMax(favIndex);
            return Clean(FreehandSettingFavourites.FormatValue(favIndex, lo + _menu._input[hand].DragFrac * (hi - lo)), MaxChars);
        }

        // True when the reset button of this row was clicked once ("Are you sure?" is shown).
        internal bool FavArmed(int hand, string key)
        {
            return _favArmHand == hand && _favArmKey == key;
        }

        internal void FavDisarm(int hand)
        {
            if (_favArmHand == hand)
            {
                _favArmHand = -1;
                _favArmKey = "";
            }
        }

        // A click on a favourite row. Returns true (the page stays open).
        internal bool ActivateFavourite(int hand, int slot)
        {
            string key = _menu._avatarRows._avKey[hand * MaxRows + slot];
            int favIndex = FavIndexOf(key);
            if (favIndex < 0) return true;
            if (_favArmHand == hand && _favArmKey != key) FavDisarm(hand);   // another row was clicked: "Are you sure?" is gone
            int kind = _favKind[favIndex];
            if (kind == FavSlider)
            {
                _menu._nav.OpenItemPage(hand, KindSlider, -1, key, slot);   // the slider page: value, line and disc
                return true;
            }
            if (kind == FavChoice && _favOptionCount[favIndex] >= 3)
            {
                _menu._nav.OpenItemPage(hand, KindChoice, -1, key, slot);   // the options page
                return true;
            }
            if (kind == FavButton && _favReset[favIndex] == 1 && !FavArmed(hand, key))
            {
                _favArmHand = hand;   // first click on a reset button: "Are you sure?"
                _favArmKey = key;
                _menu._avatarRows.RefreshRows(hand);
                return true;
            }
            FavDisarm(hand);
            try
            {
                bool ok;
                if (kind == FavButton) ok = FreehandSettingFavourites.Press(favIndex);
                else if (kind == FavChoice) ok = _favOptionCount[favIndex] == 2 && FreehandSettingFavourites.Select(favIndex, _favSelected[favIndex] == 0 ? 1 : 0);   // two options: a toggle
                else ok = FreehandSettingFavourites.SetOn(favIndex, _favOn[favIndex] == 0);
                BasisDebug.Log("[FreehandMenu] favourite " + _favKey[favIndex] + (ok ? " set" : " refused"), BasisDebug.LogTag.Avatar);
            }
            catch (Exception e) { BasisDebug.Log("[FreehandMenu] The favourite could not be set: " + e.Message, BasisDebug.LogTag.Avatar); }
            ReadFavourites(true);
            _menu._avatarRows.RefreshRows(hand);
            return true;
        }

        // ---- the "Remove favourites" page (Favourites > Edit mode > Remove favourites): each favourite with a Remove button, in the order of the Favourites page ----

        internal int FavRemoveCount()
        {
            return _favCount > 0 ? Mathf.Min(_favCount, MaxItems) : 1;
        }

        internal string FavRemoveLabel(int i)
        {
            int index = RemoveIndex(i);
            return _favCount == 0 || index < 0 ? _menu._translations.T(T_None) : _favTitle[index];
        }

        // The favourites of the page are in the order of the Favourites page, as the player arranged them (Change order and groups): the top level, and the members of a group
        // where the group is. A favourite the arrangement does not have yet comes after them, in Basis' order. _removeOrder holds their Basis indexes; it is made again once per
        // frame (and after a removal).
        private int[] _removeOrder = new int[0];
        private int _removeOrderFrame = -1;

        // The Basis index of the favourite on row `row` of the page, -1 for none.
        private int RemoveIndex(int row)
        {
            int n = _favCount;
            if (_removeOrderFrame != Time.frameCount || _removeOrder.Length < n)
            {
                if (_removeOrder.Length < _favKey.Length) _removeOrder = new int[_favKey.Length];
                BuildRemoveOrder(n);
                _removeOrderFrame = Time.frameCount;
            }
            return row >= 0 && row < n ? _removeOrder[row] : -1;
        }

        private void BuildRemoveOrder(int n)
        {
            FreehandAvatarOrganisation org = _menu._org;
            int topBase = CollFavourites * OrgMax;
            int k = 0;
            for (int t = 0; t < org._topCount[CollFavourites] && k < n; t++)
            {
                int group = org._topGroup[topBase + t];
                if (group < 0) k = AddRemoveRow(org._topKey[topBase + t], k);
                else for (int m = 0; m < org._memberCount[group] && k < n; m++) k = AddRemoveRow(org._memberKey[group * MaxMem + m], k);
            }
            for (int i = 0; i < n && k < n; i++) if (!InRemoveOrder(i, k)) _removeOrder[k++] = i;
        }

        private int AddRemoveRow(string key, int k)
        {
            int index = FavIndexOf(key);
            if (index >= 0 && !InRemoveOrder(index, k)) _removeOrder[k++] = index;
            return k;
        }

        private bool InRemoveOrder(int index, int k)
        {
            for (int j = 0; j < k; j++) if (_removeOrder[j] == index) return true;
            return false;
        }

        internal string FavRemoveValue()
        {
            return _favCount > 0 ? _menu._translations.T(T_Remove) : "";
        }

        internal int FavRemoveFlags()
        {
            return _favCount == 0 ? FlagCenter | FlagNoClick : 0;   // "None" only shows something
        }

        // Remove: Basis takes the favourite out of its list; the page stays open with the others.
        internal bool ActivateFavRemove(int hand, int slot)
        {
            int index = RemoveIndex(slot);   // (the page is in the order of the Favourites page, not Basis')
            if (index >= 0)
            {
                try
                {
                    bool ok = FreehandSettingFavourites.Remove(index);
                    BasisDebug.Log("[FreehandMenu] favourite " + _favKey[index] + (ok ? " removed" : " not removed"), BasisDebug.LogTag.Avatar);
                }
                catch (Exception e) { BasisDebug.Log("[FreehandMenu] The favourite could not be removed: " + e.Message, BasisDebug.LogTag.Avatar); }
                ReadFavourites(true);
                _removeOrderFrame = -1;   // (the order is made again for the favourites that are left)
                _menu._org.AvatarRowsChanged();
                _menu._layout.Layout(hand);
            }
            return true;
        }
    }
}
