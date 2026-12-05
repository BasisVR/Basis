using System;
using System.Collections.Generic;
using Basis.Scripts.Drivers;

namespace HVR.Freehand.Internal
{
    // The moment the menu draws: Basis' local camera driver's BeforeRender (after the avatar was animated, before the camera renders).
    internal static class FreehandRender
    {
        private static readonly Dictionary<Action, Action> s_relays = new Dictionary<Action, Action>();

        // Tests only: while true, Basis' event is ignored and the test draws the frames itself with RaiseForTest.
        internal static bool Manual;

        internal static void Add(Action onBeforeRender)
        {
            if (onBeforeRender == null || s_relays.ContainsKey(onBeforeRender)) return;
            Action relay = () =>
            {
                if (Manual) return;
                try { onBeforeRender(); }
                catch (Exception e) { BasisDebug.LogErrorOnce("[Freehand] The menu's drawing failed (logged once): " + e, BasisDebug.LogTag.Rendering); }
            };
            s_relays[onBeforeRender] = relay;
            BasisLocalCameraDriver.BeforeRender += relay;
        }

        internal static void Remove(Action onBeforeRender)
        {
            if (onBeforeRender == null || !s_relays.TryGetValue(onBeforeRender, out Action relay)) return;
            BasisLocalCameraDriver.BeforeRender -= relay;
            s_relays.Remove(onBeforeRender);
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
