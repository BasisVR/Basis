using Unity.Scripting.LifecycleManagement;
// Global illumination is optional: the define comes from the com.basis.globalillumination package
// being present (asmdef versionDefines), and the effect is not viable on mobile GPUs, so the whole
// integration compiles out on Android.
#if BASIS_HAS_GI && !UNITY_ANDROID && !UNITY_WEBGL
using System;
using System.Collections.Generic;
using Basis.BasisUI;
using Basis.Scripts.Drivers;
using Basis.Scripts.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Everything the player controls about global illumination, in one value so it can be handed to a
/// volume, compared, or built from the settings bindings without a sixteen argument call.
/// </summary>
public struct BasisGlobalIlluminationState
{
    public bool Enabled;
    public BasisGlobalIlluminationDiffuseMode Mode;
    public bool CascadeOverride;
    public float CascadeCount;
    public string CascadeSpacing;
    public float CascadeSteps;
    public bool CascadeMergeFix;
    public bool WorldSpace;
    public float WorldLevels;
    public float WorldVoxelSize;
    public BasisGlobalIlluminationRaySkinnedMode SkinnedMeshes;
    /// <summary>
    /// Which layers the ray traced path walks, kept as the dropdown option rather than a resolved mask.
    /// Nothing on the screen space path reads it.
    ///
    /// A mask here would have to be resolved by layer name, and this struct is built from a field
    /// initializer on SMModuleGlobalIlluminationURP - where Unity forbids NameToLayer outright ("not
    /// allowed to be called from a MonoBehaviour constructor"), and throwing there aborts the module's
    /// construction. The option is resolved in Apply instead, which runs well after Awake.
    /// </summary>
    public string Layers;
    public BasisGlobalIlluminationQuality Quality;
    public BasisGlobalIlluminationResolution Resolution;
    public BasisGlobalIlluminationFallback Fallback;
    /// <summary>Ray traced only - screen space always reads whatever is already on screen. See BasisGlobalIlluminationSettings.respectBakedEmission (inverted: this is the player-facing "ignore" framing).</summary>
    public bool IgnoreBakedEmission;
    /// <summary>How much of the effect a lightmapped surface still receives - its own bounce is already baked. See BasisGlobalIlluminationSettings.lightmappedReceive.</summary>
    public float LightmappedReceive;
    public float Intensity;
    public float Saturation;
    public float Obscurance;
    public float RayLength;
    public float TemporalResponse;
    public bool TemporalFilter;
    public bool WideBlur;
    public bool AlternateEyes;
    public bool WorldReflections;
    public bool RayReuse;
    public bool Emitters;
    public float EmitterIntensity;
    public bool ReflectionProbes;
    public bool Mirrors;
    public bool Specular;
    public BasisGlobalIlluminationMode ReflectionsMode;
    public float SpecularIntensity;
    public float SpecularMaxRoughness;
    public float SpecularRayLength;
    public float SpecularFadeDistance;
    // The tracing internals. Constants until an artifact needed explaining; see BasisSettingsDefaults.
    public float ObscuranceRadius;
    public float FadeDistance;
    public float NormalBias;
    public float DistanceBias;
    public float BounceThreshold;
    public float FireflyClamp;
    public bool Capture;

    public static BasisGlobalIlluminationState FromDefaults()
    {
        return new BasisGlobalIlluminationState
        {
            Enabled = BasisSettingsDefaults.UseGlobalIllumination.DefaultValue.GetDefault() && !BasisLightingSolutions.IsUnity(BasisSettingsDefaults.GlobalIlluminationSolution.DefaultValue.GetDefault()),
            Mode = SMModuleGlobalIlluminationURP.ReadDiffuseMode(BasisSettingsDefaults.GlobalIlluminationMode.DefaultValue.GetDefault()),
            CascadeOverride = BasisSettingsDefaults.GlobalIlluminationCascadeOverride.DefaultValue.GetDefault(),
            CascadeCount = BasisSettingsDefaults.GlobalIlluminationCascadeCount.DefaultValue.GetDefault(),
            CascadeSpacing = BasisSettingsDefaults.GlobalIlluminationCascadeSpacing.DefaultValue.GetDefault(),
            CascadeSteps = BasisSettingsDefaults.GlobalIlluminationCascadeSteps.DefaultValue.GetDefault(),
            CascadeMergeFix = BasisSettingsDefaults.GlobalIlluminationCascadeMergeFix.DefaultValue.GetDefault(),
            WorldSpace = BasisSettingsDefaults.GlobalIlluminationWorldSpace.DefaultValue.GetDefault(),
            WorldLevels = BasisSettingsDefaults.GlobalIlluminationWorldLevels.DefaultValue.GetDefault(),
            WorldVoxelSize = BasisSettingsDefaults.GlobalIlluminationWorldVoxelSize.DefaultValue.GetDefault(),
            SkinnedMeshes = SMModuleGlobalIlluminationURP.ReadSkinnedMode(BasisSettingsDefaults.GlobalIlluminationSkinnedMeshes.DefaultValue.GetDefault()),
            Layers = BasisSettingsDefaults.GlobalIlluminationLayers.DefaultValue.GetDefault(),
            Quality = SMModuleGlobalIlluminationURP.ReadQuality(BasisSettingsDefaults.GlobalIlluminationQuality.DefaultValue.GetDefault()),
            Resolution = SMModuleGlobalIlluminationURP.ReadResolution(BasisSettingsDefaults.GlobalIlluminationResolution.DefaultValue.GetDefault()),
            Fallback = SMModuleGlobalIlluminationURP.ReadFallback(BasisSettingsDefaults.GlobalIlluminationFallback.DefaultValue.GetDefault()),
            IgnoreBakedEmission = BasisSettingsDefaults.GlobalIlluminationIgnoreBakedEmission.DefaultValue.GetDefault(),
            LightmappedReceive = BasisSettingsDefaults.GlobalIlluminationLightmappedReceive.DefaultValue.GetDefault(),
            Intensity = BasisSettingsDefaults.GlobalIlluminationIntensity.DefaultValue.GetDefault(),
            Saturation = BasisSettingsDefaults.GlobalIlluminationSaturation.DefaultValue.GetDefault(),
            Obscurance = BasisSettingsDefaults.GlobalIlluminationObscurance.DefaultValue.GetDefault(),
            RayLength = BasisSettingsDefaults.GlobalIlluminationRayLength.DefaultValue.GetDefault(),
            TemporalResponse = BasisSettingsDefaults.GlobalIlluminationTemporalResponse.DefaultValue.GetDefault(),
            TemporalFilter = BasisSettingsDefaults.GlobalIlluminationTemporalFilter.DefaultValue.GetDefault(),
            WideBlur = BasisSettingsDefaults.GlobalIlluminationWideBlur.DefaultValue.GetDefault(),
            AlternateEyes = BasisSettingsDefaults.GlobalIlluminationAlternateEyes.DefaultValue.GetDefault(),
            WorldReflections = BasisSettingsDefaults.GlobalIlluminationWorldReflections.DefaultValue.GetDefault(),
            RayReuse = BasisSettingsDefaults.GlobalIlluminationRayReuse.DefaultValue.GetDefault(),
            Emitters = BasisSettingsDefaults.GlobalIlluminationEmitters.DefaultValue.GetDefault(),
            EmitterIntensity = BasisSettingsDefaults.GlobalIlluminationEmitterIntensity.DefaultValue.GetDefault(),
            ReflectionProbes = BasisSettingsDefaults.GlobalIlluminationReflectionProbes.DefaultValue.GetDefault(),
            Mirrors = BasisSettingsDefaults.GlobalIlluminationMirrors.DefaultValue.GetDefault(),
            Specular = BasisSettingsDefaults.GlobalIlluminationSpecular.DefaultValue.GetDefault() && !BasisLightingSolutions.IsUnity(BasisSettingsDefaults.ReflectionsSolution.DefaultValue.GetDefault()),
            ReflectionsMode = SMModuleGlobalIlluminationURP.ReadMode(BasisSettingsDefaults.ReflectionsMode.DefaultValue.GetDefault()),
            SpecularIntensity = BasisSettingsDefaults.GlobalIlluminationSpecularIntensity.DefaultValue.GetDefault(),
            SpecularMaxRoughness = BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness.DefaultValue.GetDefault(),
            SpecularRayLength = BasisSettingsDefaults.GlobalIlluminationSpecularRayLength.DefaultValue.GetDefault(),
            SpecularFadeDistance = BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance.DefaultValue.GetDefault(),
            ObscuranceRadius = BasisSettingsDefaults.GlobalIlluminationObscuranceRadius.DefaultValue.GetDefault(),
            FadeDistance = BasisSettingsDefaults.GlobalIlluminationFadeDistance.DefaultValue.GetDefault(),
            NormalBias = BasisSettingsDefaults.GlobalIlluminationNormalBias.DefaultValue.GetDefault(),
            DistanceBias = BasisSettingsDefaults.GlobalIlluminationDistanceBias.DefaultValue.GetDefault(),
            BounceThreshold = BasisSettingsDefaults.GlobalIlluminationBounceThreshold.DefaultValue.GetDefault(),
            FireflyClamp = BasisSettingsDefaults.GlobalIlluminationFireflyClamp.DefaultValue.GetDefault(),
            Capture = false
        };
    }

