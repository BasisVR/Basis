using System;
using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.Drivers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using SettingsProvider = Basis.BasisUI.SettingsProvider;

namespace Basis.Tests.UI
{
    /// <summary>
    /// The Graphics page: nothing lost, nothing twice, closed headings that say how they are set. Values are put into the
    /// bindings directly, so nothing here is saved.
    /// </summary>
    [TestFixture]
    public class BasisGraphicsPageTests
    {
        /// <summary>What the page offers in every mode and on every device.</summary>
        private static readonly IBasisSettingsBinding[] Settings =
        {
            BasisSettingsDefaults.AnisotropicFiltering,
            BasisSettingsDefaults.Antialiasing,
            BasisSettingsDefaults.AvatarMeshLOD,
            BasisSettingsDefaults.AvatarRange,
            BasisSettingsDefaults.AvatarRangeIndicator,
            BasisSettingsDefaults.BloomIntensity,
            BasisSettingsDefaults.CameraClipFar,
            BasisSettingsDefaults.CameraClipNear,
            BasisSettingsDefaults.DlssModel,
            BasisSettingsDefaults.GlobalMeshLOD,
            BasisSettingsDefaults.JiggleBroadPhaseCellSize,
            BasisSettingsDefaults.JiggleColliderLodFarDistance,
            BasisSettingsDefaults.JiggleColliderLodMidDistance,
            BasisSettingsDefaults.JiggleColliderLodNearDistance,
            BasisSettingsDefaults.JiggleCollisionCullDistance,
            BasisSettingsDefaults.JiggleCullFrustumExpansion,
            BasisSettingsDefaults.JiggleCullNearKeepRadius,
            BasisSettingsDefaults.JiggleSimulationLodDistance,
            BasisSettingsDefaults.LocalHeadBlendShapes,
            BasisSettingsDefaults.MaxPerfAnimators,
            BasisSettingsDefaults.MaxPerfBasicMeshes,
            BasisSettingsDefaults.MaxPerfBones,
            BasisSettingsDefaults.MaxPerfBoundsSize,
            BasisSettingsDefaults.MaxPerfCilboxBehaviours,
            BasisSettingsDefaults.MaxPerfCloth,
            BasisSettingsDefaults.MaxPerfColliders,
            BasisSettingsDefaults.MaxPerfJiggleBones,
            BasisSettingsDefaults.MaxPerfLineRenderers,
            BasisSettingsDefaults.MaxPerfMaterialSlots,
            BasisSettingsDefaults.MaxPerfParticleSystems,
            BasisSettingsDefaults.MaxPerfSkinnedMeshes,
            BasisSettingsDefaults.MaxPerfTextureMemoryMB,
            BasisSettingsDefaults.MaxPerfTrailRenderers,
            BasisSettingsDefaults.MaxPerfTriangles,
            BasisSettingsDefaults.MaxVisibleAvatars,
            BasisSettingsDefaults.MemoryAllocation,
            BasisSettingsDefaults.MirrorDepthBits,
            BasisSettingsDefaults.MirrorDepthPrecisionGuard,
            BasisSettingsDefaults.MirrorDistanceRateTiers,
            BasisSettingsDefaults.MirrorLodBias,
            BasisSettingsDefaults.MirrorMsaaFloor,
            BasisSettingsDefaults.MirrorQuality,
            BasisSettingsDefaults.MirrorResolutionCap,
            BasisSettingsDefaults.MotionBlurClamp,
            BasisSettingsDefaults.MotionBlurIntensity,
            BasisSettingsDefaults.MotionBlurMode,
            BasisSettingsDefaults.MotionBlurQuality,
            BasisSettingsDefaults.OpaqueDownsampling,
            BasisSettingsDefaults.PerformanceModeLevel,
            BasisSettingsDefaults.PoseLOD,
            BasisSettingsDefaults.QualityLevel,
            BasisSettingsDefaults.RenderResolution,
            BasisSettingsDefaults.ShadowQuality,
            BasisSettingsDefaults.Sharpening,
            BasisSettingsDefaults.TextureDetail,
            BasisSettingsDefaults.UpscalerQuality,
            BasisSettingsDefaults.UpscalerSharpness,
            BasisSettingsDefaults.UseAvatarShadowLod,
            BasisSettingsDefaults.UseAvatarSkinLod,
            BasisSettingsDefaults.UseAvatarVisibilityCull,
            BasisSettingsDefaults.UseBloomOverride,
            BasisSettingsDefaults.UseCameraClipOverride,
            BasisSettingsDefaults.UseJiggleColliderDistanceLod,
            BasisSettingsDefaults.UseJiggleCollisionDistanceCull,
            BasisSettingsDefaults.UseJiggleCollisionFrustumCull,
            BasisSettingsDefaults.UseJiggleSimulationDistanceLod,
            BasisSettingsDefaults.UseMaxVisibleAvatars,
            BasisSettingsDefaults.UseMirrorQualityOverride,
            BasisSettingsDefaults.UseMotionBlurOverride,
            BasisSettingsDefaults.UsePerfLimitAnimators,
            BasisSettingsDefaults.UsePerfLimitBasicMeshes,
            BasisSettingsDefaults.UsePerfLimitBones,
            BasisSettingsDefaults.UsePerfLimitBoundsSize,
            BasisSettingsDefaults.UsePerfLimitCilboxBehaviours,
            BasisSettingsDefaults.UsePerfLimitCloth,
            BasisSettingsDefaults.UsePerfLimitColliders,
            BasisSettingsDefaults.UsePerfLimitJiggleBones,
            BasisSettingsDefaults.UsePerfLimitLineRenderers,
            BasisSettingsDefaults.UsePerfLimitMaterialSlots,
            BasisSettingsDefaults.UsePerfLimitParticleSystems,
            BasisSettingsDefaults.UsePerfLimitSkinnedMeshes,
            BasisSettingsDefaults.UsePerfLimitTextureMemory,
            BasisSettingsDefaults.UsePerfLimitTrailRenderers,
            BasisSettingsDefaults.UsePerfLimitTriangles,
        };

