using System.Collections;
using System.Diagnostics;
using HVR.Freehand.Internal;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace HVR.Freehand.Tests
{
    // Not an assertion (timings vary between machines): logs what one frame of the menu costs, to compare before and after a refactor (look for "FRAMECOST" in the log).
    public class FrameCostTests
    {
        private MenuHarness _m;

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            _m?.Dispose();
            _m = null;
        }

        [UnityTest]
        public IEnumerator LogTheCostOfAFrame()
        {
            string[][] paths = { new string[0], new[] { "Options" }, new[] { "Options", "Appearance" }, new[] { "Options" }, new[] { "Options" } };
            for (int run = 0; run < paths.Length; run++)
            {
                string[] path = paths[run];
                bool ghosts = run >= 3;   // the same page, with four other players' menus shown (copies of this one): just received (drawn every frame), then settled (not drawn again)
                _m?.Dispose();
                LogAssert.ignoreFailingMessages = true;
                yield return MenuHarness.Create(false, m => _m = m);
                yield return _m.Open(MenuHarness.Right);
                foreach (string p in path) yield return _m.ClickLabel(p, MenuHarness.Right);
                yield return _m.AimAtSlot(MenuHarness.Right, 0);
                yield return _m.Frames(30);
                if (ghosts)
                {
                    byte[] packet = _m.Menu._mirror.BuildMenuPacket(MenuHarness.Right, true);
                    for (int id = 70; id < 74; id++) _m.Menu._mirror.OnNetMessageTest((ushort)id, packet);
                    if (run == 4)
                    {
                        float until = UnityEngine.Time.time + FreehandGhostView.GhostSettleSeconds + 0.2f;
                        while (UnityEngine.Time.time < until) yield return _m.Frames(1);
                    }
                }
                for (int i = 0; i < 200; i++) { FreehandTick.RaiseForTest(); FreehandRender.RaiseForTest(); }   // (warm up)
                const int n = 3000;
                Stopwatch s = Stopwatch.StartNew();
                for (int i = 0; i < n; i++) FreehandTick.RaiseForTest();
                double tick = s.Elapsed.TotalMilliseconds * 1000.0 / n;
                s.Restart();
                for (int i = 0; i < n; i++) FreehandRender.RaiseForTest();
                double draw = s.Elapsed.TotalMilliseconds * 1000.0 / n;
                UnityEngine.Debug.Log("FRAMECOST " + string.Join(" > ", path) + (run == 3 ? " + 4 other menus (just received)" : (run == 4 ? " + 4 other menus (settled)" : "")) + ": tick " + tick.ToString("F1") + " us, draw " + draw.ToString("F1") + " us");
            }
        }
    }
}
