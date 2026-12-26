using UnityEditor.Graphing;
using UnityEditor.ShaderGraph;
using UnityEditor.ShaderGraph.Drawing.Controls;
using UnityEditor.ShaderGraph.Internal;
using UnityEngine;

namespace UnityEditor.Rendering.Universal.ShaderGraph
{
    // Samples the 2D light texture at a screen position. Unlike Light Texture, it reads the slice of the current
    // view when the light textures have one slice per view (single-pass XR).
    [Title("Input", "2D", "Sample Light Texture")]
    [SubTargetFilterAttribute(new[] { typeof(UniversalSpriteCustomLitSubTarget), typeof(UniversalSpriteUnlitSubTarget) })]
    class SampleLightTextureNode : AbstractMaterialNode, IGeneratesBodyCode, IGeneratesFunction
    {
        const int k_ScreenPositionSlotId = 0;
        const int k_OutputSlotId = 1;
        const string k_ScreenPositionSlotName = "UV";
        const string k_OutputSlotName = "Out";
        const string k_ShapeLightSharedPath = "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl";
        const string k_ShapeLightTexturesPath = "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightTextures.hlsl";

        [SerializeField]
        BlendStyle m_BlendStyle = BlendStyle.LightTex0;

        [EnumControl("")]
        public BlendStyle blendStyle
        {
            get { return m_BlendStyle; }
            set
            {
                if (m_BlendStyle == value)
                    return;

                m_BlendStyle = value;
                Dirty(ModificationScope.Graph);
            }
        }

        public SampleLightTextureNode()
        {
            name = "Sample Light Texture";
            synonyms = new[] { "2d light", "light texture", "shape light" };
            UpdateNodeAfterDeserialization();
        }

        public override bool hasPreview => false;

        public sealed override void UpdateNodeAfterDeserialization()
        {
            AddSlot(new ScreenPositionMaterialSlot(k_ScreenPositionSlotId, k_ScreenPositionSlotName, k_ScreenPositionSlotName, ScreenSpaceType.Default));
            AddSlot(new ColorRGBAMaterialSlot(k_OutputSlotId, k_OutputSlotName, k_OutputSlotName, SlotType.Output, Color.white, ShaderStageCapability.Fragment));
            RemoveSlotsNameNotMatching(new[] { k_ScreenPositionSlotId, k_OutputSlotId });
        }

        int lightTextureIndex => (int)m_BlendStyle;

        // No precision suffix: one function per blend style.
        string GetFunctionName() => $"Unity_SampleLightTexture{lightTextureIndex}";

        public void GenerateNodeFunction(FunctionRegistry registry, GenerationMode generationMode)
        {
            int index = lightTextureIndex;

            // The light textures exist only in the 2D renderer, so the preview shows the unlit value.
            if (generationMode.IsPreview())
            {
                registry.ProvideFunction(GetFunctionName(), s =>
                {
                    s.AppendLine("float4 {0}(float2 uv)", GetFunctionName());
                    using (s.BlockScope())
                    {
                        s.AppendLine("return 1.0;");
                    }
                });
                return;
            }

            registry.RequiresIncludePath(k_ShapeLightSharedPath, true);
            registry.RequiresIncludePath(k_ShapeLightTexturesPath);

            registry.ProvideFunction(GetFunctionName(), s =>
            {
                s.AppendLine("float4 {0}(float2 uv)", GetFunctionName());
                using (s.BlockScope())
                {
                    s.AppendLine($"#if USE_SHAPE_LIGHT_TYPE_{index}");
                    s.AppendLine($"return SAMPLE_SHAPE_LIGHT_TEXTURE({index}, GetShapeLightUV(uv));");

                    // Other blend styles are lit but this one has no lights, so it adds no light.
                    s.AppendLine("#elif USE_SHAPE_LIGHT_TYPE_0 || USE_SHAPE_LIGHT_TYPE_1 || USE_SHAPE_LIGHT_TYPE_2 || USE_SHAPE_LIGHT_TYPE_3");
                    s.AppendLine("return 0.0;");
                    s.AppendLine("#else");
                    s.AppendLine("return 1.0;");
                    s.AppendLine("#endif");
                }
            });
        }

        public void GenerateNodeCode(ShaderStringBuilder sb, GenerationMode generationMode)
        {
            string uv = GetSlotValue(k_ScreenPositionSlotId, generationMode);
            sb.AppendLine($"$precision4 {GetVariableNameForSlot(k_OutputSlotId)} = {GetFunctionName()}({uv}.xy);");
        }
    }
}
