using System;
using System.Collections;
using System.Collections.Generic;
using HVR.Freehand.Internal;
using NUnit.Framework;
using UnityEngine.Profiling;
using UnityEngine.TestTools;

namespace HVR.Freehand.Tests
{
    // The menu's work of a frame (Basis' OnUpdate tick and the camera's BeforeRender drawing) makes no garbage, on any page, hovered or not:
    // the texts of the items are made once and found again (FreehandStringCache), not joined every frame.
    public class AllocationTests
    {
        private const int R = MenuHarness.Right;
        private MenuHarness _m;

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            _m?.Dispose();
            _m = null;
        }

        // The number of GC allocations a makes on the main thread (as Unity's Is.Not.AllocatingGCMemory counts them).
        private static int Allocs(Action a)
        {
            Recorder r = Recorder.Get("GC.Alloc");
            r.FilterToCurrentThread();
            r.enabled = false;
            r.enabled = true;
            a();
            r.enabled = false;
            int n = r.sampleBlockCount;
            r.CollectFromAllThreads();
            return n;
        }

        // A few frames, each one's tick and drawing measured on its own.
        private IEnumerator Measure(string name, List<string> bad)
        {
            for (int f = 0; f < 3; f++)
            {
                LogAssert.ignoreFailingMessages = true;
                yield return null;
                int tick = Allocs(FreehandTick.RaiseForTest);
                int draw = Allocs(FreehandRender.RaiseForTest);
                if (tick != 0 || draw != 0) bad.Add(name + " frame " + f + ": " + tick + " allocations in the tick, " + draw + " in the drawing");
            }
        }

        private void AddProp()
        {
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("test-root", "root");
            root.Items.Add(new FreehandItem("a"));
            root.Items.Add(new FreehandItem("v") { ValueRaw = "12", Flags = FreehandItemFlags.ValueIsCaption });
            FreehandMenu sub = new FreehandMenu();
            sub.Items.Add(new FreehandItem("b"));
            root.Items.Add(new FreehandItem("more") { Flags = FreehandItemFlags.Submenu, Submenu = sub });
            _m.AddProp("alloc-uuid", root, new Dictionary<string, string> { { "root", "Test menu" }, { "a", "Alpha" }, { "v", "Value" }, { "more", "More" }, { "b", "Beta" } });
        }

        [UnityTest]
        public IEnumerator Frames_DoNotAllocate_OnAnyPage()
        {
            string[][] paths =
            {
                null,   // closed
                new string[0],
                new[] { "Options" },
                new[] { "Options", "Appearance" },
                new[] { "Options", "Appearance", "Text size (VR)" },
                new[] { "Options", "Snap sliders" },
                new[] { "Options", "Debug" },
                new[] { "Options", "Debug", "Language" },
                new[] { "Options", "User-content language" },
                new[] { "Props" },
                new[] { "Props", "Test menu" },
                new[] { "Props", "Test menu", "More" },
            };
            List<string> bad = new List<string>();
            foreach (string[] path in paths)
            {
                _m?.Dispose();
                LogAssert.ignoreFailingMessages = true;
                yield return MenuHarness.Create(false, m => _m = m);
                AddProp();
                string name = path == null ? "closed" : (path.Length == 0 ? "main" : string.Join(" > ", path));
                if (path != null)
                {
                    yield return _m.Open(R);
                    foreach (string p in path) yield return _m.ClickLabel(p, R);
                }
                _m.AimAway(R);
                yield return _m.Settle();
                yield return Measure(name, bad);
                if (path == null) continue;
                yield return _m.AimAtSlot(R, 0);
                yield return _m.Frames(30);   // the hover animation
                yield return Measure(name + " (hovered)", bad);
            }
            Assert.IsEmpty(bad, "the menu made garbage:\n" + string.Join("\n", bad));
        }
    }
}
