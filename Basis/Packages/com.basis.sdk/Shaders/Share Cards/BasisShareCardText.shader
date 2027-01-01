// The writing on a card. Every letter can pop in on its own: TEXCOORD2 holds its middle and its place in the line.
Shader "Basis/Share Card/Text"
{
    Properties
    {
        _MainTex("Font", 2D) = "white" {}
        _GradientScale("Font Spread", Float) = 10
        _Shown("How Much Has Popped In", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_TexelSize;
            float _GradientScale, _Shown;
            CBUFFER_END
            struct A { float3 os : POSITION; half4 color : COLOR; float4 uv : TEXCOORD0; float4 letter : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t = saturate((_Shown - i.letter.w * 0.6) / 0.4) - 1, size = 1 + t * t * (3.2 * t + 2.2);
                float3 p = i.letter.xyz + (i.os - i.letter.xyz) * size;
                p.y += 0.02 * t * t * t;
                o.cs = TransformObjectToHClip(p);
                o.color = i.color;
                o.uv = i.uv.xy;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 texel = i.uv * _MainTex_TexelSize.zw;
                float across = sqrt(0.5 * (dot(ddx(texel), ddx(texel)) + dot(ddy(texel), ddy(texel))));
                half a = saturate((SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a - 0.5) * 2 * _GradientScale / max(across, 1e-4) + 0.5);
                return half4(i.color.rgb, i.color.a * a);
            }
            ENDHLSL
        }
    }
}
