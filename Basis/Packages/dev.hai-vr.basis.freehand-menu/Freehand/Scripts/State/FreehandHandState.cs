// The state of the menu of one hand (index 0 left, 1 right; on the desktop only 1 is used): whether it is open, where it is, what is aimed at and hovered, the page depth and
// the title animations. The menu has two of these (_hands). Per-slot state (hand * Slots + slot) and the state of the input, the sliders, the avatar editor and the
// mirroring stay with the code that uses them.
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandHandState
    {
        // ---- open, drawn, hovered ----
        internal byte Open;                     // 1 while the menu of this hand is open
        internal byte Drawn;                    // 1 while it was drawn last frame
        internal int Hover;                     // hovered slot, -1 = none
        internal int Flash;                     // slot flashed by a thumbstick release, -1 = none
        internal float FlashT;
        internal Vector3 CamLast;               // desktop: where the camera was last frame (the open menu follows its movement)
        internal byte AnchorHold;               // a sub-menu was just entered: no line until the aim has left its title
        internal byte Opened;                   // 1 while the press that opened the menu is still held
        internal float CloseAt;

        // ---- where the menu is (UI/Layout/FreehandLayoutEngine.cs) ----
        internal Vector3 Start;
        internal Quaternion MenuRot;            // the plane of the menu: the camera's rotation when it opened, swung so that its back points along the sphere's axis
        internal Vector3 Up;
        internal Vector3 Normal;
        internal float Radius;
        internal float MScale;
        internal float SphereScale;             // the scale of the virtual sphere (avatar scale, half in VR); the menu scale is this times SizeFactor
        internal float FovScale;                // desktop: the part of SphereScale that follows the camera's field of view (1 in VR)

        // ---- Keep menus centred (UI/Layout/FreehandCentering.cs) ----
        internal Vector3 Origin;                // where the menu opened (the point the centre of a page is brought to)
        internal Vector3 CenFrom;
        internal Vector3 CenTo;
        internal float CenT;
        internal byte CenOn;                    // 1 while the menu glides to its new place
        internal Vector3 Sph;                   // where the virtual sphere touches the plane of the menu. The items are laid out flat from Start and projected on that sphere. The sphere does NOT
                                              // move (it stays at the place the menu opened): a centred menu is slid across it and projected again.

        // ---- the aim (UI/Input/FreehandAim.cs) ----
        internal float AimX;                    // the aim in flat layout coordinates
        internal float AimY;
        internal byte AimOk;                    // 1 when the ray hits the menu's sphere in front of the player
        internal Vector3 AimHit;                // the hit on the sphere (world)

        // ---- navigation (UI/Pages/FreehandNavigation.cs) ----
        internal int Depth;                     // depth of the page stack (kept when the menu closes: the menu reopens on the last page)
        internal int PageVerSeen;               // the layout version (_pver) of the prop page that is laid out
        internal float EnterAt = -100f;         // when the current sub-menu was entered (its title is still moving in), -100 = no animation
        internal float OutAt = -100f;           // when < Back left a sub-menu (its title is moving out), -100 = no animation
        internal float EnterFx;                 // where the entering title starts from: the place of the item that opened the sub-menu, in the new page's flat layout coordinates
        internal float EnterFy;
        internal float ShownShiftX;             // StartShiftX / Y of the page last drawn (Keep menus centred moves the start of the layout from page to page)
        internal float ShownShiftY;
        internal string OutText = "";
        internal int OutLang;
        internal float OutFx;
        internal float OutFy;
        internal float OutTx;
        internal float OutTy;

        // ---- the faint background (UI/View/FreehandMenuDrawer.cs): its centre, in flat coordinates from the sphere's anchor (Sph) ----
        internal float GlowU;                   // where it is drawn now
        internal float GlowV;
        internal float GlowFromU;               // where it was when the page changed
        internal float GlowFromV;
        internal float GlowAt = -100f;          // when the page changed (it is moving to its new place), -100 = no animation
        internal float GlowSeconds;             // how long that move takes: as long as the title's

        // ---- mirroring: what the other players were told (Networking/FreehandMirroring.cs) ----
        internal byte NetSent;                  // 1 while the other players have been told this menu is open
        internal byte NetDirty;
        internal float NetLast;
        internal int ActKind;
        internal int ActSeq;
        internal int ActSlot = -1;                 // the last click sent to the other players: slot, ActKind (1 = trigger pulse / 2 = thumbstick release flash), ActSeq (counter)
        internal int NetHover = -2;                // the hovered slot last sent to the other players (starts at -2)

        // ---- the bookmarks bar (Bookmarks/FreehandBookmarkBar.cs) ----
        internal float BarY;                    // the height of the bookmarks bar (it starts at BarStartY when the menu opens and only goes up, to stay above the title)
        internal float BarYShown;               // the height it is drawn at now (it eases to BarY)
        internal float BarFrom;                 // where the move started
        internal float BarT = -100f;            // and when
        internal int BookmarkMask = -1;              // which bookmarks were available when the menu was last laid out
    }
}