        private static readonly BasisSettingsBinding<string>[] Choices = { BasisSettingsDefaults.QualityLevel, BasisSettingsDefaults.ShadowQuality, BasisSettingsDefaults.MirrorResolutionCap };
        private static readonly BasisSettingsBinding<bool>[] Switches = { BasisSettingsDefaults.UseBloomOverride, BasisSettingsDefaults.UseMirrorQualityOverride, BasisSettingsDefaults.UsePerfLimitTriangles };

        private readonly List<GameObject> _roots = new List<GameObject>();
        private string[] _choices;
        private bool[] _switches;

        [SetUp]
        public void SetUp()
        {
            _choices = Array.ConvertAll(Choices, binding => binding.RawValue);
            _switches = Array.ConvertAll(Switches, binding => binding.RawValue);
        }

        [TearDown]
        public void TearDown()
        {
            SettingsProviderBottleneckHints.Release(null);
            foreach (GameObject root in _roots)
            {
                if (root)
                {
                    Object.DestroyImmediate(root);
                }
            }
            _roots.Clear();
            for (int Index = 0; Index < Choices.Length; Index++)
            {
                Choices[Index].RawValue = _choices[Index];
            }
            for (int Index = 0; Index < Switches.Length; Index++)
            {
                Switches[Index].RawValue = _switches[Index];
            }
            BasisFrameClock.Tick(0f);
            LogAssert.ignoreFailingMessages = false;
            BasisAddressablePrefabCache.ResetForTests(null);
        }

        [Test]
        public void EverySettingIsOnThePageOnce()
        {
            RectTransform content = Page();
            PanelSectionToggleHelpers.BuildAllRows(content);
            PanelComponent[] rows = content.GetComponentsInChildren<PanelComponent>(true);
            foreach (IBasisSettingsBinding binding in Settings)
            {
                Assert.That(Array.FindAll(rows, row => row.BoundSettingKey == binding.BindingKey).Length, Is.EqualTo(1), binding.BindingKey);
            }
        }

