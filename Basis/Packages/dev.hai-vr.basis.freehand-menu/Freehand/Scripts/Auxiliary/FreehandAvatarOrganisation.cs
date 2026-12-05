// Arrangement and edit mode, shared by two collections: the Avatar page (the Vixxy items of the avatar, collection 0) and the Favourites page (the Basis setting favourites, collection 1; the items
// are read in Auxiliary/FreehandFavouritesRows.cs). Groups are one pool for both (each remembers its collection, _groupColl), the edit mode flag is shared. What follows says "Avatar" for both.
// Avatar edit mode: the first row of the Avatar page switches "Edit mode" ON / OFF (OFF at every start, never saved). While it is ON every item row gets a drag handle on its left; items
// can be dragged to reorder them, dropped onto another item to group them, dragged again inside their group, and taken out of a group with the "x" left of the handle. Groups can
// be dragged as a whole to reorder them; there are no groups inside groups. Outside edit mode a group is a sub-menu (a row with a folder icon that opens the page of its items). Every group has
// an identifier that never changes (_groupId), a number for its default name ("Group 3") and a name that is empty until the group is renamed (the pen, Auxiliary/FreehandGroupNaming.cs): bookmarks refer to the identifier, not to the name.
// The arrangement is saved after every edit (SaveArrangement in Data/FreehandSettingsFile.cs).
//
// The menu holds it as _org.

