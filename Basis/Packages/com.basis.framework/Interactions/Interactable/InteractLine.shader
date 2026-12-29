// Pointer line from the hand to what it is about to take. Soft across its width, fading in as it
// leaves the hand. The line renderer stretches uv.x over the whole length.
Shader "Basis/Interaction/Line"
{
    Properties
    {
        _BaseColor("Color", Color) = (0.86, 0.95, 1, 0.75)
        _HandColor("Color at the Hand", Color) = (0.86, 0.95, 1, 1)
        _FadeIn("Fade In (share of the length)", Range(0, 1)) = 0.35
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("Depth Test", Float) = 4
    }
    SubShader
    {
        Tags { "Queue"="Transparent+100" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest [_ZTest]
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "Line"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                half4  color       : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _HandColor;
                half  _FadeIn;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half across = 1.0h - abs((half)IN.uv.y * 2.0h - 1.0h);
                half alpha = smoothstep(0.0h, 0.7h, across) * smoothstep(0.0h, max(_FadeIn, 1e-3h), (half)IN.uv.x);
                alpha *= _BaseColor.a * IN.color.a;
                half3 color = lerp(_HandColor.rgb, _BaseColor.rgb, saturate((half)IN.uv.x));
                return half4(color * IN.color.rgb * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
