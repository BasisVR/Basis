using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Framework.Tests
{
    /// <summary>The player's own menu colours: reading and writing them, telling them apart, and keeping the menu readable.</summary>
    public class BasisUiColorRulesTests
    {
        /// <summary>The palette the menu comes with, as StylePalette.asset has it.</summary>
        private static BasisMenuInk Standard => new BasisMenuInk
        {
            Text = new Color(0.98f, 0.984f, 0.992f), SecondText = new Color(0.8745f, 0.8863f, 0.8863f), Icons = new Color(0.98f, 1f, 1f), Tint = Color.white,
            Dark = new Color(0.02f, 0.02f, 0.04f), Cards = new Color(0.4275f, 0.4118f, 0.5725f, 0.2f), Accent = new Color(0.4741f, 0.4917f, 0.8239f),
            Buttons = new Color(0.4257f, 0.4121f, 0.5723f), Fields = new Color(0.2343f, 0.2195f, 0.3899f),
        };

        private static Color Ground
        {
            get
            {
                Color ground = Color.Lerp(Standard.Dark, Standard.Fields, UiLook.PanelShade);
                ground.a = 1f;
                return ground;
            }
        }

        [TestCase("#7A3FE0", "7A3FE0FF")]
        [TestCase("7a3fe080", "7A3FE080")]
        [TestCase(" fff ", "FFFFFFFF")]
        [TestCase("#1234", "11223344")]
        public void ATypedColourIsReadAndWritten(string typed, string saved)
        {
            Assert.IsTrue(UiColorMath.TryParse(typed, out Color color));
            Assert.AreEqual(saved, UiColorMath.Write(color));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("#")]
        [TestCase("12345")]
        [TestCase("GGGGGG")]
        [TestCase("red")]
        [TestCase("7A3FE0FF0")]
        public void WhatIsNoColourIsRefused(string typed) => Assert.IsFalse(UiColorMath.TryParse(typed, out _));

        [Test]
        public void EverySavedByteComesBackAsItWas()
        {
            for (int value = 0; value < 256; value++)
            {
                string saved = value.ToString("X2") + "00FF" + (255 - value).ToString("X2");
                Assert.IsTrue(UiColorMath.TryParse(saved, out Color color));
                Assert.AreEqual(saved, UiColorMath.Write(color));
            }
        }

        [Test]
        public void OpacityIsOnlyShownWhenThereIsSome()
        {
            Assert.AreEqual("FF0000", UiColorMath.Show(Color.red));
            Assert.AreEqual("FF000080", UiColorMath.Show(new Color(1f, 0f, 0f, 0.5f)));
        }

        [Test]
        public void GreyKeepsTheHueItCameFrom()
        {
            UiHsvColor held = new UiHsvColor(Color.HSVToRGB(0.6f, 0.8f, 0.9f));
            held.Set(Color.gray);
            Assert.AreEqual(0.6f, held.Hue, 0.01f);
            Assert.AreEqual(0f, held.Saturation, 0.01f);
            held.Set(Color.black);
            Assert.AreEqual(0.6f, held.Hue, 0.01f);
            Assert.AreEqual(0f, held.Value);
        }

        [Test]
        public void DraggingToBlackAndBackLosesNothing()
        {
            UiHsvColor held = new UiHsvColor(Color.HSVToRGB(0.3f, 0.7f, 1f)) { Value = 0f };
            held.Set(held.Color);
            held.Value = 1f;
            Assert.IsTrue(UiColorMath.Same(Color.HSVToRGB(0.3f, 0.7f, 1f), held.Color));
        }

        [Test]
        public void ContrastOfBlackAndWhite()
        {
            Assert.AreEqual(21f, UiColorMath.Contrast(Color.black, Color.white), 0.01f);
            Assert.AreEqual(1f, UiColorMath.Contrast(Color.red, Color.red), 0.001f);
        }

        [Test]
        public void ReadableReachesWhatWasAskedForAndKeepsOpacity([Values(0f, 0.2f, 0.5f, 0.8f, 1f)] float shade, [Values(0f, 0.3f, 0.6f, 1f)] float behind, [Values(1.6f, 3f, 4.5f)] float wanted)
        {
            Color color = new Color(shade, shade * 0.5f, 1f - shade, 0.4f), against = new Color(behind, behind, behind);
            Color result = UiColorMath.Readable(color, against, wanted);
            Assert.GreaterOrEqual(UiColorMath.Contrast(result, against), wanted - 0.02f);
            Assert.AreEqual(0.4f, result.a);
            if (UiColorMath.Contrast(color, against) >= wanted)
            {
                Assert.AreEqual(color, result);
            }
        }

        [Test]
        public void TheMenusOwnColoursAreLeftAlone()
        {
            BasisMenuInk kept = BasisUiColorRules.KeepReadable(Standard, Ground);
            Assert.AreEqual(Standard, kept);
        }

        [Test]
        public void NoSetIsTouchedAndEveryTextInOneIsEasyToRead()
        {
            foreach (BasisUiColorSet set in BasisUiColorSet.All().Where(set => set.Id != BasisUiColorSet.Default))
            {
                BasisMenuInk ink = With(set);
                Assert.AreEqual(ink, BasisUiColorRules.KeepReadable(ink, Ground), set.Id);
                Color ground = BasisUiColorRules.Ground(ink, Ground);
                foreach (Color text in new[] { ink.Text, ink.SecondText })
                {
                    foreach (Color under in new[] { ground, UiColorMath.Over(ink.Cards, ground), ink.Dark, ink.Fields, ink.Buttons, ink.Accent })
                    {
                        Assert.GreaterOrEqual(UiColorMath.Contrast(text, under), text == ink.Text ? 4.5f : 3f, set.Id + " " + UiColorMath.Write(under));
                    }
                }
            }
        }

        [Test]
        public void ColoursOfASetAreValidAndOnlyCardsAndEdgeCanBeSeenThrough()
        {
            foreach (BasisUiColorSet set in BasisUiColorSet.All())
            {
                foreach (string key in set.Keys)
                {
                    Assert.IsTrue(UiColorMath.TryParse(set.ColorFor(key), out Color color), set.Id + " " + key);
                    Assert.IsTrue(color.a == 1f || key == "ui_palette_bg3" || key == "ui_palette_edge", set.Id + " " + key);
                }
            }
            Assert.IsEmpty(BasisUiColorSet.All()[0].Keys, "the first set is the menu as it comes");
        }

        [Test]
        public void EverythingInOneColourCanStillBeRead([Values(0f, 0.3f, 0.7f, 1f)] float shade)
        {
            Color all = new Color(shade, shade, shade);
            BasisMenuInk kept = BasisUiColorRules.KeepReadable(new BasisMenuInk
            {
                Text = all, SecondText = all, Icons = all, Tint = all, Dark = all, Cards = all, Accent = all, Buttons = all, Fields = all,
            }, Ground);
            Color ground = BasisUiColorRules.Ground(kept, Ground);
            foreach (Color under in new[] { ground, UiColorMath.Over(kept.Cards, ground), kept.Dark, kept.Fields, kept.Buttons, kept.Accent })
            {
                Assert.GreaterOrEqual(UiColorMath.Contrast(kept.Text, under), BasisUiColorRules.Floor - 0.02f, UiColorMath.Write(under));
            }
        }

        [Test]
        public void AColourAsBadAsTheOneItCameWithIsNoReasonToWarn()
        {
            Color dim = new Color(0.3f, 0.3f, 0.3f);
            Assert.IsFalse(BasisUiColorRules.IsPoor(dim, dim, Color.black));
            Assert.IsTrue(BasisUiColorRules.IsPoor(new Color(0.1f, 0.1f, 0.1f), Color.white, Color.black));
            Assert.IsFalse(BasisUiColorRules.IsPoor(Color.white, Color.white, Color.black));
        }

        [Test]
        public void RecentColoursAreNewestFirstWithoutRepeatsAndLimited()
        {
            string recent = string.Empty;
            for (int Index = 0; Index < 12; Index++)
            {
                recent = BasisUiColorRules.AddRecent(recent, new Color(Index / 20f, 0f, 0f));
            }
            recent = BasisUiColorRules.AddRecent(recent, new Color(10 / 20f, 0f, 0f));
            List<Color> colors = BasisUiColorRules.ReadRecent(recent);
            Assert.AreEqual(BasisUiColorRules.RecentCount, colors.Count);
            Assert.IsTrue(UiColorMath.Same(new Color(0.5f, 0f, 0f), colors[0]));
            Assert.IsTrue(UiColorMath.Same(new Color(0.55f, 0f, 0f), colors[1]));
            Assert.AreEqual(colors.Count, colors.Select(UiColorMath.Write).Distinct().Count());
            Assert.AreEqual(1, BasisUiColorRules.ReadRecent("rubbish,,00FF00").Count);
        }

        [Test]
        public void ASharedColourIsBroughtIntoForm()
        {
            Assert.IsTrue(BasisUiColorRules.TryConform("#ff000080", false, out string saved));
            Assert.AreEqual("FF0000FF", saved);
            Assert.IsTrue(BasisUiColorRules.TryConform("ff000080", true, out saved));
            Assert.AreEqual("FF000080", saved);
            Assert.IsTrue(BasisUiColorRules.TryConform(string.Empty, true, out saved));
            Assert.AreEqual(string.Empty, saved);
            Assert.IsFalse(BasisUiColorRules.TryConform("nothing", true, out _));
        }

        [Test]
        public void NothingSavedIsNotTheSameAsAColour()
        {
            Assert.IsTrue(BasisUiColorRules.SameSaved("", null));
            Assert.IsTrue(BasisUiColorRules.SameSaved("ff0000", "FF0000FF"));
            Assert.IsFalse(BasisUiColorRules.SameSaved("", "FF0000FF"));
        }

        /// <summary>A graphic with the material it comes with lies behind the menu's background, where nobody finds it.</summary>
        [Test]
        public void EveryPictureOfThePickerIsMadeWithTheMenusMaterial()
        {
            int made = 0;
            foreach (string path in Directory.GetFiles("Packages/com.basis.framework/BasisUI/Colors", "*.cs"))
            {
                string code = File.ReadAllText(path);
                StringAssert.DoesNotMatch(@"AddComponent<\w*Image>|typeof\(\w*Image\)", code, path);
                made += Regex.Matches(code, @"\bAdd<\w*Image>\(").Count;
            }
            Assert.GreaterOrEqual(made, 6);
        }

        private static BasisMenuInk With(BasisUiColorSet set)
        {
            BasisMenuInk ink = Standard;
            Put(set, "ui_palette_font1", ref ink.Text);
            Put(set, "ui_palette_font2", ref ink.SecondText);
            Put(set, "ui_palette_white", ref ink.Icons);
            Put(set, "ui_palette_bg1", ref ink.Tint);
            Put(set, "ui_palette_black", ref ink.Dark);
            Put(set, "ui_palette_bg3", ref ink.Cards);
            Put(set, "ui_palette_accent", ref ink.Accent);
            Put(set, "ui_palette_button", ref ink.Buttons);
            Put(set, "ui_palette_inputfield", ref ink.Fields);
            return ink;
        }

        private static void Put(BasisUiColorSet set, string key, ref Color color)
        {
            if (UiColorMath.TryParse(set.ColorFor(key), out Color own))
            {
                color = own;
            }
        }
    }
}
