using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBigIcons;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // A menu built through the private API (Menus/FreehandMenuApi.cs), page argument: its registry place. Two page kinds use it:
    //  - KindProp: a prop's menu or one of its nested sub-menus. Activating an item tells the prop (ActivatePropItem).
    //  - KindOwn: one of the menu's own menus (Menus/FreehandOwnMenus.cs). Its items' texts are read live (FreehandOwnItem) and a click runs the item's own code.
    //    The main menu (KindMain, the root of the page stack) is one of ours too: FreehandMenuApi.PagePlace gives its place.
    internal sealed class FreehandPropPage : FreehandPage
    {
        internal FreehandPropPage(FreehandMenuCore menu) : base(menu) { }
        internal override int Count(int hand) { return m._menus.ShownItems(hand); }

        private int At(int hand, int i)
        {
            return m._menus.PagePlace(hand) * MaxItems + m._menus.RealItem(hand, i);
        }

        // Our own item at place i (null on a prop's page).
        private FreehandOwnItem Own(int hand, int i)
        {
            return IsOwnKind(m._nav.PageKind(hand)) ? m._registry.OwnItem[At(hand, i)] : null;
        }

        internal override string Label(int hand, int i)
        {
            FreehandOwnItem own = Own(hand, i);
            if (own != null)
            {
                if (own.Label != null) return own.Label(hand, i);
                if (own.Text >= 0) return m._translations.T(own.Text);
            }
            int pi = At(hand, i);
            FreehandMenuRegistry r = m._registry;
            if ((r.Flags[pi] & FlagBig) != 0) return BigIconText;   // a large icon: no text; this stands in until the picture is there (and gives the item its room and its hover area)
            bool valueArrow = (r.Flags[pi] & FlagOpens) != 0 && (r.Flags[pi] & FlagCaption) == 0 && m._layout.PageLayout(hand) == LaySettings && r.Value[pi].Length > 0;   // the ">" goes after the value of a settings row that has one
            string sub = (r.Flags[pi] & FlagOpens) != 0 && !valueArrow ? SubIcon : "";
            if (r.Icon[pi].Length > 0 && m._layout.IconOnRight(hand, i, r.Flags[pi])) return m._strings.Join(r.Label[pi], r.IconAfter[pi], sub);
            return m._strings.Join(r.Icon[pi], r.Label[pi], sub);
        }

        internal override string Value(int hand, int i)
        {
            FreehandOwnItem own = Own(hand, i);
            if (own != null) return own.Value != null ? own.Value(hand, i) : "";
            int pi = At(hand, i);
            FreehandMenuRegistry r = m._registry;
            if ((r.Flags[pi] & FlagCaption) != 0) return r.Value[pi];   // the caption: the value, under the label, in any layout
            if (m._layout.PageLayout(hand) != LaySettings) return "";
            return m._strings.Join(r.Value[pi], r.Value[pi].Length > 0 && (r.Flags[pi] & FlagOpens) != 0 ? SubIcon : "");
        }

        internal override int Lang(int hand, int i)
        {
            FreehandOwnItem own = Own(hand, i);
            if (own != null) return own.Lang != null ? own.Lang(hand, i) : m._translations.Lang;
            return m._registry.LabelLang[At(hand, i)];
        }

        internal override int ValueLang(int hand, int i)
        {
            FreehandOwnItem own = Own(hand, i);
            if (own != null) return own.ValueLang != null ? own.ValueLang(hand, i) : Lang(hand, i);
            return m._registry.ValueLang[At(hand, i)];
        }

        internal override int Flags(int hand, int i)
        {
            FreehandOwnItem own = Own(hand, i);
            int flags = m._registry.Flags[At(hand, i)];
            if (own != null) return own.Flags != null ? own.Flags(hand, i) : flags & (FlagCenter | FlagNoClick | FlagListMask | FlagInvisible | FlagDesc);
            return flags & (FlagCenter | FlagNoClick | FlagListMask | FlagCaption | FlagInvisible | FlagBig);
        }

        internal override string Key(int hand)
        {
            FreehandOwnMenu own = m._own.PageMenu(hand);
            if (own != null) return own.Key;
            return m._bookmarkBar.PropKey(m._nav.PageArg(hand));
        }

        internal override int Layout(int hand)
        {
            int lay = m._registry.Layout[m._menus.PagePlace(hand)];
            if (lay == LayCardinal && m._menus.ShownItems(hand) > 4) return LayRadial;
            return lay;
        }

        internal override bool Activate(int hand, int slot)
        {
            FreehandOwnItem own = Own(hand, slot);
            if (own == null) return m._router.ActivatePropItem(hand, slot);
            bool stays = own.Activate == null || own.Activate(hand, slot);
            if (own.Opens != null)
            {
                m._own.Open(hand, own.Opens, slot);
                return true;
            }
            return stays;
        }
    }
}
