using Basis.Scripts.Drivers;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Basis.Scripts.Rendering
{
    // The Sharpening setting for the player's own view while no upscaler sharpens it already. Costs nothing at 0: the camera
    // hook is only installed above it.
    [AutoStaticsCleanup]
    public static partial class BasisSharpening
    {
        private const string ShaderResource = "BasisSharpen";
        private static float strength;
        private static bool sharpUpscale;
        private static bool hooked;
        private static Material material;
        private static BasisSharpeningPass pass;

        public static float Strength => strength;

        // sharpUpscaler: the chosen upscaler sharpens by itself whenever it has something to upscale.
        public static void Set(float value, bool sharpUpscaler)
        {
            strength = Mathf.Clamp01(value);
            sharpUpscale = sharpUpscaler;
            bool wanted = strength > 0f;
            if (wanted == hooked)
            {
                return;
            }
            hooked = wanted;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            if (wanted)
            {
                RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            }
        }

        private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (!BasisLocalCameraDriver.HasInstance || !ReferenceEquals(camera, BasisLocalCameraDriver.CameraInstance))
            {
                return;
            }
            UniversalAdditionalCameraData data = BasisLocalCameraDriver.Instance.CameraData;
            if (data == null || data.scriptableRenderer == null || !EnsureMaterial())
            {
                return;
            }
            pass ??= new BasisSharpeningPass();
            pass.Setup(material, strength, sharpUpscale);
            data.scriptableRenderer.EnqueuePass(pass);
        }

        private static bool EnsureMaterial()
        {
            if (material != null)
            {
                return true;
            }
            Shader shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null || !shader.isSupported)
            {
                BasisDebug.LogWarning("The sharpening shader cannot run here, the picture stays as it is.", BasisDebug.LogTag.Rendering);
                Set(0f, false);
                return false;
            }
            material = CoreUtils.CreateEngineMaterial(shader);
            return true;
        }
    }

    // Ahead of post processing, so bloom, grain and tonemapping are not sharpened.
    public sealed class BasisSharpeningPass : ScriptableRenderPass
    {
        public const float Gain = 2f, Overshoot = 0.5f;
        private static readonly int ParamsId = Shader.PropertyToID("_BasisSharpen");
        private static readonly ProfilingSampler Sampler = new ProfilingSampler("Basis Sharpening");
        private static readonly Vector4 Identity = new Vector4(1f, 1f, 0f, 0f);
        private Material material;
        private float strength;
        private bool sharpUpscale;

        private sealed class PassData
        {
            public TextureHandle source;
            public Material material;
        }

        public BasisSharpeningPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing - 1;
            profilingSampler = Sampler;
            requiresIntermediateTexture = true;
        }

        public void Setup(Material sharpen, float amount, bool sharpUpscaler)
        {
            material = sharpen;
            strength = amount;
            sharpUpscale = sharpUpscaler;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            UniversalCameraData camera = frameData.Get<UniversalCameraData>();
            if (material == null || resources.isActiveTargetBackBuffer || (sharpUpscale && camera.renderScale < 1f))
            {
                return;
            }
            TextureHandle color = resources.activeColorTexture;
            TextureDesc descriptor = renderGraph.GetTextureDesc(color);
            descriptor.name = "_BasisSharpenSource";
            descriptor.msaaSamples = MSAASamples.None;
            descriptor.bindTextureMS = false;
            descriptor.clearBuffer = false;
            descriptor.memoryless = RenderTextureMemoryless.None;
            TextureHandle source = renderGraph.CreateTexture(descriptor);
            material.SetVector(ParamsId, new Vector4(strength * Gain, strength * Overshoot, descriptor.width, descriptor.height));

            // Back into the same target rather than a new one: with MSAA the passes that follow still draw against its depth.
            Record(renderGraph, "Basis Sharpening Source", color, source, null);
            Record(renderGraph, "Basis Sharpening", source, color, material);
        }

        private static void Record(RenderGraph renderGraph, string name, TextureHandle from, TextureHandle to, Material sharpen)
        {
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass(name, out PassData data, Sampler))
            {
                data.source = from;
                data.material = sharpen;
                builder.UseTexture(from, AccessFlags.Read);
                builder.SetRenderAttachment(to, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    if (data.material == null)
                    {
                        Blitter.BlitTexture(context.cmd, data.source, Identity, 0f, false);
                    }
                    else
                    {
                        Blitter.BlitTexture(context.cmd, data.source, Identity, data.material, 0);
                    }
                });
            }
        }
    }
}
