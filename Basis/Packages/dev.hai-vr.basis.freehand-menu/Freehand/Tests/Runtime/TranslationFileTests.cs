// The menu's texts (Freehand/Localization/Languages/<code>.json), which the Basis Framework registers and resolves (BasisLocalization): the files carry the menu's keys, and the menu reads them in the framework's language.
using Basis.BasisUI;
using HVR.Freehand.Internal;
using NUnit.Framework;
using static HVR.Freehand.Internal.FreehandTranslations;

namespace HVR.Freehand.Tests
{
    public class TranslationFileTests
    {
        [TearDown]
        public void BackToEnglish()
        {
            BasisLocalization.LoadLanguage("en");
        }

        [Test]
        public void EnglishHasEveryKey()
        {
            BasisLocalization.LoadLanguage("en");
            for (int k = 0; k < Keys.Length; k++) Assert.IsTrue(BasisLocalization.TryGet(Keys[k].Name, out _), "the localization files lack " + Keys[k].Name);
            foreach (string name in FreehandBasisSettingsTab.TextNames)
            {
                string key = FreehandBasisSettingsTab.TextKey(name);
                Assert.IsTrue(BasisLocalization.TryGet(key, out _), "the localization files lack " + key);
            }
        }

        [Test]
        public void EveryLanguageOfTheFramework_HasAnIndexAndAFontSet()
        {
            var available = BasisLocalization.Available;
            Assert.AreEqual("en", available[0].Code, "English is at the top of the list");
            for (int i = 0; i < available.Count; i++)
            {
                int lang = LangOfCode(available[i].Code);
                Assert.IsTrue(lang != LangEn || available[i].Code == "en", "no language index for the framework's language " + available[i].Code);
                Assert.IsTrue(LangSet(lang) >= 0 && LangSet(lang) < Sets);
            }
        }

        [Test]
        public void TextsAreReadInTheFrameworksLanguage()
        {
            FreehandTranslations tx = new FreehandTranslations();
            BasisLocalization.LoadLanguage("en");
            tx.Sync();
            StringAssert.EndsWith("Options", tx.T(T_Options));
            BasisLocalization.LoadLanguage("ja");
            Assert.IsTrue(tx.Sync());
            Assert.AreEqual(LangJa, tx.Lang);
            StringAssert.EndsWith("戻る", tx.T(T_Back));
            BasisLocalization.LoadLanguage("fr");
            tx.Sync();
            StringAssert.EndsWith("Retour", tx.T(T_Back));
            Assert.AreEqual(tx.T(T_Props) + SubIcon, tx.T(T_PropsSub));
        }

        [Test]
        public void Labels_HaveNoIcons_OnlyWhatTheMenuDrawsHas()
        {
            FreehandTranslations tx = new FreehandTranslations();
            BasisLocalization.LoadLanguage("en");
            tx.Sync();
            Assert.AreEqual("Options", tx.Label(T_Options));
            Assert.AreEqual(IconOptions + "Options", tx.T(T_Options));
            Assert.AreEqual("Options", tx.Label(T_OptionsSub));
            Assert.AreEqual(IconOptions + "Options" + SubIcon, tx.T(T_OptionsSub));
            for (int k = 0; k < TKeys; k++)
                foreach (char c in tx.Label(k) ?? "") Assert.IsFalse(c >= '\ue000' && c <= '\uf8ff', "an icon in the label of key " + k);
        }

        [Test]
        public void FontSets_FollowTheLanguage()
        {
            Assert.AreEqual(SetLatin, LangSet(LangFr));
            Assert.AreEqual(SetLatin, LangSet(LangPt));
            Assert.AreEqual(SetZhTw, LangSet(LangOfCode("zh-Hant")));
            Assert.AreEqual(SetZhTw, LangSet(LangZhHk), "Hong Kong shares the Traditional Chinese set: its font follows the CJK glyph style");
            Assert.AreEqual(SetCyrillic, LangSet(LangOfCode("ru")));
            Assert.AreEqual(SetArabic, LangSet(LangOfCode("ur")));
        }
    }
}
