using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // A slider of an Avatar item or setting favourite (KindSlider; the sliders of Appearance are menus of ours, Menus/FreehandOwnMenus.cs). Its one item is the value, which is only a label.
    internal sealed class FreehandSliderPage : FreehandPage
    {
        internal FreehandSliderPage(FreehandMenuCore menu) : base(menu) { }
        internal override int Count(int hand) { return 1; }

        internal override string Label(int hand, int i)
        {
            int fs = m._favs.FavPageIndex(hand);
            return fs >= 0 ? m._favs.FavSliderText(hand, fs) : m._strings.Percent(m._slider.SliderPercent(hand));   // (a favourite slider shows its value with its unit, not a percentage)
        }

        internal override int Flags(int hand, int i) { return FlagNoClick; }
        internal override int Layout(int hand) { return LayHorizontal; }

        internal override string Key(int hand)
        {
            return m._nav._pageKey[hand * MaxDepth + m._hands[hand].Depth];   // an Avatar item or a setting favourite
        }
    }
}
