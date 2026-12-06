using System;
using System.Collections.Generic;
using Basis.EventDriver;

namespace HVR.Freehand.Internal
{
    // The menu's per-frame tick: Basis' BasisEventDriver.OnUpdate instead of a MonoBehaviour Update (after Basis has read the input of the frame).
    internal static class FreehandTick
    {
        private static readonly Dictionary<Action, Action> s_relays = new Dictionary<Action, Action>();

        // Tests only: while true, Basis' event is ignored and the test ticks the frames itself with RaiseForTest.
        internal static bool Manual;

        internal static void Add(Action onUpdate)
        {
            if (onUpdate == null || s_relays.ContainsKey(onUpdate)) return;
            Action relay = () =>
            {
                if (Manual) return;
                try { onUpdate(); }
                catch (Exception e) { BasisDebug.LogErrorOnce("[Freehand] The menu's update failed (logged once): " + e, BasisDebug.LogTag.Core); }
            };
            s_relays[onUpdate] = relay;
            BasisEventDriver.OnUpdate += relay;
        }

        internal static void Remove(Action onUpdate)
        {
            if (onUpdate == null || !s_relays.TryGetValue(onUpdate, out Action relay)) return;
            BasisEventDriver.OnUpdate -= relay;
            s_relays.Remove(onUpdate);
        }

        private static readonly List<Action> s_raise = new List<Action>();

        internal static void RaiseForTest()
        {
            s_raise.Clear();
            s_raise.AddRange(s_relays.Keys);   // (a copy: a handler may add or remove handlers; reused, so a test frame makes no garbage either)
            for (int i = 0, iEnd = s_raise.Count; i < iEnd; i++) s_raise[i]();
        }
    }
}
