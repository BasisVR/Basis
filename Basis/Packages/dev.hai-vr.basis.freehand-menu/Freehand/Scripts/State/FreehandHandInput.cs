// The input of the menu of one hand (index 0 left, 1 right; the desktop uses 1): the hand bone, the buttons as they were last frame, the thumbstick picking
// (Allow thumbstick select, UI/Input/FreehandStickInput.cs) and the drag of a slider or of the colour picker. The menu has two of these (_input).
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandHandInput
    {
        internal Transform Hand;                // the hand bone the menu follows (null until the avatar is known)
        internal byte Blocked;                  // 1 while this hand's pointer ray and pickups are blocked because its menu is open (SetHandBlock)
        internal byte TrigOn;
        internal byte CloseOnRelease;           // 1 = the item clicked by the trigger / mouse button has CloseMenuOnRelease: the menu closes when that button goes up
        internal byte RKeyOn;                   // desktop: 1 while the R key is held (the thumbstick click of hand 1)
        internal byte MouseOn;
        internal byte MiddleOn;                 // desktop: 1 while the middle mouse button is held
        internal byte StickDeb;
        internal float StickDebT;
        internal Vector2 StickV;                // the thumbstick, read in Tick
        internal byte StickOut;                 // 1 while pushed
        internal byte StickUsed;                // 1 once the thumbstick has picked (since the menu opened / the page changed)
        internal byte StickHeld;                // 1 when it was already pushed at the opening, at StickHeldAng
        internal float StickHeldAng;
        internal byte StickDrag;                // 1 while the thumbstick drags the slider of this hand
        internal byte StickWasOut;
        internal float StickPushAt;             // when the push began
        internal float StickPrevAng;
        internal float StickAcc;                // the angle followed as a turn that does not wrap, 0 to 360 degrees
        internal float StickIdleSince = -1f;          // since when the thumbstick has been at rest in thumbstick mode, -1 while pushed
        internal float StickFrac;               // the slider fraction it gives
        internal byte Drag;                     // 1 while the slider of this hand is being dragged (trigger / mouse button held)
        internal float DragFrac;                // the fraction (0-1) under the aim while dragging
        internal float DragAt;
        internal byte DragSet;                  // 1 once the aim has set the value of this drag (a click that never moved the aim leaves the existing value alone)
        internal byte DragSlot;                 // which control of the picker is dragged (Drag*)
    }
}
