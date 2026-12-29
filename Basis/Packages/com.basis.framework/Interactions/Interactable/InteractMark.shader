// Rounded box or disc with a rim, drawn from a signed distance. Used for the dot where the hand is
// aiming.
Shader "Basis/Interaction/Mark"
{
    Properties
    {
        _FillColor("Fill", Color) = (1, 1, 1, 1)
        _RimColor("Rim", Color) = (0, 0, 0, 0.5)
        _Size("Size (xy), Corner Radius (z), Rim Width (w)", Vector) = (1, 1, 0.5, 0.15)
        _Opacity("Opacity", Range(0, 1)) = 1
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
            Name "Mark"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 position    : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4  _FillColor;
                half4  _RimColor;
                float4 _Size;
                half   _Opacity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.position = (IN.uv - 0.5) * _Size.xy;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 corner = abs(IN.position) - _Size.xy * 0.5 + _Size.z;
                float edge = length(max(corner, 0.0)) + min(max(corner.x, corner.y), 0.0) - _Size.z;
                float width = max(fwidth(edge), 1e-5);

                half inside = (half)saturate(-edge / width);
                half inFill = (half)saturate((-edge - _Size.w) / width + 0.5);

                half4 color = lerp(half4(_RimColor.rgb * _RimColor.a, _RimColor.a), half4(_FillColor.rgb * _FillColor.a, _FillColor.a), inFill);
                return color * inside * _Opacity;
            }
            ENDHLSL
        }
    }
}
