using Basis.BasisUI;
using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Basis.Scripts.BasisSdk.Highlight
{
    /// <summary>
    /// RenderGraph pass implementation for BasisHighlight:
    ///   1. Mask     — draw every active renderer with its override material into
    ///                 a half-res texture: R is the silhouette, G how much it is
    ///                 dimmed, B the grab pulse and A the light around the point
    ///                 aimed at. A mask material that only writes R is therefore
    ///                 simply lit in full.
    ///   2. Dilate   — separable H/V max filter that grows the silhouette by N
    ///                 pixels. (dilated − raw) is the outline ring; because max
    ///                 filtering produces a constant-thickness band, the ring
    ///                 exactly follows the contour, including concave corners
    ///                 (no gaussian iso-line "skipping" across nub junctions).
    ///   3. Glow     — optional separable gaussian on the dilated mask, used as
    ///                 the soft halo trailing outward from the silhouette.
    ///   4. Composite — combine raw, dilated, and glow into a ring + halo and
    ///                 alpha-blend over camera color.
    /// </summary>
    [AutoStaticsCleanup]
    internal partial class BasisHighlightPass : ScriptableRenderPass
    {
        private static readonly int PropMask = Shader.PropertyToID("_BasisHighlightMask");
        private static readonly int PropDilated = Shader.PropertyToID("_BasisHighlightDilated");
        private static readonly int PropColor = Shader.PropertyToID("_BasisHighlightColor");
        private static readonly int PropSoftness = Shader.PropertyToID("_BasisHighlightSoftness");
        private static readonly int PropGlow = Shader.PropertyToID("_BasisHighlightGlow");
        private static readonly int PropInteriorFill = Shader.PropertyToID("_BasisHighlightInteriorFill");
        private static readonly int PropBlurRadius = Shader.PropertyToID("_BasisHighlightBlurRadius");
        private static readonly int PropDilateRadius = Shader.PropertyToID("_BasisHighlightDilateRadius");
        private static readonly int PropContactLight = Shader.PropertyToID("_BasisHighlightContactLight");
        private static readonly int PropPulseFill = Shader.PropertyToID("_BasisHighlightPulseFill");
        private static readonly int PropShade = Shader.PropertyToID("_BasisHighlightShade");
        private static readonly int PropOcclusion = Shader.PropertyToID("_BasisHighlightOcclusion");
        private const string OcclusionKeyword = "_BASIS_HIGHLIGHT_OCCLUSION";
        private const float WidthReferenceHeight = 1440f;
        private const float MaxOutlineRadius = 19f;
        private const float WideOutlineRadius = 4f;
        private const float OctagonAxisShare = 0.4142f;
        private const int MaxGlowIterations = 5;
        private static readonly int PropDebugMode = Shader.PropertyToID("_BasisHighlightDebugMode");

        // Pass indices in BasisHighlightBlur.shader
        private const int PassBlurH = 0;
        private const int PassBlurV = 1;
        private const int PassDilateH = 2;
        private const int PassDilateV = 3;
        private const int PassDilateDiagonalA = 4;
        private const int PassDilateDiagonalB = 5;

        internal static readonly List<BasisHighlightPass> Live = new();

        [NoAutoStaticsCleanup] private static readonly ProfilingSampler samplerHighlight = new ProfilingSampler("BasisHighlight");
        public static float GpuMs => samplerHighlight.gpuElapsedTime;
        public static void SetProfilingEnabled(bool enabled) => samplerHighlight.enableRecording = enabled;

        private readonly BasisHighlightSettings _settings;
        private readonly List<BasisHighlightManager.Style> _styles = new();
        private Color? _outlineColor;

        public BasisHighlightPass(BasisHighlightSettings settings)
        {
            _settings = settings;
            profilingSampler = samplerHighlight;

            // The composite hardware-blends a full-screen pass over the camera
            // color. On untethered VR (Quest/Adreno) URP renders the camera
            // straight to the backbuffer; our mask/dilate/blur passes split the
            // render pass, so the composite would have to reload the backbuffer
            // to blend over it — backbuffers aren't reloadable across that split,
            // so the scene is lost (black) and only the freshly-drawn ring shows.
            // Forcing an intermediate color texture gives a reloadable target so
            // the prior scene survives. Desktop already uses an intermediate
            // texture, which is why the bug was Quest-only. Same flag URP's own
            // FullScreenPassRendererFeature sets for its blend-over-color case.
            requiresIntermediateTexture = true;
        }

        internal void SetOutlineColor(Color color)
        {
            _outlineColor = color;
        }

        internal void ResetOutlineColor()
        {
            _outlineColor = null;
        }

        // ------------- Pass data records (per render-graph pass) -------------

        private class MaskPassData
        {
            public Material fallbackMaterial;
            public Vector4 occlusion;
            public int style;
        }

        private class FilterPassData
        {
            public Material material;
            public TextureHandle source;
            public int passIndex;
            public float blurRadius;
            public float dilateRadius;
        }

        private class CompositePassData
        {
            public Material compositeMaterial;
            public TextureHandle glow;
            public TextureHandle dilated;
            public TextureHandle rawMask;
            public Color color;
            public float softness;
            public float glowIntensity;
            public float interiorFill;
            public float contactLight;
            public float pulseFill;
            public float shade;
            public int debugMode;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (BasisHighlightManager.ActiveCount == 0)
            {
                return;
            }

            if (_settings.defaultMaskMaterial == null
                || _settings.compositeMaterial == null
                || _settings.blurMaterial == null)
            {
                return;
            }

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();

            RenderTextureDescriptor camDesc = cameraData.cameraTargetDescriptor;
            int downsample = Mathf.Clamp(_settings.maskDownsample, 1, 4);
            int w = Mathf.Max(1, camDesc.width / downsample);
            int h = Mathf.Max(1, camDesc.height / downsample);

            RenderTextureDescriptor maskDesc = new RenderTextureDescriptor(w, h, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.None, 0)
            {
                msaaSamples = 1, // intermediates (dilate/soften/glow) stay 1x
                useMipMap = false,
                autoGenerateMips = false,
                // Preserve XR setup so single-pass instanced (Quest) sees the
                // same texture-array layout the camera target uses.
                volumeDepth = camDesc.volumeDepth,
                dimension = camDesc.dimension,
                vrUsage = camDesc.vrUsage,
            };

            // MSAA-only descriptor for the silhouette. Geometry rasterized with N
            // samples gives true coverage AA on the contour; RenderGraph auto-
            // resolves to a single-sample texture when DilateH / Composite sample it.
            RenderTextureDescriptor maskDescMS = maskDesc;
            maskDescMS.msaaSamples = (int)_settings.maskMsaa;
            // Clamp to what the platform actually supports for this format.
            maskDescMS.msaaSamples = SystemInfo.GetRenderTextureSupportedMSAASampleCount(maskDescMS);

            TextureHandle sceneDepth = resourceData.cameraDepthTexture;
            bool occlusion = _settings.occludedDim > 0f && sceneDepth.IsValid();
            CoreUtils.SetKeyword(_settings.defaultMaskMaterial, OcclusionKeyword, occlusion);

            BasisHighlightManager.CollectStyles(_styles, _outlineColor ?? (_settings.outlineFollowsAccent ? (Color?)null : _settings.outlineColor));
            int styleCount = _styles.Count;
            for (int style = 0; style < styleCount; style++)
            {
                RecordStyle(renderGraph, resourceData, cameraData, maskDesc, maskDescMS, sceneDepth, occlusion, style);
            }
        }

        // One outline colour: its own mask, and everything grown from it.
        private void RecordStyle(RenderGraph renderGraph, UniversalResourceData resourceData, UniversalCameraData cameraData,
            RenderTextureDescriptor maskDesc, RenderTextureDescriptor maskDescMS, TextureHandle sceneDepth, bool occlusion, int style)
        {
            RenderTextureDescriptor camDesc = cameraData.cameraTargetDescriptor;
            int w = maskDesc.width;
            int h = maskDesc.height;
            TextureHandle rawMask = renderGraph.CreateTexture(new TextureDesc(maskDescMS)
            {
                name = "_BasisHighlightMask",
                clearBuffer = true,
                clearColor = Color.clear, // every channel carries data, alpha included
            });

            // --- 1. Mask pass ---
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<MaskPassData>(
                       "BasisHighlight Mask", out MaskPassData data, profilingSampler))
            {
                data.fallbackMaterial = _settings.defaultMaskMaterial;
                data.style = style;
                data.occlusion = new Vector4(_settings.occludedDim, camDesc.width / (float)w, camDesc.height / (float)h, 0f);
                if (occlusion)
                {
                    builder.UseTexture(sceneDepth, AccessFlags.Read);
                }
                builder.SetRenderAttachment(rawMask, 0, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc((MaskPassData d, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalVector(PropOcclusion, d.occlusion);
                    BasisHighlightManager.DrawAll(ctx.cmd, d.fallbackMaterial, d.style);
                });
            }

            // --- 2. Dilation (H then V) into dedicated buffers ---
            // Use two separate buffers — we never sample-and-write the same one
            // in a single pass, and the final dilatedV needs to live until the
            // composite reads it.
            TextureHandle dilateH = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, maskDesc, "_BasisHighlightDilateH", clear: false);
            TextureHandle dilated = UniversalRenderer.CreateRenderGraphTexture(
                renderGraph, maskDesc, "_BasisHighlightDilated", clear: false);

            float dilateRadius = _settings.outlineWidth * BasisSettingsDefaults.GrabOutlineSize.RawValue;
            if (dilateRadius > 0f)
            {
                float resolutionScale = Mathf.Max(1f, camDesc.height / WidthReferenceHeight);
                dilateRadius = Mathf.Clamp(dilateRadius * _styles[style].WidthScale * resolutionScale, 1f, MaxOutlineRadius);
            }

            // A square grows visible corners as it gets bigger, so wide outlines share the radius
            // between the axes and the diagonals, which grows an octagon.
            bool wide = dilateRadius >= WideOutlineRadius;
            float axisRadius = wide ? dilateRadius * OctagonAxisShare : dilateRadius;
            Blit1D(renderGraph, rawMask, dilateH, _settings.blurMaterial, PassDilateH,
                blurRadius: 0f, dilateRadius: axisRadius, "BasisHighlight DilateH");
            Blit1D(renderGraph, dilateH, dilated, _settings.blurMaterial, PassDilateV,
                blurRadius: 0f, dilateRadius: axisRadius, "BasisHighlight DilateV");
            if (wide)
            {
                TextureHandle diagonalA = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightDilateDiagonal", clear: false);
                TextureHandle diagonalB = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightDilatedWide", clear: false);
                float diagonalRadius = (dilateRadius - axisRadius) * 0.5f;
                Blit1D(renderGraph, dilated, diagonalA, _settings.blurMaterial, PassDilateDiagonalA,
                    blurRadius: 0f, dilateRadius: diagonalRadius, "BasisHighlight DilateDiagonalA");
                Blit1D(renderGraph, diagonalA, diagonalB, _settings.blurMaterial, PassDilateDiagonalB,
                    blurRadius: 0f, dilateRadius: diagonalRadius, "BasisHighlight DilateDiagonalB");
                dilated = diagonalB;
            }

            // --- 2b. Ring-soften: small gaussian on the dilated mask so the
            // composite's smoothstep has a real 0..1 gradient to work with.
            // Without this, the dilated mask is essentially binary and any
            // value of ringSoftness collapses to a hard step. Kept separate
            // from the glow blur so it doesn't grow with glowRadius. Skipped
            // when ringSoftenRadius is ~0 to save two passes.
            TextureHandle dilatedSoft = dilated;
            if (_settings.ringSoftenRadius > 0.01f)
            {
                TextureHandle softH = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightDilatedSoftH", clear: false);
                TextureHandle softV = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightDilatedSoft", clear: false);
                Blit1D(renderGraph, dilated, softH, _settings.blurMaterial, PassBlurH,
                    _settings.ringSoftenRadius, 0f, "BasisHighlight RingSoftenH");
                Blit1D(renderGraph, softH, softV, _settings.blurMaterial, PassBlurV,
                    _settings.ringSoftenRadius, 0f, "BasisHighlight RingSoftenV");
                dilatedSoft = softV;
            }

            // --- 2c. Inner-edge soften: optional gaussian on the RAW mask so the
            // composite's inner smoothstep (rawAA) has a multi-pixel gradient and
            // the inner edge feathers. Radius is independent from RingSoften, so
            // the inner edge (touching the object) can be softened separately from
            // the outer edge. Crucially this blurs a COPY — the dilation chain
            // above still reads the sharp rawMask, so ring width and concave-corner
            // following are unaffected. When innerSoftenRadius ~0 we skip the two
            // passes and the composite samples the crisp mask (MSAA AA only).
            TextureHandle rawSoft = rawMask;
            if (_settings.innerSoftenRadius > 0.01f)
            {
                TextureHandle rawSoftH = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightRawSoftH", clear: false);
                TextureHandle rawSoftV = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightRawSoft", clear: false);
                Blit1D(renderGraph, rawMask, rawSoftH, _settings.blurMaterial, PassBlurH,
                    _settings.innerSoftenRadius, 0f, "BasisHighlight InnerSoftenH");
                Blit1D(renderGraph, rawSoftH, rawSoftV, _settings.blurMaterial, PassBlurV,
                    _settings.innerSoftenRadius, 0f, "BasisHighlight InnerSoftenV");
                rawSoft = rawSoftV;
            }

            // --- 3. Glow: gaussian on the dilated mask (optional) ---
            TextureHandle glow = dilated; // default: skip blur, use dilated as glow source
            int glowIterations = Mathf.Max(0, _settings.glowIterations);
            float glowIntensity = _settings.glowIntensity * BasisSettingsDefaults.GrabGlowStrength.RawValue;
            if (glowIterations > 0 && glowIntensity > 0f)
            {
                TextureHandle bufA = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightBlurA", clear: false);
                TextureHandle bufB = UniversalRenderer.CreateRenderGraphTexture(
                    renderGraph, maskDesc, "_BasisHighlightBlurB", clear: false);

                TextureHandle src = dilated;
                TextureHandle dst = bufA;

                // Blurs add up by their squares. Each pass may step as far as the ones before it have
                // already smoothed, so a wide glow stays even without many passes.
                float glowSize = BasisSettingsDefaults.GrabGlowSize.RawValue;
                float wanted = glowIterations * _settings.glowRadius * _settings.glowRadius * glowSize * glowSize;
                float done = 0f;

                for (int i = 0; i < MaxGlowIterations && wanted - done > 1e-3f; i++)
                {
                    float reach = i == 0 ? _settings.glowRadius : 2f * Mathf.Sqrt(done);
                    float glowRadius = Mathf.Min(reach, Mathf.Sqrt(wanted - done));
                    done += glowRadius * glowRadius;
                    Blit1D(renderGraph, src, dst, _settings.blurMaterial, PassBlurH,
                        glowRadius, 0f, "BasisHighlight BlurH");
                    src = dst;
                    dst = src.Equals(bufA) ? bufB : bufA;

                    Blit1D(renderGraph, src, dst, _settings.blurMaterial, PassBlurV,
                        glowRadius, 0f, "BasisHighlight BlurV");
                    src = dst;
                    dst = src.Equals(bufA) ? bufB : bufA;
                }

                glow = src;
            }

            // --- 4. Composite ---
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<CompositePassData>(
                       "BasisHighlight Composite", out CompositePassData data, profilingSampler))
            {
                data.compositeMaterial = _settings.compositeMaterial;
                data.glow = glow;
                data.dilated = dilatedSoft; // softened mask drives ring AA
                data.rawMask = rawSoft; // inner-softened mask drives inner-edge AA
                data.color = _styles[style].Color;
                data.softness = _settings.ringSoftness;
                data.glowIntensity = glowIntensity;
                data.interiorFill = _settings.interiorFill;
                data.contactLight = _settings.contactLight;
                data.pulseFill = _settings.pulseFill;
                data.shade = _settings.contrastShade;
                data.debugMode = (int)_settings.debugMode;

                builder.UseTexture(glow, AccessFlags.Read);
                if (!dilatedSoft.Equals(glow))
                {
                    builder.UseTexture(dilatedSoft, AccessFlags.Read);
                }

                builder.UseTexture(rawSoft, AccessFlags.Read);

                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                builder.EnableFoveatedRasterization(cameraData.xr.supportsFoveatedRendering);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);

                builder.SetRenderFunc((CompositePassData d, RasterGraphContext ctx) =>
                {
                    Material mat = d.compositeMaterial;

                    // Differ between the styles that share this material, so they have to be queued with the draw.
                    ctx.cmd.SetGlobalTexture(PropMask, d.rawMask);
                    ctx.cmd.SetGlobalTexture(PropDilated, d.dilated);
                    ctx.cmd.SetGlobalVector(PropColor, d.color.linear);

                    mat.SetFloat(PropSoftness, d.softness);
                    mat.SetFloat(PropGlow, d.glowIntensity);
                    mat.SetFloat(PropInteriorFill, d.interiorFill);
                    mat.SetFloat(PropContactLight, d.contactLight);
                    mat.SetFloat(PropPulseFill, d.pulseFill);
                    mat.SetFloat(PropShade, d.shade);
                    mat.SetFloat(PropDebugMode, (float)d.debugMode);

                    // glow goes through _BlitTexture
                    Blitter.BlitTexture(ctx.cmd, d.glow, new Vector4(1, 1, 0, 0), mat, 0);
                });
            }
        }

        private static void Blit1D(
            RenderGraph rg, TextureHandle src, TextureHandle dst,
            Material mat, int passIndex,
            float blurRadius, float dilateRadius, string passName)
        {
            using IRasterRenderGraphBuilder builder = rg.AddRasterRenderPass<FilterPassData>(passName, out FilterPassData data);

            data.material = mat;
            data.source = src;
            data.passIndex = passIndex;
            data.blurRadius = blurRadius;
            data.dilateRadius = dilateRadius;

            builder.UseTexture(src, AccessFlags.Read);
            builder.SetRenderAttachment(dst, 0, AccessFlags.Write);
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);

            builder.SetRenderFunc((FilterPassData d, RasterGraphContext ctx) =>
            {
                // Use queued cmd.SetGlobalFloat (NOT mat.SetFloat). All four
                // blur-shader passes share one material instance; mat.SetFloat
                // mutates CPU state immediately, but Blitter.BlitTexture queues
                // a GPU draw that runs later. By GPU execution time the material
                // sees whichever SetFloat ran LAST during recording, so the
                // dilate passes would silently use the blur passes' radius=0
                // and produce no dilation. Global-float commands are queued in
                // order with the draws, so each draw gets the right value.
                ctx.cmd.SetGlobalFloat(PropBlurRadius, d.blurRadius);
                ctx.cmd.SetGlobalFloat(PropDilateRadius, d.dilateRadius);
                Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, d.passIndex);
            });
        }
    }
}
