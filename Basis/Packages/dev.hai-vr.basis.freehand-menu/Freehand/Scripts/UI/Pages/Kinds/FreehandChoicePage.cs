using HVR.Vixxy;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // The values of one Avatar item (or setting favourite) that has three or more.
    internal sealed class FreehandChoicePage : FreehandPage
    {
        internal FreehandChoicePage(FreehandMenuCore menu) : base(menu) { }

        internal override int Count(int hand)
        {
            int fc = m._favs.FavPageIndex(hand);
            return fc >= 0 ? m._favs._favOptionCount[fc] : FreehandVixxy.ChoiceCount(m._avatarRows.PageItem(hand));
        }

        internal override string Label(int hand, int i)
        {
            int fo = m._favs.FavPageIndex(hand);
            if (fo >= 0) return m._strings.Join(Radio(i == m._favs._favSelected[fo]), Clean(FreehandSettingFavourites.GetOptionLabel(fo, i), MaxChars));
            HVRVixxyMenuItem ci = m._avatarRows.PageItem(hand);
            return m._strings.Join(Radio(i == m._avatarRows.ChoiceIndex(ci)), Clean(FreehandVixxy.ChoiceTitle(ci, i), MaxChars));
        }

        internal override bool Activate(int hand, int slot) { return m._avatarRows.ActivateAvatarChoice(hand, slot); }
        internal override string Key(int hand) { return m._nav._pageKey[hand * MaxDepth + m._hands[hand].Depth]; }
        internal override int Layout(int hand) { return LaySettings; }
    }
}
