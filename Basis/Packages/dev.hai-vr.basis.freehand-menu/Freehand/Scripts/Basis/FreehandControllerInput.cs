using Basis.BasisUI;
using Basis.Scripts.Device_Management.Devices;
using Basis.Scripts.Device_Management.Devices.Desktop;
using Basis.Scripts.TransformBinders.BoneControl;
using Basis.Scripts.UI;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal enum FreehandControllerHand { Left = 0, Right = 1 }

    internal enum FreehandButton { Trigger = 0, Grip = 1, Primary = 2, Secondary = 3, StickClick = 4, Menu = 5 }

    // Direct read of the controllers through Basis (replaces BasisControllerInputShim). Like the shim, it reads nothing
    // while the Basis main menu is open or a Basis UI element is hovered by a pointer.
    internal static class FreehandControllerInput
    {
        internal const float TriggerPressThreshold = 0.5f;

        private sealed class HandState
        {
            internal readonly BasisInputState Current = new BasisInputState();
            internal readonly BasisInputState Last = new BasisInputState();
            internal bool Held;
            internal int Frame = -1;
        }

        [NoAutoStaticsCleanup] private static readonly HandState[] Hands = { new HandState(), new HandState() };

        internal static bool IsBlocked => BasisMainMenu.Instance != null || (BasisInputModuleHandler.Instance != null && BasisInputModuleHandler.Instance.HasHoverONInput);

        // Seam for the tests (Tests/Runtime/FreehandFakeInput.cs): when set, the controllers, keyboard and mouse are read from it instead of Basis and the Input System (and nothing is blocked).
        internal static IFreehandInputSource Fake;

        internal static float GetTrigger(FreehandControllerHand hand)
        {
            if (Fake != null) return Mathf.Clamp01(Fake.Trigger(hand));
            HandState state = LiveState(hand);
            return state != null ? Mathf.Clamp01(state.Current.Trigger) : 0f;
        }

        internal static Vector2 GetStick(FreehandControllerHand hand)
        {
            if (Fake != null) return Fake.Stick(hand);
            HandState state = LiveState(hand);
            return state != null ? state.Current.Primary2DAxisDeadZoned : Vector2.zero;
        }

        internal static bool GetButton(FreehandControllerHand hand, FreehandButton button)
        {
            if (Fake != null) return Fake.Pressed(hand, button);
            HandState state = LiveState(hand);
            return state != null && Pressed(state.Current, button);
        }

        [NoAutoStaticsCleanup] private static readonly BasisInputState MenuCurrent = new BasisInputState();
        [NoAutoStaticsCleanup] private static readonly BasisInputState MenuLast = new BasisInputState();

        // The button that opens Basis' main menu while a controller is used: the secondary button of the device that holds the role the "hamburger" action is bound to (the left hand by
        // default, and the player can rebind it). hand is the hand of that role; a button on anything that is not a hand (a tracker) belongs to the right hand. Read even while Basis' own
        // menu is open, as the press that closes it is not of interest here but its release is.
        internal static bool GetMainMenuButton(out FreehandControllerHand hand)
        {
            hand = FreehandControllerHand.Right;
            if (Fake != null) return Fake.MainMenuButton(out hand);
            var roles = BasisActionDriver.GetBindings(BasisActionDriver.ActionId.ToggleHamburgerOnSecondaryRelease);
            for (int i = 0, iEnd = roles.Count; i < iEnd; i++)
            {
                if (!BasisActionDriver.TryGetRoleState(roles[i], MenuCurrent, MenuLast) || !MenuCurrent.SecondaryButtonGetState) continue;
                hand = roles[i] == BasisBoneTrackedRole.LeftHand ? FreehandControllerHand.Left : FreehandControllerHand.Right;
                return true;
            }
            return false;
        }

        private static HandState LiveState(FreehandControllerHand hand) => IsBlocked ? null : Read(hand);

        private static HandState Read(FreehandControllerHand hand)
        {
            if (hand < FreehandControllerHand.Left || hand > FreehandControllerHand.Right) return null;
            HandState state = Hands[(int)hand];
            int frame = Time.frameCount;
            if (state.Frame != frame)
            {
                state.Frame = frame;
                BasisBoneTrackedRole role = hand == FreehandControllerHand.Left ? BasisBoneTrackedRole.LeftHand : BasisBoneTrackedRole.RightHand;
                state.Held = BasisActionDriver.TryGetRoleState(role, state.Current, state.Last);
            }
            return state.Held ? state : null;
        }

        internal static bool Pressed(BasisInputState input, FreehandButton button)
        {
            switch (button)
            {
                case FreehandButton.Trigger: return input.Trigger >= TriggerPressThreshold;
                case FreehandButton.Grip: return input.GripButton;
                case FreehandButton.Primary: return input.PrimaryButtonGetState;
                case FreehandButton.Secondary: return input.SecondaryButtonGetState;
                case FreehandButton.StickClick: return input.Primary2DAxisClick;
                case FreehandButton.Menu: return input.SystemOrMenuButton;
                default: return false;
            }
        }
    }

    // What the tests stand in for the controllers, the keyboard and the mouse (FreehandControllerInput.Fake).
    internal interface IFreehandInputSource
    {
        float Trigger(FreehandControllerHand hand);
        Vector2 Stick(FreehandControllerHand hand);
        bool Pressed(FreehandControllerHand hand, FreehandButton button);
        bool MainMenuButton(out FreehandControllerHand hand);   // the button that opens Basis' main menu while a controller is used, and the hand that holds it
        bool RKey { get; }
        bool MainMenuKey { get; }
        bool TabKey { get; }
        bool MouseLeft { get; }
        bool MouseMiddle { get; }
        Vector2 MouseDelta { get; }
        Vector2 MousePosition { get; }
    }

    // The desktop keys and mouse the menu reads (R, TAB, the left and middle buttons, the cursor). Everything Basis has an action for is read from Basis' own input actions
    // (BasisLocalInputActions, so the player's key bindings and Basis' typing / mode handling apply): TAB, the left and middle mouse buttons, the pointer position and Escape.
    // R has no action in Basis, and the mouse movement is read raw (Basis' Look action also carries thumbsticks and keys, and is already turned into camera rotation).
    internal static class FreehandDesktopInput
    {
        private static bool Held(UnityEngine.InputSystem.InputAction action) => action != null && action.enabled && action.IsPressed();

        internal static bool RKey => FreehandControllerInput.Fake != null ? FreehandControllerInput.Fake.RKey : UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.rKey.isPressed;
        // The key that opens Basis' main menu (Escape, as the player has bound it).
        internal static bool MainMenuKey => FreehandControllerInput.Fake != null ? FreehandControllerInput.Fake.MainMenuKey : Held(BasisLocalInputActions.Escape);
        internal static bool TabKey => FreehandControllerInput.Fake != null ? FreehandControllerInput.Fake.TabKey : Held(BasisLocalInputActions.Tab);
        internal static bool HasMouse => FreehandControllerInput.Fake != null || UnityEngine.InputSystem.Mouse.current != null;
        internal static bool MouseLeft => FreehandControllerInput.Fake != null ? FreehandControllerInput.Fake.MouseLeft : Held(BasisLocalInputActions.LeftMousePressed);
        internal static bool MouseMiddle => FreehandControllerInput.Fake != null ? FreehandControllerInput.Fake.MouseMiddle : Held(BasisLocalInputActions.MiddleMouseScrollClick);
        internal static Vector2 MouseDelta => FreehandControllerInput.Fake != null ? FreehandControllerInput.Fake.MouseDelta : (UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.delta.ReadValue() : Vector2.zero);
        internal static Vector2 MousePosition => FreehandControllerInput.Fake != null ? FreehandControllerInput.Fake.MousePosition : BasisLocalInputActions.Pointer;
    }
}
