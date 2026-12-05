using System.Collections;
using System.Collections.Generic;
using HVR.Freehand.Internal;
using NUnit.Framework;
using UnityEngine.TestTools;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Tests
{
    // Options > User-content language: which of a prop's translations a player reads, in their own menu and in the copies of other players' menus.
    public class ContentLanguageTests
    {
        private const int R = MenuHarness.Right;
        private const string Uuid = "8d2c4f61-0b7a-4e93-a5d4-6c1e9f3b2a70";

        private const int Current = FreehandContentLanguage.CurrentThenDefault;
        private const int CurrentEnglish = FreehandContentLanguage.CurrentThenEnglishThenDefault;
        private const int English = FreehandContentLanguage.EnglishThenDefault;
        private const int Default = FreehandContentLanguage.DefaultOnly;

        private MenuHarness _m;

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            _m?.Dispose();
            _m = null;
        }

        // A prop whose default language is Japanese, with English and French too.
        private static void Fill(BasisFreehandMenuShim shim)
        {
            shim.SetFallbackLanguage("ja");
            shim.AddLocalization("ja", new Dictionary<string, string> { { "root", "テスト" }, { "a", "あ" }, { "only", "のみ" } });
            shim.AddLocalization("en", new Dictionary<string, string> { { "root", "Test" }, { "a", "Letter" } });
            shim.AddLocalization("fr", new Dictionary<string, string> { { "root", "Essai" }, { "a", "Lettre" } });
        }

        [Test]
        public void TheShim_TriesTheLanguagesOfTheChoice_InOrder()
        {
            UnityEngine.GameObject owner = new UnityEngine.GameObject("Freehand test prop");
            try
            {
                BasisFreehandMenuShim shim = new BasisFreehandMenuShim(owner.AddComponent<MenuHarness.PropOwner>());
                Fill(shim);
                Check(shim, "a", "fr", Current, "Lettre", "fr");
                Check(shim, "a", "fr", CurrentEnglish, "Lettre", "fr");
                Check(shim, "a", "fr", English, "Letter", "en");
                Check(shim, "a", "fr", Default, "あ", "ja");
                Check(shim, "a", "de", Current, "あ", "ja");
                Check(shim, "a", "de", CurrentEnglish, "Letter", "en");
                Check(shim, "a", "de", English, "Letter", "en");
                Check(shim, "a", "de", Default, "あ", "ja");
                for (int order = 0; order < FreehandContentLanguage.Count; order++)
                {
                    Check(shim, "only", "fr", order, "のみ", "ja");   // only the default has it
                    Check(shim, "none", "fr", order, "", "ja");       // nobody has it: the menu shows the key
                }
                shim.Stop();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        private static void Check(BasisFreehandMenuShim shim, string key, string lang, int order, string expected, string expectedFrom)
        {
            Assert.AreEqual(expected, shim.TextFor(key, lang, order, out string from), key + " " + lang + " " + order);
            Assert.AreEqual(expectedFrom, from, key + " " + lang + " " + order);
        }

        [UnityTest]
        public IEnumerator ChoosingOnThePage_ChangesThePropsTexts_AndIsSaved()
        {
            yield return Start();
            BasisFreehandMenuShim shim = AddProp();
            yield return _m.Frames(20);
            Assert.AreEqual("Letter", _m.Menu.Host.ShownLabel(shim, "", "a"), "the default choice: the menu's language");
            yield return _m.Open(R);
            yield return _m.ClickLabel("Options");
            yield return _m.ClickLabel("User-content language");
            yield return _m.ClickLabel("Prop default");
            yield return _m.Frames(5);
            Assert.AreEqual(Default, _m.Menu._settings._options.ContentLanguage);
            Assert.AreEqual("あ", _m.Menu.Host.ShownLabel(shim, "", "a"));

            yield return _m.Restart();
            shim = AddProp();
            yield return _m.Frames(60);   // (the saved settings are loaded a moment after the start)
            Assert.AreEqual(Default, _m.Menu._settings._options.ContentLanguage, "loaded again");
            Assert.AreEqual("あ", _m.Menu.Host.ShownLabel(shim, "", "a"));
            _m.Menu._settings.ResetSettings();
            yield return _m.Frames(5);
            Assert.AreEqual("Letter", _m.Menu.Host.ShownLabel(shim, "", "a"), "Reset to defaults");
        }

        // The owner reads Japanese, the prop's default; each viewer reads what THEIR language and choice give.
        [UnityTest]
        public IEnumerator AnotherPlayersMenu_FollowsTheViewersChoice_NotTheOwners()
        {
            yield return Start();
            BasisFreehandMenuShim shim = AddProp();
            _m.Menu.Host.SetLanguageForTest("ja");
            yield return _m.Frames(20);
            Assert.AreEqual("あ", _m.Menu.Host.ShownLabel(shim, "", "a"));
            Assert.AreEqual("Letter", Seen(shim, 0, "en", Current));
            Assert.AreEqual("Test", Seen(shim, -1, "en", Current), "the title too");
            Assert.AreEqual("Letter", Seen(shim, 0, "en", CurrentEnglish));
            Assert.AreEqual("Letter", Seen(shim, 0, "en", English));
            Assert.AreEqual("あ", Seen(shim, 0, "en", Default));
            Assert.AreEqual("テスト", Seen(shim, -1, "en", Default));
            Assert.AreEqual("Lettre", Seen(shim, 0, "fr", Current));
            Assert.AreEqual("Letter", Seen(shim, 0, "fr", English));
            Assert.AreEqual("あ", Seen(shim, 0, "de", Current), "no German: the prop's default");
            Assert.AreEqual("Letter", Seen(shim, 0, "de", CurrentEnglish));
            Assert.AreEqual("のみ", Seen(shim, 1, "en", Current), "only the default has it");
            Assert.AreEqual("none", Seen(shim, 2, "en", Current), "nobody has it: the key");

            _m.Menu._settings._options.ContentLanguage = (byte)English;   // the owner now reads English
            yield return _m.Frames(5);
            Assert.AreEqual("Letter", _m.Menu.Host.ShownLabel(shim, "", "a"));
            Assert.AreEqual("あ", Seen(shim, 0, "ja", Current));
            Assert.AreEqual("あ", Seen(shim, 0, "de", Current), "the default, not what the owner reads");
            Assert.AreEqual("Lettre", Seen(shim, 0, "fr", Current));
            Assert.AreEqual("あ", Seen(shim, 0, "fr", Default));
        }

        [UnityTest]
        public IEnumerator ADefaultText_IsDrawnInTheFontOfItsLanguage()
        {
            yield return Start();
            BasisFreehandMenuShim shim = AddProp();
            _m.Menu._settings._options.ContentLanguage = (byte)Default;
            yield return _m.Open(R);
            yield return _m.ClickLabel("Props", R);
            yield return _m.FontSetLoaded(SetJa);   // (the list shows the prop's Japanese name once that font is there)
            yield return _m.Settle();
            yield return _m.ClickLabel("テスト", R);
            yield return _m.Settle();
            Assert.AreEqual("あ", _m.Menu.Host.ShownLabel(shim, "", "a"));
            int reg = _m.Menu._nav.PageArg(R);
            Assert.AreEqual(LangJa, _m.Menu._registry.LabelLang[reg * FreehandMenuRegistry.MaxItems]);
            Assert.AreEqual(LangJa, _m.Menu._registry.TitleLang[reg]);
        }

        private string Seen(BasisFreehandMenuShim shim, int slot, string viewer, int order)
        {
            return _m.Menu.Host.GhostTextSeenIn(shim, "", slot, viewer, order);
        }

        private BasisFreehandMenuShim AddProp()
        {
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("content");
            root.Items.Add(new FreehandItem("a"));
            root.Items.Add(new FreehandItem("only"));
            root.Items.Add(new FreehandItem("none"));
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, root, null);
            Fill(shim);
            return shim;
        }

        private IEnumerator Start()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return MenuHarness.Create(false, m => _m = m);
        }
    }
}
