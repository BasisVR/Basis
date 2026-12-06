using HVR.Vixxy;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandFavouritesRows;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Avatar (the Vixxy menu items and HVR Freehand Menu Items of the local avatar), a group of it, and Favourites (the setting favourites of Basis): the rows of Auxiliary/FreehandAvatarRows.cs.
    internal sealed class FreehandAvatarPage : FreehandPage
    {
        private readonly int _kind;
        internal FreehandAvatarPage(FreehandMenuCore menu, int kind) : base(menu) { _kind = kind; }
        internal override int Count(int hand) { return m._avatarRows._avCount[hand]; }
        internal override string Label(int hand, int i) { return m._org.AvatarRowLabel(hand, i); }

        // The row of an HVR Freehand Menu Item: its texts are the avatar script's, in the language they were picked in (the font follows it).
        internal override int Lang(int hand, int i)
        {
            int reg = FreehandReg(hand, i);
            if (reg < 0) return m._translations.Lang;
            int j = m._avatarRows._avFhItem[hand * MaxRows + i];
            return j < 0 ? m._registry.TitleLang[reg] : m._registry.LabelLang[reg * MaxItems + j];
        }

        internal override int ValueLang(int hand, int i)
        {
            int reg = FreehandReg(hand, i);
            int j = reg >= 0 ? m._avatarRows._avFhItem[hand * MaxRows + i] : -1;
            return j >= 0 ? m._registry.ValueLang[reg * MaxItems + j] : Lang(hand, i);
        }

        private int FreehandReg(int hand, int i)
        {
            return i < m._avatarRows._avCount[hand] ? m._avatarRows._avFhReg[hand * MaxRows + i] : -1;
        }

        internal override string Value(int hand, int i)
        {
            string v = m._avatarRows._avVal[hand * MaxRows + i];
            return m._strings.Join(v, v.Length > 0 && m._avatarRows.ItemOpensPage(hand, i) ? SubIcon : "");   // sliders and 3+ choices open a page: ">" after the value; a 2-value toggle does not
        }

        internal override int Flags(int hand, int i)
        {
            int rowKind = i < m._avatarRows._avCount[hand] ? m._org._avRowKind[hand * MaxRows + i] : RowOther;
            if (rowKind == RowEditSub) return FlagCenter;   // "Edit mode >" opens a page: centred, no label / value split
            if (rowKind == RowEdit || rowKind == RowReset) return 0;   // (the Reset values row is a row with its label and a value ("Are you sure?"), clickable)
            if (rowKind == RowGroup) return m._org._avEdit == 1 ? 0 : FlagCenter;   // a group: centred with its folder icon, or left-aligned with its handle in edit mode
            if (rowKind == RowItem && m._org.PageColl(hand) == CollFavourites)
            {
                int ffi = m._favs.FavIndexOf(m._avatarRows._avKey[hand * MaxRows + i]);
                return ffi >= 0 && m._favs._favKind[ffi] == FavButton && !m._org.AvatarLeftRow(hand, i) ? FlagCenter : 0;   // a setting favourite: a row with its value; a button is centred
            }
            int fhReg = FreehandReg(hand, i);
            if (fhReg >= 0)
            {
                int j = m._avatarRows._avFhItem[hand * MaxRows + i];
                return j < 0 ? 0 : m._registry.Flags[fhReg * MaxItems + j] & (FlagNoClick | FlagCaption);   // an avatar script's menu (opens it) or item (clickable unless it is Unclickable)
            }
            HVRVixxyMenuItem item = m._avatarRows._avItem[hand * MaxRows + i];
            if (item == null) return FlagCenter | FlagNoClick;
            if (FreehandVixxy.IsFolder(item)) return m._org._avEdit == 1 ? 0 : FlagCenter;   // a folder: drawn like a group
            if (!FreehandVixxy.HasControl(item)) return FlagNoClick;
            return 0;
        }

        internal override bool Activate(int hand, int slot) { return m._avatarRows.ActivateAvatarItem(hand, slot); }
        internal override int Layout(int hand) { return LaySettings; }

        internal override string Key(int hand)
        {
            if (_kind == KindFavourites) return m._org.FavOrderPage(hand) ? KeyFavOrder : KeyFavourites;
            if (_kind == KindAvatar) return KeyAvatars;
            if (_kind == KindFolder) return m._nav.CurrentPageKey(hand);
            int group = m._nav.PageArg(hand);   // a group
            return group >= 0 && group < MaxGroups && m._org._groupUsed[group] == 1 ? m._org.GroupKey(group) : "";
        }
    }
}