    public static BasisGlobalIlluminationState FromSettings()
    {
        return new BasisGlobalIlluminationState
        {
            Enabled = BasisLightingSolutions.BasisGlobalIllumination,
            Mode = SMModuleGlobalIlluminationURP.ReadDiffuseMode(BasisSettingsDefaults.GlobalIlluminationMode.RawValue),
            CascadeOverride = BasisSettingsDefaults.GlobalIlluminationCascadeOverride.RawValue,
            CascadeCount = BasisSettingsDefaults.GlobalIlluminationCascadeCount.RawValue,
            CascadeSpacing = BasisSettingsDefaults.GlobalIlluminationCascadeSpacing.RawValue,
            CascadeSteps = BasisSettingsDefaults.GlobalIlluminationCascadeSteps.RawValue,
            CascadeMergeFix = BasisSettingsDefaults.GlobalIlluminationCascadeMergeFix.RawValue,
            WorldSpace = BasisSettingsDefaults.GlobalIlluminationWorldSpace.RawValue,
            WorldLevels = BasisSettingsDefaults.GlobalIlluminationWorldLevels.RawValue,
            WorldVoxelSize = BasisSettingsDefaults.GlobalIlluminationWorldVoxelSize.RawValue,
            SkinnedMeshes = SMModuleGlobalIlluminationURP.ReadSkinnedMode(BasisSettingsDefaults.GlobalIlluminationSkinnedMeshes.RawValue),
            Layers = BasisSettingsDefaults.GlobalIlluminationLayers.RawValue,
            Quality = SMModuleGlobalIlluminationURP.ReadQuality(BasisSettingsDefaults.GlobalIlluminationQuality.RawValue),
            Resolution = SMModuleGlobalIlluminationURP.ReadResolution(BasisSettingsDefaults.GlobalIlluminationResolution.RawValue),
            Fallback = SMModuleGlobalIlluminationURP.ReadFallback(BasisSettingsDefaults.GlobalIlluminationFallback.RawValue),
            IgnoreBakedEmission = BasisSettingsDefaults.GlobalIlluminationIgnoreBakedEmission.RawValue,
            LightmappedReceive = BasisSettingsDefaults.GlobalIlluminationLightmappedReceive.RawValue,
            Intensity = BasisSettingsDefaults.GlobalIlluminationIntensity.RawValue,
            Saturation = BasisSettingsDefaults.GlobalIlluminationSaturation.RawValue,
            Obscurance = BasisSettingsDefaults.GlobalIlluminationObscurance.RawValue,
            RayLength = BasisSettingsDefaults.GlobalIlluminationRayLength.RawValue,
            TemporalResponse = BasisSettingsDefaults.GlobalIlluminationTemporalResponse.RawValue,
            TemporalFilter = BasisSettingsDefaults.GlobalIlluminationTemporalFilter.RawValue,
            WideBlur = BasisSettingsDefaults.GlobalIlluminationWideBlur.RawValue,
            AlternateEyes = BasisSettingsDefaults.GlobalIlluminationAlternateEyes.RawValue,
            WorldReflections = BasisSettingsDefaults.GlobalIlluminationWorldReflections.RawValue,
            RayReuse = BasisSettingsDefaults.GlobalIlluminationRayReuse.RawValue,
            Emitters = BasisSettingsDefaults.GlobalIlluminationEmitters.RawValue,
            EmitterIntensity = BasisSettingsDefaults.GlobalIlluminationEmitterIntensity.RawValue,
            ReflectionProbes = BasisSettingsDefaults.GlobalIlluminationReflectionProbes.RawValue,
            Mirrors = BasisSettingsDefaults.GlobalIlluminationMirrors.RawValue,
            Specular = BasisLightingSolutions.BasisReflections,
            ReflectionsMode = SMModuleGlobalIlluminationURP.ReadMode(BasisSettingsDefaults.ReflectionsMode.RawValue),
            SpecularIntensity = BasisSettingsDefaults.GlobalIlluminationSpecularIntensity.RawValue,
            SpecularMaxRoughness = BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness.RawValue,
            SpecularRayLength = BasisSettingsDefaults.GlobalIlluminationSpecularRayLength.RawValue,
            SpecularFadeDistance = BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance.RawValue,
            ObscuranceRadius = BasisSettingsDefaults.GlobalIlluminationObscuranceRadius.RawValue,
            FadeDistance = BasisSettingsDefaults.GlobalIlluminationFadeDistance.RawValue,
            NormalBias = BasisSettingsDefaults.GlobalIlluminationNormalBias.RawValue,
            DistanceBias = BasisSettingsDefaults.GlobalIlluminationDistanceBias.RawValue,
            BounceThreshold = BasisSettingsDefaults.GlobalIlluminationBounceThreshold.RawValue,
            FireflyClamp = BasisSettingsDefaults.GlobalIlluminationFireflyClamp.RawValue,
            Capture = false
        };
    }
}

/// <summary>
/// A per-photo substitute for the "look" half of <see cref="BasisGlobalIlluminationState"/> — the
/// fields a camera can reasonably want different from the player's live settings for one shot.
/// Deliberately excludes Enabled/Capture (not per-camera concerns), Resolution (already forced
/// Full during capture — see <see cref="SMModuleGlobalIlluminationURP.BeginCapture"/>), and
/// TemporalFilter/TemporalResponse (temporal accumulation is already forced off during capture,
/// so a value here would be inert).
///
/// Mode, SkinnedMeshes, Layers, Quality and Fallback are stored as the canonical option strings
/// (<see cref="SMModuleGlobalIlluminationURP.ModeOptions"/> and its siblings) and resolved through
/// the same <c>Read*</c> parsers the live settings use, rather than the enum types themselves —
/// which means nothing that only ever assigns into this struct needs to name a
/// BasisGlobalIllumination enum type, so com.basis.camera can keep using it without a new asmdef
/// reference (it only ever calls Camera-typed static methods on this class today).
/// </summary>
public struct BasisGlobalIlluminationCaptureOverride
{
    public string Mode;
    public string SkinnedMeshes;
    public string Layers;
    public string Quality;
    public string Fallback;
    public bool IgnoreBakedEmission;
    public float Intensity;
    public float Saturation;
    public float Obscurance;
    public float RayLength;
    public bool WideBlur;
    public bool AlternateEyes;
    public bool WorldReflections;
    public bool RayReuse;
    public bool Emitters;
    public float EmitterIntensity;
    public bool Specular;
    public float ObscuranceRadius;
    public float FadeDistance;
    public float NormalBias;
    public float DistanceBias;
    public float BounceThreshold;
    public float FireflyClamp;
    public bool ReflectionProbes;
    public bool Mirrors;
}

[AutoStaticsCleanup]
public partial class SMModuleGlobalIlluminationURP : BasisSettingsBase
{
    public const int CaptureRayCount = 8;
    public const int CaptureRaySteps = 64;

    private static readonly HashSet<Camera> registeredCameras = new HashSet<Camera>();
    private static readonly HashSet<Camera> suspendedCameras = new HashSet<Camera>();
    private static SMModuleGlobalIlluminationURP instance;

    private BasisGlobalIlluminationState state = BasisGlobalIlluminationState.FromDefaults();

