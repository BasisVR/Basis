using System.Collections;
using System.Collections.Generic;
using Basis.Network.Core;
using Basis.Scripts.BasisSdk.Interactions;
using Basis.Scripts.Common;
using HVR.Freehand.Internal;
using MenuComponent = HVR.Freehand.Internal.FreehandMenuCore;
using MenuShell = HVR.Freehand.Internal.FreehandMenu;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HVR.Freehand.Tests
{
    // Play mode tests: Basis starts as it does in the editor, FreehandBootstrap creates the menu, and the tests use the menu the way a prop does (the shim) and the adapters.
    // Errors that come from this package fail a test; errors of the rest of Basis (no server, no player...) are ignored.
    public class FreehandMenuTests
    {
        private class Owner : MonoBehaviour { }

        private readonly List<string> _ours = new List<string>();
        private System.Action _cleanup;   // run by TearDown even when the test failed half-way (a coroutine's finally may never run)

        [SetUp]
        public void SetUp()
        {
            _ours.Clear();
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += OnLog;
        }

        [TearDown]
        public void TearDown()
        {
            Application.logMessageReceived -= OnLog;
            if (_cleanup != null) { _cleanup(); _cleanup = null; }
            // The props a test made are gone even when it stopped half-way: a shim whose owner is destroyed is forgotten by the menu, and is not given to the next menu
            // that starts (the shims give their menus to every menu that attaches).
            foreach (Owner o in Object.FindObjectsByType<Owner>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Object.DestroyImmediate(o.gameObject);
            Assert.IsEmpty(_ours, "errors of the Freehand package:\n" + string.Join("\n---\n", _ours));
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if ((message + stack).Contains("HVR.Freehand") || (message + stack).Contains("FreehandMenu")) _ours.Add(type + ": " + message + "\n" + stack);
        }

        private static MenuComponent FindMenu(bool includeInactive = true)
        {
            MenuShell shell = Object.FindFirstObjectByType<MenuShell>(includeInactive ? FindObjectsInactive.Include : FindObjectsInactive.Exclude);
            return shell != null ? shell.Core : null;
        }

        private static IEnumerator WaitForMenu()
        {
            float until = Time.realtimeSinceStartup + 20f;
            while (FindMenu() == null && Time.realtimeSinceStartup < until) yield return null;
            yield return null;   // Start has run
            yield return null;
        }

        private static BasisFreehandMenuShim MakeShim(out GameObject owner)
        {
            owner = new GameObject("FreehandTestOwner");
            BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<Owner>());
            shim.AddLocalization("en", new Dictionary<string, string> { { "root", "Test menu" }, { "a", "Alpha" }, { "b", "Beta" }, { "more", "More" }, { "c", "Gamma" } });
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("test-root", "root");
            root.Items.Add(MenuHarness.Listen(new FreehandItem("a"), true, true, true, true));
            FreehandMenu sub = new FreehandMenu();
            sub.Items.Add(MenuHarness.Listen(new FreehandItem("b"), true));
            sub.Items.Add(MenuHarness.Listen(new FreehandItem("c") { ValueRaw = "value", Flags = FreehandItemFlags.ValueIsCaption | FreehandItemFlags.Unclickable }, true, true, true));
            root.Items.Add(new FreehandItem("more") { Flags = FreehandItemFlags.Submenu, Submenu = sub });
            Assert.IsTrue(shim.AddRoot(MenuHarness.AsRoot("test-uuid", root)));
            return shim;
        }

        private static IEnumerator Register(BasisFreehandMenuShim shim)
        {
            float until = Time.realtimeSinceStartup + 10f;
            while (!shim.IsRegistered() && Time.realtimeSinceStartup < until) yield return null;
        }

        [UnityTest]
        public IEnumerator Bootstrap_CreatesTheMenu()
        {
            yield return WaitForMenu();
            Assert.IsNotNull(FindMenu(), "FreehandBootstrap did not create the menu (is the prefab in Addressables, address " + FreehandBootstrap.Address + "?)");
        }

        [UnityTest]
        public IEnumerator Menu_RunsManyFramesWithoutErrors()
        {
            yield return WaitForMenu();
            for (int i = 0; i < 60; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator Shim_RegistersWithTheMenu_AndStops()
        {
            yield return WaitForMenu();
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            Assert.IsTrue(shim.IsRegistered(), "AddRoot did not give the menus to the existing menu (no Update was called)");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsTrue(shim.IsRegistered(), "still registered after some frames");
            shim.Stop();
            Assert.IsFalse(shim.IsRegistered());
            Object.Destroy(owner);
        }

        [UnityTest]
        public IEnumerator Shim_Stop_IsFinal_UntilAddRoot()
        {
            yield return WaitForMenu();
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            Assert.IsTrue(shim.IsRegistered());
            shim.PushInteraction("a", FreehandHand.LeftHand, FreehandInteractionEventType.Press);
            shim.PushIconRequest("picture");
            shim.Stop();
            Assert.IsFalse(shim.IsRegistered());
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsFalse(shim.IsRegistered(), "nothing registers the prop again after Stop");
            CollectionAssert.IsEmpty(MenuHarness.Events(shim), "the events not read yet are dropped");
            shim.PushInteraction("a", FreehandHand.LeftHand, FreehandInteractionEventType.Press);
            CollectionAssert.IsEmpty(MenuHarness.Events(shim), "a stopped shim has no items to raise events for");
            shim.SetValueRaw("", "a", "x");   // nothing to change: no error
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("test-root", "root");
            root.Items.Add(new FreehandItem("a"));
            Assert.IsTrue(shim.AddRoot(MenuHarness.AsRoot("test-uuid", root)));
            Assert.IsTrue(shim.IsRegistered(), "AddRoot brings it back");
            Assert.AreEqual("Alpha", shim.TextIn("a", "en"), "the translations are kept");
            shim.Stop();
            Object.Destroy(owner);
        }

        [Test]
        public void Shim_AddLocalization_FromJson()
        {
            Dictionary<string, string> d; string err;
            Assert.IsTrue(BasisFreehandMenuShim.TryParseFlatJson("\uFEFF { \"a\": \"Alpha\", \"b\" : \"line\\n\\\"q\\\" \\u00e9\" }", out d, out err), err);
            Assert.AreEqual("Alpha", d["a"]);
            Assert.AreEqual("line\n\"q\" \u00e9", d["b"]);
            Assert.IsTrue(BasisFreehandMenuShim.TryParseFlatJson("{}", out d, out err));
            Assert.AreEqual(0, d.Count);
            foreach (string bad in new[] { null, "", "[]", "{\"a\": 1}", "{\"a\": \"x\",}", "{\"a\": \"x\"} x", "{\"a\": \"x", "{\"a\": \"\\q\"}" })
                Assert.IsFalse(BasisFreehandMenuShim.TryParseFlatJson(bad, out d, out err), "accepted: " + bad);
            GameObject owner = new GameObject("loc-owner");
            BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<Owner>());
            Assert.IsTrue(shim.AddLocalization("en", "{\"a\": \"Alpha\"}"));
            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("AddLocalization"));   // (BasisDebug.LogWarning goes out as LogType.Log, coloured)
            Assert.IsFalse(shim.AddLocalization("en", "nope"));
            Assert.IsFalse(shim.AddLocalization("en", (TextAsset)null));
            Assert.IsTrue(shim.AddLocalization("en", new TextAsset("{\"b\": \"Beta\"}")));
            Object.Destroy(owner);
        }

        // A host that only records what the shim gives it.
        private class RecordingHost : IFreehandMenuHost
        {
            public FreehandMenuSpec Root;
            public List<FreehandMenuSpec> Subs = new List<FreehandMenuSpec>();
            public List<string> Calls = new List<string>();
            public FreehandItemSpec LastFlags;
            public bool RegisterRoot(BasisFreehandMenuShim prop, FreehandMenuSpec spec) { Root = spec; return true; }
            public bool RegisterSubmenu(BasisFreehandMenuShim prop, FreehandMenuSpec spec) { Subs.Add(spec); return true; }
            public void RemoveSubmenu(BasisFreehandMenuShim prop, string submenuId) { Calls.Add("remove " + submenuId); }
            public void SetItemLabel(BasisFreehandMenuShim prop, string menuId, string itemId, string labelKey) { Calls.Add("label " + menuId + "/" + itemId + "=" + labelKey); }
            public void SetItemLabelRaw(BasisFreehandMenuShim prop, string menuId, string itemId, string text) { Calls.Add("labelraw " + menuId + "/" + itemId + "=" + text); }
            public void SetItemValueRaw(BasisFreehandMenuShim prop, string menuId, string itemId, string value) { Calls.Add("value " + menuId + "/" + itemId + "=" + value); }
            public void SetItemValueKey(BasisFreehandMenuShim prop, string menuId, string itemId, string valueKey) { Calls.Add("valuekey " + menuId + "/" + itemId + "=" + valueKey); }
            public void SetItemSliderValue(BasisFreehandMenuShim prop, string menuId, string itemId, float value) { Calls.Add("slider " + menuId + "/" + itemId + "=" + value); }
            public void SetItemFlags(BasisFreehandMenuShim prop, string menuId, string itemId, FreehandItemSpec item) { LastFlags = item; Calls.Add("flags " + menuId + "/" + itemId); }
            public void Unregister(BasisFreehandMenuShim prop) { Calls.Add("unregister"); }
            public void SetIconTexture(BasisFreehandMenuShim prop, string name, Texture texture) { }
            public void SkipIconTexture(BasisFreehandMenuShim prop, string name) { }
            public void LocalizationChanged(BasisFreehandMenuShim prop) { }
            public void SetTexts(BasisFreehandMenuShim prop, string lang, string[] keyTextPairs) { }
        }

        [UnityTest]
        public IEnumerator Tick_IsDrivenByBasis_AndAThrowingHandlerIsLoggedOnce()
        {
            yield return WaitForMenu();
            int ticks = 0;
            System.Action probe = () => ticks++;
            int throws = 0;
            System.Action thrower = () => { throws++; throw new System.InvalidOperationException("tick test"); };
            _cleanup = () => { FreehandTick.Remove(probe); FreehandTick.Remove(thrower); };
            FreehandTick.Add(probe);
            FreehandTick.Add(thrower);
            for (int i = 0; i < 5; i++)
            {
                LogAssert.ignoreFailingMessages = true;   // (the flag lasts one frame; the error is counted below instead)
                yield return null;
            }
            LogAssert.ignoreFailingMessages = true;
            _cleanup();
            Assert.Greater(ticks, 0, "BasisEventDriver.OnUpdate did not reach FreehandTick");
            Assert.Greater(throws, 1, "the throwing handler keeps being called");
            int logged = _ours.RemoveAll(m => m.Contains("tick test"));   // (expected: the fixture fails on any other error of the package)
            Assert.AreEqual(1, logged, "the error is caught and logged once, not every frame");
            int before = ticks;
            yield return null;
            Assert.AreEqual(before, ticks, "removed: no more calls");
        }

        [UnityTest]
        public IEnumerator Shim_GivesItsMenusByItself_ToAMenuThatAttachesLater()
        {
            yield return WaitForMenu();
            MenuComponent real = FindMenu(false);
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            GameObject stoppedOwner;
            BasisFreehandMenuShim stopped = MakeShim(out stoppedOwner);
            stopped.Stop();
            RecordingHost host = new RecordingHost();
            try
            {
                BasisFreehandMenuShim.AttachHost(host);   // (as a menu that replaces the first one does in its Start)
                Assert.IsTrue(shim.IsRegistered(), "the shim gave its menus to the new menu without being called");
                Assert.IsNotNull(host.Root);
                Assert.AreEqual("test-uuid", host.Root.Uuid);
                Assert.AreEqual(1, host.Subs.Count, "one root and one sub-menu, given once (a stopped shim gives nothing)");
                Assert.IsFalse(stopped.IsRegistered());
            }
            finally
            {
                if (real != null) BasisFreehandMenuShim.AttachHost(real.Host); else BasisFreehandMenuShim.DetachHost(host);
            }
            if (real != null) Assert.IsTrue(shim.IsRegistered(), "and back to the real menu when it attaches again");
            shim.Stop();
            Object.Destroy(owner);
            Object.Destroy(stoppedOwner);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Shim_GivesTypedSpecsToTheHost()
        {
            yield return WaitForMenu();
            MenuComponent real = FindMenu(false);
            RecordingHost host = new RecordingHost();
            BasisFreehandMenuShim.AttachHost(host);
            GameObject owner = new GameObject("typed-owner");
            try
            {
                BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<Owner>());
                FreehandMenu sub = new FreehandMenu() { Layout = FreehandLayout.CenterAndSides };
                sub.Items.Add(new FreehandItem("s1") { List = FreehandItemList.Down });
                MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("main", "root.title") { Layout = FreehandLayout.Vertical, PositionHint = FreehandPositionHint.Up, Flags = FreehandMenuFlags.Reserved0 };
                root.Items.Add(new FreehandItem("a", "a.key") { ValueRaw = "v", Flags = FreehandItemFlags.ValueIsCaption | FreehandItemFlags.Unclickable, Icon = FreehandIconRef.FromName("settings"), CustomIcon = "pic" });
                root.Items.Add(new FreehandItem("more") { Submenu = sub });
                Assert.IsTrue(shim.AddRoot(MenuHarness.AsRoot("test-uuid", root, new Color(0.2f, 0.7f, 0.4f))));
                Assert.IsTrue(shim.IsRegistered());
                Assert.AreEqual("test-uuid", host.Root.Uuid);
                Assert.AreEqual("main", host.Root.MenuId);
                Assert.AreEqual("root.title", host.Root.TitleKey);
                Assert.AreEqual(FreehandPositionHint.Up, host.Root.PositionHint);
                Assert.IsTrue(host.Root.HasTheme);
                Assert.Greater(host.Root.Chroma, 0.05f);
                Assert.AreEqual(2, host.Root.Items.Length);
                FreehandItemSpec a = host.Root.Items[0];
                Assert.AreEqual("a.key", a.LabelKey); Assert.AreEqual("v", a.Value); Assert.AreEqual("pic", a.CustomIcon);
                Assert.AreEqual(FreehandItemFlags.ValueIsCaption | FreehandItemFlags.Unclickable, a.Flags);
                Assert.AreEqual("more", host.Root.Items[1].LabelKey, "no key given: the id is the key");
                Assert.IsTrue((host.Root.Items[1].Flags & FreehandItemFlags.Submenu) != 0);
                Assert.AreEqual(1, host.Subs.Count);
                Assert.AreEqual("more", host.Subs[0].SubmenuId);
                Assert.AreEqual(FreehandItemList.Down, host.Subs[0].Items[0].List);
                shim.SetValueRaw("", "a", "w"); shim.SetLabelKey("more", "s1", "s1.key"); shim.SetFlags("", "a", FreehandItemFlags.Hidden);
                CollectionAssert.AreEqual(new[] { "value /a=w", "label more/s1=s1.key", "flags /a" }, host.Calls);
                host.Calls.Clear();
                shim.SetValueKey("", "a", "a.value"); shim.SetLabelRaw("", "a", "12:00:00"); shim.SetValueRaw("", "a", "x"); shim.SetValueKey("", "a", ""); shim.SetLabelKey("", "a", "a.key");
                CollectionAssert.AreEqual(new[] { "valuekey /a=a.value", "labelraw /a=12:00:00", "value /a=x", "value /a=", "label /a=a.key" }, host.Calls, "a key and a raw text replace each other");
                Assert.AreEqual(FreehandItemFlags.Hidden, host.LastFlags.Flags);
                Assert.IsTrue(host.LastFlags.Icon.IsSet, "SetFlags keeps the icons");
                Assert.AreEqual("pic", host.LastFlags.CustomIcon);
                Assert.IsTrue(shim.AddRoot(MenuHarness.AsRoot("test-uuid", root)));
                Assert.IsFalse(host.Root.HasTheme, "no colour given: the menu keeps the user's own hover colour, not chroma 0 / hue 0");
                shim.Stop();
            }
            finally
            {
                if (real != null) BasisFreehandMenuShim.AttachHost(real.Host); else BasisFreehandMenuShim.DetachHost(host);
                Object.Destroy(owner);
            }
        }

        [UnityTest]
        public IEnumerator Menu_GhostTitleOfAPropPage_IsGivenInEachLanguage()
        {
            yield return WaitForMenu();
            MenuComponent menu = FindMenu(false);
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            shim.AddLocalization("ja", new Dictionary<string, string> { { "root", "Tesuto" }, { "more", "Tsuika" } });
            yield return Register(shim);
            yield return new WaitForSeconds(1f);   // the texts of the sub-menu are asked for a moment after it opens
            string r1 = menu.Host.GhostTitleSeenIn(shim, "", "en", "ja");
            string r2 = menu.Host.GhostTitleSeenIn(shim, "", "ja", "en");
            string r3 = menu.Host.GhostTitleSeenIn(shim, "", "ja", "ja");
            menu.Host.GhostTitleSeenIn(shim, "more", "en", "ja");
            yield return new WaitForSeconds(1f);
            string r5 = menu.Host.GhostTitleSeenIn(shim, "more", "en", "ja");
            StringAssert.StartsWith("Tesuto", r1, "root title, owner English, viewer Japanese");
            StringAssert.StartsWith("Test menu", r2, "root title, owner Japanese, viewer English");
            StringAssert.StartsWith("Tesuto", r3);
            StringAssert.StartsWith("Tsuika", r5, "nested sub-menu title");
            shim.Stop();
            Object.Destroy(owner);
        }

        // The emotes prop (prop-ai-emotes-usingfreehandpackage) as the user met the bug: the owner reads Japanese, the viewer English. Its root menu has 9 items that open sub-menus, it is titled
        // and its sub-menus are titled with keys (a sub-menu with the key of the item that opens it), and its texts are given in English and seven translations (its LoadLoc and BuildMenus).
        // The packet once ran out of room in the items' translations (each one repeats the sub-menu arrow and its markup), so the title, sent after them, went without its translations.
        [UnityTest]
        public IEnumerator Menu_GhostOfAPropPage_IsInTheViewersLanguage_LikeTheEmotesProp()
        {
            yield return WaitForMenu();
            MenuComponent menu = FindMenu(false);
            string[] tags = { "en", "ja", "ko", "zh-Hant", "zh-Hans", "es", "de", "fr" };
            string[] keys = { "emote.emotes", "emote.happy-faces", "emote.playful-faces", "emote.upset-faces", "emote.hearts", "emote.signs", "emote.symbols", "emote.objects", "emote.fun-and-nature", "emote.accessibility" };
            string[][] rows =
            {
                new[] { "Emotes", "エモート", "이모트", "表情", "表情", "Emotes", "Emotes", "Émotes" },
                new[] { "Happy faces", "うれしい顔", "행복한 얼굴", "開心的臉", "开心的脸", "Caras felices", "Fröhliche Gesichter", "Visages joyeux" },
                new[] { "Playful faces", "おちゃめな顔", "장난스러운 얼굴", "俏皮的臉", "俏皮的脸", "Caras divertidas", "Verspielte Gesichter", "Visages espiègles" },
                new[] { "Upset faces", "つらい顔", "속상한 얼굴", "難過的臉", "难过的脸", "Caras molestas", "Verärgerte Gesichter", "Visages contrariés" },
                new[] { "Hearts", "ハート", "하트", "愛心", "爱心", "Corazones", "Herzen", "Cœurs" },
                new[] { "Signs", "サイン", "표지", "標誌", "标志", "Señales", "Zeichen", "Signes" },
                new[] { "Symbols", "シンボル", "기호", "符號", "符号", "Símbolos", "Symbole", "Symboles" },
                new[] { "Objects", "もの", "사물", "物件", "物品", "Objetos", "Objekte", "Objets" },
                new[] { "Fun and nature", "楽しいもの・自然", "재미와 자연", "趣味與自然", "趣味与自然", "Diversión y naturaleza", "Spaß und Natur", "Fun et nature" },
                new[] { "Accessibility", "アクセシビリティ", "접근성", "無障礙", "无障碍", "Accesibilidad", "Barrierefreiheit", "Accessibilité" },
            };
            GameObject owner = new GameObject("FreehandTestEmotes");
            BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<Owner>());
            shim.SetFallbackLanguage("en");
            for (int t = 0; t < tags.Length; t++)
            {
                Dictionary<string, string> texts = new Dictionary<string, string>();
                for (int r = 0; r < keys.Length; r++) texts[keys[r]] = rows[r][t];
                shim.AddLocalization(tags[t], texts);
            }
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("emotes", keys[0]);
            root.Layout = FreehandLayout.RadialClockwise;
            root.Flags = FreehandMenuFlags.Reserved0;
            for (int m = 1; m < keys.Length; m++)
            {
                FreehandMenu sub = new FreehandMenu();
                sub.Layout = FreehandLayout.RadialClockwise;
                sub.Flags = FreehandMenuFlags.Reserved0;
                FreehandItem item = new FreehandItem("e" + m, keys[0]);
                item.CustomIcon = "e" + m;
                sub.Items.Add(item);
                FreehandItem opener = new FreehandItem("m" + m, keys[m]);
                opener.Submenu = sub;
                root.Items.Add(opener);
            }
            Assert.IsTrue(shim.AddRoot(MenuHarness.AsRoot("2c1bb3a4-3f8e-4d52-9a57-0f1e6d1c7e10", root, new Color(0.855f, 0.719f, 0.047f))));
            yield return Register(shim);
            menu.Host.SetLanguageForTest("ja");
            float until = Time.realtimeSinceStartup + 5f;
            while (menu.Host.ShownLabel(shim, "", "m1") != "うれしい顔" && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual("うれしい顔", menu.Host.ShownLabel(shim, "", "m1"), "the owner reads the prop in Japanese");
            string rootTitle = menu.Host.GhostTextSeenIn(shim, "", -1, "en");
            string rootItem = menu.Host.GhostTextSeenIn(shim, "", 0, "en");
            string subTitle = menu.Host.GhostTextSeenIn(shim, "m1", -1, "en");
            string rootTitleFr = menu.Host.GhostTextSeenIn(shim, "", -1, "fr");
            string rootTitleHk = menu.Host.GhostTextSeenIn(shim, "", -1, "zh-HK");
            string rootTitleJa = menu.Host.GhostTextSeenIn(shim, "", -1, "ja");
            string lastItemFr = menu.Host.GhostTextSeenIn(shim, "", 8, "fr");
            int packetLength = PropHostTestSupport.LastGhostPacketLength;
            menu.Host.SetLanguageForTest("en");
            shim.Stop();
            Object.Destroy(owner);
            StringAssert.StartsWith("Happy faces", rootItem, "an item of the prop's menu, owner Japanese, viewer English");
            Assert.AreEqual("Emotes", rootTitle, "the title of the prop's menu, owner Japanese, viewer English");
            Assert.AreEqual("Happy faces", subTitle, "the title of a sub-menu of the prop, owner Japanese, viewer English");
            Assert.AreEqual("Émotes", rootTitleFr, "the title, viewer French (the last translated language)");
            Assert.AreEqual("表情", rootTitleHk, "the title, viewer zh-HK (zh-Hant)");
            Assert.AreEqual("エモート", rootTitleJa, "the title, viewer Japanese like the owner");
            bool french = false;
            for (int r = 1; r < keys.Length; r++) if (lastItemFr != null && lastItemFr.StartsWith(rows[r][7], System.StringComparison.Ordinal)) french = true;
            Assert.Less(packetLength, 4500, "the packet of this page (6437 bytes when every translation repeated the sub-menu arrow, over the 6000 after which no more translations are sent; it was under 3000 with 9 languages, the 8 languages the framework added come last and are the first to run out of room)");
            Assert.IsTrue(french, "the last item, viewer French (the last items and the last language are the first to run out of room): " + lastItemFr);
        }

        // A long text of a prop (up to 256 characters) is shown whole, and the ghost of the menu reads it whole in the viewer's language.
        [UnityTest]
        public IEnumerator Menu_LongTextsOfProps_ReachTheGhostWhole()
        {
            yield return WaitForMenu();
            MenuComponent menu = FindMenu(false);
            GameObject owner = new GameObject("FreehandTestLong");
            BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<Owner>());
            string english = new string('e', 200);
            string japanese = new string('j', 200);
            shim.AddLocalization("en", new Dictionary<string, string> { { "root", "Long" }, { "long", english } });
            shim.AddLocalization("ja", new Dictionary<string, string> { { "root", "Long" }, { "long", japanese } });
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("long-root", "root");
            root.Items.Add(new FreehandItem("long"));
            Assert.IsTrue(shim.AddRoot(MenuHarness.AsRoot("5a1f3c7e-1c0e-4d0a-9a55-3b8a0c6f2d11", root)));
            yield return Register(shim);
            menu.Host.SetLanguageForTest("ja");
            float until = Time.realtimeSinceStartup + 5f;
            while (menu.Host.ShownLabel(shim, "", "long") != japanese && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(japanese, menu.Host.ShownLabel(shim, "", "long"), "a 200 character label is not cut");
            Assert.AreEqual(english, menu.Host.GhostTextSeenIn(shim, "", 0, "en"), "the ghost reads it whole, in the viewer's language");
            shim.Stop();
            Object.Destroy(owner);
        }

        [Test]
        public void Icons_AreFoundByTheirMaterialIconsName()
        {
            Assert.AreEqual(0xe8b8, HVR.Freehand.Internal.FreehandMaterialIcons.CodePointOf("settings"));
            Assert.AreEqual(0xe5c4, HVR.Freehand.Internal.FreehandMaterialIcons.CodePointOf("arrow_back"));
            Assert.AreEqual(0xe037, HVR.Freehand.Internal.FreehandMaterialIcons.CodePointOf("play_arrow"));
            Assert.AreEqual(-1, HVR.Freehand.Internal.FreehandMaterialIcons.CodePointOf("no_such_icon"));
            Assert.AreEqual(-1, HVR.Freehand.Internal.FreehandMaterialIcons.CodePointOf(""));
        }

        [Test]
        public void Shim_AddLocalizations_ManyLanguagesFromOneJson()
        {
            GameObject owner = new GameObject("FreehandTestOwner");
            BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<Owner>());
            Assert.IsTrue(shim.AddLocalizations("{ \"en\": { \"k\": \"Hello\", \"j\": \"Only English\" }, \"ja\": { \"k\": \"Konnichiwa\" }, \"fr\": {} }"));
            Assert.AreEqual("Konnichiwa", shim.TextIn("k", "ja"));
            Assert.AreEqual("Hello", shim.TextIn("k", "en"));
            Assert.AreEqual("Only English", shim.TextIn("j", "ja"), "the fallback language");
            Assert.IsTrue(shim.AddLocalizations("{ \"ja\": { \"k2\": \"x\" } }"));
            Assert.AreEqual("Konnichiwa", shim.TextIn("k", "ja"), "adding again keeps the earlier keys");
            Assert.AreEqual("x", shim.TextIn("k2", "ja"));
            string[] bad = { "", "[]", "{ \"ja\": [] }", "{ \"ja\": { \"a\": 1 } }", "{ \"\": { \"a\": \"b\" } }", "{ \"ja\": { \"a\": \"b\" }, }", "{ \"ja\": { \"z\": \"ok\" }, \"fr\": \"no\" }" };
            for (int b = 0; b < bad.Length; b++)
            {
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                Assert.IsFalse(shim.AddLocalizations(bad[b]), "accepted: " + bad[b]);
            }
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            Assert.AreEqual("", shim.TextIn("z", "ja"), "nothing is added when the JSON is not valid");
            Object.DestroyImmediate(owner);
        }

        [UnityTest]
        public IEnumerator Shim_GivesTheTextOfAKeyInAnyLanguage()
        {
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            Assert.IsTrue(shim.AddLocalization("en", "{\"k\": \"Hello\"}"));
            Assert.IsTrue(shim.AddLocalization("ja", "{\"k\": \"Konnichiwa\"}"));
            Assert.AreEqual("Konnichiwa", shim.TextIn("k", "ja"));
            Assert.AreEqual("Hello", shim.TextIn("k", "fr"), "no text in that language: the fallback language's");
            Assert.AreEqual("", shim.TextIn("none", "ja"), "no text at all");
            yield return null;
            Object.Destroy(owner);
        }

        [UnityTest]
        public IEnumerator Menu_ShowsTheTextOfTheKey_OrTheKeyItself()
        {
            yield return WaitForMenu();
            MenuComponent menu = FindMenu(false);
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            yield return Register(shim);
            float until = Time.realtimeSinceStartup + 5f;
            while (menu.Host.ShownLabel(shim, "", "a") != "Alpha" && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual("Alpha", menu.Host.ShownLabel(shim, "", "a"), "the text of the key comes from AddLocalization");
            Assert.AreEqual("Beta", menu.Host.ShownLabel(shim, "more", "b"));
            shim.SetLabelKey("", "a", "no.such.key");
            until = Time.realtimeSinceStartup + 5f;
            while (menu.Host.ShownLabel(shim, "", "a") != "no.such.key" && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual("no.such.key", menu.Host.ShownLabel(shim, "", "a"), "a key with no text at all is shown as itself");
            shim.Stop();
            Object.Destroy(owner);
        }

        [UnityTest]
        public IEnumerator Shim_Setters_WorkBeforeAndAfterRegistration()
        {
            yield return WaitForMenu();
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            shim.SetValueRaw("more", "c", "changed before");        // stored only
            shim.SetLabelKey("", "a", "b");
            yield return Register(shim);
            Assert.IsTrue(shim.IsRegistered());
            shim.SetValueRaw("more", "c", "changed after");
            shim.SetFlags("", "a", FreehandItemFlags.Unclickable);
            shim.SetIcon("", "a", FreehandIconRef.FromName("settings"));
            shim.SetCustomIcon("more", "b", "picture");
            shim.ClearIcons("more", "b");
            for (int i = 0; i < 5; i++) yield return null;
            shim.Stop();
            Object.Destroy(owner);
        }

        [UnityTest]
        public IEnumerator Shim_PictureRequest_IsRaisedOnPumpAndAnswered()
        {
            yield return WaitForMenu();
            MenuComponent menu = FindMenu(false);
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            yield return Register(shim);
            Texture2D tex = new Texture2D(4, 4);
            System.Collections.Generic.List<string> asked = new System.Collections.Generic.List<string>();
            shim.PushIconRequest("picture");
            shim.PumpEvents();
            Assert.AreEqual(0, asked.Count, "no listener: the request waits");
            System.Action<string> listener = n => asked.Add(n);
            shim.OnIconRequested += listener;
            shim.PumpEvents();
            Assert.AreEqual(1, asked.Count);
            Assert.AreEqual("picture", asked[0]);
            shim.PumpEvents();
            Assert.AreEqual(1, asked.Count, "raised once");
            shim.SendIconTexture("picture", tex);
            Assert.AreEqual(2, menu.Host.IconStateForTest(shim, "picture"), "the picture is there");
            shim.PushIconRequest("missing");
            shim.PumpEvents();
            Assert.AreEqual("missing", asked[1]);
            shim.SkipIcon("missing");
            Assert.AreEqual(3, menu.Host.IconStateForTest(shim, "missing"), "skipped: the menu stops asking for it");
            shim.OnIconRequested -= listener;
            shim.PushIconRequest("late");
            shim.SendIconTexture("late", null);
            Assert.AreEqual(3, menu.Host.IconStateForTest(shim, "late"), "a null texture is a skip");
            shim.SendIconTexture("missing", tex);   // a texture for a skipped name shows
            Assert.AreEqual(2, menu.Host.IconStateForTest(shim, "missing"), "sent later: it shows");
            for (int i = 0; i < 5; i++) yield return null;
            shim.Stop();
            Object.Destroy(tex);
            Object.Destroy(owner);
        }

        [UnityTest]
        public IEnumerator Shim_Events_AreGivenToTheListenersOnPump()
        {
            yield return WaitForMenu();
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            CollectionAssert.IsEmpty(MenuHarness.Events(shim));
            shim.PushInteraction("a", FreehandHand.LeftHand, FreehandInteractionEventType.Press);
            shim.PushInteraction("c", FreehandHand.LeftHand, FreehandInteractionEventType.Press);       // Unclickable: no Press
            shim.PushInteraction("c", FreehandHand.LeftHand, FreehandInteractionEventType.Release);     // Unclickable: no Release
            shim.PushInteraction("b", FreehandHand.NonHand, FreehandInteractionEventType.Press);
            shim.PushInteraction("b", FreehandHand.NonHand, FreehandInteractionEventType.Release);      // no OnRelease listener: nothing
            shim.PushInteraction("b", FreehandHand.NonHand, FreehandInteractionEventType.HoverStart);   // no OnHoverStart listener: nothing
            shim.PushInteraction("a", FreehandHand.LeftHand, FreehandInteractionEventType.Release);
            shim.PushInteraction("c", FreehandHand.RightHand, FreehandInteractionEventType.HoverStart); // Unclickable items can be hovered
            shim.PushInteraction("c", FreehandHand.RightHand, FreehandInteractionEventType.HoverEnd);   // no OnHoverEnd listener: nothing
            shim.PushInteraction("a", FreehandHand.LeftHand, FreehandInteractionEventType.HoverEnd);
            CollectionAssert.AreEqual(new[] { "Press a LeftHand", "Press b NonHand", "Release a LeftHand", "HoverStart c RightHand", "HoverEnd a LeftHand" }, MenuHarness.Events(shim));
            CollectionAssert.IsEmpty(MenuHarness.Events(shim), "each event is given once");
            shim.SetFlags("", "a", FreehandItemFlags.Hidden);
            shim.PushInteraction("a", FreehandHand.LeftHand, FreehandInteractionEventType.HoverStart);  // Hidden: cannot be hovered
            shim.PushInteraction("a", FreehandHand.LeftHand, FreehandInteractionEventType.HoverEnd);    // the end of a hover still arrives (hidden while hovered)
            CollectionAssert.AreEqual(new[] { "HoverEnd a LeftHand" }, MenuHarness.Events(shim));
            Object.Destroy(owner);
        }

        [UnityTest]
        public IEnumerator Menu_ForgetsAPropWhoseOwnerWasDestroyed()
        {
            yield return WaitForMenu();
            GameObject owner;
            BasisFreehandMenuShim shim = MakeShim(out owner);
            yield return Register(shim);
            Object.Destroy(owner);
            for (int i = 0; i < 120; i++) yield return null;   // the menu looks about twice a second
            // (a registered, destroyed prop must not break the next registration of another one)
            GameObject owner2;
            BasisFreehandMenuShim other = MakeShim(out owner2);
            yield return Register(other);
            Assert.IsTrue(other.IsRegistered());
            other.Stop();
            Object.Destroy(owner2);
        }

        [Test]
        public void Locks_AreTakenAndReleased()
        {
            BasisLocks.LockContext look = BasisLocks.GetContext(BasisLocks.LookRotation);
            BasisLocks.LockContext move = BasisLocks.GetContext(BasisLocks.Movement);
            int l0 = look.Count, m0 = move.Count;
            Assert.IsTrue(FreehandLocks.Lock(FreehandPlayerLock.LookRotation));
            Assert.AreEqual(l0 + 1, look.Count);
            Assert.AreEqual(m0, move.Count);
            Assert.IsTrue(FreehandLocks.IsLocking(FreehandPlayerLock.LookRotation));
            Assert.IsTrue(FreehandLocks.Lock(FreehandPlayerLock.All));
            Assert.AreEqual(m0 + 1, move.Count);
            FreehandLocks.ReleaseAll();
            Assert.AreEqual(l0, look.Count);
            Assert.AreEqual(m0, move.Count);
            Assert.IsFalse(FreehandLocks.IsLocking(FreehandPlayerLock.LookRotation));
        }

        [Test]
        public void HandBlocks_AreTakenAndReleased()
        {
            Assert.IsTrue(FreehandHandBlocks.Block(FreehandHandBlocks.Both, BasisHandBlockKind.Raycast | BasisHandBlockKind.Pickup));
            Assert.IsTrue(BasisHandBlocks.IsBlocked(0, BasisHandBlockKind.Raycast));
            Assert.IsTrue(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Pickup));
            Assert.IsTrue(FreehandHandBlocks.Unblock(0, BasisHandBlockKind.Raycast));
            Assert.IsFalse(BasisHandBlocks.IsBlocked(0, BasisHandBlockKind.Raycast));
            Assert.IsTrue(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Raycast));
            FreehandHandBlocks.ReleaseAll();
            Assert.IsFalse(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Raycast));
            Assert.IsFalse(BasisHandBlocks.IsBlocked(1, BasisHandBlockKind.Pickup));
        }

        [Test]
        public void Save_RoundTrips_AndMissingIsNull()
        {
            byte[] data = { 1, 2, 3, 250 };
            Assert.IsTrue(FreehandSave.Save("tests", "slot-1", data));
            Assert.AreEqual(data, FreehandSave.Load("tests", "slot-1"));
            Assert.IsNull(FreehandSave.Load("tests", "no-such-slot"));
            Assert.IsFalse(FreehandSave.Save("tests", "big", new byte[FreehandSave.MaxSlotBytes + 1]));
            Assert.IsTrue(FreehandSave.Save("tests", "slot-1", new byte[] { 9 }));   // replaces
            Assert.AreEqual(new byte[] { 9 }, FreehandSave.Load("tests", "slot-1"));
        }

        [Test]
        public void Network_NotConnected_CannotSend_AndStartStopAreSafe()
        {
            FreehandNetwork.Start();
            Assert.IsFalse(FreehandNetwork.CanSend);
            Assert.IsFalse(FreehandNetwork.Send(new byte[] { 1 }, DeliveryMethod.ReliableOrdered));
            FreehandNetwork.Stop();
            FreehandNetwork.Stop();
        }

        [Test]
        public void Shim_RejectsBadInput()
        {
            Assert.Throws<System.ArgumentException>(() => new FreehandItem(""));
            GameObject owner = new GameObject("FreehandTestOwner");
            BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<Owner>());
            Assert.IsFalse(shim.AddRoot(MenuHarness.AsRoot("", new MenuHarness.TestRootMenu("x"))));
            Assert.IsFalse(shim.AddRoot(MenuHarness.AsRoot("uuid", new MenuHarness.TestRootMenu(""))));
            Assert.Throws<System.ArgumentException>(() => shim.AddRoot(MenuHarness.AsRoot("00000000-0000-0000-0000-000000000000", new MenuHarness.TestRootMenu("x"))));
            Assert.Throws<System.ArgumentException>(() => shim.AddRoot(MenuHarness.AsRoot("00000000000000000000000000000000", new MenuHarness.TestRootMenu("x"))));
            Object.DestroyImmediate(owner);
        }
    }
}
