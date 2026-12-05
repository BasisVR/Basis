using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandNavigation;

namespace HVR.Freehand.Internal
{
    // Props: the registered props, oldest first; each one opens its menu.
    internal sealed class FreehandPropsPage : FreehandPage
    {
        internal FreehandPropsPage(FreehandMenuCore menu) : base(menu) { }
        internal override int Count(int hand) { return m._registry.OrderCount; }
        internal override string Label(int hand, int i) { return m._strings.Join(m._registry.Title[m._registry.Order[i]], SubIcon); }   // each one opens a sub-menu (its title, on that page, has no icon)
        internal override int Lang(int hand, int i) { return m._registry.TitleLang[m._registry.Order[i]]; }

        internal override bool Activate(int hand, int slot)
        {
            m._nav.OpenPage(hand, KindProp, m._registry.Order[slot], slot);
            return true;
        }
        internal override string Key(int hand) { return KeyProps; }   // (a column of the props)
    }
}