    /// <summary>Set only for the duration of a photo capture — see <see cref="BeginCapture"/>.</summary>
    private BasisGlobalIlluminationCaptureOverride? captureOverride;

    /// <summary>Canonical option strings for <see cref="BasisGlobalIlluminationCaptureOverride.Mode"/>, index-matched to the live Mode dropdown. Parsed by <see cref="ReadMode"/>.</summary>
    [NoAutoStaticsCleanup] public static readonly string[] ModeOptions = { "Radiance Cascades", "Ray Traced", "Path Traced (Baked)" };
    [NoAutoStaticsCleanup] private static readonly string[] ModeLocalizationKeys = { "settings.graphics.gi.mode.radianceCascades", "settings.graphics.gi.mode.rayTraced", "settings.graphics.gi.mode.pathTracedBaked" };
    public static bool RayTracedModeOffered => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11;

    public static void AssignModeEntries(PanelDropdown dropdown)
    {
        List<string> entries = new List<string>(ModeOptions.Length), keys = new List<string>(ModeOptions.Length);
        for (int i = 0; i < ModeOptions.Length; i++)
        {
            if (i == 1 && !RayTracedModeOffered) { continue; }
            entries.Add(ModeOptions[i]);
            keys.Add(ModeLocalizationKeys[i]);
        }
        dropdown.AssignLocalizedEntries(entries, keys);
    }

    public static void ShowRunningMode(PanelDropdown dropdown)
    {
        if (!RayTracedModeOffered && dropdown.Index < 0) { dropdown.SetValueWithoutNotify(ModeOptions[0]); }
    }
    [NoAutoStaticsCleanup] public static readonly string[] CascadeSpacingOptions = { "1", "2", "4", "8" };
    /// <summary>See <see cref="ModeOptions"/>. Parsed by <see cref="ReadSkinnedMode"/>.</summary>
    [NoAutoStaticsCleanup] public static readonly string[] SkinnedMeshesOptions = { "Off", "Proxy" };
    /// <summary>See <see cref="ModeOptions"/>. Parsed by <see cref="ReadLayers"/>.</summary>
    [NoAutoStaticsCleanup] public static readonly string[] LayersOptions = { "Avatars", "World", "World And Avatars", "Avatar Glow" };
    /// <summary>The names the panels show for <see cref="LayersOptions"/>, in the same order.</summary>
    [NoAutoStaticsCleanup] public static readonly string[] LayersLocalizationKeys = { "settings.graphics.gi.layers.avatars", "settings.graphics.gi.layers.world", "settings.graphics.gi.layers.worldAndAvatars", "settings.graphics.gi.layers.avatarGlow" };
    /// <summary>See <see cref="ModeOptions"/>. Parsed by <see cref="ReadQuality"/>.</summary>
    [NoAutoStaticsCleanup] public static readonly string[] QualityOptions = { "Low", "Medium", "High", "Ultra" };
    /// <summary>See <see cref="ModeOptions"/>. Parsed by <see cref="ReadFallback"/>.</summary>
    [NoAutoStaticsCleanup] public static readonly string[] FallbackOptions = { "None", "Sky", "Reflection Probe" };
    [NoAutoStaticsCleanup] public static readonly string[] PathTracerBackendOptions = { "DirectX", "Vulkan" };
    [NoAutoStaticsCleanup] public static readonly string[] PathTracerRayOptions = { "Auto", "2", "4", "8", "16", "32" };
    [NoAutoStaticsCleanup] public static readonly string[] PathTracerAvatarRayOptions = { "Off", "2", "4", "8", "16" };

    /// <summary>What the effect is rendering with. The settings provider writes straight into this.</summary>
    public BasisGlobalIlluminationSettings GlobalIllumination => BasisGlobalIlluminationSettings.Current;
    public bool Capturing => state.Capture;
    public BasisGlobalIlluminationState State => state;

    private static string K_USE_GI => BasisSettingsDefaults.UseGlobalIllumination.BindingKey;
    private static string K_GI_MODE => BasisSettingsDefaults.GlobalIlluminationMode.BindingKey;
    private static string K_GI_CASCADE_OVERRIDE => BasisSettingsDefaults.GlobalIlluminationCascadeOverride.BindingKey;
    private static string K_GI_CASCADE_COUNT => BasisSettingsDefaults.GlobalIlluminationCascadeCount.BindingKey;
    private static string K_GI_CASCADE_SPACING => BasisSettingsDefaults.GlobalIlluminationCascadeSpacing.BindingKey;
    private static string K_GI_CASCADE_STEPS => BasisSettingsDefaults.GlobalIlluminationCascadeSteps.BindingKey;
    private static string K_GI_CASCADE_MERGE_FIX => BasisSettingsDefaults.GlobalIlluminationCascadeMergeFix.BindingKey;
    private static string K_GI_WORLD_SPACE => BasisSettingsDefaults.GlobalIlluminationWorldSpace.BindingKey;
    private static string K_GI_WORLD_LEVELS => BasisSettingsDefaults.GlobalIlluminationWorldLevels.BindingKey;
    private static string K_GI_WORLD_VOXEL_SIZE => BasisSettingsDefaults.GlobalIlluminationWorldVoxelSize.BindingKey;
    private static string K_GI_SKINNED => BasisSettingsDefaults.GlobalIlluminationSkinnedMeshes.BindingKey;
    private static string K_GI_LAYERS => BasisSettingsDefaults.GlobalIlluminationLayers.BindingKey;
    private static string K_GI_OBSCURANCE_RADIUS => BasisSettingsDefaults.GlobalIlluminationObscuranceRadius.BindingKey;
    private static string K_GI_FADE_DISTANCE => BasisSettingsDefaults.GlobalIlluminationFadeDistance.BindingKey;
    private static string K_GI_NORMAL_BIAS => BasisSettingsDefaults.GlobalIlluminationNormalBias.BindingKey;
    private static string K_GI_DISTANCE_BIAS => BasisSettingsDefaults.GlobalIlluminationDistanceBias.BindingKey;
    private static string K_GI_BOUNCE_THRESHOLD => BasisSettingsDefaults.GlobalIlluminationBounceThreshold.BindingKey;
    private static string K_GI_FIREFLY_CLAMP => BasisSettingsDefaults.GlobalIlluminationFireflyClamp.BindingKey;
    private static string K_GI_QUALITY => BasisSettingsDefaults.GlobalIlluminationQuality.BindingKey;
    private static string K_GI_RESOLUTION => BasisSettingsDefaults.GlobalIlluminationResolution.BindingKey;
    private static string K_GI_FALLBACK => BasisSettingsDefaults.GlobalIlluminationFallback.BindingKey;
    private static string K_GI_PATH_TRACER_BACKEND => BasisSettingsDefaults.GlobalIlluminationPathTracerBackend.BindingKey;
    private static string K_GI_PATH_TRACER_GPU => BasisSettingsDefaults.GlobalIlluminationPathTracerGpu.BindingKey;
    private static string K_GI_PATH_TRACER_IN_PROCESS => BasisSettingsDefaults.GlobalIlluminationPathTracerInProcess.BindingKey;
    private static string K_GI_PATH_TRACER_RAYS => BasisSettingsDefaults.GlobalIlluminationPathTracerRays.BindingKey;
    private static string K_GI_PATH_TRACER_AVATAR_RAYS => BasisSettingsDefaults.GlobalIlluminationPathTracerAvatarRays.BindingKey;
    private static string K_GI_PATH_TRACER_RESTIR => BasisSettingsDefaults.GlobalIlluminationPathTracerRestir.BindingKey;
    private static string K_GI_IGNORE_BAKED_EMISSION => BasisSettingsDefaults.GlobalIlluminationIgnoreBakedEmission.BindingKey;
    private static string K_GI_LIGHTMAPPED_RECEIVE => BasisSettingsDefaults.GlobalIlluminationLightmappedReceive.BindingKey;
    private static string K_GI_INTENSITY => BasisSettingsDefaults.GlobalIlluminationIntensity.BindingKey;
    private static string K_GI_SATURATION => BasisSettingsDefaults.GlobalIlluminationSaturation.BindingKey;
    private static string K_GI_OBSCURANCE => BasisSettingsDefaults.GlobalIlluminationObscurance.BindingKey;
    private static string K_GI_RAY_LENGTH => BasisSettingsDefaults.GlobalIlluminationRayLength.BindingKey;
    private static string K_GI_TEMPORAL_RESPONSE => BasisSettingsDefaults.GlobalIlluminationTemporalResponse.BindingKey;
    private static string K_GI_TEMPORAL_FILTER => BasisSettingsDefaults.GlobalIlluminationTemporalFilter.BindingKey;
    private static string K_GI_WIDE_BLUR => BasisSettingsDefaults.GlobalIlluminationWideBlur.BindingKey;
    private static string K_GI_ALTERNATE_EYES => BasisSettingsDefaults.GlobalIlluminationAlternateEyes.BindingKey;
    private static string K_GI_WORLD_REFLECTIONS => BasisSettingsDefaults.GlobalIlluminationWorldReflections.BindingKey;
    private static string K_GI_RAY_REUSE => BasisSettingsDefaults.GlobalIlluminationRayReuse.BindingKey;
    private static string K_GI_EMITTERS => BasisSettingsDefaults.GlobalIlluminationEmitters.BindingKey;
    private static string K_GI_EMITTER_INTENSITY => BasisSettingsDefaults.GlobalIlluminationEmitterIntensity.BindingKey;
    private static string K_GI_REFLECTION_PROBES => BasisSettingsDefaults.GlobalIlluminationReflectionProbes.BindingKey;
    private static string K_GI_MIRRORS => BasisSettingsDefaults.GlobalIlluminationMirrors.BindingKey;
    private static string K_GI_SPECULAR => BasisSettingsDefaults.GlobalIlluminationSpecular.BindingKey;
    private static string K_GI_SPECULAR_INTENSITY => BasisSettingsDefaults.GlobalIlluminationSpecularIntensity.BindingKey;
    private static string K_GI_SPECULAR_MAX_ROUGHNESS => BasisSettingsDefaults.GlobalIlluminationSpecularMaxRoughness.BindingKey;
    private static string K_GI_SPECULAR_RAY_LENGTH => BasisSettingsDefaults.GlobalIlluminationSpecularRayLength.BindingKey;
    private static string K_GI_SPECULAR_FADE_DISTANCE => BasisSettingsDefaults.GlobalIlluminationSpecularFadeDistance.BindingKey;
    private static string K_GI_DEBUG_VIEW => BasisSettingsDefaults.DevGiDebugView.BindingKey;
    private static string K_GI_SOLUTION => BasisSettingsDefaults.GlobalIlluminationSolution.BindingKey;
    private static string K_REFLECTIONS_SOLUTION => BasisSettingsDefaults.ReflectionsSolution.BindingKey;
    private static string K_REFLECTIONS_MODE => BasisSettingsDefaults.ReflectionsMode.BindingKey;

