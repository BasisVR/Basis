using Basis.Scripts.BasisSdk.Interactions;
using Unity.Scripting.LifecycleManagement;

namespace HVR.Freehand.Internal
{
    // Direct use of Basis' hand blocks (replaces BasisHandBlockShim): while the menu is open the hand cannot raycast or pick up.
    [AutoStaticsCleanup]
    internal static partial class FreehandHandBlocks
    {
        internal const int Left = 0, Right = 1, Both = 2;
        private const string Owner = "HVR.Freehand";

        internal static bool Block(int hand, BasisHandBlockKind kinds) => Change(hand, kinds, true);

        internal static bool Unblock(int hand, BasisHandBlockKind kinds) => Change(hand, kinds, false);

        internal static void ReleaseAll() => BasisHandBlocks.RemoveOwner(Owner);

        private static bool Change(int hand, BasisHandBlockKind kinds, bool add)
        {
            if (!BasisHandBlocks.ValidKinds(kinds) || hand < Left || hand > Both) return false;
            bool ok = true;
            for (int side = Left; side <= Right; side++)
            {
                if (hand != Both && hand != side) continue;
                ok &= add ? BasisHandBlocks.Add(Owner, side, kinds) : BasisHandBlocks.Remove(Owner, side, kinds);
            }
            return ok;
        }
    }
}
