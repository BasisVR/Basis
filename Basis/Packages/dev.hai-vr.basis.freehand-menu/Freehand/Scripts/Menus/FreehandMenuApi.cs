// The private API of the Freehand menu: every menu it shows that is not a hand-made page is created and changed here, into the registry (State/FreehandMenuRegistry.cs).
//  - A prop's menus: BasisFreehandMenuShim (the stable public API that Cilbox scripts call) hands typed specs to IFreehandMenuHost (Props/FreehandPropHost.cs), which calls
//    RegisterRoot / RegisterSubmenu and the item setters below.
//  - The menu's own menus (Options and its pages, Menus/FreehandOwnMenus.cs): built from the same specs and registered with RegisterOwn. They can carry what props cannot
//    ask for (FreehandMenuSpec.Own, FreehandItemSpec.Own and ExtraFlags: live texts, a bookmark key, their own click, descriptions...); the shim never sets those.
// Both are drawn by the same page (UI/Pages/Kinds/FreehandPropPage.cs: page kind KindProp for a prop's menu, KindOwn for ours).
// The menu holds it as _menus.

using System.Collections.Generic;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandPropHost;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandMenuApi
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandMenuApi(FreehandMenuCore menu)
        {
            _menu = menu;
        }

        private FreehandMenuRegistry R => _menu._registry;

        // ---- creating menus ----

        // Adds a prop, or replaces its menu. Returns its registry place, -1 when the menu refuses (full).
        internal int RegisterRoot(BasisFreehandMenuShim prop, FreehandMenuSpec spec)
        {
            if (prop == null || spec == null || spec.Items == null) return -1;
            int i = R.FindProp(prop);
            if (i < 0)
            {
                i = R.Take(prop, 0, MaxProps);
                if (i < 0) return -1;   // full
                _menu._propText.ClearPropText(i);
                R.Named[i] = 0;   // a new prop: it gets its number below
            }
            string baseTitle = spec.TitleKey ?? "";
            string uuid = Clean(spec.Uuid, 64);
            string menuId = Clean(spec.MenuId, 64);
            if (uuid.Length == 0 && menuId.Length == 0) menuId = baseTitle;   // a prop that gives no identifiers: its title stands in
            string mid = uuid + "|" + menuId;
            if (R.TitleKey[i] != baseTitle || R.Named[i] == 0 || R.Identity[i] != mid) R.Name(i, baseTitle, mid);   // a new prop (or a new identity) takes the lowest index nobody else with that UUID + identifier uses
            ResolveTitle(i);
            R.SetTheme(i, spec);
            R.Owner[i] = i;
            R.Anchor[i] = spec.Anchor;
            WriteMenu(i, spec);
            R.CopyTheme(i);
            R.Dirty = 1;
            return i;
        }

        // A nested sub-menu of the prop's menu, opened by an item with the Submenu flag and the id spec.SubmenuId. Returns its place, -1 when refused.
        internal int RegisterSubmenu(BasisFreehandMenuShim prop, FreehandMenuSpec spec)
        {
            if (prop == null || spec == null || spec.Items == null) return -1;
            int i = R.FindProp(prop);
            if (i < 0) return -1;   // register the prop's own menu first
            string id = FreehandMenuRegistry.SubIdOf(spec.SubmenuId);
            if (id.Length == 0) return -1;
            int k = R.FindSub(i, id);
            if (k < 0)
            {
                k = R.Take(prop, MaxProps, Regs);
                if (k < 0) return -1;   // full
                R.Owner[k] = i;
                R.SubmenuId[k] = id;
            }
            R.TitleKey[k] = spec.TitleKey ?? "";
            ResolveTitle(k);
            WriteMenu(k, spec);
            R.Version[k]++;
            R.CopyTheme(i);
            R.Dirty = 1;
            return k;
        }

        // One of the menu's own menus (spec.Own set). They are registered once, when the menu starts, and stay. Returns its place, -1 when there is no room.
        internal int RegisterOwn(FreehandMenuSpec spec)
        {
            if (spec == null || spec.Items == null || spec.Own == null) return -1;
            int k = spec.Own.Place;
            if (k < 0)
            {
                for (int p = FreehandMenuRegistry.OwnBase; p < FreehandMenuRegistry.Places && k < 0; p++) if (R.OwnMenu[p] == null) k = p;
                if (k < 0) return -1;
            }
            spec.Own.Place = k;
            R.Owner[k] = k;
            R.SubmenuId[k] = "";
            R.TitleKey[k] = "";
            R.HasTheme[k] = 0;   // the player's own colour (MainTheme), as every page of the menu has
            WriteMenu(k, spec);
            ResolveTitle(k);
            R.Version[k]++;
            return k;
        }

        // What every menu has, whoever gives it: the layout, its place on the page and its items.
        private void WriteMenu(int place, FreehandMenuSpec spec)
        {
            R.OwnMenu[place] = spec.Own;
            R.Layout[place] = LayoutIndex(spec.Layout);
            R.Above[place] = GoesUp(spec) ? (byte)1 : (byte)0;
            ReadItems(place, spec);
        }

        private int LayoutIndex(FreehandLayout layout)
        {
            switch (layout)
            {
                case FreehandLayout.Settings: return LaySettings;
                case FreehandLayout.Horizontal: return LayHorizontal;
                case FreehandLayout.RadialClockwise: return LayRadial;
                case FreehandLayout.Cardinal: return LayCardinal;
                case FreehandLayout.RadialUpDown: return LayUpDown;
                case FreehandLayout.CenterAndSides: return LaySides;
                default: return LayVertical;
            }
        }

        // The column goes up from < Back: Vertical or Settings with the Up hint.
        private bool GoesUp(FreehandMenuSpec spec)
        {
            bool up = spec.PositionHint == FreehandPositionHint.Up;
            return up && (spec.Layout == FreehandLayout.Vertical || spec.Layout == FreehandLayout.Settings);
        }

        // Reads the items of a menu spec into the registry place i.
        private void ReadItems(int i, FreehandMenuSpec spec)
        {
            int n = spec.Items.Length;
            if (n > MaxItems) n = MaxItems;
            R.Count[i] = n;
            for (int j = 0; j < n; j++)
            {
                SetItemFields(i, j, spec.Items[j]);
                SetItemLabel(i, j, spec.Items[j]);
            }
            R.Version[i]++;   // an open page of this menu is laid out again
        }

        private void SetItemFields(int reg, int j, FreehandItemSpec item)
        {
            int at = reg * MaxItems + j;
            R.ItemId[at] = Clean(item.Id, MaxRaw);
            R.ValueText[at] = Clean(item.Value, MaxRaw);
            R.ValueKey[at] = item.ValueKey ?? "";
            R.OwnItem[at] = item.Own;
            ApplyItemFlags(reg, j, item);
        }

        internal void SetItemLabel(int reg, int j, FreehandItemSpec item)
        {
            int at = reg * MaxItems + j;
            R.LabelKey[at] = item.LabelKey ?? "";
            R.LabelRaw[at] = Clean(item.LabelRaw, MaxRaw);
            ResolveItem(reg, j);
        }

        // Flags, list and icons of an item.
        private void ApplyItemFlags(int reg, int j, FreehandItemSpec item)
        {
            int at = reg * MaxItems + j;
            R.Flags[at] = FreehandMenuRegistry.ItemFlagBits(item);
            R.SliderMin[at] = item.SliderMin;
            R.SliderMax[at] = item.SliderMax;
            R.SliderValue[at] = item.SliderValue;
            string icon = ItemIcon(item.Icon);
            R.Icon[at] = icon;
            R.IconAfter[at] = icon.Length > 0 ? " " + icon.Substring(0, icon.Length - 1) : "";
            R.BigIcon[at] = item.CustomIcon ?? "";
        }

        // ---- changing one item (menu place reg, item j) ----

        internal void SetItemLabelKey(int reg, int j, string labelKey)
        {
            R.LabelKey[reg * MaxItems + j] = labelKey ?? "";
            R.LabelRaw[reg * MaxItems + j] = "";
            ResolveItem(reg, j);
            R.Version[reg]++;   // a label can change a layout that depends on text widths
        }

        internal void SetItemLabelText(int reg, int j, string text)
        {
            R.LabelRaw[reg * MaxItems + j] = Clean(text, MaxRaw);
            ResolveItem(reg, j);
            R.Version[reg]++;
        }

        internal void SetItemValueText(int reg, int j, string value)
        {
            R.ValueText[reg * MaxItems + j] = Clean(value, MaxRaw);
            R.ValueKey[reg * MaxItems + j] = "";
            ResolveItem(reg, j);
        }

        internal void SetItemValueKey(int reg, int j, string valueKey)
        {
            R.ValueKey[reg * MaxItems + j] = valueKey ?? "";
            ResolveItem(reg, j);
        }

        internal void SetItemSliderValue(int reg, int j, float value)
        {
            R.SliderValue[reg * MaxItems + j] = value;
            ShowSliderPercent(reg * MaxItems + j);
            for (int hand = 0; hand < 2; hand++) _menu._hands[hand].NetDirty = 1;   // (the others' copy of a slider page)
        }

        internal void SetItemFlags(int reg, int j, FreehandItemSpec item)
        {
            ApplyItemFlags(reg, j, item);
            ResolveItem(reg, j);
        }

        // ---- texts ----

        // Picks the title of registry place reg in the player's language: a prop's from its translations, one of ours from the menu's.
        internal void ResolveTitle(int reg)
        {
            FreehandOwnMenu own = R.OwnMenu[reg];
            if (own != null)
            {
                R.TitleLang[reg] = _menu._translations.Lang;
                R.Title[reg] = own.TitleText >= 0 ? _menu._translations.T(own.TitleText) : "";
                return;
            }
            int lg;
            string t = ShownText(_menu._propText.PickKeyText(reg, R.TitleKey[reg], LangEn, out lg), MaxPropChars);
            R.TitleLang[reg] = lg;
            R.Title[reg] = R.CopyIndex[reg] == 0 ? t : t + " #" + (R.CopyIndex[reg] + 1);
        }

        // Picks one item of registry place reg in the player's language. (Our own items are read live by the page; this keeps the registry's copy for the rest.)
        internal void ResolveItem(int reg, int j)
        {
            int at = reg * MaxItems + j;
            FreehandOwnItem own = R.OwnItem[at];
            if (own != null)
            {
                R.Label[at] = own.Text >= 0 ? _menu._translations.T(own.Text) : R.LabelRaw[at];
                R.Value[at] = R.ValueText[at];
                R.LabelLang[at] = _menu._translations.Lang;
                R.ValueLang[at] = _menu._translations.Lang;
                ShowSliderPercent(at);
                return;
            }
            int lg;
            string label;
            if (R.LabelRaw[at].Length > 0) { label = R.LabelRaw[at]; lg = LangEn; }   // a raw label: shown as it is
            else label = _menu._propText.PickKeyText(reg, R.LabelKey[at], LangEn, out lg);
            R.Label[at] = ShownText(label, MaxPropChars);
            int vlg;
            bool keyed = R.ValueKey[at].Length > 0;
            vlg = lg;   // (a raw value is drawn like the label)
            R.Value[at] = ShownText(keyed ? _menu._propText.PickKeyText(reg, R.ValueKey[at], LangEn, out vlg) : R.ValueText[at], MaxPropChars);
            R.LabelLang[at] = lg;
            R.ValueLang[at] = vlg;
            ShowSliderPercent(at);
        }

        // A slider without a value text reads as a percentage.
        internal void ShowSliderPercent(int at)
        {
            if ((R.Flags[at] & FlagSlider) != 0 && R.SliderIsPercent(at)) R.Value[at] = _menu._strings.Percent(Mathf.RoundToInt(R.SliderFraction(at) * 100f));
        }

        // The player's language changed: every text of every menu is picked again (and the page, if one is open, is laid out again).
        internal void OnLanguageChanged()
        {
            if (R == null) return;
            for (int reg = 0; reg < FreehandMenuRegistry.Places; reg++)
            {
                if (!R.InUse(reg)) continue;
                ResolveTitle(reg);
                for (int j = 0; j < R.Count[reg]; j++) ResolveItem(reg, j);
                R.Version[reg]++;
            }
        }

        // A text of a prop made ready to show: like Clean (no rich text tags, no line breaks, at most `max` characters, a longer one ends with "~"), and every run of Material Icons characters
        // (private use, U+E000 to U+F8FF) is wrapped in the voffset that the menu's own icons use, so that it sits on the line. An icon counts as one character; the wrapper does not count.
        internal string ShownText(string s, int max)
        {
            string r = Clean(s, max);
            bool any = false;
            for (int i = 0; i < r.Length; i++)
            {
                if (r[i] >= '' && r[i] <= '') { any = true; break; }
            }
            if (!any) return r;
            string o = "";
            bool run = false;
            for (int i = 0; i < r.Length; i++)
            {
                bool icon = r[i] >= '' && r[i] <= '';
                if (icon && !run) o = o + "<voffset=-0.14em>";
                else if (!icon && run) o = o + "</voffset>";
                o = o + r[i];
                run = icon;
            }
            if (run) o = o + "</voffset>";
            return o;
        }

        // The icon of an item, before its label (or after it: FreehandLayoutEngine.IconOnRight): a Material Icons identifier (FreehandMaterialIcons) or a code point. Returns the text to put before the label (the icon in the voffset the menu's
        // icons use, and a space), "" when there is none. (The arrow after the label of a sub-menu item is not an icon of the item: it comes with the Submenu flag.)
        private static readonly HashSet<string> s_unknownIcons = new HashSet<string>();

        private string ItemIcon(FreehandIconRef icon)
        {
            if (!icon.IsSet) return "";
            int code = icon.CodePoint > 0 ? icon.CodePoint : FreehandMaterialIcons.CodePointOf(icon.Name);
            if (code < 0xe000 || code > 0xf8ff)
            {
                if (icon.CodePoint == 0 && s_unknownIcons.Add(icon.Name)) BasisDebug.LogWarning("[Freehand] There is no Material Icons icon named \"" + icon.Name + "\".", BasisDebug.LogTag.Props);
                return "";
            }
            string g = "<voffset=-0.14em>" + (char)code + "</voffset>";
            return g + " ";
        }

        // ---- the items a page shows ----

        // How the player uses the menu of the hand: FlagLeftHand, FlagRightHand or FlagDesktop (the desktop menu lives on hand 1).
        internal int HandModeFlag(int hand)
        {
            if (FreehandPlatform.IsDesktop) return FlagDesktop;
            return hand == 0 ? FlagLeftHand : FlagRightHand;
        }

        // The place in the registered list of the item shown at place i of the menu of the hand: items that are not for the way this hand is used, and hidden items, are skipped (no gap).
        // The registry place of the menu shown on the page of the hand: the page argument of a prop's page or of one of ours; the main menu (the root of the page stack, KindMain) is ours too.
        internal int PagePlace(int hand)
        {
            return _menu._nav.PageKind(hand) == FreehandNavigation.KindMain ? _menu._own.Main.Place : _menu._nav.PageArg(hand);
        }

        internal int RealItem(int hand, int i)
        {
            int propIndex = PagePlace(hand);
            if (R.OwnMenu[propIndex] != null && R.OwnMenu[propIndex].Repeats) return 0;   // (one item for every row)
            int mode = HandModeFlag(hand);
            int seen = 0;
            for (int j = 0; j < R.Count[propIndex]; j++)
            {
                if ((R.Flags[propIndex * MaxItems + j] & FlagHidden) != 0) continue;
                int itemMode = R.Flags[propIndex * MaxItems + j] & FlagModeMask;
                if (itemMode != 0 && (itemMode & mode) == 0) continue;
                if (seen == i) return j;
                seen++;
            }
            return 0;
        }

        internal int ShownItems(int hand)
        {
            int propIndex = PagePlace(hand);
            FreehandOwnMenu own = R.OwnMenu[propIndex];
            if (own != null && own.Count != null) return own.Count(hand);
            int mode = HandModeFlag(hand);
            int seen = 0;
            for (int j = 0; j < R.Count[propIndex]; j++)
            {
                if ((R.Flags[propIndex * MaxItems + j] & FlagHidden) != 0) continue;
                int itemMode = R.Flags[propIndex * MaxItems + j] & FlagModeMask;
                if (itemMode == 0 || (itemMode & mode) != 0) seen++;
            }
            return seen;
        }

        // Our own item shown at place i of the page of the hand, null when the page is not one of our own menus (or has no such item).
        internal FreehandOwnItem OwnItemAt(int hand, int i)
        {
            if (!FreehandNavigation.IsOwnKind(_menu._nav.PageKind(hand)) || i < 0 || i >= _menu._router.ItemCount(hand)) return null;
            return R.OwnItem[PagePlace(hand) * MaxItems + RealItem(hand, i)];
        }

        internal static string Clean(string s, int max)
        {
            return FreehandMenuRegistry.Clean(s, max);
        }
    }
}