    public override void Awake()
    {
        base.Awake();
        instance = this;
        BasisGlobalIlluminationFeature.CameraFilter = AcceptsCamera;
        BasisGlobalIlluminationPass.WorldAnchor = IsWorldAnchor;
        BasisReflectionFeature.CameraFilter = AcceptsCamera;
        BasisGlobalIlluminationFeature.KeepRenderingWithDebugger = true;
        BasisExternalRayTracer.SetBackend(ReadPathTracerVulkan(BasisSettingsDefaults.GlobalIlluminationPathTracerBackend.RawValue));
        BasisExternalRayTracer.SetAdapter(BasisSettingsDefaults.GlobalIlluminationPathTracerGpu.RawValue);
        BasisExternalRayTracer.SetInProcess(BasisSettingsDefaults.GlobalIlluminationPathTracerInProcess.RawValue);
        BasisExternalRayTracer.QueryAdapters();
        BasisExternalRayTracer.RayCount = ReadPathTracerRays(BasisSettingsDefaults.GlobalIlluminationPathTracerRays.RawValue);
        BasisExternalRayTracer.AvatarRayCount = ReadPathTracerRays(BasisSettingsDefaults.GlobalIlluminationPathTracerAvatarRays.RawValue);
        BasisExternalRayTracer.RestirGI = BasisSettingsDefaults.GlobalIlluminationPathTracerRestir.RawValue;
        ApplyOverride();
    }

    public new void OnDestroy()
    {
        base.OnDestroy();
        RestoreAuthoredFeatureValues();
        if (instance == this)
        {
            BasisGlobalIlluminationFeature.CameraFilter = null;
            BasisGlobalIlluminationPass.WorldAnchor = null;
            BasisReflectionFeature.CameraFilter = null;
            instance = null;
        }
    }

    public static bool AcceptsCamera(Camera camera)
    {
        Camera localCamera = BasisLocalCameraDriver.CameraInstance;
        if (localCamera == null || ReferenceEquals(camera, localCamera))
        {
            return true;
        }
        // Mirrors are not registered by anything - they are created by whatever world the player walked
        // into, not by a Basis system that could announce them - so an allow-list of registered cameras
        // rejects every one of them. That is why a mirror has never shown a bounce. The feature itself
        // decides whether mirrors are wanted; this only stops the allow-list from being the thing that
        // silently answers the question.
        if (BasisGlobalIlluminationFeature.IsMirrorReflection(camera))
        {
            return !suspendedCameras.Contains(camera);
        }
        return registeredCameras.Contains(camera) && !suspendedCameras.Contains(camera);
    }

    public static bool IsCameraRegistered(Camera camera)
    {
        return !(camera is null) && registeredCameras.Contains(camera);
    }

    public static void RegisterCamera(Camera camera)
    {
        if (camera == null)
        {
            return;
        }
        registeredCameras.Add(camera);
        if (instance != null)
        {
            instance.ApplyOverride();
        }
    }

    public static void UnregisterCamera(Camera camera)
    {
        if (camera is null)
        {
            return;
        }
        registeredCameras.Remove(camera);
        suspendedCameras.Remove(camera);
    }

    public static void SuspendCamera(Camera camera, bool suspended)
    {
        if (camera is null)
        {
            return;
        }
        if (suspended)
        {
            suspendedCameras.Add(camera);
        }
        else
        {
            suspendedCameras.Remove(camera);
        }
    }

    /// <summary>
    /// <paramref name="photoOverride"/>, when given, substitutes its fields into the effective
    /// state for exactly the duration of this capture — see <see cref="ApplyOverride"/>, which is
    /// where it is actually applied, so every caller of that method (not just this one) sees a
    /// consistent picture for as long as the capture is open.
    /// </summary>
    public static void BeginCapture(Camera camera, BasisGlobalIlluminationCaptureOverride? photoOverride = null)
    {
        if (instance == null || instance.state.Capture || !IsCameraRegistered(camera))
        {
            return;
        }
        BasisGlobalIlluminationState drawn = instance.Effective(cameraOpen);
        if (!(drawn.Enabled || drawn.Specular))
        {
            return;
        }
        instance.state.Capture = true;
        instance.captureOverride = photoOverride;
        instance.ApplyOverride();
    }

    // The path tracer needs a few frames for a picture of a new size.
    public static bool CaptureIsPathTraced(Camera camera, BasisGlobalIlluminationCaptureOverride? photoOverride = null, bool? light = null)
    {
        if (instance == null || !IsCameraRegistered(camera) || !(light.HasValue ? DrawsLight(light.Value) : instance.state.Enabled))
        {
            return false;
        }
        BasisGlobalIlluminationDiffuseMode mode = photoOverride.HasValue ? ReadDiffuseMode(photoOverride.Value.Mode) : instance.state.Mode;
        return mode == BasisGlobalIlluminationDiffuseMode.PathTracedBaked || mode == BasisGlobalIlluminationDiffuseMode.PathTracedExternal;
    }

    /// <summary>Between <see cref="BeginCapture"/> and <see cref="EndCapture"/>, when the settings hold a photo's own values.</summary>
    public static bool CapturingPhoto => instance != null && instance.state.Capture;

