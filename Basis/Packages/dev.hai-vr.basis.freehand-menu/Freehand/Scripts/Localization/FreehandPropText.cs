// Localization keys in props' texts. The title and the label of a prop's item are a localization key (KEY: at most 64 characters). The menu asks the PROP (the shim) for the text of each key in the
// player's language and by their "User-content language" setting (FreehandContentLanguage), and the shim answers at once from AddLocalization: it is given [key1, key2, ...] (up to 16 keys per
// request) and answers [key1, text1, language1, ...]; an EMPTY text means "no text for that key at all", and the key itself is shown. Answers are kept per prop, key and language for as long
// as the prop stays registered; changing the language asks only for what is missing, changing the setting asks for everything again. A key that gets no answer is asked again every 3 s, 3 times
// at most. Other players' copies get the prop's texts in its languages and each viewer picks by their own setting (Networking/FreehandMirroring.cs).
// The menu holds it as _propText.

using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;

using static HVR.Freehand.Internal.FreehandBookmarkBar;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandPropText
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandPropText(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        private const int LocCap = 256;                    // translations kept per prop
        private const int LocBatch = 16;
        private const float LocRetry = 3f;
        private const float LocEvery = 0.2f;
        private string[] _lookupKey;                       // [prop * LocCap + n]
        private int[] _lookupLang;
        private string[] _lookupText;
        private int[] _lookupTextLang;                     // the language (Lang*) of that text
        private int _order;                                // the "User-content language" the answers were asked with
        private byte[] _lookupState;                       // 0 free, 1 to ask / asked, 2 answered
        private float[] _lookupAskedAt;
        private byte[] _lookupTries;
        private float _lookupNext;

        internal void InitPropText()
        {
            int n = MaxProps * LocCap;
            _lookupKey = new string[n];
            _lookupLang = new int[n];
            _lookupText = new string[n];
            _lookupTextLang = new int[n];
            _lookupState = new byte[n];
            _lookupAskedAt = new float[n];
            _lookupTries = new byte[n];
        }

        internal void ClearPropText(int prop)
        {
            if (_lookupState == null) return;
            for (int n = 0; n < LocCap; n++) _lookupState[prop * LocCap + n] = 0;
        }

        internal int OwnerOfReg(int reg)
        {
            return reg < MaxProps ? reg : _menu._registry.Owner[reg];
        }

        private int FindLookup(int prop, string key, int lang)
        {
            for (int n = 0; n < LocCap; n++)
            {
                int at = prop * LocCap + n;
                if (_lookupState[at] != 0 && _lookupLang[at] == lang && _lookupKey[at] == key) return at;
            }
            return -1;
        }

        // The text of the key for the registry place reg: the one the prop picked for this player (lang: its language) when it has given it, else the key itself when the prop has no text for it at all;
        // "" while the text is being asked for (the answer comes within LocEvery seconds).
        internal string PickKeyText(int reg, string key, int baseLang, out int lang)
        {
            lang = baseLang;
            if (key.Length == 0 || _lookupState == null || key.Length > 64) return "";
            int prop = OwnerOfReg(reg);
            if (prop < 0 || prop >= MaxProps) return "";
            int at = FindLookup(prop, key, _menu._translations.Lang);
            if (at < 0)
            {
                for (int n = 0; n < LocCap; n++)
                {
                    int lookup = prop * LocCap + n;
                    if (_lookupState[lookup] != 0) continue;
                    _lookupState[lookup] = 1;
                    _lookupKey[lookup] = key;
                    _lookupLang[lookup] = _menu._translations.Lang;
                    _lookupText[lookup] = "";
                    _lookupAskedAt[lookup] = -100f;
                    _lookupTries[lookup] = 0;
                    break;
                }
                return "";
            }
            if (_lookupState[at] == 2)
            {
                bool found = _lookupText[at].Length > 0;
                lang = found ? _lookupTextLang[at] : _menu._translations.Lang;
                return found ? _lookupText[at] : key;
            }
            return "";
        }

        // ---- Other players' copies: the texts of props in every language ----
        // The viewer of a ghost picks the language of a prop's texts by THEIR OWN settings, so a prop's text goes in the packet in every language the prop has it in, and as its default
        // (see Networking/FreehandMirroring.cs). `source` below says which: a language index (Lang*), or PropDefault.
        internal const int PropDefault = -1;

        // The title of registry place reg, written like _registry.Title (same clean-up, same " #2" suffix); null when the prop does not have it in that source.
        private string PropTitleIn(int reg, int source)
        {
            return PropTitleIn(reg, source, _menu._registry.CopyIndex[reg]);
        }

        private string PropTitleIn(int reg, int source, int idx)
        {
            string key = PropKeyTextIn(reg, _menu._registry.TitleKey[reg], source);
            if (key == null) return null;
            string t = _menu._menus.ShownText(key, MaxPropChars);
            return idx == 0 ? t : t + " #" + (idx + 1);
        }

        private BasisFreehandMenuShim ShimOfReg(int reg)
        {
            int prop = OwnerOfReg(reg);
            return prop < 0 || prop >= MaxProps ? null : _menu._registry.Prop[prop];
        }

        // The text of a key straight from the prop's shim. In a language: the prop's text in it (the key itself when that text is empty), null when it has none. PropDefault: its text in its
        // fallback language, else the key itself (what a player reads who finds the key in none of their languages).
        private string PropKeyTextIn(int reg, string key, int source)
        {
            BasisFreehandMenuShim shim = key.Length == 0 || key.Length > 64 ? null : ShimOfReg(reg);
            if (shim == null) return source == PropDefault ? key : null;
            string text = shim.OwnText(key, source == PropDefault ? shim.FallbackTag() : _menu._propHost.LangTagOf(source));
            if (text == null) return source == PropDefault ? key : null;
            return text.Length > 0 ? text : key;
        }

        // The language (Lang*) of the default texts of registry place reg's prop: picks their font.
        internal int PropDefaultLang(int reg)
        {
            BasisFreehandMenuShim shim = ShimOfReg(reg);
            return shim == null ? LangEn : LangIndex(shim.FallbackTag());
        }

        // The label of a slot of the page of the hand from `source`, when the slot shows text a prop translates (the list of props, the items and the title of a prop page, a breadcrumb or a
        // bookmark that is a prop's menu); null when it is not such a text (a raw label is the same in every language) or when the prop does not have it in that source. It is built like
        // Label() builds it. reg: the registry place of the text.
        internal string PropSlotLabelIn(int hand, int slot, int source, out int reg)
        {
            reg = -1;
            int kind = _menu._nav.PageKind(hand);
            if (slot < SlotBack)
            {
                if (slot >= _menu._router.ItemCount(hand)) return null;
                if (kind == KindProps)
                {
                    reg = _menu._registry.Order[slot];
                    string title = PropTitleIn(reg, source);
                    return title == null ? null : _menu._strings.Join(title, SubIcon);
                }
                if (kind == KindPropSlider)
                {
                    int at = _menu._bookmarkBar.PageSliderItem(hand);   // the value text of a prop's slider, when it is a localization key
                    if (at < 0 || _menu._registry.ValueKey[at].Length == 0) return null;
                    reg = at / MaxItems;
                    string value = PropKeyTextIn(reg, _menu._registry.ValueKey[at], source);
                    return value == null ? null : _menu._menus.ShownText(value, MaxPropChars);
                }
                if (kind != KindProp) return null;
                reg = _menu._nav.PageArg(hand);
                int pi = reg * MaxItems + _menu._menus.RealItem(hand, slot);
                if ((_menu._registry.Flags[pi] & FlagBig) != 0) return null;
                bool valueArrow = (_menu._registry.Flags[pi] & FlagOpens) != 0 && (_menu._registry.Flags[pi] & FlagCaption) == 0 && _menu._layout.PageLayout(hand) == LaySettings && _menu._registry.Value[pi].Length > 0;
                if (_menu._registry.LabelRaw[pi].Length > 0) return null;
                string labelText = PropKeyTextIn(reg, _menu._registry.LabelKey[pi], source);
                if (labelText == null) return null;
                string sub = (_menu._registry.Flags[pi] & FlagOpens) != 0 && !valueArrow ? SubIcon : "";
                string text = _menu._menus.ShownText(labelText, MaxPropChars);
                if (_menu._registry.Icon[pi].Length > 0 && _menu._layout.IconOnRight(hand, slot, _menu._registry.Flags[pi])) return _menu._strings.Join(text, _menu._registry.IconAfter[pi], sub);   // (same side as FreehandPropPage.Label)
                return _menu._strings.Join(_menu._registry.Icon[pi], text, sub);
            }
            string key = null;
            bool crumb = false;
            if (slot == SlotTitle) key = _menu._bookmarkBar.PageKey(hand);
            else if (_menu._crumbs.IsCrumbSlot(slot)) { key = _menu._crumbs.CrumbKey(hand, slot - SlotCrumb0); crumb = true; }
            else if (_menu._bookmarkBar.IsBookmarkSlot(slot)) { int bookmark = _menu._bookmarkBar.BookmarkAt(slot - SlotBookmark0); if (bookmark >= 0) key = _menu._bookmarkBar._bookmarks.Keys[bookmark]; }
            if (key != null && IsPropSliderKey(key))
            {
                int at = _menu._bookmarkBar.FindPropSlider(key);   // titled by the label of its item
                if (at < 0 || _menu._registry.LabelRaw[at].Length > 0) return null;
                reg = at / MaxItems;
                string own = PropKeyTextIn(reg, _menu._registry.LabelKey[at], source);
                return own == null ? null : _menu._strings.Join(_menu._menus.ShownText(own, MaxPropChars), crumb ? SubIcon : "");
            }
            if (key == null || key.Length == 0 || !_menu._bookmarkBar.IsPropKey(key)) return null;
            int propIndex = _menu._bookmarkBar.FindPropKey(key);
            if (propIndex < 0) return null;
            reg = propIndex;
            string name = PropTitleIn(propIndex, source);
            return name == null ? null : _menu._strings.Join(name, crumb ? SubIcon : "");
        }

        // The value of an item of a prop page from `source`, written like FreehandPropPage.Value writes it, when the value is a localization key; null otherwise (a raw value is the same in every
        // language) and when the prop does not have it in that source.
        internal string PropSlotValueIn(int hand, int slot, int source, out int reg)
        {
            reg = -1;
            if (slot >= SlotBack || _menu._nav.PageKind(hand) != KindProp || slot >= _menu._router.ItemCount(hand)) return null;
            reg = _menu._nav.PageArg(hand);
            int pi = reg * MaxItems + _menu._menus.RealItem(hand, slot);
            FreehandMenuRegistry r = _menu._registry;
            if (r.ValueKey[pi].Length == 0) return null;
            string text = PropKeyTextIn(reg, r.ValueKey[pi], source);
            if (text == null) return null;
            string v = _menu._menus.ShownText(text, MaxPropChars);
            if ((r.Flags[pi] & FlagCaption) != 0) return v;
            if (_menu._layout.PageLayout(hand) != LaySettings) return "";
            return _menu._strings.Join(v, v.Length > 0 && (r.Flags[pi] & FlagOpens) != 0 ? SubIcon : "");
        }

        // Every LocEvery seconds: asks each prop for the keys of the player's language that it has not answered yet. A change of "User-content language" (a click, Basis' Settings, the saved
        // settings arriving, Reset to defaults) is noticed here, and everything is asked for again at once.
        // (Called every frame by FreehandControls.Tick.)
        private readonly string[] _lookupBatch = new string[LocBatch];   // the keys gathered for one request (reused: most passes find nothing to ask)

        internal void PumpPropText()
        {
            if (_lookupState == null) return;
            if (_order != _menu._settings._options.ContentLanguage)
            {
                _order = _menu._settings._options.ContentLanguage;
                _menu._propHost.ContentLanguageChanged();
                _lookupNext = 0f;
            }
            if (Time.time < _lookupNext) return;
            _lookupNext = Time.time + LocEvery;
            for (int p = 0; p < MaxProps; p++)
            {
                if (_menu._registry.Prop[p] == null) continue;
                string[] a = _lookupBatch;
                int count = 0;
                for (int n = 0; n < LocCap; n++)
                {
                    int at = p * LocCap + n;
                    if (_lookupState[at] != 1 || _lookupLang[at] != _menu._translations.Lang || _lookupTries[at] >= 3 || Time.time < _lookupAskedAt[at] + LocRetry) continue;
                    a[count] = _lookupKey[at];
                    count++;
                    _lookupAskedAt[at] = Time.time;
                    _lookupTries[at]++;
                    if (count == LocBatch) break;
                }
                if (count == 0) continue;
                string[] msg = new string[count];
                for (int q = 0; q < count; q++) msg[q] = a[q];
                _menu._registry.Prop[p].PushTextRequest(_menu._propHost.LangTagOf(_menu._translations.Lang), _order, msg);
            }
        }

        // The answer of prop i for the language tag lang: [key1, text1, language1, ...]
        internal void OnTextAnswer(int i, string langTag, string[] a)
        {
            if (_lookupState == null || a == null) return;
            int lang = LangIndex(langTag);
            for (int q = 0; q + 2 < a.Length; q += 3)
            {
                int at = FindLookup(i, a[q], lang);
                if (at < 0) continue;   // never asked: ignored
                _lookupText[at] = a[q + 1] == null ? "" : a[q + 1];
                _lookupTextLang[at] = LangIndex(a[q + 2]);
                _lookupState[at] = 2;
            }
            for (int reg = 0; reg < Regs; reg++)
            {
                if (_menu._registry.Prop[reg] == null || OwnerOfReg(reg) != i) continue;
                _menu._menus.ResolveTitle(reg);
                for (int j = 0; j < _menu._registry.Count[reg]; j++) _menu._menus.ResolveItem(reg, j);
                _menu._registry.Version[reg]++;
            }
        }
    }
}
