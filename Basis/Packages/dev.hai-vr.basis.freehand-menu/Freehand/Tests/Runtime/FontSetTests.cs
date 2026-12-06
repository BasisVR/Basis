using System.Collections;
using System.Collections.Generic;
using Basis.BasisUI;
using HVR.Freehand.Internal;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Tests
{
    // The fonts of Japanese, Korean and Chinese (FreehandFontSets): not part of the menu prefab, loaded through Addressables when a text needs them.
    public class FontSetTests
    {
        private const int R = MenuHarness.Right;
        private const string Uuid = "5b0f7a52-1c3e-4f7d-8a2b-9d4e6c1f0a37";

        private MenuHarness _m;
        private string _style;

        [SetUp]
        public void SetUp()
        {
            _style = BasisSettingsDefaults.CjkGlyphStyle.RawValue;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            _m?.Dispose();
            _m = null;
            SetStyle(_style);
        }

        // The framework's "CJK glyph style" setting, for this run only (not saved).
        private static void SetStyle(string style)
        {
            BasisSettingsDefaults.CjkGlyphStyle.SetValueWithoutNotify(style);
            BasisTMPFontFallbacks.RefreshCjkPriority();
        }

        // Waits until the Traditional Chinese set is drawn with the font of that name.
        private IEnumerator TraditionalChineseFontIs(string name)
        {
            for (int i = 0; i < 600 && _m.Menu._view.FontSet(SetZhTw)?.Font.name != name; i++) yield return _m.Frames(1);
            Assert.AreEqual(name, _m.Menu._view.FontSet(SetZhTw)?.Font.name);
            yield return _m.Settle();
        }

        private static TMP_FontAsset FontOfCharacter(TextMeshPro text, char wanted)
        {
            for (int i = 0; i < text.textInfo.characterCount; i++)
            {
                if (text.textInfo.characterInfo[i].character == wanted) return text.textInfo.characterInfo[i].fontAsset;
            }
            Assert.Fail("the character was not drawn");
            return null;
        }

        [UnityTest]
        public IEnumerator TheCjkGlyphStyle_ChoosesTheHongKongOrTheTaiwanFont()
        {
            SetStyle(BasisTMPFontFallbacks.StyleTraditionalChinese);
            yield return Start();
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, Prop(), new Dictionary<string, string> { { "root", "Fonts" }, { "a", "A" } });
            shim.AddLocalization("zh-Hant", new Dictionary<string, string> { { "root", "繁體測試" } });
            yield return _m.Open(R);
            yield return _m.ClickLabel("Props", R);
            _m.Menu.Host.SetLanguageForTest("zh-Hant");
            string[] styles = { BasisTMPFontFallbacks.StyleTraditionalChinese, BasisTMPFontFallbacks.StyleHongKongChinese, BasisTMPFontFallbacks.StyleTraditionalChinese };
            string[] fonts = { "MenuFontDynResourceHanTW", "MenuFontDynResourceHanHK", "MenuFontDynResourceHanTW" };
            for (int i = 0; i < styles.Length; i++)
            {
                SetStyle(styles[i]);
                yield return TraditionalChineseFontIs(fonts[i]);
                TextMeshPro text = TextShowing("繁體測試");
                Assert.AreSame(_m.Menu._view.FontSet(SetZhTw).Font, text.font, styles[i]);
                Assert.AreSame(text.font.atlasTexture, text.fontSharedMaterial.mainTexture, "the material of that font");
                foreach (char c in "繁體測試") Assert.AreSame(text.font, FontOfCharacter(text, c), styles[i] + " " + c);
            }
        }

        [UnityTest]
        public IEnumerator InTheEnglishMenu_HanCharactersTakeHongKongForms_WithThatStyle()
        {
            SetStyle(BasisTMPFontFallbacks.StyleTraditionalChinese);
            yield return Start();
            _m.AddProp(Uuid, Prop(), new Dictionary<string, string> { { "root", "Cube 漢字" }, { "a", "A" } });
            yield return _m.Open(R);
            yield return _m.ClickLabel("Props", R);
            yield return _m.FontSetLoaded(SetJa);
            yield return _m.Frames(5);
            TextMeshPro text = TextShowing("漢字");
            Assert.AreSame(_m.Menu._view.FontSet(SetJa).Font, FontOfCharacter(text, '漢'), "the usual order: Japanese first");

            SetStyle(BasisTMPFontFallbacks.StyleHongKongChinese);   // while the text is shown
            yield return TraditionalChineseFontIs("MenuFontDynResourceHanHK");
            text = TextShowing("漢字");
            Assert.AreSame(PrefabEnglishFont(), text.font, "still the English font");
            Assert.AreSame(_m.Menu._view.FontSet(SetZhTw).Font, FontOfCharacter(text, '漢'));

            SetStyle(BasisTMPFontFallbacks.StyleTraditionalChinese);
            yield return _m.Settle();
            text = TextShowing("漢字");
            Assert.AreSame(_m.Menu._view.FontSet(SetJa).Font, FontOfCharacter(text, '漢'), "back to the usual order");
        }

        private IEnumerator Start()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return MenuHarness.Create(false, m => _m = m);
        }

        private static MenuHarness.TestRootMenu Prop()
        {
            MenuHarness.TestRootMenu root = new MenuHarness.TestRootMenu("fonts");
            root.Items.Add(new FreehandItem("a"));
            return root;
        }

        private TextMeshPro TextShowing(string text)
        {
            foreach (TextMeshPro t in _m.Menu.menuTextRoot.GetComponentsInChildren<TextMeshPro>(false))
            {
                if (t.text.Contains(text)) return t;
            }
            Assert.Fail("no text shows \"" + text + "\"\n" + _m.Describe(R));
            return null;
        }

        private static TMP_FontAsset PrefabEnglishFont()
        {
#if UNITY_EDITOR
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(FreehandBootstrap.PrefabGuid));
            return prefab.GetComponentInChildren<HVR.Freehand.Internal.FreehandMenu>(true).menuTextRoot.GetChild(0).GetComponent<TextMeshPro>().font;