    /// <summary>Whether a photo from this camera has its light or its reflections traced, whatever traces them.</summary>
    public static bool CaptureIsTraced(BasisGlobalIlluminationCaptureOverride? photoOverride, bool? light, bool? reflections)
    {
        if (instance == null || !BasisGlobalIlluminationFeature.SupportsPlatform())
        {
            return false;
        }
        bool drawsLight = light.HasValue ? DrawsLight(light.Value) : instance.state.Enabled;
        if (drawsLight && (photoOverride.HasValue ? ReadDiffuseMode(photoOverride.Value.Mode) : instance.state.Mode) != BasisGlobalIlluminationDiffuseMode.RadianceCascades)
        {
            return true;
        }
        bool drawsReflections = reflections.HasValue ? DrawsReflections(reflections.Value) : photoOverride.HasValue ? DrawsReflections(photoOverride.Value.Specular) : instance.state.Specular;
        return drawsReflections && instance.state.ReflectionsMode == BasisGlobalIlluminationMode.RayTraced;
    }

    public static bool CaptureLightPending(Camera camera, out bool render)
    {
        BasisExternalRayTracer.CaptureLight light = BasisExternalRayTracer.CaptureLightOf(camera);
        render = light == BasisExternalRayTracer.CaptureLight.Missing;
        return render || light == BasisExternalRayTracer.CaptureLight.Waiting;
    }

    public static void EndCapture()
    {
        if (instance == null || !instance.state.Capture)
        {
            return;
        }
        instance.state.Capture = false;
        instance.captureOverride = null;
        instance.ApplyOverride();
    }

    private static readonly int WorldParams = Shader.PropertyToID("_BasisGIWorldParams"), WorldSpecularParams = Shader.PropertyToID("_BasisGIWorldSpecularParams");
    [NoAutoStaticsCleanup] private static readonly BasisGlobalIlluminationSettings cameraSettings = new BasisGlobalIlluminationSettings(), playerSettings = new BasisGlobalIlluminationSettings();
    private static Camera openCamera;
    private static bool cameraOpen, cameraReady;
    private static bool? cameraLight, cameraReflections;
    private static BasisGlobalIlluminationCaptureOverride? cameraLook;
    private static BasisGlobalIlluminationState cameraState;

    /// <summary>Whether this device can draw global illumination for one camera, whatever the player's settings say.</summary>
    public static bool CanDrawLight => BasisGlobalIlluminationFeature.SupportsPlatform() && (FindFeature() != null || BasisLightingSolutions.PicksUnityGlobalIllumination(BasisSettingsDefaults.GlobalIlluminationSolution.RawValue));
    /// <summary>See <see cref="CanDrawLight"/>.</summary>
    public static bool CanDrawReflections => BasisGlobalIlluminationFeature.SupportsPlatform() && (FindReflectionFeature() != null || BasisLightingSolutions.PicksUnityReflections(BasisSettingsDefaults.ReflectionsSolution.RawValue));

    private static bool DrawsLight(bool wanted) => wanted && !BasisLightingSolutions.PicksUnityGlobalIllumination(BasisSettingsDefaults.GlobalIlluminationSolution.RawValue);
    private static bool DrawsReflections(bool wanted) => wanted && !BasisLightingSolutions.PicksUnityReflections(BasisSettingsDefaults.ReflectionsSolution.RawValue);

    /// <summary>
    /// Gives one camera its own answer until <see cref="EndCamera"/>, called around that camera's render only:
    /// null follows the player's settings. The values are worked out once and swapped in whole after that.
    /// </summary>
    public static void BeginCamera(Camera camera, bool? light, bool? reflections, BasisGlobalIlluminationCaptureOverride? look)
    {
        if (instance == null || cameraOpen || instance.state.Capture || !IsCameraRegistered(camera) || !(light.HasValue || reflections.HasValue))
        {
            return;
        }
        if (!cameraReady || !ReferenceEquals(openCamera, camera) || cameraLight != light || cameraReflections != reflections)
        {
            openCamera = camera;
            cameraLight = light;
            cameraReflections = reflections;
            cameraLook = light == true ? look : null;
            cameraState = instance.Effective(true);
            cameraSettings.CopyFrom(BasisGlobalIlluminationSettings.Current);
            Apply(cameraSettings, cameraState);
            cameraReady = true;
        }
        playerSettings.CopyFrom(BasisGlobalIlluminationSettings.Current);
        BasisGlobalIlluminationSettings.Current.CopyFrom(cameraSettings);
        cameraOpen = true;
        instance.ApplyFeature(cameraState);
    }

    public static void EndCamera()
    {
        if (!cameraOpen)
        {
            return;
        }
        cameraOpen = false;
        BasisGlobalIlluminationSettings.Current.CopyFrom(playerSettings);
        if (instance == null)
        {
            return;
        }
        instance.ApplyFeature(instance.state);
        // The world's light is kept up by whoever draws it. Left behind it would light the player's own reflections.
        if (cameraState.Enabled && !instance.state.Enabled)
        {
            Shader.SetGlobalVector(WorldParams, Vector4.zero);
            Shader.SetGlobalVector(WorldSpecularParams, Vector4.zero);
        }
    }

    /// <summary>The next <see cref="BeginCamera"/> works the camera's values out again.</summary>
    public static void ForgetCamera() => cameraReady = false;

    /// <summary>Hands back what only a camera's own choice still held. Not during a render.</summary>
    public static void ReleaseCamera()
    {
        EndCamera();
        cameraReady = false;
        openCamera = null;
        cameraLook = null;
        if (instance == null || instance.state.Enabled || instance.state.Specular)
        {
            return;
        }
        BasisGlobalIlluminationHistory.ReleaseAll();
        BasisGlobalIlluminationPass.ReleaseWorld();
        BasisGlobalIlluminationRayTracer.Release();
    }

