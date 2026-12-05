// One menu of another player that this client draws (a "ghost", from "Show menu to other users"; Networking/FreehandMirroring.cs): who it is, where it is and what it shows
// besides its slots. FreehandGhosts holds Ghosts (4) of these (State), and the per-slot arrays (ghost * Slots + slot) are in FreehandGhosts.
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandGhostState
    {
        internal int Id = -1;                   // player id * 2 + hand, -1 = free
        internal float HeardAt;
        internal Vector3 Start;
        internal Vector3 Normal;
        internal Quaternion MenuRot;
        internal float Radius;
        internal float MScale;
        internal int Hover;
        internal float HoverR;
        internal float HoverG;
        internal float HoverB;
        internal byte Slider;                   // 1 while it shows a slider page
        internal float SliderFraction;
        internal float SliderX;
        internal float SliderY;
        internal int Depth;                     // how deep in the sub-menus the sender is (a title animation starts when it changes)
        internal float EnterT = -100f;          // when the sender entered a sub-menu (-100 = no animation)
        internal float OutT = -100f;            // when the sender left one (its title, ghost slot SlotTitleOut, moves back to the item)
        internal float OutTitleX;
        internal float OutTitleY;
        internal int ActSeq = -1;               // the last click counter seen (-1 = none yet)
        internal int Flash = -1;                // the slot the sender released the thumbstick on (FlashHighlight and growing, the others hidden), -1 = none
        internal float FlashT;
        // the sender's cursor (PacketCursor): it glides from where it was drawn to each new place
        internal float CursorSize;              // the ring's scale over the menu's, 0 = no cursor
        internal Vector3 CursorFrom;            // from the sphere's anchor, in the menu's frame at menu scale 1
        internal Vector3 CursorTo;
        internal float CursorT;                 // when CursorTo arrived
        internal Vector3 CursorTrail;           // the trailing ring, from the anchor (world)
        internal bool CursorTrailing;           // it was drawn last frame

        // Where the cursor is now.
        internal Vector3 CursorNow(float now)
        {
            return Vector3.Lerp(CursorFrom, CursorTo, (now - CursorT) / FreehandPacket.CursorSeconds);
        }
    }
}
