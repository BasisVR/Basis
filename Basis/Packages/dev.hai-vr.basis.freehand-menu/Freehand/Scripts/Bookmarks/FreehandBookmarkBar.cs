// Bookmarks: the star that bookmarks a sub-menu, the triangles that move a bookmark, the row of bookmarks above the menu (the bookmarks bar), the stable identifiers (keys) of the pages, and the
// "Bookmark paths" page (Options > Debug > Bookmark paths). Saving and loading them is in Data/FreehandSettingsFile.cs.
// The menu holds it as _bookmarkBar.

using System;
using HVR.Vixxy;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandBookmarkBar
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandBookmarkBar(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Limits and stable identifiers ----
        internal const int MaxBookmarks = FreehandBookmarks.Max;                    // 4 rows of 8 places above the menu (each place is a pre-built text slot)
        // The stable identifiers of the bookmarks (a path of identifiers, joined with "/"). Our own pages: main, props, avatars, options, languages, options/text-size,
        // options/snap-sliders, options/debug, options/debug/favourite-paths. An Avatar slider or choice: "avatar|TITLE" (plus "|N" for the N-th later item with the same title).
        // A sub-menu of a prop: "prop|UUID|MENUID|INDEX" (the UUID and the identifier the prop registered with, INDEX = which live copy of that prop it is, 0 = the first); the path of a
        // sub-menu inside it would continue with "|identifier" per level.
        internal const string KeyMain = "main";
        internal const string KeyProps = "props";
        internal const string KeyAvatars = "avatars";
        internal const string KeyOptions = "options";
        internal const string KeyTracking = "tracking";
        internal const string KeyFavourites = "shortcuts";   // (the Favourites page was once called Shortcuts; saved bookmarks keep the old key, as do the KeyFav* keys below)
        internal const string KeyLanguage = "languages";
        internal const string KeyContentLanguage = "options/user-content-language";
        internal const string KeyTextColor = "options/text-color";
        internal const string KeyBright = "options/text-brightness";
        internal const string KeyShadow = "options/text-shadow";
        internal const string KeyShare = "options/show-menu-to-others";
        internal const string KeyAlyx = "options/alyx-weapon-switch";
        internal const string KeyAppearance = "options/appearance";
        internal const string KeyBackground = "options/background-transparency";
        internal const string KeyMenuBackground = "options/background-opacity";
        internal const string KeyTextSize = "options/text-size";                    // Text size (VR)
        internal const string KeyTextSizeDesktop = "options/text-size-non-vr";    // Text size (Non-VR)
        internal const string KeySnap = "options/snap-sliders";
        internal const string KeyBookmarks = "options/bookmarks";
        private const string KeyCenter = "options/keep-centered";   // no page anymore (see BookmarkAvailable)
        internal const string KeyDebug = "options/debug";
        internal const string KeyBookmarkPaths = "options/debug/favourite-paths";
        internal const string KeyColorTest = "options/debug/color-picker";
        internal const string KeyFavEdit = "shortcuts/edit-mode";
        internal const string KeyFavOrder = "shortcuts/edit-mode/order";
        internal const string KeyFavRemove = "shortcuts/edit-mode/remove";

        // ---- State ----
        internal readonly FreehandBookmarks _bookmarks = new FreehandBookmarks();

        // Called from Start.
        internal void InitBar()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                _menu._hands[hand].BarY = BarStartY;
                _menu._hands[hand].BarYShown = BarStartY;
                _menu._hands[hand].BarFrom = BarStartY;
            }
        }

        // ---- identifiers, the row, the star and the triangles ----

        // The key of the current page, "" when it cannot be bookmarked.
        internal string PageKey(int hand)
        {
            return _menu._router._pages[_menu._nav.PageKind(hand)].Key(hand);   // UI/Pages/FreehandPage.cs
        }

        internal string PropKey(int propIndex)
        {
            if (propIndex >= MaxProps) return _menu._strings.Join(_menu._registry.BookmarkKey[_menu._registry.Owner[propIndex]], "/", _menu._registry.SubmenuId[propIndex]);   // a nested sub-menu: its prop's key and its identifier
            return _menu._registry.BookmarkKey[propIndex];
        }

        internal bool IsPropKey(string key)
        {
            return key.Length > 5 && key.StartsWith("prop|", System.StringComparison.Ordinal);
        }

        // The live prop a bookmark refers to (same UUID, identifier and index), -1 when it is not registered right now.
        internal int FindPropKey(string key)
        {
            for (int i = 0; i < Regs; i++) if (_menu._registry.Prop[i] != null && PropKey(i) == key) return i;
            return -1;
        }

        // The slider of a prop's item: "pslider|" + the key of its menu + "#" + the item's identifier.
        private const string PropSliderPrefix = "pslider|";

        internal static bool IsPropSliderKey(string key)
        {
            return key.StartsWith(PropSliderPrefix, System.StringComparison.Ordinal);
        }

        internal string PropSliderKey(int reg, string itemId)
        {
            return PropSliderPrefix + PropKey(reg) + "#" + itemId;
        }

        // The slider item (reg * MaxItems + item) of such a key, -1 when it is not there now (no prop, no item, or no longer a slider).
        internal int FindPropSlider(string key)
        {
            if (!IsPropSliderKey(key)) return -1;
            FreehandMenuRegistry r = _menu._registry;
            for (int reg = 0; reg < Regs; reg++)
            {
                if (r.Prop[reg] == null) continue;
                string menuKey = PropKey(reg);
                int idAt = PropSliderPrefix.Length + menuKey.Length + 1;
                if (key.Length <= idAt || key[idAt - 1] != '#' || string.CompareOrdinal(key, PropSliderPrefix.Length, menuKey, 0, menuKey.Length) != 0) continue;
                for (int j = 0; j < r.Count[reg]; j++)
                {
                    string id = r.ItemId[reg * MaxItems + j];
                    if ((r.Flags[reg * MaxItems + j] & (FlagSlider | FlagHidden)) == FlagSlider && key.Length == idAt + id.Length && string.CompareOrdinal(key, idAt, id, 0, id.Length) == 0) return reg * MaxItems + j;
                }
            }
            return -1;
        }

        // The item of the prop slider page of the hand, -1 when this is no such page or the item is gone.
        internal int PageSliderItem(int hand)
        {
            return _menu._nav.PageKind(hand) == KindPropSlider ? FindPropSlider(_menu._nav.CurrentPageKey(hand)) : -1;
        }

        // A favourite (a Basis setting put in the Favourites page): "fav|" + its setting key.
        private bool IsFavItemKey(string key)
        {
            return key.Length > 4 && key.StartsWith(FavItemPrefix, System.StringComparison.Ordinal);
        }

        internal bool IsAvatarKey(string key)
        {
            return key.Length > 7 && key.StartsWith("avatar|", System.StringComparison.Ordinal);
        }

        internal bool BookmarkAvailable(string key)
        {
            if (key == KeyAlyx) return FreehandMenuSettings.HoldClickOffered;   // a saved bookmark of the disabled option is kept, not shown
            if (key == KeyCenter) return false;   // the page Keep menus centred had before it was a switch: a saved bookmark of it is kept, not shown
            if (IsAvatarKey(key)) return _menu._org.AvatarIndexOf(key) >= 0;
            if (IsFavItemKey(key))
            {
                _menu._favs.EnsureFresh();   // (the favourites were not read before the Favourites page was opened)
                return _menu._favs.FavOpensPage(_menu._favs.FavIndexOf(key));
            }
            if (_menu._org.IsGroupKey(key))
            {
                _menu._favs.EnsureFresh();   // (the groups of favourites are arranged when the favourites are read)
                int group = _menu._org.FindGroupKey(key);
                return group >= 0 && !(_menu._org._avByHierarchy && _menu._org._groupColl[group] == CollAvatar);   // (the avatar's own folders replace the groups)
            }
            if (key == KeyProps) return _menu._registry.OrderCount > 0;
            if (IsPropKey(key)) return FindPropKey(key) >= 0;
            if (IsPropSliderKey(key)) return FindPropSlider(key) >= 0;
            return key.Length > 0;
        }

        // The bookmark shown in the j-th place of the bar (the bookmarks whose submenu exists right now), -1 when there are fewer.
        internal int BookmarkAt(int j)
        {
            int n = 0;
            for (int i = 0, iEnd = _bookmarks.Count; i < iEnd; i++)
            {
                if (!BookmarkAvailable(_bookmarks.Keys[i])) continue;
                if (n == j) return i;
                n++;
            }
            return -1;
        }

        internal int BookmarkMaskNow()
        {
            int mask = 0;
            for (int i = 0, iEnd = _bookmarks.Count; i < iEnd; i++) if (BookmarkAvailable(_bookmarks.Keys[i])) mask = mask | (1 << i);
            return mask | (_bookmarks.Count << 16);
        }

        internal int BookmarkShownCount()
        {
            int n = 0;
            for (int i = 0, iEnd = _bookmarks.Count; i < iEnd; i++) if (BookmarkAvailable(_bookmarks.Keys[i])) n++;
            return n;
        }

        internal int BookmarkIndex(string key)
        {
            return _bookmarks.IndexOf(key);
        }

        // A bookmark's key as its path of identifiers, e.g. ["options","snap-sliders"] or ["prop","UUID","menu-id","0"].
        private string PathText(string key)
        {
            string r = "[\"";
            for (int i = 0; i < key.Length; i++)
            {
                if (key[i] == '/' || key[i] == '|') r = r + "\",\"";
                else r = r + key[i];
            }
            return r + "\"]";
        }

        // The translation key of the name of one of our own pages, -1 for an Avatar or a prop page (their names are literal).
        internal int KeyTextKey(string key)
        {
            FreehandOwnMenu own = _menu._own.FindByKey(key);
            if (own != null) return own.TitleText;   // a menu built through the private API (Menus/FreehandOwnMenus.cs)
            if (key == KeyMain) return T_Freehand;
            if (key == KeyProps) return T_Props;
            if (key == KeyFavourites) return T_Favourites;
            if (key == KeyAvatars) return T_Avatar;
            if (key == KeyFavOrder) return T_FavOrder;
            return -1;
        }

        internal string BookmarkName(string key)
        {
            int tk = KeyTextKey(key);
            if (tk >= 0) return _menu._translations.T(tk);
            if (IsPropSliderKey(key))
            {
                int at = FindPropSlider(key);
                return at >= 0 ? _menu._registry.Label[at] : "";
            }
            if (IsAvatarKey(key)) return _menu._org.AvatarNameOf(key);
            if (key.Length > 4 && _menu._org.KeyColl(key) == CollFavourites)
            {
                int ff = _menu._favs.FavIndexOf(key);   // the slider / options page of a setting favourite is titled with the setting
                return ff >= 0 ? _menu._favs._favTitle[ff] : "";
            }
            if (_menu._org.IsGroupKey(key))
            {
                int fg = _menu._org.FindGroupKey(key);
                return fg >= 0 ? _menu._strings.Join(IconFolder, Clean(_menu._org.GroupName(fg), MaxChars)) : "";   // the folder icon marks a group, in its title and in the bookmarks bar
            }
            int propIndex = FindPropKey(key);
            return propIndex >= 0 ? _menu._registry.Title[propIndex] : "";
        }

        internal int BookmarkLang(string key)
        {
            if (key == KeyMain) return _menu._translations.Lang;
            if (IsPropSliderKey(key))
            {
                int at = FindPropSlider(key);
                return at >= 0 ? _menu._registry.LabelLang[at] : LangEn;
            }
            if (IsPropKey(key))
            {
                int propIndex = FindPropKey(key);
                return propIndex >= 0 ? _menu._registry.TitleLang[propIndex] : LangEn;
            }
            return _menu._translations.Lang;
        }

        // The text of the star (a filled one for a bookmark) or of a place of the bar; "" = nothing there.
        internal string BookmarkLabel(int hand, int slot)
        {
            if (slot == SlotTitle)
            {
                string tk = PageKey(hand);
                if (_menu._nav.PageKind(hand) == KindMain) return _menu._settings._options.RootTitle == 1 ? _menu._translations.T(T_FreehandMenu) : "";   // the main menu is named too (Options > Show root menu title)
                return tk.Length == 0 ? "" : BookmarkName(tk);
            }
            if (slot == SlotTitleOut) return Time.time < _menu._hands[hand].OutAt + OutSeconds ? _menu._hands[hand].OutText : "";
            if (slot == SlotClose) return _menu._settings._options.CloseButton == 1 ? "\ue5cd" : "";   // the Material Icons "close" (x)
            if (_menu._settings._options.LockBookmarks != 0 && (slot == SlotStar || slot == SlotLeft || slot == SlotRight)) return "";   // locked: the bookmarks cannot be edited
            if (slot == SlotStar)
            {
                string key = PageKey(hand);
                if (key.Length == 0) return "";
                return BookmarkIndex(key) >= 0 ? "" : "";
            }
            if (slot == SlotLeft || slot == SlotRight)
            {
                string pk = PageKey(hand);
                if (pk.Length == 0 || BookmarkIndex(pk) < 0 || BookmarkShownCount() < 2) return "";
                return slot == SlotLeft ? "" : "";
            }
            if (_menu._settings._options.LockBookmarks == 2) return "";   // Bookmarks: Hidden, the bar is not shown at all
            int bookmark = BookmarkAt(slot - SlotBookmark0);
            if (bookmark < 0) return "";
            return BookmarkName(_bookmarks.Keys[bookmark]);   // the current one is drawn as a negative image (UI/Widgets/FreehandPlates.cs)
        }

        // The bookmark this page's bookmark would swap places with when a triangle is clicked, -1 when it is at that end of the bar (the bar does not cycle).
        internal int ArrowTarget(int hand, int slot)
        {
            int cur = BookmarkIndex(PageKey(hand));
            if (cur < 0) return -1;
            int jc = -1;
            for (int j = 0; j < MaxBookmarks; j++)
            {
                int bookmark = BookmarkAt(j);
                if (bookmark < 0) break;
                if (bookmark == cur) jc = j;
            }
            if (jc < 0) return -1;
            int dir = slot == SlotLeft ? -1 : 1;
            int t = jc + dir;
            return t >= 0 ? BookmarkAt(t) : -1;
        }

        private void MoveBookmark(int hand, int slot)
        {
            int to = ArrowTarget(hand, slot);
            int from = BookmarkIndex(PageKey(hand));
            if (to < 0 || from < 0) return;
            _bookmarks.Swap(from, to);
            _menu._settingsFile.SettingsChanged();
        }

        internal bool IsBookmarkSlot(int slot)
        {
            return slot >= SlotBookmark0 && slot < SlotBookmark0 + MaxBookmarks;
        }

        internal string BookmarkLabelAt(int hand, int j)
        {
            return BookmarkLabel(hand, SlotBookmark0 + j);
        }

        // The bookmark at index i leaves the list (the others close up).
        private void RemoveBookmarkAt(int i)
        {
            _bookmarks.RemoveAt(i);
        }

        private void ToggleBookmark(int hand)
        {
            string key = PageKey(hand);
            if (key.Length == 0) return;
            int at = BookmarkIndex(key);
            if (at >= 0) RemoveBookmarkAt(at);
            else _bookmarks.Add(key);
            _menu._settingsFile.SettingsChanged();
        }

        // Switches directly to a bookmark: its < Back goes where this page's < Back is (the centre on the main page), and goes back to the main page.
        private void JumpToBookmark(int hand, int bookmark)
        {
            string key = _bookmarks.Keys[bookmark];
            if (IsPropKey(key) && FindPropKey(key) < 0) return;   // the prop of this bookmark is not registered right now (it left, or has not announced itself yet): nothing to open
            if (IsPropSliderKey(key) && FindPropSlider(key) < 0) return;
            float anchorX = 0f;
            float anchorY = 0f;
            if (_menu._hands[hand].Depth > 0)
            {
                anchorX = _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth];
                anchorY = _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth];
            }
            _menu._hands[hand].Depth = 0;
            if (key == KeyMain)
            {
                _menu._nav.NewPage(hand);
                return;
            }
            FreehandOwnMenu own = _menu._own.FindByKey(key);
            if (own != null)
            {
                _menu._own.PushParents(hand, own, anchorX, anchorY);   // so that < Back leads to the parent of the page, not to the main menu
                _menu._own.OpenAt(hand, own, anchorX, anchorY);
                return;
            }
            PushAncestors(hand, key, anchorX, anchorY);   // so that < Back leads to the parent of the page, not to the main menu
            if (key == KeyProps) _menu._nav.OpenPageAt(hand, KindProps, -1, anchorX, anchorY);
            else if (key == KeyFavourites) _menu._nav.OpenPageAt(hand, KindFavourites, -1, anchorX, anchorY);
            else if (key == KeyFavOrder) _menu._org.OpenFavOrder(hand, anchorX, anchorY);
            else if (key == KeyAvatars)
            {
                _menu._avatarRows.LoadItems();
                _menu._nav.OpenPageAt(hand, KindAvatar, -1, anchorX, anchorY);
            }
            else if (IsFavItemKey(key))
            {
                // the slider page or the values page of a setting favourite (like the Favourites page opens them: no Avatar index, the page is found by the key)
                _menu._favs.ReadFavourites(true);
                int favIndex = _menu._favs.FavIndexOf(key);
                if (!_menu._favs.FavOpensPage(favIndex)) return;
                _menu._nav.PushPage(hand, _menu._favs._favKind[favIndex] == FreehandFavouritesRows.FavSlider ? KindSlider : KindChoice, -1, key, anchorX, anchorY);
            }
            else if (IsAvatarKey(key))
            {
                _menu._avatarRows.LoadItems();
                int avatarIndex = _menu._org.AvatarIndexOf(key);
                HVRVixxyMenuItem target = avatarIndex >= 0 ? _menu._avatarRows._avAll[avatarIndex] as HVRVixxyMenuItem : null;   // (an HVR Freehand Menu Item has no page of its own: its pages are prop pages)
                if (target == null) return;
                _menu._nav.PushPage(hand, FreehandVixxy.IsFolder(target) ? KindFolder : FreehandVixxy.IsSlider(target) ? KindSlider : KindChoice, avatarIndex, key, anchorX, anchorY);
            }
            else if (_menu._org.IsGroupKey(key))
            {
                int fg = _menu._org.FindGroupKey(key);
                if (fg >= 0) _menu._nav.OpenPageAt(hand, KindGroup, fg, anchorX, anchorY);
            }
            else if (IsPropSliderKey(key)) _menu._nav.PushPage(hand, KindPropSlider, FindPropSlider(key) / MaxItems, key, anchorX, anchorY);
            else _menu._nav.OpenPageAt(hand, KindProp, FindPropKey(key), anchorX, anchorY);
        }

        // The pages above the page of a bookmark (Options for Snap sliders, the Props list and the parent sub-menus for a prop's sub-menu...), pushed under it with their < Back at the same place,
        // so that < Back on the page opened from the bookmarks bar goes to its parent like when it was opened by hand.
        private void PushAncestors(int hand, string key, float anchorX, float anchorY)
        {
            if (key == KeyFavOrder) _menu._own.PushParents(hand, _menu._own.FavRemove, anchorX, anchorY);   // the Favourites page, Edit mode (the parents of Remove favourites too)
            else if (IsFavItemKey(key)) _menu._nav.PushPage(hand, KindFavourites, -1, "", anchorX, anchorY);   // its parent is the Favourites page
            else if (IsAvatarKey(key))
            {
                _menu._avatarRows.LoadItems();
                _menu._nav.PushPage(hand, KindAvatar, -1, "", anchorX, anchorY);
                int at = _menu._org.AvatarIndexOf(key);
                if (at >= 0) PushFolders(hand, _menu._org._avParent[at], 0, anchorX, anchorY);
            }
            else if (_menu._org.IsGroupKey(key))
            {
                int fg = _menu._org.FindGroupKey(key);
                if (fg >= 0) _menu._nav.PushPage(hand, _menu._org._groupColl[fg] == CollFavourites ? KindFavourites : KindAvatar, -1, "", anchorX, anchorY);
            }
            else if (key != KeyProps && key != KeyOptions && key != KeyFavourites && key != KeyAvatars)
            {
                bool slider = IsPropSliderKey(key);
                int sliderAt = slider ? FindPropSlider(key) : -1;
                int propIndex = slider ? (sliderAt < 0 ? -1 : sliderAt / MaxItems) : FindPropKey(key);
                if (propIndex < 0) return;
                int[] chain = new int[MaxDepth];
                int n = 0;
                int c = propIndex;
                while (c >= MaxProps && n < MaxDepth - 2)
                {
                    int parent = ParentSub(c);
                    if (parent < 0) break;
                    chain[n++] = parent;
                    c = parent;
                }
                if (_menu._registry.IsAvatarMenu(propIndex))
                {
                    _menu._avatarRows.LoadItems();
                    _menu._nav.PushPage(hand, KindAvatar, -1, "", anchorX, anchorY);   // an avatar's menu is reached from the Avatar page (its HVR Freehand Menu Item), not from Props
                }
                else _menu._nav.PushPage(hand, KindProps, -1, "", anchorX, anchorY);
                for (int i = n - 1; i >= 0; i--) _menu._nav.PushPage(hand, KindProp, chain[i], "", anchorX, anchorY);
                if (slider) _menu._nav.PushPage(hand, KindProp, propIndex, "", anchorX, anchorY);   // the menu that holds the item
            }
        }

        // The folders of the avatar down to `folder` (outermost first).
        private void PushFolders(int hand, int folder, int depth, float anchorX, float anchorY)
        {
            if (folder < 0 || depth >= MaxDepth) return;
            PushFolders(hand, _menu._org._avParent[folder], depth + 1, anchorX, anchorY);
            _menu._nav.PushPage(hand, KindFolder, folder, _menu._org._avIdKey[folder], anchorX, anchorY);
        }

        // The menu of a prop that has the item opening the nested sub-menu in place `sub`, -1 when none (the prop changed its menu).
        private int ParentSub(int sub)
        {
            int owner = _menu._registry.Owner[sub];
            for (int c = 0; c < Regs; c++)
            {
                if (_menu._registry.Prop[c] == null || _menu._registry.Owner[c] != owner || c == sub) continue;
                for (int j = 0; j < _menu._registry.Count[c] && j < MaxItems; j++)
                    if ((_menu._registry.Flags[c * MaxItems + j] & FlagSub) != 0 && _menu._registry.ItemId[c * MaxItems + j] == _menu._registry.SubmenuId[sub]) return c;
            }
            return -1;
        }

        private const float BarMoveSeconds = 0.05f;   // the bookmarks bar goes up in this time when the page needs room

        // Every frame: eases the bookmarks bar towards its height (an ease-out cubic), moving the places of its labels.
        internal void AnimateBar(int hand)
        {
            if (_menu._hands[hand].BarYShown == _menu._hands[hand].BarY) return;
            float progress = Mathf.Clamp01((Time.time - _menu._hands[hand].BarT) / BarMoveSeconds);
            float y = progress >= 1f ? _menu._hands[hand].BarY : Mathf.Lerp(_menu._hands[hand].BarFrom, _menu._hands[hand].BarY, _menu._nav.EaseOutCubic(progress));
            float d = y - _menu._hands[hand].BarYShown;
            _menu._hands[hand].BarYShown = y;
            int slotBase = hand * Slots;
            for (int j = 0; j < MaxBookmarks; j++)
            {
                int i = slotBase + SlotBookmark0 + j;
                _menu._layout._offsetY[i] += d;
                _menu._layout._pos[i] = _menu._layout.PosAt(hand, _menu._layout._offsetX[i], _menu._layout._offsetY[i]);
            }
            _menu._hands[hand].NetDirty = 1;
        }

        // ---- hooks used by the rest of the menu ----

        // A click on the star, on a triangle or on a bookmark of the bar. Returns false when the slot is none of those.
        internal bool ActivateBookmarkSlot(int hand, int slot)
        {
            if (slot == SlotClose)
            {
                _menu._router.Click(hand, slot);
                _menu._controls.ForceMenu(hand, 2);   // closes like the thumbstick: the page stack is kept, so the menu reopens on this page
                return true;
            }
            if (slot == SlotStar)
            {
                _menu._router.Click(hand, slot);
                ToggleBookmark(hand);
                return true;
            }
            if (slot == SlotLeft || slot == SlotRight)
            {
                if (ArrowTarget(hand, slot) < 0) return true;   // cannot move: not clickable (no sound, nothing happens)
                _menu._router.Click(hand, slot);
                MoveBookmark(hand, slot);
                return true;
            }
            if (IsBookmarkSlot(slot))
            {
                int bookmark = BookmarkAt(slot - SlotBookmark0);
                _menu._router.Click(hand, slot);
                if (bookmark >= 0) JumpToBookmark(hand, bookmark);
                return true;
            }
            return false;
        }

        // ---- the "Bookmark paths" page (Options > Debug > Bookmark paths): the technical path of each bookmark, one per line, with a Delete button ----

        internal int BookmarkPathsCount()
        {
            return _bookmarks.Count > 0 ? _bookmarks.Count : 1;
        }

        internal string BookmarkPathsLabel(int i)
        {
            return _bookmarks.Count == 0 ? _menu._translations.T(T_None) : PathText(_bookmarks.Keys[i]);   // the technical path of the bookmark
        }

        internal string BookmarkPathsValue()
        {
            return _bookmarks.Count > 0 ? _menu._translations.T(T_Delete) : "";
        }

        internal int BookmarkPathsLang()
        {
            return LangEn;   // technical text: Latin
        }

        internal int BookmarkPathsFlags()
        {
            return _bookmarks.Count == 0 ? FlagCenter | FlagNoClick : 0;   // "None" only shows something; the other rows have a Delete button
        }

        // Delete: this bookmark is removed from the list (the others close up). Returns true (the page stays open).
        internal bool ActivateBookmarkPaths(int hand, int slot)
        {
            if (slot < _bookmarks.Count)
            {
                RemoveBookmarkAt(slot);
                _menu._settingsFile.SettingsChanged();
                _menu._layout.Layout(hand);
            }
            return true;
        }
    }
}
