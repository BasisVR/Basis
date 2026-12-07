using System;
using Basis.Scripts.Common;
using Unity.Scripting.LifecycleManagement;

namespace HVR.Freehand.Internal
{
    [Flags]
    internal enum FreehandPlayerLock { None = 0, Movement = 1, LookRotation = 2, Crouching = 4, LeftThumbstick = 8, RightThumbstick = 16, All = Movement | LookRotation | Crouching | LeftThumbstick | RightThumbstick }

    // Direct use of the Basis lock registry (replaces BasisLockShim). This is first-party code: no consent prompt. The owner key is
    // ours alone; the locks are released when the user respawns (as the shim did) and when the menu is destroyed (ReleaseAll).
    [AutoStaticsCleanup]
    internal static partial class FreehandLocks
    {
        private const string Owner = "HVR.Freehand";
        [NoAutoStaticsCleanup] private static readonly BasisLocks.LockContext[] Contexts =
        {
            BasisLocks.GetContext(BasisLocks.Movement),
            BasisLocks.GetContext(BasisLocks.LookRotation),
            BasisLocks.GetContext(BasisLocks.Crouching),
            BasisLocks.GetContext(BasisLocks.LeftThumbstick),
            BasisLocks.GetContext(BasisLocks.RightThumbstick),
        };
        private static int _mask;

        internal static bool Lock(FreehandPlayerLock kinds) => Change(kinds, true);

        internal static bool Unlock(FreehandPlayerLock kinds) => Change(kinds, false);

        internal static bool IsLocking(FreehandPlayerLock kinds) => kinds != FreehandPlayerLock.None && (_mask & (int)kinds) == (int)kinds;

        internal static void ReleaseAll() => Change(FreehandPlayerLock.All, false);

        internal static bool Change(FreehandPlayerLock kinds, bool add)
        {
            if (kinds == FreehandPlayerLock.None || ((int)kinds & ~(int)FreehandPlayerLock.All) != 0) return false;
            for (int k = 0; k < Contexts.Length; k++)
            {
                if (((int)kinds & (1 << k)) == 0) continue;
                if (add) Contexts[k].Add(Owner); else Contexts[k].Remove(Owner);
            }
            _mask = add ? _mask | (int)kinds : _mask & ~(int)kinds;
            return true;
        }
    }
}