    public override void ValidSettingsChange(string matchedSettingName, string optionValue)
    {
        if (matchedSettingName == K_USE_GI) { state.Enabled = optionValue == "true" && !BasisLightingSolutions.PicksUnityGlobalIllumination(BasisSettingsDefaults.GlobalIlluminationSolution.RawValue); }
        else if (matchedSettingName == K_GI_SOLUTION) { state.Enabled = BasisSettingsDefaults.UseGlobalIllumination.RawValue && !BasisLightingSolutions.PicksUnityGlobalIllumination(optionValue); }
        else if (matchedSettingName == K_REFLECTIONS_SOLUTION) { state.Specular = BasisSettingsDefaults.GlobalIlluminationSpecular.RawValue && !BasisLightingSolutions.PicksUnityReflections(optionValue); }
        else if (matchedSettingName == K_REFLECTIONS_MODE) { state.ReflectionsMode = ReadMode(optionValue); }
        else if (matchedSettingName == K_GI_MODE) { state.Mode = ReadDiffuseMode(optionValue); }
        else if (matchedSettingName == K_GI_CASCADE_OVERRIDE) { state.CascadeOverride = optionValue == "true"; }
        else if (matchedSettingName == K_GI_CASCADE_COUNT)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.CascadeCount = value;
        }
        else if (matchedSettingName == K_GI_CASCADE_SPACING) { state.CascadeSpacing = optionValue; }
        else if (matchedSettingName == K_GI_CASCADE_STEPS)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.CascadeSteps = value;
        }
        else if (matchedSettingName == K_GI_CASCADE_MERGE_FIX) { state.CascadeMergeFix = optionValue == "true"; }
        else if (matchedSettingName == K_GI_WORLD_SPACE) { state.WorldSpace = optionValue == "true"; }
        else if (matchedSettingName == K_GI_WORLD_LEVELS)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.WorldLevels = value;
        }
        else if (matchedSettingName == K_GI_WORLD_VOXEL_SIZE)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.WorldVoxelSize = value;
        }
        else if (matchedSettingName == K_GI_SKINNED) { state.SkinnedMeshes = ReadSkinnedMode(optionValue); }
        else if (matchedSettingName == K_GI_LAYERS) { state.Layers = optionValue; }
        else if (matchedSettingName == K_GI_OBSCURANCE_RADIUS)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.ObscuranceRadius = value;
        }
        else if (matchedSettingName == K_GI_FADE_DISTANCE)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.FadeDistance = value;
        }
        else if (matchedSettingName == K_GI_NORMAL_BIAS)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.NormalBias = value;
        }
        else if (matchedSettingName == K_GI_DISTANCE_BIAS)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.DistanceBias = value;
        }
        else if (matchedSettingName == K_GI_BOUNCE_THRESHOLD)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.BounceThreshold = value;
        }
        else if (matchedSettingName == K_GI_FIREFLY_CLAMP)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.FireflyClamp = value;
        }
        else if (matchedSettingName == K_GI_QUALITY) { state.Quality = ReadQuality(optionValue); }
        else if (matchedSettingName == K_GI_RESOLUTION) { state.Resolution = ReadResolution(optionValue); }
        else if (matchedSettingName == K_GI_FALLBACK) { state.Fallback = ReadFallback(optionValue); }
        else if (matchedSettingName == K_GI_PATH_TRACER_BACKEND) { BasisExternalRayTracer.SetBackend(ReadPathTracerVulkan(optionValue)); }
        else if (matchedSettingName == K_GI_PATH_TRACER_GPU) { BasisExternalRayTracer.SetAdapter(optionValue); }
        else if (matchedSettingName == K_GI_PATH_TRACER_IN_PROCESS) { BasisExternalRayTracer.SetInProcess(optionValue == "true"); }
        else if (matchedSettingName == K_GI_PATH_TRACER_RAYS) { BasisExternalRayTracer.RayCount = ReadPathTracerRays(optionValue); }
        else if (matchedSettingName == K_GI_PATH_TRACER_AVATAR_RAYS) { BasisExternalRayTracer.AvatarRayCount = ReadPathTracerRays(optionValue); }
        else if (matchedSettingName == K_GI_PATH_TRACER_RESTIR) { BasisExternalRayTracer.RestirGI = optionValue == "true"; }
        else if (matchedSettingName == K_GI_IGNORE_BAKED_EMISSION) { state.IgnoreBakedEmission = optionValue == "true"; }
        else if (matchedSettingName == K_GI_LIGHTMAPPED_RECEIVE)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.LightmappedReceive = value;
        }
        else if (matchedSettingName == K_GI_TEMPORAL_FILTER) { state.TemporalFilter = optionValue == "true"; }
        else if (matchedSettingName == K_GI_WIDE_BLUR) { state.WideBlur = optionValue == "true"; }
        else if (matchedSettingName == K_GI_ALTERNATE_EYES) { state.AlternateEyes = optionValue == "true"; }
        else if (matchedSettingName == K_GI_WORLD_REFLECTIONS) { state.WorldReflections = optionValue == "true"; }
        else if (matchedSettingName == K_GI_RAY_REUSE) { state.RayReuse = optionValue == "true"; }
        else if (matchedSettingName == K_GI_EMITTERS) { state.Emitters = optionValue == "true"; }
        else if (matchedSettingName == K_GI_REFLECTION_PROBES) { state.ReflectionProbes = optionValue == "true"; }
        else if (matchedSettingName == K_GI_MIRRORS) { state.Mirrors = optionValue == "true"; }
        else if (matchedSettingName == K_GI_SPECULAR) { state.Specular = optionValue == "true" && !BasisLightingSolutions.PicksUnityReflections(BasisSettingsDefaults.ReflectionsSolution.RawValue); }
        else if (matchedSettingName == K_GI_SPECULAR_INTENSITY)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.SpecularIntensity = value;
        }
        else if (matchedSettingName == K_GI_SPECULAR_MAX_ROUGHNESS)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.SpecularMaxRoughness = value;
        }
        else if (matchedSettingName == K_GI_SPECULAR_RAY_LENGTH)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.SpecularRayLength = value;
        }
        else if (matchedSettingName == K_GI_SPECULAR_FADE_DISTANCE)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.SpecularFadeDistance = value;
        }
        else if (matchedSettingName == K_GI_DEBUG_VIEW)
        {
            BasisGlobalIlluminationFeature feature = FindFeature();
            if (feature != null) { feature.DebugView = ReadDebugView(optionValue); }
            return;
        }
        else if (matchedSettingName == K_GI_INTENSITY)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.Intensity = value;
        }
        else if (matchedSettingName == K_GI_SATURATION)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.Saturation = value;
        }
        else if (matchedSettingName == K_GI_OBSCURANCE)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.Obscurance = value;
        }
        else if (matchedSettingName == K_GI_RAY_LENGTH)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.RayLength = value;
        }
        else if (matchedSettingName == K_GI_TEMPORAL_RESPONSE)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.TemporalResponse = value;
        }
        else if (matchedSettingName == K_GI_EMITTER_INTENSITY)
        {
            if (!SliderReadOption(optionValue, out float value)) { return; }
            state.EmitterIntensity = value;
        }
        else
        {
            return;
        }
        ApplyOverride();
    }

    public override void ChangedSettings()
    {
        bool capture = state.Capture;
        state = BasisGlobalIlluminationState.FromSettings();
        state.Capture = capture;
        BasisGlobalIlluminationFeature debugTarget = FindFeature();
        if (debugTarget != null)
        {
            debugTarget.DebugView = ReadDebugView(BasisSettingsDefaults.DevGiDebugView.RawValue);
        }
        ApplyOverride();
    }

    /// <summary>
    /// Which gather the effect runs. A GPU with no ray tracing backend still reports Ray Traced here - the
    /// remembered rather than rewritten under them.
    /// </summary>
    public static BasisGlobalIlluminationDiffuseMode ReadDiffuseMode(string optionValue)
    {
        string lowered = optionValue?.ToLowerInvariant();
        if (lowered == "path traced (baked)" || lowered == "pathtracedbaked" || lowered == "path traced" || lowered == "pathtraced" || lowered == "path traced (avatars)" || lowered == "pathtracedavatars") { return BasisGlobalIlluminationDiffuseMode.PathTracedBaked; }
        return ReadMode(optionValue) == BasisGlobalIlluminationMode.RayTraced ? BasisGlobalIlluminationDiffuseMode.RayTraced : BasisGlobalIlluminationDiffuseMode.RadianceCascades;
    }

    public static int ReadCascadeSpacing(string optionValue)
    {
        return int.TryParse(optionValue, out int spacing) && System.Array.IndexOf(CascadeSpacingOptions, optionValue) >= 0 ? spacing : 2;
    }

    public static bool IsWorldAnchor(Camera camera)
    {
        Camera localCamera = BasisLocalCameraDriver.CameraInstance;
        // With the effect on for one camera alone that camera is the only one left to keep the world's light up.
        return localCamera == null || ReferenceEquals(camera, localCamera) || (cameraOpen && ReferenceEquals(camera, openCamera) && instance != null && !instance.state.Enabled);
    }

    public static BasisGlobalIlluminationMode ReadMode(string optionValue)
    {
        switch (optionValue?.ToLowerInvariant())
        {
            case "ray traced":
            case "raytraced": return BasisGlobalIlluminationMode.RayTraced;
            default: return BasisGlobalIlluminationMode.ScreenSpace;
        }
    }

    /// <summary>
    /// Static and Dynamic still read, because a settings file written before they were removed keeps
    /// saying one of them for as long as that file survives. Both meant "put avatars in the trace", which
    /// is what Proxy does now, so they land there rather than on Off - answering Off would quietly take
    /// the bounce off avatars away from everyone who had asked for it.
    /// </summary>
    /// <summary>
    /// Which layers the ray traced path walks, as the three sets a player can actually tell apart. Anything
    /// finer belongs on the renderer feature, where a full mask field already exists.
    ///
    /// The default is the widest set, because that is what the trace walked before this was a choice and
    /// bounce light off the room is most of what the effect is for.
    /// </summary>
    public static LayerMask ReadLayers(string optionValue)
    {
        switch (optionValue?.ToLowerInvariant())
        {
            case "avatars":
            case "avatar glow": return BasisGlobalIlluminationSettings.AvatarLayers();
            case "world": return BasisGlobalIlluminationSettings.WorldLayers();
            default: return BasisGlobalIlluminationSettings.DefaultRayTracedLayers();
        }
    }

    public static bool ReadAvatarGlowOnly(string optionValue) => string.Equals(optionValue, LayersOptions[3], System.StringComparison.OrdinalIgnoreCase);

    public static BasisGlobalIlluminationRaySkinnedMode ReadSkinnedMode(string optionValue)
    {
        switch (optionValue?.ToLowerInvariant())
        {
            case "off": return BasisGlobalIlluminationRaySkinnedMode.Off;
            default: return BasisGlobalIlluminationRaySkinnedMode.Proxy;
        }
    }

    public static BasisGlobalIlluminationQuality ReadQuality(string optionValue)
    {
        switch (optionValue?.ToLowerInvariant())
        {
            case "low": return BasisGlobalIlluminationQuality.Low;
            case "high": return BasisGlobalIlluminationQuality.High;
            case "ultra": return BasisGlobalIlluminationQuality.Ultra;
            default: return BasisGlobalIlluminationQuality.Medium;
        }
    }

    public static BasisGlobalIlluminationResolution ReadResolution(string optionValue)
    {
        switch (optionValue?.ToLowerInvariant())
        {
            case "full": return BasisGlobalIlluminationResolution.Full;
            case "85": return BasisGlobalIlluminationResolution.Percent85;
            case "75": return BasisGlobalIlluminationResolution.Percent75;
            case "67": return BasisGlobalIlluminationResolution.Percent67;
            case "third": return BasisGlobalIlluminationResolution.Third;
            case "quarter": return BasisGlobalIlluminationResolution.Quarter;
            default: return BasisGlobalIlluminationResolution.Half;
        }
    }

    public static bool ReadPathTracerVulkan(string optionValue) => string.Equals(optionValue, "vulkan", System.StringComparison.OrdinalIgnoreCase);

    public static int ReadPathTracerRays(string optionValue) => int.TryParse(optionValue, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int rays) && rays > 0 ? rays : 0;

    public static BasisGlobalIlluminationFallback ReadFallback(string optionValue)
    {
        switch (optionValue?.ToLowerInvariant())
        {
            case "none": return BasisGlobalIlluminationFallback.None;
            case "sky": return BasisGlobalIlluminationFallback.Sky;
            default: return BasisGlobalIlluminationFallback.ReflectionProbe;
        }
    }

    public static BasisGlobalIlluminationDebugView ReadDebugView(string optionValue)
    {
        switch (optionValue?.ToLowerInvariant())
        {
            case "indirect": return BasisGlobalIlluminationDebugView.Indirect;
            case "obscurance": return BasisGlobalIlluminationDebugView.Obscurance;
            case "normals": return BasisGlobalIlluminationDebugView.Normals;
            case "ray hits": return BasisGlobalIlluminationDebugView.RayHits;
            case "indirect only": return BasisGlobalIlluminationDebugView.IndirectOnly;
            case "surface colour": return BasisGlobalIlluminationDebugView.SurfaceColour;
            default: return BasisGlobalIlluminationDebugView.None;
        }
    }

    public void ApplyOverride()
    {
        BasisGlobalIlluminationState effective = Effective(cameraOpen);
        cameraReady = false;
        Apply(BasisGlobalIlluminationSettings.Current, effective);
        ApplyFeature(effective);
    }

    private BasisGlobalIlluminationState Effective(bool forCamera)
    {
        BasisGlobalIlluminationState effective = state;
        BasisGlobalIlluminationCaptureOverride? look = effective.Capture ? captureOverride : forCamera ? cameraLook : null;
        if (look.HasValue)
        {
            BasisGlobalIlluminationCaptureOverride o = look.Value;
            effective.Mode = ReadDiffuseMode(o.Mode);
            effective.SkinnedMeshes = ReadSkinnedMode(o.SkinnedMeshes);
            effective.Layers = o.Layers;
            effective.Quality = ReadQuality(o.Quality);
            effective.Fallback = ReadFallback(o.Fallback);
            effective.IgnoreBakedEmission = o.IgnoreBakedEmission;
            effective.Intensity = o.Intensity;
            effective.Saturation = o.Saturation;
            effective.Obscurance = o.Obscurance;
            effective.RayLength = o.RayLength;
            effective.WideBlur = o.WideBlur;
            effective.AlternateEyes = o.AlternateEyes;
            effective.WorldReflections = o.WorldReflections;
            effective.RayReuse = o.RayReuse;
            effective.Emitters = o.Emitters;
            effective.EmitterIntensity = o.EmitterIntensity;
            effective.Specular = o.Specular && !BasisLightingSolutions.PicksUnityReflections(BasisSettingsDefaults.ReflectionsSolution.RawValue);
            effective.ObscuranceRadius = o.ObscuranceRadius;
            effective.FadeDistance = o.FadeDistance;
            effective.NormalBias = o.NormalBias;
            effective.DistanceBias = o.DistanceBias;
            effective.BounceThreshold = o.BounceThreshold;
            effective.FireflyClamp = o.FireflyClamp;
            effective.ReflectionProbes = o.ReflectionProbes;
            effective.Mirrors = o.Mirrors;
        }
        if (forCamera)
        {
            effective.Enabled = cameraLight.HasValue ? DrawsLight(cameraLight.Value) : effective.Enabled;
            effective.Specular = cameraReflections.HasValue ? DrawsReflections(cameraReflections.Value) : effective.Specular;
        }
        return effective;
    }


    /// <summary>
    /// Pushes the renderer-level options onto the feature itself, and the master switch onto the feature's
    /// own active flag. Turning the feature off is what actually stops the effect: the volume stack only
    /// decides what the feature does once URP has already called into it, so a profile the player's volume
    /// never reaches can hold the effect on by itself.
    /// </summary>
    public void ApplyFeature(BasisGlobalIlluminationState effective)
    {
        BasisGlobalIlluminationFeature feature = FindFeature();
        BasisReflectionFeature reflections = FindReflectionFeature();
        RememberAuthoredFeatureValues(feature, reflections);
        Apply(feature, effective.Enabled, effective.ReflectionProbes, effective.Mirrors);
        Apply(reflections, effective.Specular, effective.ReflectionProbes, effective.Mirrors);
    }

    // The feature is a sub-asset of the renderer, not a scene object, so writing to it in the editor
    // edits the project. The authored values are kept so play mode leaves the asset as it found it.
    private bool hasAuthoredFeatureValues;
    private bool authoredActive;
    private bool authoredReflectionProbes;
    private bool authoredMirrors;
    private bool hasAuthoredReflectionValues;
    private bool authoredReflectionsActive;
    private bool authoredReflectionsProbes;
    private bool authoredReflectionsMirrors;

    private void RememberAuthoredFeatureValues(BasisGlobalIlluminationFeature feature, BasisReflectionFeature reflections)
    {
        if (!hasAuthoredFeatureValues && feature != null)
        {
            hasAuthoredFeatureValues = true;
            authoredActive = feature.isActive;
            authoredReflectionProbes = feature.ReflectionProbes;
            authoredMirrors = feature.Mirrors;
        }
        if (!hasAuthoredReflectionValues && reflections != null)
        {
            hasAuthoredReflectionValues = true;
            authoredReflectionsActive = reflections.isActive;
            authoredReflectionsProbes = reflections.ReflectionProbes;
            authoredReflectionsMirrors = reflections.Mirrors;
        }
    }

    public void RestoreAuthoredFeatureValues()
    {
        if (hasAuthoredFeatureValues)
        {
            hasAuthoredFeatureValues = false;
            Apply(FindFeature(), authoredActive, authoredReflectionProbes, authoredMirrors);
        }
        if (hasAuthoredReflectionValues)
        {
            hasAuthoredReflectionValues = false;
            Apply(FindReflectionFeature(), authoredReflectionsActive, authoredReflectionsProbes, authoredReflectionsMirrors);
        }
    }

    public static void Apply(BasisGlobalIlluminationFeature feature, bool enabled, bool reflectionProbes, bool mirrors)
    {
        if (feature == null)
        {
            return;
        }
        feature.ReflectionProbes = reflectionProbes;
        feature.Mirrors = mirrors;
        if (feature.isActive != enabled)
        {
            feature.SetActive(enabled);
        }
    }

    public static void Apply(BasisReflectionFeature feature, bool enabled, bool reflectionProbes, bool mirrors)
    {
        if (feature == null)
        {
            return;
        }
        feature.ReflectionProbes = reflectionProbes;
        feature.Mirrors = mirrors;
        if (feature.isActive != enabled)
        {
            feature.SetActive(enabled);
        }
    }

    /// <summary>
    /// The global illumination feature on the active pipeline asset, or null when the platform's renderer
    /// does not carry one (Android ships without it).
    /// </summary>
    public static BasisGlobalIlluminationFeature FindFeature()
    {
        return FindFeature(QualitySettings.renderPipeline as UniversalRenderPipelineAsset)
            ?? FindFeature(GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)
            ?? FindFeature(GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset);
    }

    public static BasisReflectionFeature FindReflectionFeature()
    {
        return FindFeature<BasisReflectionFeature>(QualitySettings.renderPipeline as UniversalRenderPipelineAsset)
            ?? FindFeature<BasisReflectionFeature>(GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)
            ?? FindFeature<BasisReflectionFeature>(GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset);
    }

    public static BasisGlobalIlluminationFeature FindFeature(UniversalRenderPipelineAsset asset)
    {
        return FindFeature<BasisGlobalIlluminationFeature>(asset);
    }

    public static T FindFeature<T>(UniversalRenderPipelineAsset asset) where T : ScriptableRendererFeature
    {
        if (asset == null)
        {
            return null;
        }
        ReadOnlySpan<ScriptableRendererData> renderers = asset.rendererDataList;
        for (int Index = 0; Index < renderers.Length; Index++)
        {
            ScriptableRendererData data = renderers[Index];
            if (data == null)
            {
                continue;
            }
            List<ScriptableRendererFeature> features = data.rendererFeatures;
            for (int Feature = 0; Feature < features.Count; Feature++)
            {
                if (features[Feature] is T match)
                {
                    return match;
                }
            }
        }
        return null;
    }

    public static void Apply(BasisGlobalIlluminationSettings target, BasisGlobalIlluminationState state)
    {
        if (target == null)
        {
            return;
        }

        target.enable = state.Enabled;
        target.ClearPhoto();

        // into the acceleration structure is what makes it cost that on a busy instance, so both are the
        // player's call.
        target.mode = state.Mode;
        target.cascadeOverride = state.CascadeOverride;
        target.cascadeCount = Mathf.RoundToInt(Mathf.Clamp(state.CascadeCount, BasisSettingsDefaults.GI_CASCADE_COUNT_MIN, BasisSettingsDefaults.GI_CASCADE_COUNT_MAX));
        target.cascadeSpacing = ReadCascadeSpacing(state.CascadeSpacing);
        target.cascadeSteps = Mathf.RoundToInt(Mathf.Clamp(state.CascadeSteps, BasisSettingsDefaults.GI_CASCADE_STEPS_MIN, BasisSettingsDefaults.GI_CASCADE_STEPS_MAX));
        target.mergeFix = state.CascadeMergeFix;
        target.worldSpace = state.WorldSpace;
        target.worldLevels = Mathf.RoundToInt(Mathf.Clamp(state.WorldLevels, BasisSettingsDefaults.GI_WORLD_LEVELS_MIN, BasisSettingsDefaults.GI_WORLD_LEVELS_MAX));
        target.worldVoxelSize = Mathf.Clamp(state.WorldVoxelSize, BasisSettingsDefaults.GI_WORLD_VOXEL_SIZE_MIN, BasisSettingsDefaults.GI_WORLD_VOXEL_SIZE_MAX);
        target.rayTracedSkinnedMeshes = state.SkinnedMeshes;
        // Only traced light can come from the glow alone; the other modes keep bouncing the whole room.
        bool traced = target.IsRayTraced() || target.IsExternal();
        string layers = !traced && ReadAvatarGlowOnly(state.Layers) ? LayersOptions[2] : state.Layers;
        target.rayTracedLayerMask = ReadLayers(layers);
        target.avatarGlowOnly = ReadAvatarGlowOnly(layers);

        // Independent of Mode by design (see BasisGlobalIlluminationSettings.specular) - a reflection is
        // Mode still decides the backend: Ray Traced walks the shared acceleration structure, Screen
        // Space (and any GPU without ray tracing) walks the depth buffer against the previous frame.
        target.specular = state.Specular;
        target.specularMode = state.ReflectionsMode;
        target.specularIntensity = Mathf.Clamp(state.SpecularIntensity, BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MIN, BasisSettingsDefaults.GI_SPECULAR_INTENSITY_MAX);
        target.specularMaxRoughness = Mathf.Clamp(state.SpecularMaxRoughness, BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MIN, BasisSettingsDefaults.GI_SPECULAR_MAX_ROUGHNESS_MAX);
        target.specularRayLength = Mathf.Clamp(state.SpecularRayLength, BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MIN, BasisSettingsDefaults.GI_SPECULAR_RAY_LENGTH_MAX);
        target.specularFadeDistance = Mathf.Clamp(state.SpecularFadeDistance, BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MIN, BasisSettingsDefaults.GI_SPECULAR_FADE_DISTANCE_MAX);

        // The tracing internals. Clamp() below holds every one of them inside its documented range, so a
        // hand edited settings file cannot hand the tracer a radius of zero or a bias of a metre.
        target.obscuranceRadius = state.ObscuranceRadius;
        target.fadeDistance = state.FadeDistance;
        target.rayTracedNormalBias = state.NormalBias;
        target.rayDistanceBias = state.DistanceBias;
        target.rayBounceThreshold = state.BounceThreshold;
        target.fireflyClamp = state.FireflyClamp;

        target.quality = state.Quality;
        target.resolution = state.Capture ? BasisGlobalIlluminationResolution.Full : state.Resolution;

        // A photo is a single frame, so the temporal filter has nothing to accumulate from and the ray
        // budget is the only thing that decides how clean it is.
        target.overrideQualityCounts = state.Capture;
        target.rayCount = CaptureRayCount;
        target.rayMaxSteps = CaptureRaySteps;

        target.fallback = state.Fallback;

        // The player-facing toggle is framed as "ignore" (double up the bounce); the field it drives is
        // framed as "respect" (do not double count). Same bit, opposite polarity.
        target.respectBakedEmission = !state.IgnoreBakedEmission;

        // The receiving half of the same double-count: how much of the effect a lightmapped surface keeps.
        target.lightmappedReceive = Mathf.Clamp(state.LightmappedReceive, BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MIN, BasisSettingsDefaults.GI_LIGHTMAPPED_RECEIVE_MAX);

        // Clamped to the range the SLIDER advertises, which is narrower than the range the value itself
        // permits - Max Ray Length is the clearest case, 64 on the panel against a 128 ceiling on the
        // field. Clamp() below is the backstop for anything that never came through a slider; this is
        // what stops a hand-edited settings file handing the player a value their panel cannot show.
        target.intensity = Mathf.Clamp(state.Intensity, BasisSettingsDefaults.GI_INTENSITY_MIN, BasisSettingsDefaults.GI_INTENSITY_MAX);
        target.saturation = Mathf.Clamp(state.Saturation, BasisSettingsDefaults.GI_SATURATION_MIN, BasisSettingsDefaults.GI_SATURATION_MAX);
        target.obscuranceIntensity = Mathf.Clamp(state.Obscurance, BasisSettingsDefaults.GI_OBSCURANCE_MIN, BasisSettingsDefaults.GI_OBSCURANCE_MAX);
        target.maxRayLength = Mathf.Clamp(state.RayLength, BasisSettingsDefaults.GI_RAY_LENGTH_MIN, BasisSettingsDefaults.GI_RAY_LENGTH_MAX);

        // Temporal accumulation is a comfort setting: at a low response the bounce trails behind anything
        // that moves, so the player's choice is what drives it.
        target.temporalFilter = state.TemporalFilter && !state.Capture;
        target.temporalResponse = Mathf.Clamp(state.TemporalResponse, BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MIN, BasisSettingsDefaults.GI_TEMPORAL_RESPONSE_MAX);

        target.wideBlur = state.WideBlur;
        target.alternateEyes = state.AlternateEyes;
        target.worldReflections = state.WorldReflections;
        target.rayReuse = state.RayReuse;

        target.emitters = state.Emitters;
        target.emitterIntensity = Mathf.Clamp(state.EmitterIntensity, BasisSettingsDefaults.GI_EMITTER_INTENSITY_MIN, BasisSettingsDefaults.GI_EMITTER_INTENSITY_MAX);

        // The sliders carry their own ranges, but a persisted settings file is just text on disk and a
        // hand-edited one reaches here unchecked. One call holds the whole object inside its documented
        // ranges rather than clamping value by value at the twelve call sites that used to.
        target.Clamp();
    }

}
#endif