using System;
using HVR.Vixxy;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandAvatarOrganisation
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandAvatarOrganisation(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Rows of the Avatar page (kinds of _avRowKind) ----
        internal const int RowOther = 0;                    // the "+N" and "None" rows: only text
        internal const int RowItem = 1;                     // an item of the avatar
        internal const int RowGroup = 2;                    // the header of a group (click: open / close it)
        internal const int RowReset = 4;                    // the "Reset to defaults" row, always the last one of a top page (two clicks)
        internal const int RowEdit = 3;                     // the "Edit mode" row, the first one of the Avatar page (Edit mode ON / OFF); Change order and groups (Favourites in edit mode) has none
        internal const int RowEditSub = 5;                  // the first row of the Favourites page outside edit mode: "Edit mode >" opens FreehandOwnMenus.FavEdit

        // ---- Limits ----
        internal const int OrgMax = 96;                     // items that can be arranged in one collection (and entries of its top level)
        internal const int Colls = 2;                       // the collections: CollAvatar and CollFavourites
        internal const int CollAvatar = 0;
        internal const int CollFavourites = 1;
        internal const string FreehandItemPrefix = "freehand:";   // the title part of the identifier of an HVR Freehand Menu Item: "avatar|freehand:" + its id
        internal const string FavItemPrefix = "fav|";       // the identifier of a favourites item: "fav|" + its setting key (the avatar items start with "avatar|")
        internal const int MaxGroups = 16;                  // groups of both collections together
        internal const int MaxMem = 24;                     // members of one group

        // ---- Where a drop lands relative to the row under the aim ----
        private const int ZoneBefore = -1;
        private const int ZoneInto = 0;
        private const int ZoneAfter = 1;

        // ---- Icons (Material Icons, in the pre-rendered icon list of the builder) ----
        private const string IconHandle = "<voffset=-0.14em></voffset> ";     // drag_indicator
        private const string IconClose = "<voffset=-0.14em></voffset> ";      // close: take the item out of its group
        internal const string IconFolder = "<voffset=-0.14em></voffset> ";     // folder: a group (its row, its page title, its bookmark)
        private const string IconPen = "<voffset=-0.14em>\ue3c9</voffset> ";       // edit: rename the group (edit mode, left of the folder; see Auxiliary/FreehandGroupNaming.cs)
        private const string GroupKeyPrefix = "group|";                             // the bookmark key of a group: "group|" + its identifier
        private const string IconOpen = " <voffset=-0.14em></voffset>";       // expand_more: the group is open
        private const string IconClosed = " <voffset=-0.14em></voffset>";     // chevron_right: the group is closed

        // ---- Where the grab zones of a row of edit mode end (units of the text size, from the item's place; the text starts at 0.03, an icon and its space are about 0.062 wide) ----
        private const float EdXEnd = 0.092f;               // the "x" of a grouped item: left of this
        private const float EdTextMove = 0.03f;            // the aim must move this far (flat layout metres) for a press on a text to become a drag
        private const float EdHandleEnd = 0.092f;          // the handle of an item that is not in a group
        private const float EdHandleEndGrouped = 0.155f;   // the handle of an item in a group (it comes after the "x")
        private const float EdPenEnd = 0.154f;             // the pen of a group header (it comes after the handle)

        // ---- State ----
        internal int _editColl;                             // the collection (Avatar or Favourites) edit mode was turned on in: leaving it (or its groups) turns edit mode OFF
        internal byte _avEdit;                              // 1 = edit mode ON (not saved)
        internal int[] _avRowKind;                          // per row (hand * MaxRows + row): RowOther / RowItem / RowGroup / RowEdit
        internal int[] _avRowGroup;                         // per row: the group of an item row, the group of a group row, -1 otherwise
        internal string[] _avIdKey;                         // per item of _avAll (first OrgMax): its identifier ("avatar|TITLE", plus "|N" for the N-th later item with the same title)
        private MonoBehaviour[] _avPrev;                // the items the identifiers were made for
        internal int _avIdCount;
        internal int[] _avParent;                           // per item of _avAll (first OrgMax): the folder item it is in (the nearest one above it in the hierarchy), -1 for none
        // At least one folder of the avatar has an item inside: the Avatar page is exactly the hierarchy of the avatar, with no edit mode and no groups. The player's own arrangement is
        // neither shown nor changed (it comes back with an avatar without folders).
        internal bool _avByHierarchy;
        internal string[] _topKey;                          // the top level of collection c in display order, from c * OrgMax: an item's identifier, "" for a group
        internal int[] _topGroup;                           // ... and the group of a group entry, -1 for an item
        internal int[] _topCount;                           // per collection: how many entries
        internal int[] _groupColl;                          // per group: its collection
        internal string[] _memberKey;                       // per group: MaxMem identifiers from group * MaxMem, in display order
        internal int[] _memberCount;
        internal byte[] _groupUsed;
        internal byte[] _groupOpen;                         // edit mode: the items of the group are listed under it
        internal int[] _groupId;                            // per group: its identifier, never changes and is never reused (bookmarks refer to it)
        internal int[] _groupNumber;                        // the number in its default name ("Group 3")
        internal string[] _groupName;                       // its own name, "" = the default name (reserved for renaming)
        internal int _groupNextId;                          // the identifier of the next group that is made
        private byte[] _edText;                            // per hand: 1 when the drag was started on the TEXT of a row (not its handle): a press that never moves stays a click (a group opens / closes)
        private byte[] _edMoved;                           // ... and 1 once the aim has moved away from the press
        private float[] _edPressX;                         // ... the aim at the press (flat layout coordinates)
        private float[] _edPressY;
        private int[] _edPressRow;
        internal byte[] _edDrag;                            // per hand: 0 nothing dragged, 1 an item, 2 a group
        private string[] _edSrcKey;
        private int[] _edSrcGroup;
        private int[] _edRow;                              // the row under the aim that a drop would land on, -1 = none
        private int[] _edZone;

        // Called from InitAvatar.
        internal void InitAvatarEdit()
        {
            _avRowKind = new int[2 * MaxRows];
            _avRowGroup = new int[2 * MaxRows];
            _avIdKey = new string[0];
            _avPrev = new MonoBehaviour[0];
            _avParent = new int[OrgMax];
            _topKey = new string[Colls * OrgMax];
            _topGroup = new int[Colls * OrgMax];
            _topCount = new int[Colls];
            _groupColl = new int[MaxGroups];
            _memberKey = new string[MaxGroups * MaxMem];
            _memberCount = new int[MaxGroups];
            _groupUsed = new byte[MaxGroups];
            _groupOpen = new byte[MaxGroups];
            _groupId = new int[MaxGroups];
            _groupNumber = new int[MaxGroups];
            _groupName = new string[MaxGroups];
            for (int group = 0; group < MaxGroups; group++) _groupName[group] = "";
            _groupNextId = 1;
            _edDrag = new byte[2];
            _edText = new byte[2];
            _edMoved = new byte[2];
            _edPressX = new float[2];
            _edPressY = new float[2];
            _edPressRow = new int[2];
            _edSrcKey = new string[2];
            _edSrcGroup = new int[2];
            _edRow = new int[2];
            _edZone = new int[2];
            _edSrcKey[0] = "";
            _edSrcKey[1] = "";
            _edRow[0] = -1;
            _edRow[1] = -1;
        }

        // ---- the arrangement (top level and groups) ----

        internal int AvatarIndexOf(string key)
        {
            for (int i = 0; i < _avIdCount; i++) if (_avIdKey[i] == key) return i;
            return -1;
        }

        // The collection an item belongs to, by its identifier.
        internal int KeyColl(string key)
        {
            return key.Length > 4 && key.StartsWith(FavItemPrefix, System.StringComparison.Ordinal) ? CollFavourites : CollAvatar;
        }

        // The place of an item in the top level of its collection, -1 when it is not there.
        internal int TopOfItem(string key)
        {
            int coll = KeyColl(key);
            int topBase = coll * OrgMax;
            for (int i = 0; i < _topCount[coll]; i++) if (_topGroup[topBase + i] < 0 && _topKey[topBase + i] == key) return i;
            return -1;
        }

        private int TopOfGroup(int group)
        {
            int coll = _groupColl[group];
            int topBase = coll * OrgMax;
            for (int i = 0; i < _topCount[coll]; i++) if (_topGroup[topBase + i] == group) return i;
            return -1;
        }

        internal int GroupOf(string key)
        {
            for (int group = 0; group < MaxGroups; group++)
            {
                if (_groupUsed[group] == 0) continue;
                for (int j = 0; j < _memberCount[group]; j++) if (_memberKey[group * MaxMem + j] == key) return group;
            }
            return -1;
        }

        private int MemberAt(int group, string key)
        {
            for (int j = 0; j < _memberCount[group]; j++) if (_memberKey[group * MaxMem + j] == key) return j;
            return -1;
        }

        private void TopRemove(int coll, int i)
        {
            int topBase = coll * OrgMax;
            for (int k = i; k < _topCount[coll] - 1; k++)
            {
                _topKey[topBase + k] = _topKey[topBase + k + 1];
                _topGroup[topBase + k] = _topGroup[topBase + k + 1];
            }
            _topCount[coll]--;
        }

        // Inserts at index i (0 to _topCount[c]) of collection c; an item of a full list is not added.
        internal void TopInsert(int coll, int i, string key, int group)
        {
            if (_topCount[coll] >= OrgMax) return;
            if (i < 0) i = 0;
            if (i > _topCount[coll]) i = _topCount[coll];
            int topBase = coll * OrgMax;
            for (int k = _topCount[coll]; k > i; k--)
            {
                _topKey[topBase + k] = _topKey[topBase + k - 1];
                _topGroup[topBase + k] = _topGroup[topBase + k - 1];
            }
            _topKey[topBase + i] = key;
            _topGroup[topBase + i] = group;
            _topCount[coll]++;
        }

        // A free place for a group of collection c (its number, identifier and name are set by the caller), -1 when all MaxGroups are used.
        internal int FreeGroupSlot(int coll)
        {
            for (int group = 0; group < MaxGroups; group++)
            {
                if (_groupUsed[group] == 1) continue;
                _groupUsed[group] = 1;
                _groupColl[group] = coll;
                _memberCount[group] = 0;
                _groupOpen[group] = 1;
                _groupName[group] = "";
                return group;
            }
            return -1;
        }

        // A new group: a new identifier (never used before) and the lowest number that no group has.
        private int NewGroup(int coll)
        {
            int group = FreeGroupSlot(coll);
            if (group < 0) return -1;
            _groupId[group] = _groupNextId++;
            int num = 1;
            bool taken = true;
            while (taken)
            {
                taken = false;
                for (int k = 0; k < MaxGroups; k++)
                {
                    if (k != group && _groupUsed[k] == 1 && _groupNumber[k] == num) { taken = true; num++; break; }
                }
            }
            _groupNumber[group] = num;
            return group;
        }

        // The name of a group: its own, or "Group N" in the language of the menu.
        internal string GroupName(int group)
        {
            return _groupName[group].Length > 0 ? _groupName[group] : _menu._translations.T(T_Group) + " " + _groupNumber[group];
        }

        internal string GroupKey(int group)
        {
            return _menu._strings.Join(GroupKeyPrefix, _menu._strings.Int(_groupId[group]));
        }

        internal bool IsGroupKey(string key)
        {
            return key.Length > 6 && key.StartsWith(GroupKeyPrefix, System.StringComparison.Ordinal);
        }

        // The group a bookmark refers to, -1 when it does not exist (any more).
        internal int FindGroupKey(string key)
        {
            for (int group = 0; group < MaxGroups; group++) if (_groupUsed[group] == 1 && GroupKey(group) == key) return group;
            return -1;
        }

        private void GroupDelete(int group)
        {
            int topIndex = TopOfGroup(group);
            if (topIndex >= 0) TopRemove(_groupColl[group], topIndex);
            _groupUsed[group] = 0;
            _memberCount[group] = 0;
            _groupOpen[group] = 0;
            _groupName[group] = "";
        }

        // Takes the member at index out of the group; a group that becomes empty is deleted.
        private void MemberRemove(int group, int index)
        {
            for (int k = index; k < _memberCount[group] - 1; k++) _memberKey[group * MaxMem + k] = _memberKey[group * MaxMem + k + 1];
            _memberCount[group]--;
            if (_memberCount[group] == 0) GroupDelete(group);
        }

        private void MemberInsert(int group, int index, string key)
        {
            if (_memberCount[group] >= MaxMem) return;
            if (index < 0) index = 0;
            if (index > _memberCount[group]) index = _memberCount[group];
            for (int k = _memberCount[group]; k > index; k--) _memberKey[group * MaxMem + k] = _memberKey[group * MaxMem + k - 1];
            _memberKey[group * MaxMem + index] = key;
            _memberCount[group]++;
        }

        // Takes an item out of wherever it is (the top level or a group). Top-level indexes found before this call are no longer valid (a group may have been deleted).
        private void DetachItem(string key)
        {
            int group = GroupOf(key);
            if (group >= 0) MemberRemove(group, MemberAt(group, key));
            else
            {
                int topIndex = TopOfItem(key);
                if (topIndex >= 0) TopRemove(KeyColl(key), topIndex);
            }
        }

        // An item that is nowhere goes to the end of the top level (a drop that could not be completed must never lose an item).
        private void EnsurePlaced(string key)
        {
            if (key.Length == 0) return;
            if (GroupOf(key) < 0 && TopOfItem(key) < 0) TopInsert(KeyColl(key), _topCount[KeyColl(key)], key, -1);
        }

        // The "x" of an item of a group: it leaves the group and goes right after it in the top level.
        private void RetireItem(string key)
        {
            int group = GroupOf(key);
            if (group < 0) return;
            int topIndex = TopOfGroup(group);
            MemberRemove(group, MemberAt(group, key));
            int at = _groupUsed[group] == 1 ? TopOfGroup(group) + 1 : topIndex;   // after its group, or where the group was when it is gone
            TopInsert(KeyColl(key), at, key, -1);
        }

        // ---- reading the avatar's items: identifiers and arrangement ----

        // Makes the identifiers of the avatar's items (the title, and which of the items with that title this is) and brings the arrangement in line with them, when the items changed.
        internal void ReadIdentities()
        {
            int total = _menu._avatarRows._avAll != null ? _menu._avatarRows._avAllN : 0;
            int lim = total > OrgMax ? OrgMax : total;
            bool same = lim == _avIdCount;
            for (int i = 0; same && i < lim; i++)
            {
                if (_menu._avatarRows._avAll[i] != _avPrev[i]) same = false;
            }
            bool wasByHierarchy = _avByHierarchy;
            if (same)
            {
                ReadFolders(lim);   // (an item can be moved in the hierarchy, or get its control, without the list changing)
                if (wasByHierarchy && !_avByHierarchy) SyncOrg(CollAvatar);
                return;
            }
            _avIdCount = lim;
            _avPrev = new MonoBehaviour[lim];
            _menu._avatarRows._avTitle = new string[lim];
            _avIdKey = new string[lim];
            for (int i = 0; i < lim; i++)
            {
                MonoBehaviour item = _menu._avatarRows._avAll[i];
                _avPrev[i] = item;
                if (item == null)
                {
                    _menu._avatarRows._avTitle[i] = null;
                    _avIdKey[i] = "";
                    continue;
                }
                string nm = item is HVRFreehandMenuItem fh ? FreehandItemPrefix + (fh.Id ?? "") : _menu._avatarRows.AvatarTitle(item);   // (a Freehand item by its id: its title is only known once the script gave its menus)
                _menu._avatarRows._avTitle[i] = nm;
                int same2 = 0;
                for (int k = 0; k < i; k++)
                {
                    if (_menu._avatarRows._avAll[k] != null && _menu._avatarRows._avTitle[k] == nm) same2++;
                }
                _avIdKey[i] = "avatar|" + nm.Replace('|', '-').Replace('/', '-') + (same2 > 0 ? "|" + same2 : "");
            }
            ReadFolders(lim);
            SyncOrg(CollAvatar);
        }

        private void ReadFolders(int count)
        {
            MonoBehaviour[] all = _menu._avatarRows._avAll;
            _avByHierarchy = false;
            for (int i = 0; i < count; i++)
            {
                _avParent[i] = -1;
                if (all[i] == null) continue;
                for (Transform t = all[i].transform.parent; t != null && _avParent[i] < 0; t = t.parent)
                {
                    if (!t.TryGetComponent(out HVRVixxyMenuItem above) || !FreehandVixxy.IsFolder(above)) continue;
                    for (int k = 0; k < count; k++) if (all[k] == above) { _avParent[i] = k; break; }
                }
                if (_avParent[i] >= 0) _avByHierarchy = true;
            }
            if (_avByHierarchy && _editColl == CollAvatar) _avEdit = 0;
        }

        private bool IsFolderKey(string key)
        {
            int i = AvatarIndexOf(key);
            return i >= 0 && FreehandVixxy.IsFolder(_menu._avatarRows._avAll[i] as HVRVixxyMenuItem);
        }

        // Reset values to defaults (second click), like the Reset to default button of the Avatar customization tab of the main menu: every item of the avatar that has a control takes the default
        // value authored on its control (Basis stores nothing for a value that is the default). The arrangement (groups, order) and the setting favourites are not touched.
        internal void ResetValues()
        {
            _menu._settings._resetHand = -1;
            int n = 0;
            for (int i = 0; i < _avIdCount; i++)
            {
                HVRVixxyMenuItem item = _menu._avatarRows._avAll[i] as HVRVixxyMenuItem;   // (an HVR Freehand Menu Item has no value of its own)
                if (item == null) continue;
                try
                {
                    if (!FreehandVixxy.HasControl(item)) continue;
                    item.ApplyValue(FreehandVixxy.DefaultValue(item));
                    n++;
                }
                catch (Exception e) { BasisDebug.Log("[FreehandMenu] A value could not be reset: " + e.Message, BasisDebug.LogTag.Avatar); }
            }
            BasisDebug.Log("[FreehandMenu] Values reset to defaults: " + n, BasisDebug.LogTag.Avatar);
            AvatarRowsChanged();
        }

        // Whether the source of collection c still has the item (the avatar's items; the setting favourites).
        private bool SourceHasItem(int coll, string key)
        {
            return coll == CollAvatar ? AvatarIndexOf(key) >= 0 : _menu._favs.FavIndexOf(key) >= 0;
        }

        // Brings the arrangement of collection c in line with its items: new items go to the end of the top level, items that are gone leave.
        internal void SyncOrg(int coll)
        {
            if (coll == CollAvatar && _avByHierarchy) return;   // the saved arrangement is kept as it is
            int n = coll == CollAvatar ? _avIdCount : _menu._favs._favCount;
            if (n > 0)
            {
                // items the source no longer has leave the arrangement (an avatar that is still loading, with no items yet, keeps it; so do favourites that cannot be read yet)
                int topBase = coll * OrgMax;
                for (int i = _topCount[coll] - 1; i >= 0; i--)
                {
                    if (_topGroup[topBase + i] < 0 && !SourceHasItem(coll, _topKey[topBase + i])) TopRemove(coll, i);
                }
                for (int group = 0; group < MaxGroups; group++)
                {
                    for (int j = _memberCount[group] - 1; j >= 0 && _groupUsed[group] == 1 && _groupColl[group] == coll; j--)
                    {
                        if (!SourceHasItem(coll, _memberKey[group * MaxMem + j])) MemberRemove(group, j);
                    }
                }
            }
            for (int i = 0; i < n; i++)
            {
                string k = coll == CollAvatar ? _avIdKey[i] : _menu._favs._favKey[i];
                if (k.Length == 0) continue;
                if (GroupOf(k) < 0 && TopOfItem(k) < 0) TopInsert(coll, _topCount[coll], k, -1);
            }
        }

        // ---- which page is which ----

        // The collection a page shows: CollAvatar for the Avatar page, CollFavourites for the Favourites page, the group's collection for a group page, -1 for the other pages.
        internal int PageColl(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            if (kind == KindAvatar || kind == KindFolder) return CollAvatar;
            if (kind == KindFavourites) return CollFavourites;
            if (kind == KindGroup)
            {
                int group = _menu._nav.PageArg(hand);
                return group >= 0 && group < MaxGroups && _groupUsed[group] == 1 ? _groupColl[group] : CollAvatar;
            }
            return -1;
        }

        // The Favourites page in edit mode: "Change order and groups" (Favourites > Edit mode).
        internal bool FavOrderPage(int hand)
        {
            return _menu._nav.PageKind(hand) == KindFavourites && _avEdit == 1 && _editColl == CollFavourites;
        }

        // Opens "Change order and groups": the Favourites page with edit mode ON (leaving it turns edit mode OFF, see NewPage).
        internal void OpenFavOrder(int hand, float anchorX, float anchorY)
        {
            _menu._nav.OpenPageAt(hand, KindFavourites, -1, anchorX, anchorY);
            _avEdit = 1;
            _editColl = CollFavourites;
            AvatarRowsChanged();
        }

        // The top page of a collection (Avatar, Favourites): the one with the Edit mode row, where items are moved and grouped.
        internal bool OrgTopPage(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            return kind == KindAvatar || kind == KindFavourites;
        }

        // The rows changed (edit mode, a group opened or closed, an item moved): read them again and lay out the Avatar and group pages that are open.
        internal void AvatarRowsChanged()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                if (PageColl(hand) < 0) continue;
                _menu._avatarRows.RefreshRows(hand);
                if (_menu._hands[hand].Drawn == 1) _menu._layout.Layout(hand);
            }
        }

        // ---- the rows ----

        // True for the rows of the hand drawn left-aligned (edit mode: handle, text): the items and the group headers of the Avatar page.
        internal bool AvatarLeftRow(int hand, int i)
        {
            if (_avEdit == 0 || !OrgTopPage(hand) || i < 0 || i >= _menu._avatarRows._avCount[hand]) return false;
            int rowKind = _avRowKind[hand * MaxRows + i];
            return rowKind == RowItem || rowKind == RowGroup;
        }

        internal string AvatarRowLabel(int hand, int i)
        {
            int rowIndex = hand * MaxRows + i;
            int rowKind = _avRowKind[rowIndex];
            if (rowKind == RowEdit || rowKind == RowOther || rowKind == RowReset) return _menu._avatarRows._avName[rowIndex];
            int group = _avRowGroup[rowIndex];
            if (rowKind == RowGroup)
            {
                if (_avEdit == 1) return IconHandle + IconPen + IconFolder + _menu._avatarRows._avName[rowIndex] + (_groupOpen[group] == 1 ? IconOpen : IconClosed);   // the items are listed under it
                return _menu._strings.Join(IconFolder, _menu._avatarRows._avName[rowIndex], SubIcon);                                                                      // a sub-menu
            }
            HVRVixxyMenuItem item = rowKind == RowItem ? _menu._avatarRows._avItem[rowIndex] : null;
            if (_avEdit == 0 && FreehandVixxy.IsFolder(item)) return _menu._strings.Join(IconFolder, _menu._avatarRows._avName[rowIndex], SubIcon);
            if (_avEdit == 1 && OrgTopPage(hand)) return (group >= 0 ? IconClose : "") + IconHandle + _menu._avatarRows._avName[rowIndex];
            return _menu._avatarRows._avName[rowIndex];
        }

        // A name for the bookmark of an item (when its page is not open): "" when the avatar has no such item.
        internal string AvatarNameOf(string key)
        {
            int avatarIndex = AvatarIndexOf(key);
            if (avatarIndex < 0 || _menu._avatarRows._avAll[avatarIndex] == null) return "";
            string name = Clean(_menu._avatarRows.AvatarTitle(_menu._avatarRows._avAll[avatarIndex]), MaxChars);
            return FreehandVixxy.IsFolder(_menu._avatarRows._avAll[avatarIndex] as HVRVixxyMenuItem) ? _menu._strings.Join(IconFolder, name) : name;
        }

        // ---- drag and drop ----

        // Where the aim is relative to a row (flat layout coordinates, see FreehandAim): u along the row (0 at the item's place, in units of the text size), dy up the row (1 = half a row above its centre).
        // False when there is no aim.
        private bool EditAim(int hand, int row, out float u, out float dy)
        {
            u = 0f;
            dy = 0f;
            if (_menu._hands[hand].AimOk == 0) return false;
            u = (_menu._hands[hand].AimX - _menu._layout._offsetX[hand * Slots + row]) / SubScale;
            dy = (_menu._hands[hand].AimY - _menu._layout._offsetY[hand * Slots + row]) / (RowStep * 0.5f);
            return true;
        }

        // 0 = the text, 1 = the drag handle, 2 = the "x", 3 = the pen of a group header (u as from EditAim).
        private int EditZone(int hand, int row, float u)
        {
            if (_avRowKind[hand * MaxRows + row] == RowGroup) return u < EdHandleEnd ? 1 : (u < EdPenEnd ? 3 : 0);
            bool grouped = _avRowKind[hand * MaxRows + row] == RowItem && _avRowGroup[hand * MaxRows + row] >= 0;
            if (grouped && u < EdXEnd) return 2;
            if (u < (grouped ? EdHandleEndGrouped : EdHandleEnd)) return 1;
            return 0;
        }

        // The trigger went down on a row of the Avatar page: in edit mode on the "x" of an item, the item leaves its group; on a handle, the drag starts. Returns true when the press was used.
        internal bool EditPress(int hand, int slot)
        {
            if (_avEdit == 0 || !OrgTopPage(hand) || slot < 0 || slot >= _menu._avatarRows._avCount[hand]) return false;
            int rowKind = _avRowKind[hand * MaxRows + slot];
            if (rowKind != RowItem && rowKind != RowGroup) return false;
            float u;
            if (!EditAim(hand, slot, out u, out _)) return false;
            int zone = EditZone(hand, slot, u);
            bool text = zone == 0;   // the text of a row drags it too, as the handle does; a press that never moves is a click (see DropEdit)
            if (!text) _menu._router.Click(hand, slot);
            if (zone == 3)
            {
                _menu._naming.BeginRename(_avRowGroup[hand * MaxRows + slot]);
                return true;
            }
            if (zone == 2)
            {
                RetireItem(_menu._avatarRows._avKey[hand * MaxRows + slot]);
                AvatarRowsChanged();
                _menu._settingsFile.SaveArrangement();
                return true;
            }
            _edText[hand] = text ? (byte)1 : (byte)0;
            _edMoved[hand] = 0;
            _edPressX[hand] = _menu._hands[hand].AimX;
            _edPressY[hand] = _menu._hands[hand].AimY;
            _edPressRow[hand] = slot;
            _edDrag[hand] = rowKind == RowItem ? (byte)1 : (byte)2;
            _edSrcKey[hand] = _menu._avatarRows._avKey[hand * MaxRows + slot];
            _edSrcGroup[hand] = rowKind == RowGroup ? _avRowGroup[hand * MaxRows + slot] : -1;
            _edRow[hand] = -1;
            return true;
        }

        // Each frame while dragging: the row under the aim that a drop would land on, and where relative to it.
        internal void UpdateEditDrag(int hand)
        {
            if (_edDrag[hand] == 0) return;
            if (!OrgTopPage(hand) || _avEdit == 0)
            {
                _edDrag[hand] = 0;
                return;
            }
            if (_edText[hand] == 1 && _edMoved[hand] == 0)
            {
                // dragged by the text: nothing lands anywhere until the aim has really moved away from the press
                float mx = _menu._hands[hand].AimX - _edPressX[hand];
                float my = _menu._hands[hand].AimY - _edPressY[hand];
                if (_menu._hands[hand].AimOk == 1 && mx * mx + my * my > EdTextMove * EdTextMove) _edMoved[hand] = 1;
                else
                {
                    _edRow[hand] = -1;
                    return;
                }
            }
            bool group = _edDrag[hand] == 2;
            int best = -1;
            float bestAbs = 99f;
            float bestDy = 0f;
            int b0 = hand * MaxRows;
            for (int rowIndex = 0; rowIndex < _menu._avatarRows._avCount[hand]; rowIndex++)   // (from row 0: Change order and groups has no Edit mode row)
            {
                int rowKind = _avRowKind[b0 + rowIndex];
                if (rowKind != RowItem && rowKind != RowGroup) continue;
                if (rowKind == RowItem && _menu._avatarRows._avKey[b0 + rowIndex] == _edSrcKey[hand] && !group) continue;                  // over itself
                if (group && (_avRowGroup[b0 + rowIndex] == _edSrcGroup[hand] || (rowKind == RowItem && _avRowGroup[b0 + rowIndex] >= 0))) continue;   // a group goes between top-level entries
                float u;
                float dy;
                if (!EditAim(hand, rowIndex, out u, out dy)) continue;
                if (_menu._layout.ColumnArea(hand, rowIndex, out float from, out float to))
                {
                    if (u * SubScale < from || u * SubScale > to) continue;                          // not over this row's column
                }
                else if (u < -0.6f || u > 1.2f) continue;                                            // not over the list
                float a = Mathf.Abs(dy);
                if (a < bestAbs)
                {
                    bestAbs = a;
                    best = rowIndex;
                    bestDy = dy;
                }
            }
            if (bestAbs > 2.2f) best = -1;
            _edRow[hand] = best;
            if (best < 0) return;
            int krow = _avRowKind[b0 + best];
            int grp = _avRowGroup[b0 + best];
            if (group) _edZone[hand] = bestDy >= 0f ? ZoneBefore : ZoneAfter;
            else if (krow == RowItem && grp < 0) _edZone[hand] = bestDy > 0.45f ? ZoneBefore : (bestDy < -0.45f ? ZoneAfter : ZoneInto);   // on an item: above it, below it, or onto it (a new group)
            else if (krow == RowItem) _edZone[hand] = bestDy >= 0f ? ZoneBefore : ZoneAfter;                                                  // on a member of a group: before or after it
            else _edZone[hand] = bestDy > 0.45f ? ZoneBefore : ZoneInto;                                                                      // on a group header: before the group, or into it
        }

        // The line of an insertion (the slider's line, which no other page of the Avatar menu uses) and the row it is drawn at.
        internal void ShowEditDrag(int hand)
        {
            int row = _edRow[hand];
            if (_edDrag[hand] == 0 || row < 0 || _edZone[hand] == ZoneInto) return;
            if (_edDrag[hand] == 2 && _edZone[hand] == ZoneAfter && _avRowKind[hand * MaxRows + row] == RowGroup)
            {
                // after a group: under its last member
                int group = _avRowGroup[hand * MaxRows + row];
                while (row + 1 < _menu._avatarRows._avCount[hand] && _avRowKind[hand * MaxRows + row + 1] == RowItem && _avRowGroup[hand * MaxRows + row + 1] == group) row++;
            }
            float x = _menu._layout._offsetX[hand * Slots + row];   // (in a single column: where < Back is)
            float length = _menu._layout.ColumnArea(hand, row, out _, out float to) ? to : 0.4f;
            float y = _menu._layout._offsetY[hand * Slots + row] + (_edZone[hand] == ZoneBefore ? 0.5f : -0.5f) * RowStep;
            Vector3 a = _menu._layout.PosAt(hand, x - 0.02f, y);
            Vector3 b = _menu._layout.PosAt(hand, x + length, y);
            _menu._view.ShowCap(CapSlider + hand, true, a, b);
            _menu._view.ShowCap(CapSliderShadow + hand, true, a, b);
        }

        // The colour of a row while something is dragged: the dragged row is dimmed, the row an item would be grouped into is in the vivid version of its colour (FlashHighlight).
        internal Color EditDragColor(int hand, int slot, Color col)
        {
            if (slot >= _menu._avatarRows._avCount[hand]) return col;
            int rowIndex = hand * MaxRows + slot;
            int rowKind = _avRowKind[rowIndex];
            if ((_edDrag[hand] == 1 && rowKind == RowItem && _menu._avatarRows._avKey[rowIndex] == _edSrcKey[hand]) || (_edDrag[hand] == 2 && _avRowGroup[rowIndex] == _edSrcGroup[hand] && (rowKind == RowGroup || (rowKind == RowItem && _avRowGroup[rowIndex] >= 0)))) return new Color(0.6f, 0.6f, 0.6f, 0.6f);
            if (slot == _edRow[hand] && _edZone[hand] == ZoneInto) return _menu._nav.FlashHighlight(col);
            return col;
        }

        // The trigger was released: the dragged item or group lands where the aim is.
        private void DropEdit(int hand)
        {
            if (_edDrag[hand] == 0) return;
            int row = _edRow[hand];
            byte what = _edDrag[hand];
            _edDrag[hand] = 0;
            if (_edText[hand] == 1 && _edMoved[hand] == 0)
            {
                // a press on a text that never moved is a click: a group opens / closes, an item does nothing in edit mode
                _edText[hand] = 0;
                int pg = _edSrcGroup[hand];
                if (what == 2 && pg >= 0 && pg < MaxGroups && _groupUsed[pg] == 1)
                {
                    _menu._router.Click(hand, _edPressRow[hand]);
                    _groupOpen[pg] = _groupOpen[pg] == 1 ? (byte)0 : (byte)1;
                    AvatarRowsChanged();
                    _menu._settingsFile.SaveArrangement();
                }
                return;
            }
            _edText[hand] = 0;
            if (row < 0 || row >= _menu._avatarRows._avCount[hand] || !OrgTopPage(hand)) return;
            int rowKind = _avRowKind[hand * MaxRows + row];
            string tKey = _menu._avatarRows._avKey[hand * MaxRows + row];
            int targetGroup = _avRowGroup[hand * MaxRows + row];
            int zone = _edZone[hand];
            _menu._router.Click(hand, row);
            if (what == 1)
            {
                DropItem(_edSrcKey[hand], rowKind, tKey, targetGroup, zone);
                EnsurePlaced(_edSrcKey[hand]);
            }
            else DropGroup(_edSrcGroup[hand], rowKind, tKey, targetGroup, zone);
            AvatarRowsChanged();
            _menu._settingsFile.SaveArrangement();
        }

        // An item dropped on a row: rowKind / tKey / targetGroup = the kind, the item and the group of the row.
        private void DropItem(string s, int rowKind, string tKey, int targetGroup, int zone)
        {
            if (rowKind == RowItem && tKey == s) return;
            if (rowKind == RowItem && targetGroup < 0)
            {
                if (zone == ZoneInto)
                {
                    // onto an item: a new group where that item is, with it and the dropped one
                    int coll = KeyColl(s);
                    int group = NewGroup(coll);
                    if (group < 0) return;
                    DetachItem(s);
                    int topIndex = TopOfItem(tKey);
                    if (topIndex < 0)
                    {
                        _groupUsed[group] = 0;
                        return;
                    }
                    _topKey[coll * OrgMax + topIndex] = "";
                    _topGroup[coll * OrgMax + topIndex] = group;
                    _memberKey[group * MaxMem] = tKey;
                    _memberKey[group * MaxMem + 1] = s;
                    _memberCount[group] = 2;
                    return;
                }
                DetachItem(s);
                int tj = TopOfItem(tKey);
                if (tj >= 0) TopInsert(KeyColl(s), zone == ZoneBefore ? tj : tj + 1, s, -1);
                return;
            }
            if (rowKind == RowItem)
            {
                // on a member of a group: before or after it
                if (_memberCount[targetGroup] >= MaxMem && GroupOf(s) != targetGroup) return;
                DetachItem(s);
                int j = MemberAt(targetGroup, tKey);
                if (j >= 0) MemberInsert(targetGroup, zone == ZoneBefore ? j : j + 1, s);
                return;
            }
            // on a group header: before the group, or into it as its first item
            if (zone == ZoneBefore)
            {
                int at = TopOfGroup(targetGroup);
                DetachItem(s);
                int now = TopOfGroup(targetGroup);
                TopInsert(KeyColl(s), now >= 0 ? now : at, s, -1);   // the group is gone when the item was its only member: it takes its place
                return;
            }
            if (GroupOf(s) == targetGroup && _memberCount[targetGroup] == 1) return;
            if (_memberCount[targetGroup] >= MaxMem && GroupOf(s) != targetGroup) return;
            DetachItem(s);
            MemberInsert(targetGroup, 0, s);
        }

        // A group dropped before or after the top-level entry of the row (an item, or a group header).
        private void DropGroup(int sg, int rowKind, string tKey, int targetGroup, int zone)
        {
            if (rowKind == RowGroup && targetGroup == sg) return;
            int si = TopOfGroup(sg);
            if (si < 0) return;
            int coll = _groupColl[sg];
            TopRemove(coll, si);
            int topIndex = (rowKind == RowItem && targetGroup < 0) ? TopOfItem(tKey) : TopOfGroup(targetGroup);
            if (topIndex < 0)
            {
                TopInsert(coll, si, "", sg);
                return;
            }
            TopInsert(coll, zone == ZoneBefore ? topIndex : topIndex + 1, "", sg);
        }

        // The trigger / mouse button was released.
        internal void ReleaseTrigger(int hand)
        {
            DropEdit(hand);
            _menu._slider.EndDrag(hand);
            _menu._propEvents.SendRelease(hand);   // a prop item pressed by this button: Release (Props/FreehandPropEvents.cs)
            _menu._controls.CloseAfterRelease(hand);   // an item with CloseMenuOnRelease: the menu closes now
        }
    }
}
