// Shim host: the implementation of IFreehandMenuHost. Props (BasisFreehandMenuShim) register, update and remove menus on us with typed specs, which go to the private API that
// builds every menu (Menus/FreehandMenuApi.cs); we tell them when an item is activated, and they may give an anchor position. The API is described in SHIM.md.
//
// The menu holds it as _propHost.

using System.Collections.Generic;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPacket;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandMirroring;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandPropHost : IFreehandMenuHost
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandPropHost(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Limits (the registry's are in FreehandMenuRegistry) ----
        internal const int MaxProps = FreehandMenuRegistry.MaxProps;
        internal const int MaxSubs = FreehandMenuRegistry.MaxSubs;
        internal const int Regs = FreehandMenuRegistry.Regs;
        internal const int MainTheme = FreehandMenuRegistry.MainTheme;
        internal const int MaxItems = FreehandMenuRegistry.MaxItems;
        internal const int MaxChars = 32;                   // the menu's own rows (avatar items, group names)
        internal const int MaxPropChars = 256;              // a text of a prop (title, label, value): a longer one ends with "~"
        internal const int MaxRaw = 640;                    // a text a prop gives is cut to this length (it is cut again to MaxChars when shown)

        // ---- Item flags (FreehandMenuRegistry.ItemFlagBits) ----
        internal const int FlagCenter = FreehandMenuRegistry.FlagCenter;
        internal const int FlagNoClick = FreehandMenuRegistry.FlagNoClick;
        internal const int FlagListMask = FreehandMenuRegistry.FlagListMask;
        internal const int FlagListShift = FreehandMenuRegistry.FlagListShift;
        internal const int FlagListDown = FreehandMenuRegistry.FlagListDown;
        internal const int FlagListLeft = FreehandMenuRegistry.FlagListLeft;
        internal const int FlagListRight = FreehandMenuRegistry.FlagListRight;
        internal const int FlagLeftHand = FreehandMenuRegistry.FlagLeftHand;
        internal const int FlagRightHand = FreehandMenuRegistry.FlagRightHand;
        internal const int FlagDesktop = FreehandMenuRegistry.FlagDesktop;
        internal const int FlagModeMask = FreehandMenuRegistry.FlagModeMask;
        internal const int FlagCaption = FreehandMenuRegistry.FlagCaption;
        internal const int FlagHidden = FreehandMenuRegistry.FlagHidden;
        internal const int FlagInvisible = FreehandMenuRegistry.FlagInvisible;
        internal const int FlagDim = FreehandMenuRegistry.FlagDim;
        internal const int FlagDesc = FreehandMenuRegistry.FlagDesc;
        internal const int FlagBig = FreehandMenuRegistry.FlagBig;
        internal const int FlagSub = FreehandMenuRegistry.FlagSub;
        internal const int FlagSlider = FreehandMenuRegistry.FlagSlider;
        internal const int FlagOpens = FlagSub | FlagSlider;  // the item opens another page: it has the ">"

        // ---- Thematic colour ----
        // The main menu's hover colour is the bluish-purple accent of the Basis UI (AccentColor of the Basis StylePalette, sRGB 0.474 0.492 0.824) in OKLch: chroma 0.1266, hue 279.8 degrees; its lightness is
        // L = 0.7875 (the one of the old pink #ff8ae0, which is kept for every thematic colour: a prop only chooses the chroma and the hue; the chroma is lowered when it does not fit in sRGB).
        // The colour the menu ships with, in OKLch: chroma 0.126 and hue 280 degrees (Options > Appearance > Text colour changes it, in steps of 0.002 and 1 degree: see _opt.TextChroma, _opt.TextHue).

        // ---- Registered props (the API) ----
        private FreehandMenuRegistry _registry => _menu._registry;   // (the menu's: it holds our own menus too, Menus/FreehandMenuRegistry.cs)
        private float _expireAt;

        // ---- the API: messages from props ----

        internal FreehandHand ModeName(int hand)
        {
            if (FreehandPlatform.IsDesktop) return FreehandHand.NonHand;
            return hand == 0 ? FreehandHand.LeftHand : FreehandHand.RightHand;
        }

        // ---- translations: the text of a localization key comes from the prop (Localization/FreehandPropText.cs) ----

        // The k-th tag the player's language accepts, best first; null after the last.
        private string CandidateTag(int lang, int k)
        {
            if (lang == LangJa) return k == 0 ? TagJa : null;
            if (lang == LangKo) return k == 0 ? TagKo : null;
            if (lang == LangZhTw) return k == 0 ? TagZhTw : (k == 1 ? TagZhHant : null);
            if (lang == LangZhHk) return k == 0 ? TagZhHk : (k == 1 ? TagZhHantHk : (k == 2 ? TagZhHant : (k == 3 ? TagZhTw : null)));
            if (lang == LangZhCn) return k == 0 ? TagZhCn : (k == 1 ? TagZhHans : null);
            if (lang == LangEsMx) return k == 0 ? TagEsMx : (k == 1 ? TagEs : null);
            if (lang == LangEs) return k == 0 ? TagEs : null;
            if (lang == LangDe) return k == 0 ? TagDe : null;
            if (lang == LangFr) return k == 0 ? TagFr : null;
            if (lang == LangIt) return k == 0 ? TagIt : null;
            if (lang == LangPt) return k == 0 ? TagPt : null;
            if (lang == LangNl) return k == 0 ? TagNl : null;
            if (lang == LangRu) return k == 0 ? TagRu : null;
            if (lang == LangAr) return k == 0 ? TagAr : null;
            if (lang == LangUr) return k == 0 ? TagUr : null;
            if (lang == LangHi) return k == 0 ? TagHi : null;
            if (lang == LangBn) return k == 0 ? TagBn : null;
            return k == 0 ? TagEn : null;
        }

        // The player moved the slider of item `at` of registry place reg to `fraction` (0 to 1).
        internal void MoveSlider(int hand, int reg, int at, float fraction)
        {
            float value = Mathf.Lerp(_registry.SliderMin[at], _registry.SliderMax[at], fraction);
            if (value == _registry.SliderValue[at]) return;
            _registry.SliderValue[at] = value;
            _menu._menus.ShowSliderPercent(at);
            _registry.Prop[reg].PushSliderDrag(_registry.ItemId[at], ModeName(hand), value);
        }

        // The player took the slider of item `at`.
        internal void BeginSlider(int hand, int at)
        {
            _registry.Prop[at / FreehandMenuRegistry.MaxItems].PushInteraction(_registry.ItemId[at], ModeName(hand), FreehandInteractionEventType.DragBegan);
        }

        // The player let go of it; `moved` = the drag set a value.
        internal void EndSlider(int hand, int at, bool moved)
        {
            BasisFreehandMenuShim prop = _registry.Prop[at / FreehandMenuRegistry.MaxItems];
            if (moved) prop.PushSliderRelease(_registry.ItemId[at], ModeName(hand), _registry.SliderValue[at]);
            prop.PushInteraction(_registry.ItemId[at], ModeName(hand), FreehandInteractionEventType.DragEnded);
        }

        public void SetItemSliderValue(BasisFreehandMenuShim prop, string menuId, string itemId, float value)
        {
            int reg, j;
            if (FindItemPlace(prop, menuId, itemId, out reg, out j)) _menu._menus.SetItemSliderValue(reg, j, value);
        }

        // The player chose another "User-content language": every answer is forgotten and every text picked again; open menus and the others' menus are drawn again.
        internal void ContentLanguageChanged()
        {
            if (_registry == null) return;
            for (int i = 0; i < MaxProps; i++) _menu._propText.ClearPropText(i);
            _menu._menus.OnLanguageChanged();
            for (int hand = 0; hand < 2; hand++)
            {
                _menu._hands[hand].BookmarkMask = -1;   // (the names of the bookmarks of props)
                if (_menu._hands[hand].Open == 1) _menu._layout.Layout(hand);
            }
            _menu._ghostView.Redraw();
        }

        internal string LangTagOf(int lang)
        {
            return CandidateTag(lang, 0);
        }

        // ---- IFreehandMenuHost: what the props' BasisFreehandMenuShim objects call (direct calls with typed specs) ----

        internal static string Clean(string s, int max)
        {
            return FreehandMenuRegistry.Clean(s, max);
        }

        // Adds the prop, or replaces its menu (Menus/FreehandMenuApi.cs, which builds every menu).
        // A menu made by a script of an avatar is only for the player who wears that avatar: on the other players' clients it is refused (the shim keeps it, and ExpireProps asks again, in
        // case the avatar was not linked to its player yet). It is never in the Props page: the avatar's HVR Freehand Menu Items show it in the Avatar page (Auxiliary/HVRFreehandMenuItem.cs).
        public bool RegisterRoot(BasisFreehandMenuShim prop, FreehandMenuSpec spec)
        {
            if (prop == null || prop.InertHere()) return false;   // an avatar's menu, on the client of a player who does not wear it
            Component avatar = prop.OwnerAvatar();
            int i = _menu._menus.RegisterRoot(prop, spec);
            if (i < 0) return false;
            byte avatarRoot = avatar != null ? (byte)1 : (byte)0;
            if (_registry.AvatarRoot[i] != avatarRoot)
            {
                _registry.AvatarRoot[i] = avatarRoot;
                _registry.Dirty = 1;
            }
            return true;
        }

        // A nested sub-menu of the prop's menu, opened by an item with the Submenu flag and the id spec.SubmenuId.
        public bool RegisterSubmenu(BasisFreehandMenuShim prop, FreehandMenuSpec spec)
        {
            return _menu._menus.RegisterSubmenu(prop, spec) >= 0;
        }

        public void RemoveSubmenu(BasisFreehandMenuShim prop, string id)
        {
            int i = _registry.FindProp(prop);
            int k = i >= 0 && id != null ? _registry.FindSub(i, FreehandMenuRegistry.SubIdOf(id)) : -1;
            if (k >= 0) _registry.FreeSub(k);
        }

        // The place of the item itemId in the prop's own menu (menuId "") or in its sub-menu menuId: registry place reg and item j. false when there is none.
        private bool FindItemPlace(BasisFreehandMenuShim prop, string menuId, string itemId, out int reg, out int j)
        {
            reg = -1; j = -1;
            int i = _registry.FindProp(prop);
            if (i < 0) return false;
            reg = i;
            if (!string.IsNullOrEmpty(menuId))
            {
                reg = _registry.FindSub(i, FreehandMenuRegistry.SubIdOf(menuId));
                if (reg < 0) return false;
            }
            j = _registry.FindItem(reg, itemId);
            return j >= 0;
        }

        // For tests: the text the menu shows now for the label of an item of the prop's own menu (menuId "") or of its sub-menu menuId; null when there is no such item.
        internal string ShownLabel(BasisFreehandMenuShim prop, string menuId, string itemId)
        {
            int reg, j;
            return FindItemPlace(prop, menuId, itemId, out reg, out j) ? _registry.Label[reg * MaxItems + j] : null;
        }

        // For tests: opens the prop's menu on hand 0 and gives its title as the ghost packet would carry it for that language (index of LangTagOf), null when it carries none.
        private string GhostTitleIn(BasisFreehandMenuShim prop, string menuId, string langTag)
        {
            for (int i = 0; i < MaxProps; i++)
            {
                if (_registry.Prop[i] != prop) continue;
                int reg = string.IsNullOrEmpty(menuId) ? i : _registry.FindSub(i, FreehandMenuRegistry.SubIdOf(menuId));
                if (reg < 0) return null;
                _menu._nav.OpenPageAt(0, KindProp, reg, 0f, 0f);
                return _menu._propText.PropSlotLabelIn(0, SlotTitle, LangIndex(langTag), out _);
            }
            return null;
        }

        // For tests: sends the open prop menu of hand 0 through the packet and reads it back as the player with language viewerTag would draw the title of the ghost.
        internal string GhostTitleSeenIn(BasisFreehandMenuShim prop, string menuId, string senderTag, string viewerTag)
        {
            int saved = _menu._translations.Lang;
            _menu._translations.Lang = LangIndex(senderTag);
            GhostTitleIn(prop, menuId, senderTag);   // (opens the page, which also makes the arrays below)
            _menu._hands[0].MenuRot = Quaternion.identity;
            _menu._hands[0].MScale = 1f;
            _menu._hands[0].Radius = 0.3f;
            _menu._hands[0].Normal = Vector3.back;
            _menu._hands[0].Sph = Vector3.zero;
            byte[] packet = _menu._mirror.BuildMenuPacket(0, true);
            _menu._translations.Lang = LangIndex(viewerTag);
            _menu._mirror.OnNetMessageTest(99, packet);
            string seen = null;
            for (int ghost = 0; ghost < Ghosts; ghost++)
            {
                if (_menu._ghostView._ghosts.State[ghost].Id != 99 * 2) continue;
                int ghostSlot = ghost * FreehandNetSlots.Slots + FreehandNetSlots.SlotTitle;
                if (_menu._ghostView._ghosts.On[ghostSlot] == 0) seen = "(title not in the packet)";
                else seen = _menu._ghostView.GhostLabel(ghostSlot, out _);
                _menu._ghostView.FreeGhost(ghost);
            }
            _menu._translations.Lang = saved;
            return seen;
        }

        // For tests: the display language, as the Language page sets it (every prop text is picked again, asked for in that language).
        internal void SetLanguageForTest(string langTag)
        {
            int lang = LangIndex(langTag);
            global::Basis.BasisUI.BasisLocalization.LoadLanguage(lang == LangZhHk ? "zh-Hant" : LangCodes[lang]);   // (the menu's own texts follow the framework's language; the event makes the menu read them)
            _menu._translations.Lang = lang;
            _menu._menus.OnLanguageChanged();
        }

        internal int LastGhostPacketLength;   // for tests: the size of the packet GhostTextSeenIn sent

        // For tests: hand 0 goes Main > Props > the prop's menu (> its sub-menu menuId), the way a player opens it, in the current language; that menu goes through the packet and is read back by
        // a player with the language viewerTag (and the "User-content language" viewerOrder; -1: the sender's own, as one menu plays both); returns the text that player's ghost draws in the slot
        // (SlotTitle when slot < 0), null when the slot is not in the packet.
        internal string GhostTextSeenIn(BasisFreehandMenuShim prop, string menuId, int slot, string viewerTag, int viewerOrder = -1)
        {
            int i = _registry.FindProp(prop);
            if (i < 0) return null;
            int reg = string.IsNullOrEmpty(menuId) ? i : _registry.FindSub(i, FreehandMenuRegistry.SubIdOf(menuId));
            if (reg < 0) return null;
            _menu._hands[0].Depth = 0;
            _menu._nav.OpenPageAt(0, KindProps, 0, 0f, 0f);
            _menu._nav.OpenPageAt(0, KindProp, i, 0f, 0f);
            if (reg != i) _menu._nav.OpenPageAt(0, KindProp, reg, 0f, 0f);
            _menu._hands[0].MenuRot = Quaternion.identity;
            _menu._hands[0].MScale = 1f;
            _menu._hands[0].Radius = 0.3f;
            _menu._hands[0].Normal = Vector3.back;
            _menu._hands[0].Sph = Vector3.zero;
            byte[] packet = _menu._mirror.BuildMenuPacket(0, true);
            LastGhostPacketLength = packet.Length;
            int saved = _menu._translations.Lang;
            byte savedOrder = _menu._settings._options.ContentLanguage;
            if (viewerOrder >= 0) _menu._settings._options.ContentLanguage = (byte)viewerOrder;
            _menu._translations.Lang = LangIndex(viewerTag);
            _menu._mirror.OnNetMessageTest(98, packet);
            string seen = null;
            int shownSlot = slot < 0 ? FreehandNetSlots.SlotTitle : slot;
            for (int ghost = 0; ghost < Ghosts; ghost++)
            {
                if (_menu._ghostView._ghosts.State[ghost].Id != 98 * 2) continue;
                int ghostSlot = ghost * FreehandNetSlots.Slots + shownSlot;
                if (_menu._ghostView._ghosts.On[ghostSlot] == 1) seen = _menu._ghostView.GhostLabel(ghostSlot, out _);   // as DrawGhost picks it
                _menu._ghostView.FreeGhost(ghost);
            }
            _menu._translations.Lang = saved;
            _menu._settings._options.ContentLanguage = savedOrder;
            _menu._hands[0].Depth = 0;
            return seen;
        }

        public void SetItemValueRaw(BasisFreehandMenuShim prop, string menuId, string itemId, string value)
        {
            int reg, j;
            if (!FindItemPlace(prop, menuId, itemId, out reg, out j)) return;
            _menu._menus.SetItemValueText(reg, j, value);
        }

        public void SetItemValueKey(BasisFreehandMenuShim prop, string menuId, string itemId, string valueKey)
        {
            int reg, j;
            if (!FindItemPlace(prop, menuId, itemId, out reg, out j)) return;
            _menu._menus.SetItemValueKey(reg, j, valueKey);
        }

        public void SetItemLabel(BasisFreehandMenuShim prop, string menuId, string itemId, string labelKey)
        {
            int reg, j;
            if (!FindItemPlace(prop, menuId, itemId, out reg, out j)) return;
            _menu._menus.SetItemLabelKey(reg, j, labelKey);
        }

        public void SetItemLabelRaw(BasisFreehandMenuShim prop, string menuId, string itemId, string text)
        {
            int reg, j;
            if (!FindItemPlace(prop, menuId, itemId, out reg, out j)) return;
            _menu._menus.SetItemLabelText(reg, j, text);
        }

        public void SetItemFlags(BasisFreehandMenuShim prop, string menuId, string itemId, FreehandItemSpec item)
        {
            int reg, j;
            if (item == null || !FindItemPlace(prop, menuId, itemId, out reg, out j)) return;
            _menu._menus.SetItemFlags(reg, j, item);
        }

        public void Unregister(BasisFreehandMenuShim prop)
        {
            int i = _registry.FindProp(prop);
            if (i >= 0) RemoveProp(i);
        }

        // The prop has no picture of that name: the item keeps its stand-in glyph and the menu stops asking (state 3). A texture given later still shows.
        public void SkipIconTexture(BasisFreehandMenuShim prop, string name)
        {
            int i = _registry.FindProp(prop);
            if (i < 0 || string.IsNullOrEmpty(name)) return;
            int icon = _menu._bigIcons.FindIcon(i, name);
            if (icon < 0) icon = _menu._bigIcons.NewIcon(i, name);
            _menu._bigIcons.DropPicture(icon);
            _menu._bigIcons._icState[icon] = 3;
        }

        // For tests: the state of the picture of that name (1 asked, 2 there, 3 skipped, 4 wanted), -1 when the menu knows nothing about it.
        internal int IconStateForTest(BasisFreehandMenuShim prop, string name)
        {
            int i = _registry.FindProp(prop);
            int icon = i < 0 ? -1 : _menu._bigIcons.FindIcon(i, name);
            return icon < 0 ? -1 : _menu._bigIcons._icState[icon];
        }

        public void SetIconTexture(BasisFreehandMenuShim prop, string name, Texture texture)
        {
            int i = _registry.FindProp(prop);
            if (i >= 0 && texture != null) _menu._bigIcons.OnIconTexture(i, name, new FreehandSharedTexture(texture));
        }

        // The prop's texts changed: forget what was answered, the menu asks again for the keys it shows.
        public void LocalizationChanged(BasisFreehandMenuShim prop)
        {
            int i = _registry.FindProp(prop);
            if (i < 0) return;
            _menu._propText.ClearPropText(i);
            for (int reg = 0; reg < Regs; reg++)
            {
                if (_registry.Prop[reg] == null || _menu._propText.OwnerOfReg(reg) != i) continue;
                _menu._menus.ResolveTitle(reg);
                for (int j = 0; j < _registry.Count[reg]; j++) _menu._menus.ResolveItem(reg, j);
                _registry.Version[reg]++;
            }
        }

        // The answer to PushTextRequest: [key1, text1, language1, key2, text2, language2, ...].
        public void SetTexts(BasisFreehandMenuShim prop, string lang, string[] keyTextLanguages)
        {
            int i = _registry.FindProp(prop);
            if (i >= 0) _menu._propText.OnTextAnswer(i, lang, keyTextLanguages);
        }

        private void RemoveProp(int i)
        {
            _registry.FreeSubsOf(i);
            _menu._bigIcons.FreeIcons(i);
            _registry.FreeProp(i);
        }

        // A prop whose owner object was destroyed is dropped; the menus that were refused (an avatar's, before it was known to be the local player's) are asked for again.
        internal void ExpireProps()
        {
            if (Time.time < _expireAt) return;
            _expireAt = Time.time + 0.5f;
            BasisFreehandMenuShim.RetryRegistrations();
            for (int i = 0; i < MaxProps; i++)
            {
                if (_registry.Prop[i] == null) continue;
                if (_registry.Prop[i].Owner == null) RemoveProp(i);   // its object was destroyed
            }
        }

        // Called from Start: the registry of every menu (the props' and our own), then the props' texts.
        internal void InitRegistry()
        {
            _menu._registry = new FreehandMenuRegistry();
            _menu._propText.InitPropText();
            _menu._settings.ApplyTextColor();   // the main menu's own colour (extra entry after the props): the player's Text colour
        }

        // Called from Start: the props' shim objects find this menu.
        internal void AttachToShim()
        {
            BasisFreehandMenuShim.AttachHost(this);
        }

        // Called from OnDestroy.
        internal void DetachFromShim()
        {
            BasisFreehandMenuShim.DetachHost(this);
        }

        // The prop's item was activated: tell it (a Press event, see Props/FreehandPropEvents.cs).
        internal void SendActivated(int hand, int propIndex, int slot)
        {
            _menu._propEvents.SendPress(hand, propIndex, slot);
        }
    }
}
