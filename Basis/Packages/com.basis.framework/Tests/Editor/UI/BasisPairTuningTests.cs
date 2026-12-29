using System.Collections.Generic;
using Basis.BasisUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Basis.Tests.UI
{
    /// <summary>
    /// The "Feel" choice on the Tracker Settings page is read off the sliders. Values are put into the bindings
    /// directly, so nothing here is saved.
    /// </summary>
    [TestFixture]
    public class BasisPairTuningTests
    {
        private static readonly BasisSettingsBinding<float>[] Bindings =
        {
            BasisSettingsDefaults.PairingSurprisePenalty,
            BasisSettingsDefaults.PairingSurpriseClamp,
            BasisSettingsDefaults.PairingEmaFloor,
            BasisSettingsDefaults.PairingMaxCorrectionStrength,
            BasisSettingsDefaults.PairingSoftSnapHalfLife,
            BasisSettingsDefaults.PairingLockstepTolerance,
            BasisSettingsDefaults.PairingEmaAlpha,
            BasisSettingsDefaults.PairingDistanceEmaAlpha,
            BasisSettingsDefaults.PairingWeightSmoothing,
            BasisSettingsDefaults.PairingRotationHalfLife,
        };

        private static readonly float[] Standard = { 2f, 3f, 0.005f, 0.3f, 0.05f, 0.05f, 0.1f, 0.05f, 0.25f, 0f };

        private readonly List<GameObject> _roots = new List<GameObject>();
        private float[] _before;

        [SetUp]
        public void SetUp()
        {
            _before = new float[Bindings.Length];
            for (int Index = 0; Index < Bindings.Length; Index++)
            {
                _before[Index] = Bindings[Index].RawValue;
                Bindings[Index].RawValue = Standard[Index];
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int Index = 0; Index < Bindings.Length; Index++)
            {
                Bindings[Index].RawValue = _before[Index];
            }
            LogAssert.ignoreFailingMessages = false;
            BasisAddressablePrefabCache.ResetForTests(null);
            for (int Index = 0; Index < _roots.Count; Index++)
            {
                if (_roots[Index])
                {
                    Object.DestroyImmediate(_roots[Index]);
                }
            }
            _roots.Clear();
        }

        [Test]
        public void TheDefaultsAreBalanced()
        {
            Assert.That(SettingsProviderPairTuning.CurrentFeel(), Is.EqualTo(SettingsProviderPairTuning.Balanced));
        }

        [Test]
        public void TheValuesOfAChoiceAreRecognisedAsThatChoice()
        {
            BasisSettingsDefaults.PairingSurpriseClamp.RawValue = 2f;
            BasisSettingsDefaults.PairingRotationHalfLife.RawValue = 0.02f;
            Assert.That(SettingsProviderPairTuning.CurrentFeel(), Is.EqualTo(SettingsProviderPairTuning.Steady));

            BasisSettingsDefaults.PairingSurpriseClamp.RawValue = 3f;
            BasisSettingsDefaults.PairingRotationHalfLife.RawValue = 0f;
            BasisSettingsDefaults.PairingEmaFloor.RawValue = 0.015f;
            Assert.That(SettingsProviderPairTuning.CurrentFeel(), Is.EqualTo(SettingsProviderPairTuning.Responsive));
        }

        [Test]
        public void AnyOtherValueIsCustom()
        {
            for (int Index = 0; Index < Bindings.Length; Index++)
            {
                float standard = Bindings[Index].RawValue;
                Bindings[Index].RawValue = standard + 0.001f;
                Assert.That(SettingsProviderPairTuning.CurrentFeel(), Is.EqualTo(SettingsProviderPairTuning.Custom), Bindings[Index].BindingKey);
                Bindings[Index].RawValue = standard;
            }
        }

        [Test]
        public void ThePageOffersEverySliderOnceChangesNothingAndKeepsTheOldNamesFindable()
        {
            LogAssert.ignoreFailingMessages = true;
            BasisAddressablePrefabCache.ResetForTests(path => AssetDatabase.LoadAssetAtPath<GameObject>(path));
            BasisSettingsDefaults.PairingSurprisePenalty.RawValue = 4.5f;

            GameObject canvas = new GameObject("CanvasRoot", typeof(Canvas));
            _roots.Add(canvas);
            RectTransform host = (RectTransform)new GameObject("Host", typeof(RectTransform)).transform;
            host.SetParent(canvas.transform, false);
            host.sizeDelta = new Vector2(1200, 1000);
            RectTransform content = PanelTabPage.CreateVertical(host).Descriptor.ContentParent;
            SettingsProviderPairTuning.Build(content, content, _ => { });

            Assert.That(BasisSettingsDefaults.PairingSurprisePenalty.RawValue, Is.EqualTo(4.5f));
            PanelSlider[] sliders = content.GetComponentsInChildren<PanelSlider>(true);
            for (int Index = 0; Index < Bindings.Length; Index++)
            {
                string key = Bindings[Index].BindingKey;
                Assert.That(System.Array.FindAll(sliders, slider => slider.BoundSettingKey == key).Length, Is.EqualTo(1), key);
            }
            PanelSlider penalty = System.Array.Find(sliders, slider => slider.BoundSettingKey == BasisSettingsDefaults.PairingSurprisePenalty.BindingKey);
            Assert.That(BasisPanelSearch.Matches(penalty.Descriptor, BasisLocalization.Get("trackerLinking.tuning.surprisePenalty")), Is.True);
            Assert.That(content.GetComponentInChildren<PanelDropdown>(true).Value, Is.EqualTo(SettingsProviderPairTuning.Custom));
        }
    }
}