        [Test]
        public void EveryTextIsThere()
        {
            RectTransform content = Page();
            PanelSectionToggleHelpers.BuildAllRows(content);
            foreach (PanelComponent row in content.GetComponentsInChildren<PanelComponent>(true))
            {
                if (row.Descriptor == null)
                {
                    continue;
                }
                Assert.That(row.Descriptor.Title ?? "", Does.Not.StartWith("settings."), row.name);
                Assert.That(row.Descriptor.Description ?? "", Does.Not.StartWith("settings."), row.name);
                Assert.That(row.Descriptor.Tooltip ?? "", Does.Not.StartWith("settings."), row.name);
            }
        }

        [Test]
        public void AHeadingSaysHowItsGroupIsSet()
        {
            BasisSettingsDefaults.QualityLevel.RawValue = "High";
            BasisSettingsDefaults.UseMirrorQualityOverride.RawValue = false;
            BasisSettingsDefaults.MirrorResolutionCap.RawValue = BasisSettingsDefaults.MirrorAuto;
            RectTransform content = Page();

            PanelSectionToggle mirror = Section(content, "settings.graphics.mirrorQuality.title");
            Assert.That(mirror.StateText, Is.EqualTo(BasisLocalization.Get("camera.fog.world")));

            BasisSettingsDefaults.MirrorResolutionCap.RawValue = "1024";
            BasisSettingsDefaults.MirrorResolutionCap.OnChanged?.Invoke("1024");
            Assert.That(mirror.StateText, Is.EqualTo(BasisLocalization.Get("settings.graphics.state.atMost", "1024")));
            Assert.That(mirror.Descriptor.Title, Is.EqualTo(BasisLocalization.Get("settings.graphics.mirrorQuality.title")));
        }

        [Test]
        public void ARowHeldBackByTheQualityLevelSaysSo()
        {
            BasisSettingsDefaults.QualityLevel.RawValue = "Very Low";
            BasisSettingsDefaults.ShadowQuality.RawValue = "Ultra";
            RectTransform content = Page();
            PanelSectionToggleHelpers.BuildAllRows(content);
            PanelComponent shadows = Array.Find(content.GetComponentsInChildren<PanelComponent>(true), row => row.BoundSettingKey == BasisSettingsDefaults.ShadowQuality.BindingKey);

            Assert.That(shadows.Descriptor.Description, Does.Contain(BasisLocalization.Get("settings.graphics.held.off", BasisLocalization.Get("settings.graphics.quality.veryLow"))));
            Assert.That(Section(content, "settings.graphics.bloom.title").StateText, Is.EqualTo(BasisLocalization.Get("settings.graphics.state.offAt", BasisLocalization.Get("settings.graphics.quality.veryLow"))));
        }

        [TestCase("settings.graphics.quality.title", "settings.graphics.group.sharpness")]
        [TestCase("settings.graphics.overrides.title", "settings.graphics.group.light")]
        [TestCase("settings.perf.intro.title", "settings.graphics.group.limits")]
        public void ALinkToAnOldGroupFindsTheNewOne(string oldTitle, string newTitle)
        {
            RectTransform content = Page();
            Predicate<PanelComponent> match = BasisMenuLocation.Matcher("#" + oldTitle);
            PanelSectionToggle[] found = Array.FindAll(content.GetComponentsInChildren<PanelSectionToggle>(true), section => match(section));

            Assert.That(found.Length, Is.EqualTo(1));
            Assert.That(found[0], Is.SameAs(Section(content, newTitle)));
        }

        private static PanelSectionToggle Section(RectTransform content, string titleKey)
        {
            string title = BasisLocalization.Get(titleKey);
            return Array.Find(content.GetComponentsInChildren<PanelSectionToggle>(true), section => section.Descriptor.Title == title);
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
            SettingsProvider.BuildGraphicsPage(content);
            return content;
        }
    }
}
