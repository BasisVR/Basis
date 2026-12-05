// Asks the page of the menu what its items are and what they do: the page kind (FreehandPage and its subclasses, one per kind of page) answers the count, label, value, flags and the click of an item.
// The menu holds it as _router.

using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSettings;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandPageRouter
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandPageRouter(FreehandMenuCore menu)
        {
            _menu = menu;
        }



        // ---- the pages ----

        // What the current page of the hand says about its items (UI/Pages/FreehandPage.cs).
        internal int ItemCount(int hand)
        {
            return _pages[_menu._nav.PageKind(hand)].Count(hand);
        }

        internal string ItemLabel(int hand, int i)
        {
            return _pages[_menu._nav.PageKind(hand)].Label(hand, i);
        }

        internal string ItemValue(int hand, int i)
        {
            return _pages[_menu._nav.PageKind(hand)].Value(hand, i);
        }

        // The language (Lang*, 0-8) the text of an item was written in, which picks its font.
        internal int ItemLang(int hand, int i)
        {
            return _pages[_menu._nav.PageKind(hand)].Lang(hand, i);
        }

        internal int ItemValueLang(int hand, int i)
        {
            return _pages[_menu._nav.PageKind(hand)].ValueLang(hand, i);
        }

        // FlagCenter = centred (settings layout), FlagNoClick = cannot be activated (see the API notes). Sliders and the "+N" / "None" rows of Avatar only show something.
        internal int ItemFlags(int hand, int i)
        {
            return _pages[_menu._nav.PageKind(hand)].Flags(hand, i);
        }

        // An item drawn as a settings row: its label right-aligned left of its place, its value left-aligned right of it (a centred item is drawn like the items of the other layouts).
        internal bool IsSettingsRow(int hand, int slot, int flags)
        {
            return slot < SlotBack && _menu._nav.PageKind(hand) != KindMain && _menu._layout.PageLayout(hand) == LaySettings && (flags & (FlagCenter | FlagCaption)) == 0 && !_menu._org.AvatarLeftRow(hand, slot);   // (a caption item is drawn like a centred one)
        }

        // What the slot shows on the current page ("" = not shown).
        internal string Label(int hand, int slot)
        {
            if (slot == SlotBack) return _menu._hands[hand].Depth > 0 ? _menu._translations.T(T_Back) : "";
            if (_menu._crumbs.IsCrumbSlot(slot)) return _menu._crumbs.CrumbLabel(hand, slot - SlotCrumb0);
            if (slot >= SlotStar) return _menu._bookmarkBar.BookmarkLabel(hand, slot);
            if (slot == SlotReserved) return "";
            if (slot >= ItemCount(hand)) return "";
            if (slot < SlotBack && (ItemFlags(hand, slot) & FlagInvisible) != 0) return "";   // an invisible item keeps its place (ItemLabel still gives the width) but shows nothing and cannot be hovered
            return ItemLabel(hand, slot);
        }

        private UnityEngine.Audio.AudioMixerGroup _menuGroup;

        internal void Click(int hand, int slot)
        {
            if (_menu.menuClickSource == null || _menu.menuClickClip == null || _menu._settings._options.Sound == 0) return;
            // Basis' Menu volume applies to the click (FreehandAudio.cs). Not only when the group is null: Basis gives every scene AudioSource without a group the World group (BasisSceneFactory.AttachMixerToAllSceneAudioSources), which would win otherwise.
            if (_menuGroup == null) _menuGroup = FreehandAudio.MenuGroup();   // tried again until Basis' audio is there
            if (_menuGroup != null && _menu.menuClickSource.outputAudioMixerGroup != _menuGroup) _menu.menuClickSource.outputAudioMixerGroup = _menuGroup;
            _menu.menuClickSource.transform.position = _menu._layout._pos[hand * Slots + slot];
            _menu.menuClickSource.PlayOneShot(_menu.menuClickClip);
        }

        // The item of this slot was activated. Returns true when the menu stays open after a thumbstick release (it only moved to another page or changed a setting).
        internal bool Activate(int hand, int slot)
        {
            if (slot == SlotTitle || slot == SlotTitleOut) return true;   // the title does nothing when clicked
            if (_menu._bookmarkBar.ActivateBookmarkSlot(hand, slot)) return true;   // the star, the triangles, a bookmark of the bar
            if (_menu._crumbs.IsCrumbSlot(slot))
            {
                Click(hand, slot);
                _menu._crumbs.GoBackTo(hand, slot - SlotCrumb0);   // a breadcrumb: back to that page
                return true;
            }
            // the click plays unless the menu sound is OFF; the "Menu sound" item is special: turning it OFF is silent, turning it ON clicks (see FreehandSettings.ActivateOption)
            if (slot < SlotBack && slot < ItemCount(hand) && (ItemFlags(hand, slot) & (FlagNoClick | FlagInvisible)) != 0) return true;   // not clickable: nothing happens, the menu stays
            FreehandOwnItem own = slot < SlotBack ? _menu._menus.OwnItemAt(hand, slot) : null;
            bool soundRow = own != null && own.OwnClick;   // (an item of our own menus that plays its click itself)
            if (!soundRow) Click(hand, slot);
            if (slot == SlotBack)
            {
                _menu._nav.GoBack(hand);
                return true;
            }
            if (slot >= ItemCount(hand)) return true;
            return _pages[_menu._nav.PageKind(hand)].Activate(hand, slot);
        }

        // An item of a prop's menu was activated (FreehandPropPage).
        internal bool ActivatePropItem(int hand, int slot)
        {
            int propIndex = _menu._nav.PageArg(hand);
            if (_menu._registry.Prop[propIndex] == null) return false;
            int at = propIndex * MaxItems + _menu._menus.RealItem(hand, slot);
            if ((_menu._registry.Flags[at] & FlagSub) != 0)
            {
                // an item that opens a nested sub-menu: the page opens (when the prop registered it) and the prop is told, so that it can refresh the sub-menu or register it late
                int sub = _menu._registry.FindSub(_menu._registry.Owner[propIndex], _menu._registry.ItemId[at]);
                _menu._propHost.SendActivated(hand, propIndex, slot);
                if (sub >= 0) _menu._nav.OpenPage(hand, KindProp, sub, slot);
                return true;
            }
            if ((_menu._registry.Flags[at] & FlagSlider) != 0)
            {
                string key = _menu._bookmarkBar.PropSliderKey(propIndex, _menu._registry.ItemId[at]);
                _menu._propHost.SendActivated(hand, propIndex, slot);
                _menu._nav.OpenItemPage(hand, KindPropSlider, propIndex, key, slot);
                return true;
            }
            _menu._propHost.SendActivated(hand, propIndex, slot);
            return false;
        }
        internal FreehandPage[] _pages;   // indexed by Kind*

        internal void InitPages()
        {
            _pages = new FreehandPage[Kinds];
            _pages[KindProps] = new FreehandPropsPage(_menu);
            _pages[KindProp] = new FreehandPropPage(_menu);
            _pages[KindOwn] = new FreehandPropPage(_menu);   // our own menus: drawn by the page of the props' menus (Menus/FreehandOwnMenus.cs)
            _pages[KindMain] = _pages[KindOwn];              // the main menu is one of them
            _pages[KindAvatar] = new FreehandAvatarPage(_menu, KindAvatar);
            _pages[KindGroup] = new FreehandAvatarPage(_menu, KindGroup);
            _pages[KindFolder] = new FreehandAvatarPage(_menu, KindFolder);
            _pages[KindFavourites] = new FreehandAvatarPage(_menu, KindFavourites);
            _pages[KindChoice] = new FreehandChoicePage(_menu);
            _pages[KindSlider] = new FreehandSliderPage(_menu);
            _pages[KindPropSlider] = new FreehandPropSliderPage(_menu);
            for (int k = 0; k < _pages.Length; k++)
            {
                if (_pages[k] == null) _pages[k] = _pages[KindMain];   // (every number has a page; the free ones are never opened)
            }
        }
    }
}
