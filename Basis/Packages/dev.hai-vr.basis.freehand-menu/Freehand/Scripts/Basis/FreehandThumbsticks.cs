using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.TransformBinders.BoneControl;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // What the thumbstick of a hand normally does in Basis (the player's bindings, or the one-handed mode), and taking that away.
    internal static class FreehandThumbsticks
    {
        private const int Priority = 0;
        private static readonly Dictionary<Action, Action> s_relays = new Dictionary<Action, Action>();

        // Whether the thumbstick of the hand (0 = left, 1 = right) walks / strafes the player, and whether it turns them.
        internal static void Functions(int hand, out bool movement, out bool turning)
        {
            BasisBoneTrackedRole role = hand == 0 ? BasisBoneTrackedRole.LeftHand : BasisBoneTrackedRole.RightHand;
            if (BasisOneHanded.TryGetHand(out BasisBoneTrackedRole oneHand))
            {
                movement = turning = role == oneHand;   // one-handed: that stick walks and turns whatever the bindings say, the other does nothing
                return;
            }
            movement = false;
            turning = false;
            IReadOnlyList<BasisActionDriver.ActionId> actions = BasisActionDriver.GetActionsForRole(role);   // (the driver's own list: no allocation)
            for (int i = 0, iEnd = actions.Count; i < iEnd; i++)
            {
                if (actions[i] == BasisActionDriver.ActionId.SetMovementVectorFromPrimary2DAxis) movement = true;
                else if (actions[i] == BasisActionDriver.ActionId.RotateFromPrimary2DAxis) turning = true;
            }
        }

        // Undoes what the sticks have asked of the character driver since the input was applied.
        internal static void Stop(bool movement, bool turning)
        {
            BasisLocalPlayer player = BasisLocalPlayer.Instance;
            if (player == null || player.LocalCharacterDriver == null) return;
            if (movement)
            {
                player.LocalCharacterDriver.SetMovementVector(Vector2.zero);
                player.LocalCharacterDriver.UpdateMovementSpeed(true);
            }
            if (turning) player.LocalCharacterDriver.Rotation = new Vector2(0f, player.LocalCharacterDriver.Rotation.y);
        }

        // Run every frame after the hands' input was applied and before the character moves. Basis' delegate has no guard of its own: an exception here would stop
        // the player's movement for that frame and every handler after this one, so it stays inside.
        internal static void AddBeforeMovement(Action action)
        {
            if (action == null || s_relays.ContainsKey(action)) return;
            Action relay = () =>
            {
                try { action(); }
                catch (Exception e) { BasisDebug.LogErrorOnce("[Freehand] The menu's thumbstick block failed (logged once): " + e, BasisDebug.LogTag.Input); }
            };
            s_relays[action] = relay;
            BasisLocalPlayer.BeforeCharacterMovement.AddAction(Priority, relay);
        }

        internal static void RemoveBeforeMovement(Action action)
        {
            if (action == null || !s_relays.TryGetValue(action, out Action relay)) return;
            BasisLocalPlayer.BeforeCharacterMovement.RemoveAction(Priority, relay);
            s_relays.Remove(action);
        }
    }
}