#else
            return null;
#endif
        }

        [Test]
        public void ThePrefab_DoesNotBringTheLargeFonts()
        {
#if UNITY_EDITOR
            string prefab = UnityEditor.AssetDatabase.GUIDToAssetPath(FreehandBootstrap.PrefabGuid);
            foreach (string dependency in UnityEditor.AssetDatabase.GetDependencies(prefab, true))
            {
                StringAssert.DoesNotContain("ResourceHan", dependency);
            }
            Assert.AreEqual(1, PrefabEnglishFont().fallbackFontAssetTable.Count, "the English font falls back to the icons only: the others are added when loaded");
#else
            Assert.Ignore("editor only");
#endif
        }

        [UnityTest]
        public IEnumerator Japanese_LoadsItsFont_AndTheTextsUseIt()
        {
            yield return Start();
            BasisFreehandMenuShim shim = _m.AddProp(Uuid, Prop(), new Dictionary<string, string> { { "root", "Fonts" }, { "a", "A" } });
            shim.AddLocalization("ja", new Dictionary<string, string> { { "root", "テスト漢字" } });
            yield return _m.Open(R);
            yield return _m.ClickLabel("Props", R);
            _m.Menu.Host.SetLanguageForTest("ja");
            yield return _m.FontSetLoaded(SetJa);
            yield return _m.Settle();
            TextMeshPro text = TextShowing("テスト漢字");
            Assert.AreSame(_m.Menu._view.FontSet(SetJa).Font, text.font);
            Assert.AreSame(text.font.atlasTexture, text.fontSharedMaterial.mainTexture, "the material of that font");
            foreach (char c in "テスト漢字") Assert.IsTrue(text.font.HasCharacter(c, false, true), "no glyph for " + c);
        }

        [UnityTest]
        public IEnumerator AJapaneseTextInTheEnglishMenu_IsDrawnWithTheLoadedFallback()
        {
            yield return Start();
            Assert.IsNull(_m.Menu._view.FontSet(SetJa), "nothing asked for it yet");
            _m.AddProp(Uuid, Prop(), new Dictionary<string, string> { { "root", "Cube 漢字" }, { "a", "A" } });
            yield return _m.Open(R);
            yield return _m.ClickLabel("Props", R);
            yield return _m.FontSetLoaded(SetJa);
            TextMeshPro text = TextShowing("漢字");
            TMP_FontAsset english = text.font;
            Assert.AreSame(PrefabEnglishFont(), english, "still the English font");
            Assert.Contains(_m.Menu._view.FontSet(SetJa).Font, english.fallbackFontAssetTable);
            yield return _m.Frames(5);
            foreach (TMP_CharacterInfo c in text.textInfo.characterInfo)
            {
                if (c.character == '漢') { Assert.AreSame(_m.Menu._view.FontSet(SetJa).Font, c.fontAsset); yield break; }
            }
            Assert.Fail("the character was not drawn");
        }

        [UnityTest]
        public IEnumerator WhenTheMenuIsGone_ThePrefabsFontsAreAsTheyWere()
        {
            yield return Start();
            _m.Menu.Host.SetLanguageForTest("ko");
            yield return _m.FontSetLoaded(SetKo);
            Transform root = _m.Menu.menuTextRoot;
            TextMeshPro korean = root.GetChild(SetKo * 6 * FreehandNetSlots.Slots).GetComponent<TextMeshPro>();
            TMP_FontAsset english = PrefabEnglishFont();
            Assert.AreNotSame(english, korean.font);
            _m.Menu.OnDestroy();   // (the menu stops while the prefab's objects stay)
            Assert.AreSame(english, korean.font);
            Assert.AreEqual(1, english.fallbackFontAssetTable.Count);
        }
    }
}
