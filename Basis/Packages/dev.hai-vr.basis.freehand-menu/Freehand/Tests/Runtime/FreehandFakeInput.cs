using UnityEngine;

namespace HVR.Freehand.Internal
{
    // The state of the fake controllers, keyboard and mouse (FreehandControllerInput.Fake, FreehandDesktopInput).
    internal sealed class FreehandFakeInput : IFreehandInputSource
    {
        internal sealed class Controller
        {
            internal float Trigger;
            internal Vector2 Stick;
            internal bool StickClick;
            private bool Grip;
            private bool Primary;
            internal bool Secondary;
            internal bool Menu;

            internal bool Pressed(FreehandButton button)
            {
                switch (button)
                {
                    case FreehandButton.Trigger: return Trigger >= FreehandControllerInput.TriggerPressThreshold;
                    case FreehandButton.Grip: return Grip;
                    case FreehandButton.Primary: return Primary;
                    case FreehandButton.Secondary: return Secondary;
                    case FreehandButton.StickClick: return StickClick;
                    case FreehandButton.Menu: return Menu;
                    default: return false;
                }
            }
        }

        internal readonly Controller Left = new Controller();
        internal readonly Controller Right = new Controller();
        internal bool RKey;
        internal bool MainMenuKey;        // the key that opens Basis' main menu on the desktop (Escape unless rebound)
        internal bool TabKey;
        internal bool MouseLeft;
        internal bool MouseMiddle;
        internal Vector2 MouseDelta;      // this frame's movement (pixels)
        internal Vector2 MousePosition;   // screen pixels

        internal Controller Hand(FreehandControllerHand hand) => hand == FreehandControllerHand.Left ? Left : Right;

        float IFreehandInputSource.Trigger(FreehandControllerHand hand) => Hand(hand).Trigger;
        Vector2 IFreehandInputSource.Stick(FreehandControllerHand hand) => Hand(hand).Stick;
        bool IFreehandInputSource.Pressed(FreehandControllerHand hand, FreehandButton button) => Hand(hand).Pressed(button);

        bool IFreehandInputSource.MainMenuButton(out FreehandControllerHand hand)
        {
            hand = FreehandControllerHand.Right;
            if (Left.Secondary)
            {
                hand = FreehandControllerHand.Left;
                return true;
            }
            return Right.Secondary;
        }

        bool IFreehandInputSource.RKey => RKey;
        bool IFreehandInputSource.MainMenuKey => MainMenuKey;
        bool IFreehandInputSource.TabKey => TabKey;
        bool IFreehandInputSource.MouseLeft => MouseLeft;
        bool IFreehandInputSource.MouseMiddle => MouseMiddle;
        Vector2 IFreehandInputSource.MouseDelta => MouseDelta;
        Vector2 IFreehandInputSource.MousePosition => MousePosition;
    }
}
