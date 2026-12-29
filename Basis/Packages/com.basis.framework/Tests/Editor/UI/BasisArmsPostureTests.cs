using System;
using System.Collections.Generic;
using Basis.BasisUI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Basis.Tests.UI
{
    /// <summary>
    /// The choices in Arms &amp; Legs and Posture are read off the settings behind them. Values are put into the bindings
    /// directly, so nothing here is saved.
    /// </summary>
    [TestFixture]
    public class BasisArmsPostureTests
    {
        private static readonly BasisSettingsBinding<float>[] Amounts =
        {
            BasisSettingsDefaults.FBIKShoulderElevation,
            BasisSettingsDefaults.FBIKShoulderProtraction,
            BasisSettingsDefaults.FBIKShoulderTrackerBlend,
            BasisSettingsDefaults.FBIKArmSwivelMaxRate,
            BasisSettingsDefaults.FBIKElbowReachSoftness,
            BasisSettingsDefaults.FBIKKneeReachSoftness,
            BasisSettingsDefaults.FBIKMoveBodyBackWhenCrouching,
            BasisSettingsDefaults.DesktopHeadSwingStrength,
            BasisSettingsDefaults.VSpineTorsoYawSoftZoneDeg,
            BasisSettingsDefaults.VSpineTorsoYawDeadzoneDeg,
            BasisSettingsDefaults.VSpineTorsoYawSoftFollowSpeed,
            BasisSettingsDefaults.VSpineTorsoYawBlendSpeed,
        };

        private static readonly BasisSettingsBinding<bool>[] Switches =
        {
            BasisSettingsDefaults.FBIKShoulderSolveEnabled,
            BasisSettingsDefaults.FBIKElbowHintRotationOnly,
            BasisSettingsDefaults.DesktopHeadSwingEnabled,
        };

        private static readonly float[] ShippedAmounts = { 1f, 1f, 0.25f, 720f, 0.2f, 0.1f, 1f, 1f, 35f, 50f, 3f, 8f };
        private static readonly bool[] ShippedSwitches = { true, false, true };

        private readonly List<GameObject> _roots = new List<GameObject>();
        private float[] _amounts;
        private bool[] _switches;

        [SetUp]
        public void SetUp()
        {
            _amounts = Array.ConvertAll(Amounts, binding => binding.RawValue);
            _switches = Array.ConvertAll(Switches, binding => binding.RawValue);
            for (int Index = 0; Index < Amounts.Length; Index++)
            {
                Amounts[Index].RawValue = ShippedAmounts[Index];
            }
            for (int Index = 0; Index < Switches.Length; Index++)
            {
                Switches[Index].RawValue = ShippedSwitches[Index];
            }
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject root in _roots)
            {
                if (root)
                {
                    Object.DestroyImmediate(root);
                }
            }
            _roots.Clear();
            for (int Index = 0; Index < Amounts.Length; Index++)
            {
                Amounts[Index].RawValue = _amounts[Index];
            }
            for (int Index = 0; Index < Switches.Length; Index++)
            {
                Switches[Index].RawValue = _switches[Index];
            }
            LogAssert.ignoreFailingMessages = false;
            BasisAddressablePrefabCache.ResetForTests(null);
        }

        [Test]
        public void TheShippedValuesAreNaturalAndNormal()
        {
            Assert.That(SettingsProviderArmsPosture.CurrentShoulders(), Is.EqualTo(SettingsProviderArmsPosture.Natural));
            Assert.That(SettingsProviderArmsPosture.CurrentTurn(), Is.EqualTo(SettingsProviderArmsPosture.Normal));
        }

        [Test]
        public void TheShoulderChoiceIsReadOffTheValues()
        {
            Amounts[0].RawValue = Amounts[1].RawValue = SettingsProviderArmsPosture.SlightShoulders;
            Assert.That(SettingsProviderArmsPosture.CurrentShoulders(), Is.EqualTo(SettingsProviderArmsPosture.Slight));

            Amounts[1].RawValue = 0.7f;
            Assert.That(SettingsProviderArmsPosture.CurrentShoulders(), Is.EqualTo(SettingsProviderArmsPosture.Custom));

            Switches[0].RawValue = false;
            Assert.That(SettingsProviderArmsPosture.CurrentShoulders(), Is.EqualTo(SettingsProviderArmsPosture.Off));
        }

        [Test]
        public void TheTurnChoiceIsReadOffTheValues()
        {
            BasisSettingsDefaults.VSpineTorsoYawSoftZoneDeg.RawValue = SettingsProviderArmsPosture.EarlyStart;
            BasisSettingsDefaults.VSpineTorsoYawDeadzoneDeg.RawValue = SettingsProviderArmsPosture.EarlyLimit;
            Assert.That(SettingsProviderArmsPosture.CurrentTurn(), Is.EqualTo(SettingsProviderArmsPosture.Early));

            BasisSettingsDefaults.VSpineTorsoYawSoftZoneDeg.RawValue = SettingsProviderArmsPosture.LateStart;
            BasisSettingsDefaults.VSpineTorsoYawDeadzoneDeg.RawValue = SettingsProviderArmsPosture.LateLimit;
            Assert.That(SettingsProviderArmsPosture.CurrentTurn(), Is.EqualTo(SettingsProviderArmsPosture.Late));

            BasisSettingsDefaults.VSpineTorsoYawSoftFollowSpeed.RawValue = 4f;
            Assert.That(SettingsProviderArmsPosture.CurrentTurn(), Is.EqualTo(SettingsProviderArmsPosture.Custom));
        }

        [Test]
        public void EverySettingIsOnThePageOnceAndBuildingItChangesNone()
        {
            Amounts[1].RawValue = 0.7f;
            Switches[2].RawValue = false;
            float[] amounts = Array.ConvertAll(Amounts, binding => binding.RawValue);
            RectTransform content = Page();

            Assert.That(Array.ConvertAll(Amounts, binding => binding.RawValue), Is.EqualTo(amounts));
            PanelComponent[] rows = content.GetComponentsInChildren<PanelComponent>(true);
            foreach (BasisSettingsBinding<float> binding in Amounts)
            {
                Assert.That(Array.FindAll(rows, row => row.BoundSettingKey == binding.BindingKey).Length, Is.EqualTo(1), binding.BindingKey);
            }
            foreach (BasisSettingsBinding<bool> binding in Switches)
            {
                PanelComponent[] found = Array.FindAll(rows, row => row.BoundSettingKey == binding.BindingKey);
                Assert.That(found.Length, Is.EqualTo(1), binding.BindingKey);
                Assert.That(found[0].gameObject.activeSelf, Is.False, binding.BindingKey);
                Assert.That(found[0].Descriptor.SearchStandIn, Is.Not.Null, binding.BindingKey);
            }
        }

        [Test]
        public void ASwitchedOffHeadSwingStandsAtZeroAndKeepsItsStrength()
        {
            Switches[2].RawValue = false;
            BasisSettingsDefaults.DesktopHeadSwingStrength.RawValue = 1.5f;
            PanelSlider lean = (PanelSlider)Row(Page(), BasisSettingsDefaults.DesktopHeadSwingStrength.BindingKey);

            Assert.That(lean.Value, Is.EqualTo(0f));
            Assert.That(BasisSettingsDefaults.DesktopHeadSwingStrength.RawValue, Is.EqualTo(1.5f));
        }

        [Test]
        public void RowsForAMissingTrackerAreHiddenAndNotFound()
        {
            RectTransform content = Page();
            PanelComponent fade = Row(content, BasisSettingsDefaults.FBIKShoulderTrackerBlend.BindingKey), elbow = Row(content, BasisSettingsDefaults.FBIKElbowHintRotationOnly.BindingKey);

            Assert.That(fade.gameObject.activeSelf, Is.False);
            Assert.That(elbow.Descriptor.SearchStandIn.gameObject.activeSelf, Is.False);
            Assert.That(BasisPanelSearch.BuildHaystack(fade.Descriptor), Is.Null);
            Assert.That(BasisPanelSearch.BuildHaystack(elbow.Descriptor), Is.Null);
            Assert.That(BasisPanelSearch.BuildHaystack(elbow.Descriptor.SearchStandIn), Is.Null);
        }

        private static PanelComponent Row(RectTransform content, string key)
        {
            return Array.Find(content.GetComponentsInChildren<PanelComponent>(true), row => row.BoundSettingKey == key);
        }

        private RectTransform Page()
        {
            LogAssert.ignoreFailingMessages = true;
            BasisAddressablePrefabCache.ResetForTests(path => AssetDatabase.LoadAssetAtPath<GameObject>(path));
            GameObject canvas = new GameObject("CanvasRoot", typeof(Canvas));
            _roots.Add(canvas);
            RectTransform host = (RectTransform)new GameObject("Host", typeof(RectTransform)).transform;
            host.SetParent(canvas.transform, false);
            host.sizeDelta = new Vector2(1200, 1000);
            RectTransform content = PanelTabPage.CreateVertical(host).Descriptor.ContentParent;
            SettingsProviderArmsPosture.BuildArms(content, content);
            SettingsProviderArmsPosture.BuildPosture(content, content);
            return content;
        }
    }
}
