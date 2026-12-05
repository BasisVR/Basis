// Avatar: the Avatar page and the page of a group (rows of the Vixxy menu items of the local avatar, as in the IK Grab menu) and the clicks on them; the same rows, edit mode and groups serve the
// Favourites page (rows built by AddItemRow from the setting favourites, see Auxiliary/FreehandFavouritesRows.cs); the page of one item (toggle values,
// choices, sliders) works on the item itself.
// The avatar's HVR Freehand Menu Items (Auxiliary/HVRFreehandMenuItem.cs) are rows too, among the Vixxy items: a menu that a script of the avatar gave (the row opens it, a prop page), or one item of
// such a menu (the row shows its label and value, and a click does what it does in its menu). Their row has no Vixxy item (_avItem null) but a target (_avFhReg, _avFhItem).
// The menu holds it as _avatarRows.

using System.Collections.Generic;
using HVR.Vixxy;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandFavouritesRows;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandAvatarRows
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandAvatarRows(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Avatar (the Vixxy menu items of the local avatar, as in the IK Grab menu) ----
        internal MonoBehaviour[] _avAll;            // every item of the avatar, an HVRVixxyMenuItem or an HVRFreehandMenuItem (the first _avAllN places; reused, grown when needed)
        internal int _avAllN;
        private readonly List<MonoBehaviour> _avScan = new List<MonoBehaviour>();
        // The rows of the Avatar page or of a group page, per hand: index hand * MaxRows + row.
        internal HVRVixxyMenuItem[] _avItem;        // the Vixxy item of each row (null for the Edit mode, group, "+N", "None" and Freehand rows)
        internal int[] _avFhReg;                    // a Freehand row: the registry place of the menu it opens, or of the menu that holds its item; -1 for the other rows
        internal int[] _avFhItem;                   // a Freehand row: its item in that menu, -1 when the row opens the menu
        private int[] _avRowAi;                    // its index in _avAll, -1 when the row has no item
        internal string[] _avName;
        internal string[] _avVal;
        internal string[] _avKey;                   // the bookmark key of each item row ("avatar|TITLE", plus "|N" for the N-th (from 1) later item with the same title), "" for the other rows
        internal string[] _avTitle;                 // per item of _avAll (first OrgMax): its title, read by ReadIdentities
        internal int[] _avCount;                    // per hand: the number of rows
        internal float[] _avRefreshAt;              // per hand: when its rows are read again (every 0.25 s on the Avatar and group pages, every 2 s on the other pages while the menu is open)

        // Called from Start.
        internal void InitAvatar()
        {
            _avItem = new HVRVixxyMenuItem[2 * MaxRows];
            _avFhReg = new int[2 * MaxRows];
            _avFhItem = new int[2 * MaxRows];
            for (int i = 0; i < 2 * MaxRows; i++) _avFhReg[i] = -1;
            _avRowAi = new int[2 * MaxRows];
            _avName = new string[2 * MaxRows];
            _avVal = new string[2 * MaxRows];
            _avKey = new string[2 * MaxRows];
            for (int i = 0; i < 2 * MaxRows; i++) _avKey[i] = "";
            _avCount = new int[2];
            _avRefreshAt = new float[2];
            _avTitle = new string[0];
            _menu._org.InitAvatarEdit();
        }

        // The title of an item, its object's name when it has none. A Freehand item: the title of the menu it opens, or the label of its item, its id while there is none.
        internal string AvatarTitle(MonoBehaviour item)
        {
            if (item is HVRFreehandMenuItem fh)
            {
                int reg = _menu._registry.FindAvatarTarget(fh.Id, out int j);
                if (reg < 0) return fh.Id ?? "";
                return j < 0 ? _menu._registry.Title[reg] : _menu._registry.Label[reg * MaxItems + j];
            }
            string nm = FreehandVixxy.Title(item as HVRVixxyMenuItem);
            if (nm == null || nm.Length == 0) nm = item.gameObject.name;
            return nm;
        }

        // ---- Avatar ----

        // Reads the avatar's items (and the identifiers, and the arrangement when they changed). The rows are read again by RefreshRows.
        internal void LoadItems()
        {
            FreehandVixxy.GetLocalMenuItems(_avScan);
            int n = _avScan.Count;
            if (_avAll == null || _avAll.Length < n) _avAll = new MonoBehaviour[n];
            for (int i = 0; i < n; i++) _avAll[i] = _avScan[i];
            for (int i = n; i < _avAll.Length; i++) _avAll[i] = null;   // (no stale item after the avatar lost some)
            _avAllN = n;
            _avScan.Clear();   // (no reference kept to the avatar's objects)
            _menu._org.ReadIdentities();
        }

        // The item of the page of one item (a slider, or the values of a choice): found by its identifier, which stays when the items move; null when the avatar no longer has it.
        internal HVRVixxyMenuItem PageItem(int hand)
        {
            int at = hand * MaxDepth + _menu._hands[hand].Depth;
            int a = _menu._nav._pageArg[at];
            if (a < 0 || a >= _menu._org._avIdCount || _menu._org._avIdKey[a] != _menu._nav._pageKey[at])
            {
                a = _menu._org.AvatarIndexOf(_menu._nav._pageKey[at]);
                _menu._nav._pageArg[at] = a;
            }
            return a >= 0 ? _avAll[a] as HVRVixxyMenuItem : null;
        }

        // The index of the choice whose value is the closest to the current value of the item, -1 when it has none.
        internal int ChoiceIndex(HVRVixxyMenuItem item)
        {
            if (item == null) return -1;
            float v = item.GetValue();
            int n = FreehandVixxy.ChoiceCount(item);
            int best = -1;
            float bestD = 0f;
            for (int c = 0; c < n; c++)
            {
                float d = Mathf.Abs(FreehandVixxy.ChoiceValue(item, c) - v);
                if (best < 0 || d < bestD) { best = c; bestD = d; }
            }
            return best;
        }

        // The rows of the hand, when its page is the Avatar page or the page of a group. The Avatar page: the Edit mode row first, then the items and the groups in the order of the arrangement (AvatarEdit);
        // a group is one row (it opens its page), or, in edit mode, a header with its items under it while it is open. A group page: its items. An item shows its title and its state: a toggle
        // shows the title of its current value, a choice of 3 or more the chosen value, a slider a percentage.
        internal void RefreshRows(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            int coll = _menu._org.PageColl(hand);
            if (coll < 0) return;
            _avRefreshAt[hand] = Time.time + 0.25f;
            if (coll == CollFavourites) _menu._favs.ReadFavourites(false);   // the setting favourites are read again when Basis says they changed
            int group = kind == KindGroup ? _menu._nav.PageArg(hand) : -1;
            if (coll == CollAvatar && (kind == KindFolder || _menu._org._avByHierarchy))
            {
                RefreshHierarchyRows(hand, kind);
                return;
            }
            int topBase = coll * OrgMax;
            bool editRow = !(coll == CollFavourites && _menu._org._avEdit == 1);   // Change order and groups (Favourites > Edit mode) has no Edit mode row: the page already is edit mode, < Back leaves it
            int want;
            if (group >= 0) want = _menu._org._groupUsed[group] == 1 ? _menu._org._memberCount[group] : 0;
            else
            {
                want = editRow ? 1 : 0;
                for (int t = 0; t < _menu._org._topCount[coll]; t++)
                {
                    want++;
                    if (_menu._org._topGroup[topBase + t] >= 0 && _menu._org._avEdit == 1 && _menu._org._groupOpen[_menu._org._topGroup[topBase + t]] == 1) want += _menu._org._memberCount[_menu._org._topGroup[topBase + t]];
                }
            }
            bool resetRow = kind == KindAvatar && _menu._org._avEdit == 0;     // the Avatar page ends with Reset values to defaults (the Favourites page, the groups and edit mode do not)
            int total = resetRow ? want + 1 : want;                 // (the rows asked for, with the reset row: never more than MaxRows rows are written)
            int cap = total > MaxRows ? MaxRows - 1 : MaxRows;     // (cannot happen with the limits of the arrangement; the last row would say how many more there are)
            if (resetRow) cap--;                                    // (the reset row is the last one, after "+N")
            int lines = 0;
            if (group >= 0)
            {
                if (_menu._org._groupUsed[group] == 1)
                {
                    for (int j = 0; j < _menu._org._memberCount[group] && lines < cap; j++) lines = AddItemRow(hand, lines, _menu._org._memberKey[group * MaxMem + j], group);
                }
            }
            else
            {
                if (coll == CollFavourites && _menu._org._avEdit == 0) SetRow(hand, 0, RowEditSub, _menu._translations.T(T_EditModeSub), "", null, -1, "", -1);   // Favourites: "Edit mode >" opens its page (FreehandOwnMenus.FavEdit)
                else if (editRow) SetRow(hand, 0, RowEdit, _menu._translations.T(T_EditMode), _menu._translations.T(_menu._org._avEdit == 1 ? T_On : T_Off), null, -1, "", -1);
                lines = editRow ? 1 : 0;
                for (int t = 0; t < _menu._org._topCount[coll] && lines < cap; t++)
                {
                    int entryGroup = _menu._org._topGroup[topBase + t];
                    if (entryGroup < 0)
                    {
                        lines = AddItemRow(hand, lines, _menu._org._topKey[topBase + t], -1);
                        continue;
                    }
                    SetRow(hand, lines, RowGroup, Clean(_menu._org.GroupName(entryGroup), MaxChars), "", null, -1, "", entryGroup);
                    lines++;
                    if (_menu._org._avEdit == 1 && _menu._org._groupOpen[entryGroup] == 1)
                    {
                        for (int j = 0; j < _menu._org._memberCount[entryGroup] && lines < cap; j++) lines = AddItemRow(hand, lines, _menu._org._memberKey[entryGroup * MaxMem + j], entryGroup);
                    }
                }
            }
            if (want > lines && lines >= cap)
            {
                SetRow(hand, lines, RowOther, "+" + (want - lines), "", null, -1, "", -1);
                lines++;
            }
            else if (group < 0 && _menu._org._topCount[coll] == 0)
            {
                SetRow(hand, lines, RowOther, _menu._translations.T(T_None), "", null, -1, "", -1);
                lines++;
            }
            if (resetRow)
            {
                SetRow(hand, lines, RowReset, _menu._translations.T(T_ResetValues), _menu._settings._resetHand == hand ? _menu._translations.T(T_AreYouSure) : "", null, -1, "", -1);
                lines++;
            }
            SetRowCount(hand, lines);
        }

        private void SetRowCount(int hand, int lines)
        {
            if (lines != _avCount[hand])
            {
                _avCount[hand] = lines;
                if (_menu._hands[hand].Drawn == 1) _menu._layout.Layout(hand);
            }
        }

        // The Avatar page and the page of a folder, as the hierarchy of the avatar has them: the items of that level in hierarchy order; the Avatar page ends with Reset values. A group
        // page that was open when the avatar turned out to have folders is empty.
        private void RefreshHierarchyRows(int hand, int kind)
        {
            int folder = -1;
            if (kind == KindFolder)
            {
                PageItem(hand);   // (finds the folder again when the items moved)
                folder = _menu._nav.PageArg(hand);
            }
            bool resetRow = kind == KindAvatar;
            bool shown = kind == KindAvatar || (kind == KindFolder && folder >= 0);
            int cap = resetRow ? MaxRows - 2 : MaxRows - 1;   // (room for "+N")
            int lines = 0;
            int over = 0;
            for (int i = 0; shown && i < _menu._org._avIdCount; i++)
            {
                if (_avAll[i] == null || _menu._org._avParent[i] != folder) continue;
                if (lines < cap) lines = AddItemRow(hand, lines, _menu._org._avIdKey[i], -1);
                else over++;
            }
            if (over > 0 || lines == 0)
            {
                SetRow(hand, lines, RowOther, over > 0 ? "+" + over : _menu._translations.T(T_None), "", null, -1, "", -1);
                lines++;
            }
            if (resetRow)
            {
                SetRow(hand, lines, RowReset, _menu._translations.T(T_ResetValues), _menu._settings._resetHand == hand ? _menu._translations.T(T_AreYouSure) : "", null, -1, "", -1);
                lines++;
            }
            SetRowCount(hand, lines);
        }

        private void SetRow(int hand, int rowIndex, int kind, string name, string val, HVRVixxyMenuItem item, int avatarIndex, string key, int grp, int fhReg = -1, int fhItem = -1)
        {
            int i = hand * MaxRows + rowIndex;
            _avName[i] = name;
            _avVal[i] = val;
            _avItem[i] = item;
            _avFhReg[i] = fhReg;
            _avFhItem[i] = fhItem;
            _avRowAi[i] = avatarIndex;
            _avKey[i] = key;
            _menu._org._avRowKind[i] = kind;
            _menu._org._avRowGroup[i] = grp;
        }

        // The row of an item (by its identifier); returns the next free row.
        private int AddItemRow(int hand, int lines, string key, int grp)
        {
            if (_menu._org.KeyColl(key) == CollFavourites)
            {
                int favIndex = _menu._favs.FavIndexOf(key);
                if (favIndex < 0) return lines;
                // a setting favourite (no Vixxy item): a toggle shows ON / OFF, a slider its value, a choice the chosen option, a button nothing (a reset button asks "Are you sure?" after its first click)
                int fk = _menu._favs._favKind[favIndex];
                string fname = _menu._favs._favTitle[favIndex];
                string fval = fk == FavToggle ? _menu._translations.T(_menu._favs._favOn[favIndex] == 1 ? T_On : T_Off) : (fk == FavButton ? "" : _menu._favs._favValue[favIndex]);
                if (fk == FavButton && _menu._favs.FavArmed(hand, key)) fname = _menu._translations.T(T_AreYouSure);
                SetRow(hand, lines, RowItem, fname, fval, null, -1, key, grp);
                return lines + 1;
            }
            int avatarIndex = _menu._org.AvatarIndexOf(key);
            if (avatarIndex < 0 || _avAll[avatarIndex] == null) return lines;
            if (_avAll[avatarIndex] is HVRFreehandMenuItem fh) return AddFreehandRow(hand, lines, fh, avatarIndex, key, grp);
            HVRVixxyMenuItem item = _avAll[avatarIndex] as HVRVixxyMenuItem;
            string state = "";
            if (FreehandVixxy.HasControl(item))
            {
                if (FreehandVixxy.IsSlider(item)) state = _menu._strings.Percent(Mathf.RoundToInt(_menu._slider.SliderFraction(item) * 100f));
                else
                {
                    int best = ChoiceIndex(item);
                    if (best >= 0) state = Clean(FreehandVixxy.ChoiceTitle(item, best), MaxChars);
                }
            }
            SetRow(hand, lines, RowItem, Clean(AvatarTitle(item), MaxChars), state, item, avatarIndex, key, grp);
            return lines + 1;
        }

        // The row of an HVR Freehand Menu Item: none while nothing of the worn avatar's menus matches its id (or its item is hidden). A menu: its title and ">". An item: its label (with its
        // icon) and value, as on its own menu's settings rows.
        private int AddFreehandRow(int hand, int lines, HVRFreehandMenuItem fh, int avatarIndex, string key, int grp)
        {
            FreehandMenuRegistry r = _menu._registry;
            int reg = r.FindAvatarTarget(fh.Id, out int j);
            if (reg < 0) return lines;
            if (j < 0)
            {
                SetRow(hand, lines, RowItem, _menu._strings.Join(r.Title[reg], SubIcon), "", null, avatarIndex, key, grp, reg, -1);
                return lines + 1;
            }
            int at = reg * MaxItems + j;
            if ((r.Flags[at] & (FlagHidden | FlagInvisible)) != 0 || ((r.Flags[at] & FlagModeMask) != 0 && (r.Flags[at] & _menu._menus.HandModeFlag(hand)) == 0)) return lines;
            string label = _menu._strings.Join(r.Icon[at], r.Label[at], (r.Flags[at] & FlagOpens) != 0 && r.Value[at].Length == 0 ? SubIcon : "");
            SetRow(hand, lines, RowItem, label, r.Value[at], null, avatarIndex, key, grp, reg, j);
            return lines + 1;
        }

        // True when clicking row i opens a sub-menu (a slider, or a choice of three or more values), false for a toggle that flips in place.
        internal bool ItemOpensPage(int hand, int i)
        {
            if (i < 0 || i >= _avCount[hand]) return false;
            string key = _avKey[hand * MaxRows + i];
            if (key.Length > 4 && _menu._org.KeyColl(key) == CollFavourites)
            {
                int favIndex = _menu._favs.FavIndexOf(key);
                return favIndex >= 0 && (_menu._favs._favKind[favIndex] == FavSlider || (_menu._favs._favKind[favIndex] == FavChoice && _menu._favs._favOptionCount[favIndex] >= 3));   // a favourite slider or a choice of three or more opens a page
            }
            int fhReg = _avFhReg[hand * MaxRows + i];
            if (fhReg >= 0) return _avFhItem[hand * MaxRows + i] < 0 || (_menu._registry.Flags[fhReg * MaxItems + _avFhItem[hand * MaxRows + i]] & FlagOpens) != 0;
            HVRVixxyMenuItem item = _avItem[hand * MaxRows + i];
            if (item == null || !FreehandVixxy.HasControl(item)) return false;
            return FreehandVixxy.IsSlider(item) || FreehandVixxy.ChoiceCount(item) >= 3;
        }

        // ---- clicks on the Avatar page, on a group page and on the values page of a choice ----

        // A row of the Avatar page or of a group page was clicked: the Edit mode row switches edit mode, a group opens its page (in edit mode it opens or closes in the list), a slider opens its
        // page, a toggle (two values) flips, a choice of three or more opens its values. Returns true (the menu stays open).
        internal bool ActivateAvatarItem(int hand, int slot)
        {
            int rowIndex = hand * MaxRows + slot;
            int rowKind = _menu._org._avRowKind[rowIndex];
            if (rowKind == RowEditSub)
            {
                _menu._own.Open(hand, _menu._own.FavEdit, slot);   // (Menus/FreehandOwnMenus.cs)
                return true;
            }
            if (rowKind == RowEdit && _menu._org.FavOrderPage(hand))
            {
                _menu._nav.GoBack(hand);   // Change order and groups: "Edit mode ON" goes back to the Edit mode page (leaving turns edit mode OFF)
                return true;
            }
            if (rowKind == RowEdit)
            {
                _menu._org._avEdit = _menu._org._avEdit == 1 ? (byte)0 : (byte)1;
                _menu._org._editColl = _menu._org.PageColl(hand);
                _menu._org.AvatarRowsChanged();
                return true;
            }
            if (_menu._settings._resetHand == hand && rowKind != RowReset) { _menu._settings._resetHand = -1; RefreshRows(hand); }   // another row was clicked: "Are you sure?" is gone
            if (rowKind == RowReset)
            {
                if (_menu._settings._resetHand != hand) _menu._settings._resetHand = hand;   // first click: "Are you sure?" (until the page is left)
                else _menu._org.ResetValues();
                RefreshRows(hand);
                return true;
            }
            if (rowKind == RowGroup)
            {
                int group = _menu._org._avRowGroup[rowIndex];
                if (_menu._org._avEdit == 1)
                {
                    _menu._org._groupOpen[group] = _menu._org._groupOpen[group] == 1 ? (byte)0 : (byte)1;   // in edit mode the items are listed under the group so that they can be moved
                    _menu._org.AvatarRowsChanged();
                    _menu._settingsFile.SaveArrangement();
                }
                else _menu._nav.OpenPage(hand, KindGroup, group, slot);
                return true;
            }
            if (_menu._org.OrgTopPage(hand) && _menu._org._avEdit == 1) return true;   // in edit mode the items are moved, not used
            if (rowKind == RowItem && _menu._org.KeyColl(_avKey[rowIndex]) == CollFavourites) return _menu._favs.ActivateFavourite(hand, slot);
            if (_avFhReg[rowIndex] >= 0) return ActivateFreehandRow(hand, slot, _avFhReg[rowIndex], _avFhItem[rowIndex]);
            HVRVixxyMenuItem item = _avItem[rowIndex];
            if (FreehandVixxy.IsFolder(item))
            {
                _menu._nav.OpenItemPage(hand, KindFolder, _avRowAi[rowIndex], _avKey[rowIndex], slot);
                return true;
            }
            if (item == null || !FreehandVixxy.HasControl(item)) return true;
            if (FreehandVixxy.IsSlider(item))
            {
                _menu._nav.OpenItemPage(hand, KindSlider, _avRowAi[rowIndex], _avKey[rowIndex], slot);   // the slider page: percentage, line and disc
                return true;
            }
            int n = FreehandVixxy.ChoiceCount(item);
            if (n == 2)
            {
                // a toggle: to the other one of its two values
                item.ApplyValue(FreehandVixxy.ChoiceValue(item, ChoiceIndex(item) == 0 ? 1 : 0));
                RefreshRows(hand);
            }
            else if (n >= 3) _menu._nav.OpenItemPage(hand, KindChoice, _avRowAi[rowIndex], _avKey[rowIndex], slot);
            return true;
        }

        // A click on the row of an HVR Freehand Menu Item: a menu opens (a prop page); an item does what a click on it in its own menu does (FreehandPageRouter.ActivatePropItem): it opens its
        // sub-menu or its slider page, and the script is told (Press). The registry place is checked again: the avatar's script may have changed its menus since the rows were read.
        private bool ActivateFreehandRow(int hand, int slot, int reg, int j)
        {
            FreehandMenuRegistry r = _menu._registry;
            if (!r.IsAvatarMenu(reg) || (j >= 0 && j >= r.Count[reg])) return true;
            if (j < 0)
            {
                _menu._nav.OpenPage(hand, KindProp, reg, slot);
                return true;
            }
            int at = reg * MaxItems + j;
            if ((r.Flags[at] & (FlagNoClick | FlagHidden | FlagInvisible)) != 0) return true;
            _menu._propEvents.SendPressAt(hand, reg, j);
            if ((r.Flags[at] & FlagSub) != 0)
            {
                int sub = r.FindSub(r.Owner[reg], r.ItemId[at]);
                if (sub >= 0) _menu._nav.OpenPage(hand, KindProp, sub, slot);
                return true;
            }
            if ((r.Flags[at] & FlagSlider) != 0)
            {
                _menu._nav.OpenItemPage(hand, KindPropSlider, reg, _menu._bookmarkBar.PropSliderKey(reg, r.ItemId[at]), slot);
                return true;
            }
            RefreshRows(hand);
            return false;
        }

        // A value was chosen on the values page of a choice.
        internal bool ActivateAvatarChoice(int hand, int slot)
        {
            int favIndex = _menu._favs.FavPageIndex(hand);
            if (favIndex >= 0)
            {
                if (slot < _menu._favs._favOptionCount[favIndex])
                {
                    try { FreehandSettingFavourites.Select(favIndex, slot); }
                    catch (System.Exception e) { BasisDebug.Log("[FreehandMenu] The favourite could not be set: " + e.Message, BasisDebug.LogTag.Avatar); }
                    _menu._favs.RefreshFavValues();
                }
                return true;
            }
            HVRVixxyMenuItem item = PageItem(hand);
            if (item != null && slot < FreehandVixxy.ChoiceCount(item)) item.ApplyValue(FreehandVixxy.ChoiceValue(item, slot));   // the "•" moves to the chosen value; we stay on this page (like every other submenu, a click does not go back)
            return true;
        }
    }
}
