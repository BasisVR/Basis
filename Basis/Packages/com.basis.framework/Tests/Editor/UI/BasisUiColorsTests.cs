using System;
using System.Collections.Generic;
using System.Linq;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Basis.Tests.UI
{
    /// <summary>The list of colours the player can choose, and that nothing looks different until one is chosen.</summary>
    public class BasisUiColorsTests
    {
        [TearDown]
        public void TearDown()
        {
            foreach (UiColorSlot slot in Enum.GetValues(typeof(UiColorSlot)))
            {
                UiColors.Clear(slot);
            }
        }

        [Test]
        public void EveryColourHasASettingOfItsOwn()
        {
            HashSet<string> keys = new HashSet<string>();
            foreach (BasisUiColor color in BasisUiColors.All)
            {
                Assert.IsTrue(keys.Add(color.Binding.BindingKey), color.Binding.BindingKey);
            }
        }

        [Test]
        public void EveryPlaceTheMenuTakesAColourFromIsInTheList()
        {
            foreach (UiColorSlot slot in Enum.GetValues(typeof(UiColorSlot)))
            {
                Assert.AreEqual(1, BasisUiColors.All.Count(color => color.Slot == slot), slot.ToString());
            }
            foreach (UiPaletteStyle style in Enum.GetValues(typeof(UiPaletteStyle)))
            {
                Assert.AreEqual(1, BasisUiColors.All.Count(color => color.Style == style), style.ToString());
            }
        }

        [Test]
        public void SetsOnlyNameColoursThatExist()
        {
            foreach (BasisUiColorSet set in BasisUiColors.Sets)
            {
                foreach (string key in set.Keys)
                {
                    Assert.IsTrue(BasisUiColors.All.Any(color => color.Binding.BindingKey == key), set.Id + " " + key);
                }
            }
        }

        [Test]
        public void EveryTitleIsATextOfTheMenu()
        {
            foreach (BasisUiColor color in BasisUiColors.All)
            {
                Assert.IsTrue(BasisLocalization.TryGet(color.TitleKey, out _), color.TitleKey);
                Assert.IsTrue(color.OldTitleKey == null || BasisLocalization.TryGet(color.OldTitleKey, out _), color.OldTitleKey);
            }
            foreach (BasisUiColorSet set in BasisUiColors.Sets)
            {
                Assert.IsTrue(BasisLocalization.TryGet(set.TextKey, out _), set.TextKey);
            }
        }

        [Test]
        public void UntilOneIsChosenEveryPartKeepsTheColourItBrings()
        {
            Color own = new Color(0.12f, 0.34f, 0.56f, 0.78f);
            foreach (UiColorSlot slot in Enum.GetValues(typeof(UiColorSlot)))
            {
                Assert.AreEqual(own, UiColors.Or(slot, own));
                Assert.AreEqual(own, BasisVoiceColors.Resting(slot, own));
                Assert.AreEqual(own, BasisVoiceColors.Talking(slot, own));
            }
            foreach (UiPaletteStyle style in Enum.GetValues(typeof(UiPaletteStyle)))
            {
                if (!UiColors.IsChosen(style))
                {
                    Assert.AreEqual(own, UiColors.Or(style, own));
                }
            }
            Assert.AreEqual(new Color(0.35f, 0.55f, 0.85f, 1f), UiLook.FillStart);
            Assert.AreEqual(new Color(0.25f, 0.8f, 0.5f, 1f), UiLook.FillEnd);
        }

        [Test]
        public void AChosenOneIsUsedAndLetGoAgain()
        {
            UiColors.Choose(UiColorSlot.SliderEnd, Color.magenta);
            Assert.AreEqual(Color.magenta, UiLook.FillEnd);
            UiColors.Clear(UiColorSlot.SliderEnd);
            Assert.AreEqual(UiLook.StandardFillEnd, UiLook.FillEnd);
        }

        [Test]
        public void ThePartsOfThePickerAreDrawnWithTheMenuAndNotBehindIt()
        {
            Material menu = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.basis.sdk/Materials/BasisUI_main.mat");
            GameObject root = new GameObject("Picker Parts", typeof(RectTransform));
            try
            {
                BasisColorSwatch.Create(root.transform, "Swatch");
                BasisColorField field = BasisColorPickerWindow.CreateField(root.transform, "Field", new Rect(0f, 0f, 10f, 10f), false);
                BasisColorPickerWindow.CreateMark(field, new Vector2(4f, 4f));
                Graphic[] graphics = root.GetComponentsInChildren<Graphic>(true);
                Assert.AreEqual(6, graphics.Length);
                foreach (Graphic graphic in graphics)
                {
                    Assert.GreaterOrEqual(graphic.material.renderQueue, menu.renderQueue, graphic.name);
                    Assert.AreEqual(menu.shader, graphic.material.shader, graphic.name);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void TheClassicSwitchIsShownInThePickerAsItsPrefabHasIt()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PanelToggle.Styles.Entry);
            PanelToggle toggle = prefab.GetComponent<PanelToggle>();
            Assert.IsTrue(UiColorMath.Same(toggle.OnColor, BasisUiColors.ClassicSwitchOn));
            Assert.IsTrue(UiColorMath.Same(toggle.OffColor, BasisUiColors.ClassicSwitchOff));
        }
    }
}
