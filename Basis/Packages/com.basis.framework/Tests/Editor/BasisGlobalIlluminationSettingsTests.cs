// Global illumination is optional: the define comes from the com.basis.globalillumination package
// being present (asmdef versionDefines), and the effect is not viable on mobile GPUs, so the whole
// integration compiles out on Android.
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
using System;
using System.Globalization;
using Basis.BasisUI;
using Basis.Scripts.Drivers;
using Basis.Scripts.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Basis.Tests.Graphics
{
    public class BasisGlobalIlluminationSettingsTests
    {
        private GameObject host;
        private Func<UnityEngine.Camera, bool> previousFilter;
        private Func<UnityEngine.Camera, bool> previousReflectionFilter;
        private UnityEngine.Camera previousCameraInstance;
        private BasisGlobalIlluminationSettings previousSettings;

        [SetUp]
        public void SetUp()
        {
            previousFilter = BasisGlobalIlluminationFeature.CameraFilter;
            previousReflectionFilter = BasisReflectionFeature.CameraFilter;
            previousCameraInstance = BasisLocalCameraDriver.CameraInstance;
            previousSettings = BasisGlobalIlluminationSettings.Current.Clone();
        }

        [TearDown]
        public void TearDown()
        {
            BasisGlobalIlluminationFeature.CameraFilter = previousFilter;
            BasisReflectionFeature.CameraFilter = previousReflectionFilter;
            BasisLocalCameraDriver.CameraInstance = previousCameraInstance;
            BasisGlobalIlluminationSettings.Current.CopyFrom(previousSettings);
            if (host != null)
            {
                if (host.TryGetComponent(out SMModuleGlobalIlluminationURP module))
                {
                    module.RestoreAuthoredFeatureValues();
                }
                UnityEngine.Object.DestroyImmediate(host);
                host = null;
            }
        }

        private SMModuleGlobalIlluminationURP NewModule()
        {
            host = new GameObject("gi-settings-module");
            return host.AddComponent<SMModuleGlobalIlluminationURP>();
        }

        private static BasisGlobalIlluminationSettings NewVolume()
        {
            return new BasisGlobalIlluminationSettings();
        }

        private static string Invariant(float value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        // ----- defaults -----

        [Test]
        public void GlobalIlluminationIsOffByDefault()
        {
            Assert.IsFalse(BasisSettingsDefaults.UseGlobalIllumination.DefaultValue.GetDefault());
            Assert.AreEqual("Medium", BasisSettingsDefaults.GlobalIlluminationQuality.DefaultValue.GetDefault());
            Assert.AreEqual("Half", BasisSettingsDefaults.GlobalIlluminationResolution.DefaultValue.GetDefault());
            Assert.AreEqual("Reflection Probe", BasisSettingsDefaults.GlobalIlluminationFallback.DefaultValue.GetDefault());
            Assert.AreEqual(1f, BasisSettingsDefaults.GlobalIlluminationIntensity.DefaultValue.GetDefault());
        }

        [Test]
        public void NoSliderUsesZeroAsItsDefaultOrItsMinimum()
        {
            // A slider whose bottom is 0 makes "off" a magic value on a continuous control; Basis uses a
            // toggle plus a slider for that instead.
            AssertSliderRange(BasisSettingsDefaults.GI_INTENSITY_MIN, BasisSettingsDefaults.GI_INTENSITY_MAX, BasisSettingsDefaults.GlobalIlluminationIntensity.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_SATURATION_MIN, BasisSettingsDefaults.GI_SATURATION_MAX, BasisSettingsDefaults.GlobalIlluminationSaturation.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_OBSCURANCE_MIN, BasisSettingsDefaults.GI_OBSCURANCE_MAX, BasisSettingsDefaults.GlobalIlluminationObscurance.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_RAY_LENGTH_MIN, BasisSettingsDefaults.GI_RAY_LENGTH_MAX, BasisSettingsDefaults.GlobalIlluminationRayLength.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MIN, BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MAX, BasisSettingsDefaults.GlobalIlluminationTemporalResponse.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_EMITTER_INTENSITY_MIN, BasisSettingsDefaults.GI_EMITTER_INTENSITY_MAX, BasisSettingsDefaults.GlobalIlluminationEmitterIntensity.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MIN, BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MAX, BasisSettingsDefaults.GlobalIlluminationLightmappedReceive.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MIN, BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MAX, BasisSettingsDefaults.GlobalIlluminationSpecularIntensity.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MIN, BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MAX, BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MIN, BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MAX, BasisSettingsDefaults.GlobalIlluminationSpecularRayLength.DefaultValue.GetDefault());
            AssertSliderRange(BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MIN, BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MAX, BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance.DefaultValue.GetDefault());
        }

        private static void AssertSliderRange(float min, float max, float value)
        {
            Assert.Greater(min, 0f, "slider minimum is zero");
            Assert.Greater(max, min);
            Assert.GreaterOrEqual(value, min);
            Assert.LessOrEqual(value, max);
            Assert.Greater(value, 0f, "slider default is zero");
        }

        [Test]
        public void EverySettingsRangeSitsInsideTheRangeItDrives()
        {
            // A binding range wider than the volume's own would silently clip in the inspector and read
            // back a different value than the player chose.
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_INTENSITY_MIN, BasisGlobalIlluminationSettings.IntensityMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_INTENSITY_MAX, BasisGlobalIlluminationSettings.IntensityMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_SATURATION_MIN, BasisGlobalIlluminationSettings.SaturationMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_SATURATION_MAX, BasisGlobalIlluminationSettings.SaturationMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_OBSCURANCE_MIN, BasisGlobalIlluminationSettings.ObscuranceMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_OBSCURANCE_MAX, BasisGlobalIlluminationSettings.ObscuranceMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_RAY_LENGTH_MIN, BasisGlobalIlluminationSettings.RayLengthMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_RAY_LENGTH_MAX, BasisGlobalIlluminationSettings.RayLengthMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MIN, BasisGlobalIlluminationSettings.TemporalResponseMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MAX, BasisGlobalIlluminationSettings.TemporalResponseMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_EMITTER_INTENSITY_MIN, BasisGlobalIlluminationSettings.EmitterIntensityMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_EMITTER_INTENSITY_MAX, BasisGlobalIlluminationSettings.EmitterIntensityMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MIN, BasisGlobalIlluminationSettings.LightmappedReceiveMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MAX, BasisGlobalIlluminationSettings.LightmappedReceiveMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MIN, BasisGlobalIlluminationSettings.IntensityMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MAX, BasisGlobalIlluminationSettings.IntensityMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MIN, BasisGlobalIlluminationSettings.SpecularRoughnessMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MAX, BasisGlobalIlluminationSettings.SpecularRoughnessMax);
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MIN, BasisGlobalIlluminationSettings.RayLengthMin);
            Assert.LessOrEqual(BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MAX, BasisGlobalIlluminationSettings.SpecularRayLengthMax);
            // The volume clamps its fade distance to a floor of one and no ceiling, so only the floor
            // constrains the slider from that side.
            Assert.GreaterOrEqual(BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MIN, 1f);
        }

        // ----- dropdown parsing -----

        [TestCase("low", BasisGlobalIlluminationQuality.Low)]
        [TestCase("Medium", BasisGlobalIlluminationQuality.Medium)]
        [TestCase("HIGH", BasisGlobalIlluminationQuality.High)]
        [TestCase("UlTrA", BasisGlobalIlluminationQuality.Ultra)]
        [TestCase("garbage", BasisGlobalIlluminationQuality.Medium)]
        [TestCase("", BasisGlobalIlluminationQuality.Medium)]
        [TestCase(null, BasisGlobalIlluminationQuality.Medium)]
        public void QualityDropdownValuesParseCaseInsensitively(string option, BasisGlobalIlluminationQuality expected)
        {
            Assert.AreEqual(expected, SMModuleGlobalIlluminationURP.ReadQuality(option));
        }

        [TestCase("Screen Space", BasisGlobalIlluminationDiffuseMode.RadianceCascades)]
        [TestCase("Radiance Cascades", BasisGlobalIlluminationDiffuseMode.RadianceCascades)]
        [TestCase("Ray Traced", BasisGlobalIlluminationDiffuseMode.RayTraced)]
        [TestCase("garbage", BasisGlobalIlluminationDiffuseMode.RadianceCascades)]
        public void DiffuseModeValuesMigrateToCascades(string option, BasisGlobalIlluminationDiffuseMode expected)
        {
            Assert.AreEqual(expected, SMModuleGlobalIlluminationURP.ReadDiffuseMode(option));
        }

        [Test]
        public void TheDiffuseDefaultIsRadianceCascades()
        {
            Assert.AreEqual("Radiance Cascades", BasisSettingsDefaults.GlobalIlluminationMode.DefaultValue.GetDefault());
            Assert.AreEqual(BasisGlobalIlluminationDiffuseMode.RadianceCascades, new BasisGlobalIlluminationSettings().mode);
        }

        [TestCase("Screen Space", BasisGlobalIlluminationMode.ScreenSpace)]
        [TestCase("ray traced", BasisGlobalIlluminationMode.RayTraced)]
        [TestCase("RayTraced", BasisGlobalIlluminationMode.RayTraced)]
        [TestCase("garbage", BasisGlobalIlluminationMode.ScreenSpace)]
        [TestCase("", BasisGlobalIlluminationMode.ScreenSpace)]
        [TestCase(null, BasisGlobalIlluminationMode.ScreenSpace)]
        public void ModeDropdownValuesParseCaseInsensitively(string option, BasisGlobalIlluminationMode expected)
        {
            Assert.AreEqual(expected, SMModuleGlobalIlluminationURP.ReadMode(option));
        }

        [TestCase("Off", BasisGlobalIlluminationRaySkinnedMode.Off)]
        // Retired modes: a settings file written before they were removed still says one of them, and both
        // meant avatars are in the trace - which is what Proxy does now.
        [TestCase("static", BasisGlobalIlluminationRaySkinnedMode.Proxy)]
        [TestCase("DYNAMIC", BasisGlobalIlluminationRaySkinnedMode.Proxy)]
        [TestCase("Proxy", BasisGlobalIlluminationRaySkinnedMode.Proxy)]
        // Unreadable input lands on the shipped default, which is now the proxy path.
        [TestCase("garbage", BasisGlobalIlluminationRaySkinnedMode.Proxy)]
        [TestCase(null, BasisGlobalIlluminationRaySkinnedMode.Proxy)]
        public void SkinnedMeshDropdownValuesParseCaseInsensitively(string option, BasisGlobalIlluminationRaySkinnedMode expected)
        {
            Assert.AreEqual(expected, SMModuleGlobalIlluminationURP.ReadSkinnedMode(option));
        }

        [TestCase("Full", BasisGlobalIlluminationResolution.Full)]
        [TestCase("half", BasisGlobalIlluminationResolution.Half)]
        [TestCase("QUARTER", BasisGlobalIlluminationResolution.Quarter)]
        [TestCase("garbage", BasisGlobalIlluminationResolution.Half)]
        [TestCase(null, BasisGlobalIlluminationResolution.Half)]
        public void ResolutionDropdownValuesParseCaseInsensitively(string option, BasisGlobalIlluminationResolution expected)
        {
            Assert.AreEqual(expected, SMModuleGlobalIlluminationURP.ReadResolution(option));
        }

        [TestCase("None", BasisGlobalIlluminationFallback.None)]
        [TestCase("sky", BasisGlobalIlluminationFallback.Sky)]
        [TestCase("Reflection Probe", BasisGlobalIlluminationFallback.ReflectionProbe)]
        [TestCase("garbage", BasisGlobalIlluminationFallback.ReflectionProbe)]
        [TestCase(null, BasisGlobalIlluminationFallback.ReflectionProbe)]
        public void FallbackDropdownValuesParseCaseInsensitively(string option, BasisGlobalIlluminationFallback expected)
        {
            Assert.AreEqual(expected, SMModuleGlobalIlluminationURP.ReadFallback(option));
        }

        [TestCase("Off", BasisGlobalIlluminationDebugView.None)]
        [TestCase("indirect", BasisGlobalIlluminationDebugView.Indirect)]
        [TestCase("Obscurance", BasisGlobalIlluminationDebugView.Obscurance)]
        [TestCase("NORMALS", BasisGlobalIlluminationDebugView.Normals)]
        [TestCase("ray hits", BasisGlobalIlluminationDebugView.RayHits)]
        [TestCase("Indirect Only", BasisGlobalIlluminationDebugView.IndirectOnly)]
        [TestCase("garbage", BasisGlobalIlluminationDebugView.None)]
        [TestCase(null, BasisGlobalIlluminationDebugView.None)]
        public void DebugViewDropdownValuesParse(string option, BasisGlobalIlluminationDebugView expected)
        {
            Assert.AreEqual(expected, SMModuleGlobalIlluminationURP.ReadDebugView(option));
        }

        [Test]
        public void EveryDropdownDefaultParsesBackToItsOwnValue()
        {
            // A default string that does not round-trip silently lands on the parser's fallback, so the
            // menu would show one option while the effect ran another.
            Assert.AreEqual(BasisGlobalIlluminationQuality.Medium, SMModuleGlobalIlluminationURP.ReadQuality(BasisSettingsDefaults.GlobalIlluminationQuality.DefaultValue.GetDefault()));
            Assert.AreEqual(BasisGlobalIlluminationResolution.Half, SMModuleGlobalIlluminationURP.ReadResolution(BasisSettingsDefaults.GlobalIlluminationResolution.DefaultValue.GetDefault()));
            Assert.AreEqual(BasisGlobalIlluminationFallback.ReflectionProbe, SMModuleGlobalIlluminationURP.ReadFallback(BasisSettingsDefaults.GlobalIlluminationFallback.DefaultValue.GetDefault()));
            Assert.AreEqual(BasisGlobalIlluminationDebugView.None, SMModuleGlobalIlluminationURP.ReadDebugView(BasisSettingsDefaults.DevGiDebugView.DefaultValue.GetDefault()));
        }

        [Test]
        public void DebugViewIsOffByDefault()
        {
            Assert.AreEqual("Off", BasisSettingsDefaults.DevGiDebugView.DefaultValue.GetDefault());
        }

        // ----- state -----

        [Test]
        public void StateFromDefaultsMatchesTheBindings()
        {
            BasisGlobalIlluminationState state = BasisGlobalIlluminationState.FromDefaults();
            Assert.AreEqual(BasisSettingsDefaults.UseGlobalIllumination.DefaultValue.GetDefault(), state.Enabled);
            Assert.AreEqual(BasisGlobalIlluminationQuality.Medium, state.Quality);
            Assert.AreEqual(BasisGlobalIlluminationResolution.Half, state.Resolution);
            Assert.AreEqual(BasisGlobalIlluminationFallback.ReflectionProbe, state.Fallback);
            Assert.AreEqual(BasisSettingsDefaults.GlobalIlluminationIntensity.DefaultValue.GetDefault(), state.Intensity);
            Assert.AreEqual(BasisSettingsDefaults.GlobalIlluminationTemporalResponse.DefaultValue.GetDefault(), state.TemporalResponse);
            Assert.IsTrue(state.TemporalFilter);
            Assert.IsTrue(state.Emitters);
            Assert.IsFalse(state.ReflectionProbes);
            Assert.IsFalse(state.Capture);
            Assert.IsFalse(state.Specular);
            Assert.AreEqual(BasisSettingsDefaults.GlobalIlluminationSpecularIntensity.DefaultValue.GetDefault(), state.SpecularIntensity);
            Assert.AreEqual(BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness.DefaultValue.GetDefault(), state.SpecularMaxRoughness);
            Assert.AreEqual(BasisSettingsDefaults.GlobalIlluminationSpecularRayLength.DefaultValue.GetDefault(), state.SpecularRayLength);
            Assert.AreEqual(BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance.DefaultValue.GetDefault(), state.SpecularFadeDistance);
        }

        // ----- apply to the volume -----

        [Test]
        public void ApplyDrivesEveryPlayerFacingParameter()
        {
            BasisGlobalIlluminationSettings gi = NewVolume();
            try
            {
                BasisGlobalIlluminationState state = BasisGlobalIlluminationState.FromDefaults();
                state.Enabled = true;
                state.Quality = BasisGlobalIlluminationQuality.High;
                state.Resolution = BasisGlobalIlluminationResolution.Quarter;
                state.Fallback = BasisGlobalIlluminationFallback.Sky;
                state.Intensity = 1.5f;
                state.Saturation = 0.5f;
                state.Obscurance = 0.75f;
                state.RayLength = 32f;
                state.TemporalResponse = 0.4f;
                state.EmitterIntensity = 2f;
                state.Specular = true;
                state.SpecularIntensity = 2f;
                state.SpecularMaxRoughness = 0.8f;
                state.SpecularRayLength = 128f;
                state.SpecularFadeDistance = 120f;
                SMModuleGlobalIlluminationURP.Apply(gi, state);

                Assert.IsTrue(gi.enable);
                Assert.AreEqual(BasisGlobalIlluminationQuality.High, gi.quality);
                Assert.AreEqual(BasisGlobalIlluminationResolution.Quarter, gi.resolution);
                Assert.AreEqual(BasisGlobalIlluminationFallback.Sky, gi.fallback);
                Assert.AreEqual(1.5f, gi.intensity, 0.0001f);
                Assert.AreEqual(0.5f, gi.saturation, 0.0001f);
                Assert.AreEqual(0.75f, gi.obscuranceIntensity, 0.0001f);
                Assert.AreEqual(32f, gi.maxRayLength, 0.0001f);
                Assert.AreEqual(0.4f, gi.temporalResponse, 0.0001f);
                Assert.AreEqual(2f, gi.emitterIntensity, 0.0001f);
                Assert.IsTrue(gi.specular);
                Assert.AreEqual(2f, gi.specularIntensity, 0.0001f);
                Assert.AreEqual(0.8f, gi.specularMaxRoughness, 0.0001f);
                Assert.AreEqual(128f, gi.specularRayLength, 0.0001f);
                Assert.AreEqual(120f, gi.specularFadeDistance, 0.0001f);

            }
            finally
            {
            }
        }


        [Test]
        public void EverySliderIsClampedToItsSettingsRange()
        {
            BasisGlobalIlluminationSettings gi = NewVolume();
            try
            {
                BasisGlobalIlluminationState high = BasisGlobalIlluminationState.FromDefaults();
                high.Enabled = true;
                high.Intensity = 999f;
                high.Saturation = 999f;
                high.Obscurance = 999f;
                high.RayLength = 999f;
                high.TemporalResponse = 999f;
                high.EmitterIntensity = 999f;
                high.SpecularIntensity = 999f;
                high.SpecularMaxRoughness = 999f;
                high.SpecularRayLength = 999f;
                high.SpecularFadeDistance = 99999f;
                SMModuleGlobalIlluminationURP.Apply(gi, high);

                Assert.AreEqual(BasisSettingsDefaults.GI_INTENSITY_MAX, gi.intensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SATURATION_MAX, gi.saturation, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_OBSCURANCE_MAX, gi.obscuranceIntensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_RAY_LENGTH_MAX, gi.maxRayLength, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MAX, gi.temporalResponse, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_EMITTER_INTENSITY_MAX, gi.emitterIntensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MAX, gi.specularIntensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MAX, gi.specularMaxRoughness, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MAX, gi.specularRayLength, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MAX, gi.specularFadeDistance, 0.0001f);

                BasisGlobalIlluminationState low = BasisGlobalIlluminationState.FromDefaults();
                low.Enabled = true;
                low.Intensity = -5f;
                low.Saturation = -5f;
                low.Obscurance = -5f;
                low.RayLength = -5f;
                low.TemporalResponse = -5f;
                low.EmitterIntensity = -5f;
                low.SpecularIntensity = -5f;
                low.SpecularMaxRoughness = -5f;
                low.SpecularRayLength = -5f;
                low.SpecularFadeDistance = -5f;
                SMModuleGlobalIlluminationURP.Apply(gi, low);

                Assert.AreEqual(BasisSettingsDefaults.GI_INTENSITY_MIN, gi.intensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SATURATION_MIN, gi.saturation, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_OBSCURANCE_MIN, gi.obscuranceIntensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_RAY_LENGTH_MIN, gi.maxRayLength, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MIN, gi.temporalResponse, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_EMITTER_INTENSITY_MIN, gi.emitterIntensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MIN, gi.specularIntensity, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MIN, gi.specularMaxRoughness, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MIN, gi.specularRayLength, 0.0001f);
                Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MIN, gi.specularFadeDistance, 0.0001f);
            }
            finally
            {
            }
        }

        [Test]
        public void DisablingActuallyDisables()
        {
            BasisGlobalIlluminationSettings gi = NewVolume();
            try
            {
                BasisGlobalIlluminationState state = BasisGlobalIlluminationState.FromDefaults();
                state.Enabled = false;
                SMModuleGlobalIlluminationURP.Apply(gi, state);

                Assert.IsFalse(gi.enable);
                Assert.IsFalse(gi.IsActive());
            }
            finally
            {
            }
        }

        [Test]
        public void ACaptureRaisesResolutionAndRayBudgetOnlyWhileItLasts()
        {
            BasisGlobalIlluminationSettings gi = NewVolume();
            try
            {
                BasisGlobalIlluminationState state = BasisGlobalIlluminationState.FromDefaults();
                state.Enabled = true;
                state.Quality = BasisGlobalIlluminationQuality.Low;
                state.Resolution = BasisGlobalIlluminationResolution.Quarter;
                state.Capture = true;
                SMModuleGlobalIlluminationURP.Apply(gi, state);

                Assert.AreEqual(BasisGlobalIlluminationResolution.Full, gi.resolution);
                Assert.IsTrue(gi.overrideQualityCounts);
                Assert.AreEqual(SMModuleGlobalIlluminationURP.CaptureRayCount, gi.ResolvedRayCount());
                Assert.AreEqual(SMModuleGlobalIlluminationURP.CaptureRaySteps, gi.ResolvedRaySteps());
                Assert.AreEqual(BasisGlobalIlluminationQuality.Low, gi.quality);

                state.Capture = false;
                SMModuleGlobalIlluminationURP.Apply(gi, state);
                Assert.AreEqual(BasisGlobalIlluminationResolution.Quarter, gi.resolution);
                Assert.IsFalse(gi.overrideQualityCounts);
                Assert.AreEqual(1, gi.ResolvedRayCount());
            }
            finally
            {
            }
        }

        [Test]
        public void ACaptureTurnsTheTemporalFilterOffBecauseAPhotoHasNoHistory()
        {
            BasisGlobalIlluminationSettings gi = NewVolume();
            try
            {
                BasisGlobalIlluminationState state = BasisGlobalIlluminationState.FromDefaults();
                state.Enabled = true;
                state.TemporalFilter = true;
                state.Capture = true;
                SMModuleGlobalIlluminationURP.Apply(gi, state);
                Assert.IsFalse(gi.temporalFilter);

                state.Capture = false;
                SMModuleGlobalIlluminationURP.Apply(gi, state);
                Assert.IsTrue(gi.temporalFilter);
            }
            finally
            {
            }
        }

        [Test]
        public void CaptureRayBudgetIsAtLeastTheHighestQualityTier()
        {
            // A photo that traced fewer rays than the player's own quality tier would be noisier than
            // what they were looking at when they pressed the shutter.
            BasisGlobalIlluminationSettings gi = NewVolume();
            try
            {
                gi.quality = BasisGlobalIlluminationQuality.Ultra;
                Assert.GreaterOrEqual(SMModuleGlobalIlluminationURP.CaptureRayCount, gi.ResolvedRayCount());
                Assert.GreaterOrEqual(SMModuleGlobalIlluminationURP.CaptureRaySteps, gi.ResolvedRaySteps());
                Assert.LessOrEqual(SMModuleGlobalIlluminationURP.CaptureRayCount, BasisGlobalIlluminationSettings.RayCountMax);
                Assert.LessOrEqual(SMModuleGlobalIlluminationURP.CaptureRaySteps, BasisGlobalIlluminationSettings.RayStepsMax);
            }
            finally
            {
            }
        }

        [Test]
        public void ApplyingToNullSettingsIsHarmless()
        {
            Assert.DoesNotThrow(() => SMModuleGlobalIlluminationURP.Apply((BasisGlobalIlluminationSettings)null, BasisGlobalIlluminationState.FromDefaults()));
        }

        // ----- the feature -----

        [Test]
        public void TurningTheEffectOffDeactivatesTheRendererFeature()
        {
            // The master switch cannot be a volume value alone: a world volume or a pipeline default
            // profile the player's own volume never outranks would keep the effect rendering. URP skips
            // AddRenderPasses entirely for an inactive feature, so that is the switch that holds.
            BasisGlobalIlluminationFeature feature = ScriptableObject.CreateInstance<BasisGlobalIlluminationFeature>();
            try
            {
                SMModuleGlobalIlluminationURP.Apply(feature, false, false, true);
                Assert.IsFalse(feature.isActive);

                SMModuleGlobalIlluminationURP.Apply(feature, true, false, true);
                Assert.IsTrue(feature.isActive);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(feature);
            }
        }

        [Test]
        public void RendererOptionsReachTheFeature()
        {
            BasisGlobalIlluminationFeature feature = ScriptableObject.CreateInstance<BasisGlobalIlluminationFeature>();
            try
            {
                SMModuleGlobalIlluminationURP.Apply(feature, true, true, true);
                Assert.IsTrue(feature.ReflectionProbes);
                Assert.IsTrue(feature.Mirrors);

                SMModuleGlobalIlluminationURP.Apply(feature, true, false, false);
                Assert.IsFalse(feature.ReflectionProbes);
                Assert.IsFalse(feature.Mirrors, "switching mirrors off did not reach the feature, so the setting cannot turn a mirror's bounce back off");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(feature);
            }
        }

        [Test]
        public void ApplyingRendererOptionsWithoutAFeatureIsHarmless()
        {
            // Android ships a renderer without the feature, so the lookup returns null every frame there.
            Assert.DoesNotThrow(() => SMModuleGlobalIlluminationURP.Apply((BasisGlobalIlluminationFeature)null, true, true, true));
            Assert.IsNull(SMModuleGlobalIlluminationURP.FindFeature(null));
        }


        [Test]
        public void TheModuleDrivesTheFeatureActiveStateFromTheSetting()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            BasisGlobalIlluminationFeature feature = SMModuleGlobalIlluminationURP.FindFeature();
            if (feature == null)
            {
                Assert.Ignore("The active render pipeline carries no global illumination feature.");
            }
            bool authored = feature.isActive;
            try
            {
                module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "true");
                Assert.IsTrue(feature.isActive);

                module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "false");
                Assert.IsFalse(feature.isActive);
            }
            finally
            {
                feature.SetActive(authored);
            }
        }

        [Test]
        public void ReflectionsRunWithGlobalIlluminationOff()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "false");
            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSpecular.BindingKey, "true");
            Assert.IsFalse(module.GlobalIllumination.enable);
            Assert.IsTrue(module.GlobalIllumination.specular);
            Assert.IsTrue(module.GlobalIllumination.SpecularActive());
            BasisReflectionFeature feature = SMModuleGlobalIlluminationURP.FindReflectionFeature();
            if (feature != null)
            {
                Assert.IsTrue(feature.isActive, "the reflection feature has to follow the reflections setting, not the global illumination one");
            }
        }

        [Test]
        public void ReflectionsKeepTheirOwnMode()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationMode.BindingKey, "ray traced");
            module.ValidSettingsChange(BasisSettingsDefaults.ReflectionsMode.BindingKey, "screen space");
            Assert.IsTrue(module.GlobalIllumination.IsRayTraced());
            Assert.IsFalse(module.GlobalIllumination.IsSpecularRayTraced());

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationMode.BindingKey, "screen space");
            module.ValidSettingsChange(BasisSettingsDefaults.ReflectionsMode.BindingKey, "ray traced");
            Assert.IsFalse(module.GlobalIllumination.IsRayTraced());
            Assert.IsTrue(module.GlobalIllumination.IsSpecularRayTraced());
        }

        [Test]
        public void PickingUnitysSolutionTurnsOnlyThatBasisEffectOff()
        {
            if (!BasisLightingSolutions.HasUnityGlobalIllumination || !BasisLightingSolutions.HasUnityReflections)
            {
                Assert.Ignore("The active render pipeline carries no Unity global illumination or reflections feature.");
            }
            SMModuleGlobalIlluminationURP module = NewModule();
            bool useGlobalIllumination = BasisSettingsDefaults.UseGlobalIllumination.RawValue;
            bool useReflections = BasisSettingsDefaults.GlobalIlluminationSpecular.RawValue;
            BasisSettingsDefaults.UseGlobalIllumination.SetValueWithoutNotify(true);
            BasisSettingsDefaults.GlobalIlluminationSpecular.SetValueWithoutNotify(true);
            try
            {
                module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSolution.BindingKey, "basis");
                module.ValidSettingsChange(BasisSettingsDefaults.ReflectionsSolution.BindingKey, "basis");
                Assert.IsTrue(module.GlobalIllumination.enable);
                Assert.IsTrue(module.GlobalIllumination.specular);

                module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSolution.BindingKey, "builtin");
                Assert.IsFalse(module.GlobalIllumination.enable);
                Assert.IsTrue(module.GlobalIllumination.specular, "the global illumination solution must not decide the reflections");

                module.ValidSettingsChange(BasisSettingsDefaults.ReflectionsSolution.BindingKey, "builtin");
                Assert.IsFalse(module.GlobalIllumination.specular);
            }
            finally
            {
                BasisSettingsDefaults.UseGlobalIllumination.SetValueWithoutNotify(useGlobalIllumination);
                BasisSettingsDefaults.GlobalIlluminationSpecular.SetValueWithoutNotify(useReflections);
            }
        }

        // ----- settings plumbing -----

        [Test]
        public void EverySliderReachesTheSettings()
        {
            // Regression shape: a slider persisted and threaded through the state but never read at the
            // point of application looks wired up and changes nothing on screen.
            SMModuleGlobalIlluminationURP module = NewModule();
            module.ApplyOverride();

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationIntensity.BindingKey, Invariant(BasisSettingsDefaults.GI_INTENSITY_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_INTENSITY_MAX, module.GlobalIllumination.intensity, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSaturation.BindingKey, Invariant(BasisSettingsDefaults.GI_SATURATION_MIN));
            Assert.AreEqual(BasisSettingsDefaults.GI_SATURATION_MIN, module.GlobalIllumination.saturation, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationObscurance.BindingKey, Invariant(BasisSettingsDefaults.GI_OBSCURANCE_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_OBSCURANCE_MAX, module.GlobalIllumination.obscuranceIntensity, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationRayLength.BindingKey, Invariant(BasisSettingsDefaults.GI_RAY_LENGTH_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_RAY_LENGTH_MAX, module.GlobalIllumination.maxRayLength, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationTemporalResponse.BindingKey, Invariant(BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MAX, module.GlobalIllumination.temporalResponse, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationEmitterIntensity.BindingKey, Invariant(BasisSettingsDefaults.GI_EMITTER_INTENSITY_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_EMITTER_INTENSITY_MAX, module.GlobalIllumination.emitterIntensity, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationLightmappedReceive.BindingKey, Invariant(BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MIN));
            Assert.AreEqual(BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MIN, module.GlobalIllumination.lightmappedReceive, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSpecularIntensity.BindingKey, Invariant(BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MAX, module.GlobalIllumination.specularIntensity, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness.BindingKey, Invariant(BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MAX, module.GlobalIllumination.specularMaxRoughness, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSpecularRayLength.BindingKey, Invariant(BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MAX, module.GlobalIllumination.specularRayLength, 0.0001f);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance.BindingKey, Invariant(BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MAX));
            Assert.AreEqual(BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MAX, module.GlobalIllumination.specularFadeDistance, 0.0001f);
        }

        [Test]
        public void EveryToggleAndDropdownReachesTheSettings()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.ApplyOverride();

            module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "true");
            Assert.IsTrue(module.GlobalIllumination.enable);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationQuality.BindingKey, "ultra");
            Assert.AreEqual(BasisGlobalIlluminationQuality.Ultra, module.GlobalIllumination.quality);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationResolution.BindingKey, "quarter");
            Assert.AreEqual(BasisGlobalIlluminationResolution.Quarter, module.GlobalIllumination.resolution);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationFallback.BindingKey, "sky");
            Assert.AreEqual(BasisGlobalIlluminationFallback.Sky, module.GlobalIllumination.fallback);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationTemporalFilter.BindingKey, "false");
            Assert.IsFalse(module.GlobalIllumination.temporalFilter);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationWideBlur.BindingKey, "false");
            Assert.IsFalse(module.GlobalIllumination.wideBlur);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationRayReuse.BindingKey, "false");
            Assert.IsFalse(module.GlobalIllumination.rayReuse);

            module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationEmitters.BindingKey, "false");
            Assert.IsFalse(module.GlobalIllumination.emitters);
        }

        [Test]
        public void AnUnparseableSliderValueLeavesTheSettingsAlone()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.ApplyOverride();
            float before = module.GlobalIllumination.intensity;

            Assert.DoesNotThrow(() => module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationIntensity.BindingKey, "not a number"));
            Assert.AreEqual(before, module.GlobalIllumination.intensity, 0.0001f);
        }

        [Test]
        public void AnUnrelatedSettingKeyIsIgnored()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.ApplyOverride();
            Assert.DoesNotThrow(() => module.ValidSettingsChange("somethingelse", "true"));
            Assert.IsFalse(module.GlobalIllumination.enable);
        }

        [Test]
        public void ChangingTheDebugViewWithoutAFeatureIsQuiet()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.ApplyOverride();
            Assert.DoesNotThrow(() => module.ValidSettingsChange(BasisSettingsDefaults.DevGiDebugView.BindingKey, "obscurance"));
        }



        // ----- the module's own volumes -----



        // ----- the camera gate -----

        [Test]
        public void CameraGateAllowsEverythingWithoutALocalPlayerAndOnlyTheMainCameraWithOne()
        {
            GameObject mainObject = new GameObject("main-camera");
            GameObject otherObject = new GameObject("mirror-camera");
            try
            {
                UnityEngine.Camera main = mainObject.AddComponent<UnityEngine.Camera>();
                UnityEngine.Camera other = otherObject.AddComponent<UnityEngine.Camera>();

                BasisLocalCameraDriver.CameraInstance = null;
                Assert.IsTrue(SMModuleGlobalIlluminationURP.AcceptsCamera(main));
                Assert.IsTrue(SMModuleGlobalIlluminationURP.AcceptsCamera(other));

                BasisLocalCameraDriver.CameraInstance = main;
                Assert.IsTrue(SMModuleGlobalIlluminationURP.AcceptsCamera(main));
                Assert.IsFalse(SMModuleGlobalIlluminationURP.AcceptsCamera(other));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mainObject);
                UnityEngine.Object.DestroyImmediate(otherObject);
            }
        }

        [Test]
        public void RegisteredCaptureCamerasPassTheGateUntilSuspendedOrUnregistered()
        {
            GameObject mainObject = new GameObject("main-camera");
            GameObject captureObject = new GameObject("capture-camera");
            UnityEngine.Camera capture = captureObject.AddComponent<UnityEngine.Camera>();
            try
            {
                BasisLocalCameraDriver.CameraInstance = mainObject.AddComponent<UnityEngine.Camera>();
                Assert.IsFalse(SMModuleGlobalIlluminationURP.IsCameraRegistered(capture));
                Assert.IsFalse(SMModuleGlobalIlluminationURP.AcceptsCamera(capture));

                SMModuleGlobalIlluminationURP.RegisterCamera(capture);
                Assert.IsTrue(SMModuleGlobalIlluminationURP.IsCameraRegistered(capture));
                Assert.IsTrue(SMModuleGlobalIlluminationURP.AcceptsCamera(capture));

                SMModuleGlobalIlluminationURP.SuspendCamera(capture, true);
                Assert.IsTrue(SMModuleGlobalIlluminationURP.IsCameraRegistered(capture));
                Assert.IsFalse(SMModuleGlobalIlluminationURP.AcceptsCamera(capture));

                SMModuleGlobalIlluminationURP.SuspendCamera(capture, false);
                Assert.IsTrue(SMModuleGlobalIlluminationURP.AcceptsCamera(capture));

                SMModuleGlobalIlluminationURP.UnregisterCamera(capture);
                Assert.IsFalse(SMModuleGlobalIlluminationURP.IsCameraRegistered(capture));
                Assert.IsFalse(SMModuleGlobalIlluminationURP.AcceptsCamera(capture));

                SMModuleGlobalIlluminationURP.RegisterCamera(null);
                SMModuleGlobalIlluminationURP.SuspendCamera(null, true);
                SMModuleGlobalIlluminationURP.UnregisterCamera(null);
                Assert.IsFalse(SMModuleGlobalIlluminationURP.IsCameraRegistered(null));
                Assert.IsFalse(SMModuleGlobalIlluminationURP.AcceptsCamera(null));
            }
            finally
            {
                SMModuleGlobalIlluminationURP.UnregisterCamera(capture);
                UnityEngine.Object.DestroyImmediate(captureObject);
                UnityEngine.Object.DestroyImmediate(mainObject);
            }
        }


        // ----- capture lifecycle -----

        [Test]
        public void OnlyAPathTracedPhotoWaitsForItsLight()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.Awake();
            GameObject captureObject = new GameObject("capture-camera");
            UnityEngine.Camera capture = captureObject.AddComponent<UnityEngine.Camera>();
            try
            {
                SMModuleGlobalIlluminationURP.RegisterCamera(capture);
                module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "true");
                module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationMode.BindingKey, "ray traced");
                Assert.IsFalse(SMModuleGlobalIlluminationURP.CaptureIsPathTraced(capture));

                module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationMode.BindingKey, "path traced");
                Assert.IsTrue(SMModuleGlobalIlluminationURP.CaptureIsPathTraced(capture));
                Assert.IsFalse(SMModuleGlobalIlluminationURP.CaptureIsPathTraced(capture, new BasisGlobalIlluminationCaptureOverride { Mode = "ray traced" }), "The photo's own mode decides.");

                module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "false");
                Assert.IsFalse(SMModuleGlobalIlluminationURP.CaptureIsPathTraced(capture));
            }
            finally
            {
                SMModuleGlobalIlluminationURP.UnregisterCamera(capture);
                UnityEngine.Object.DestroyImmediate(captureObject);
                module.OnDestroy();
            }
        }

        [TestCase(false, null, false)]
        [TestCase(false, true, true)]
        [TestCase(false, false, false)]
        [TestCase(true, null, true)]
        [TestCase(true, true, true)]
        [TestCase(true, false, false)]
        public void ACamerasOwnChoiceCountsForItsRenderOnly(bool inSettings, bool? own, bool drawn)
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.Awake();
            GameObject captureObject = new GameObject("capture-camera");
            UnityEngine.Camera capture = captureObject.AddComponent<UnityEngine.Camera>();
            try
            {
                string setting = inSettings ? "true" : "false";
                module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, setting);
                module.ValidSettingsChange(BasisSettingsDefaults.GlobalIlluminationSpecular.BindingKey, setting);
                SMModuleGlobalIlluminationURP.RegisterCamera(capture);
                SMModuleGlobalIlluminationURP.BeginCamera(capture, own, own, null);
                Assert.AreEqual(drawn, module.GlobalIllumination.enable);
                Assert.AreEqual(drawn, module.GlobalIllumination.specular);
                SMModuleGlobalIlluminationURP.BeginCapture(capture);
                Assert.AreEqual(drawn, module.Capturing);
                Assert.AreEqual(drawn, module.GlobalIllumination.enable, "A photo shows what the camera shows.");
                SMModuleGlobalIlluminationURP.EndCapture();
                Assert.AreEqual(drawn, module.GlobalIllumination.enable);
                SMModuleGlobalIlluminationURP.EndCamera();
                Assert.AreEqual(inSettings, module.GlobalIllumination.enable, "The player's own view keeps its setting.");
                Assert.AreEqual(inSettings, module.GlobalIllumination.specular);
            }
            finally
            {
                SMModuleGlobalIlluminationURP.EndCamera();
                SMModuleGlobalIlluminationURP.UnregisterCamera(capture);
                UnityEngine.Object.DestroyImmediate(captureObject);
                module.OnDestroy();
            }
        }

        [Test]
        public void CaptureOnlyEngagesForARegisteredCameraWhileTheEffectIsOn()
        {
            SMModuleGlobalIlluminationURP module = NewModule();
            module.Awake();
            GameObject captureObject = new GameObject("capture-camera");
            UnityEngine.Camera capture = captureObject.AddComponent<UnityEngine.Camera>();
            try
            {
                module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "false");
                SMModuleGlobalIlluminationURP.RegisterCamera(capture);
                SMModuleGlobalIlluminationURP.BeginCapture(capture);
                Assert.IsFalse(module.Capturing, "A capture must not engage while the effect is switched off.");

                module.ValidSettingsChange(BasisSettingsDefaults.UseGlobalIllumination.BindingKey, "true");
                SMModuleGlobalIlluminationURP.UnregisterCamera(capture);
                SMModuleGlobalIlluminationURP.BeginCapture(capture);
                Assert.IsFalse(module.Capturing, "A capture must not engage for an unregistered camera.");

                SMModuleGlobalIlluminationURP.RegisterCamera(capture);
                SMModuleGlobalIlluminationURP.BeginCapture(capture);
                Assert.IsTrue(module.Capturing);
                Assert.AreEqual(BasisGlobalIlluminationResolution.Full, module.GlobalIllumination.resolution);

                SMModuleGlobalIlluminationURP.EndCapture();
                Assert.IsFalse(module.Capturing);
                Assert.AreEqual(BasisGlobalIlluminationResolution.Half, module.GlobalIllumination.resolution);

                Assert.DoesNotThrow(SMModuleGlobalIlluminationURP.EndCapture);
            }
            finally
            {
                SMModuleGlobalIlluminationURP.UnregisterCamera(capture);
                UnityEngine.Object.DestroyImmediate(captureObject);
                module.OnDestroy();
            }
        }

        [Test]
        public void AwakeInstallsTheCameraGateAndTeardownRemovesIt()
        {
            BasisGlobalIlluminationFeature.CameraFilter = null;
            SMModuleGlobalIlluminationURP module = NewModule();
            module.Awake();
            Assert.IsNotNull(BasisGlobalIlluminationFeature.CameraFilter);

            module.OnDestroy();
            Assert.IsNull(BasisGlobalIlluminationFeature.CameraFilter);
        }
    }
}
#endif
