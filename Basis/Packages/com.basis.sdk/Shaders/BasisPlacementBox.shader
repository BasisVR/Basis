// Box that marks where something will stand, or what is selected. Goes on a unit cube and reads its size from the
// transform, so lines and corners are the same width on every side. +Z is the front.
Shader "Basis/Interaction/Placement Box"
{
    Properties
    {
        _BaseColor("Color", Color) = (0.47, 0.49, 0.82, 1)
        _Front("Mark the Front", Range(0, 1)) = 0
        [Toggle] _Arrow("Arrow Instead of a Box", Float) = 0
        _LineWidth("Line Width (metres)", Float) = 0.01
        _CornerRadius("Corner Radius (metres)", Float) = 0.035
        _Glow("Glow", Range(0, 1)) = 0.45
        _Fill("Fill", Range(0, 1)) = 0.1
        _FarSide("Far Side", Range(0, 1)) = 0.5
        _EdgeLight("Edge Brightness", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue"="Transparent+90" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest LEqual
        Offset -1, -1
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "PlacementBox"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS          : SV_POSITION;
                float3 position             : TEXCOORD0; // on the face in metres, height from 0 to 1
                nointerpolation float2 size : TEXCOORD1; // half the face in metres
                nointerpolation half2 side  : TEXCOORD2; // is front, is top or bottom
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half  _Front;
                half  _Arrow;
                float _LineWidth;
                float _CornerRadius;
                half  _Glow;
                half  _Fill;
                half  _FarSide;
                half  _EdgeLight;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);

                float4x4 toWorld = GetObjectToWorldMatrix();
                float3 scale = float3(length(toWorld._m00_m10_m20), length(toWorld._m01_m11_m21), length(toWorld._m02_m12_m22));
                float3 metres = IN.positionOS.xyz * scale;
                float3 facing = abs(IN.normalOS);
                float2 onFace = facing.x > 0.5 ? metres.zy : facing.y > 0.5 ? metres.xz : metres.xy;
                OUT.position = float3(onFace, IN.positionOS.y + 0.5);
                OUT.size = 0.5 * (facing.x > 0.5 ? scale.zy : facing.y > 0.5 ? scale.xz : scale.xy);
                OUT.side = half2(IN.normalOS.z > 0.5, facing.y > 0.5);
                return OUT;
            }

            half BoxAlpha(float2 position, float2 size, half height, half front, out half edge)
            {
                float least = min(size.x, size.y);
                float radius = min(_CornerRadius, least * 0.4);
                float2 corner = abs(position) - size + radius;
                float depth = radius - length(max(corner, 0.0)) - min(max(corner.x, corner.y), 0.0);
                float pixel = max(fwidth(depth), 1e-5);
                float width = max(min(_LineWidth, least * 0.2), pixel * 2.0);

                half inside = (half)saturate(depth / pixel);
                edge = (half)saturate((width - depth) / pixel + 0.5);
                half glow = _Glow * (half)exp(-max(depth, 0.0) / max(min(0.06, least * 0.5), 1e-4));
                half fill = _Fill + front * lerp(0.3h, 0.04h, height);
                return inside * max(edge, saturate(glow + fill));
            }

            half ArrowAlpha(float2 position)
            {
                float2 from = float2(abs(position.x), position.y) - float2(0.0, 0.22);
                float2 along = float2(0.34, -0.34);
                float depth = 0.075 - length(from - along * saturate(dot(from, along) / dot(along, along)));
                return (half)saturate(depth / max(fwidth(depth), 1e-5) + 0.5);
            }

            half4 frag(Varyings IN, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                half edge = 1.0h;
                half alpha = _Arrow > 0.5h
                    ? ArrowAlpha(IN.position.xy / (2.0 * IN.size)) * IN.side.y * isFrontFace
                    : BoxAlpha(IN.position.xy, IN.size, (half)IN.position.z, IN.side.x * _Front, edge) * (isFrontFace ? 1.0h : _FarSide);
                alpha *= _BaseColor.a;
                return half4(lerp(_BaseColor.rgb, 1.0h, edge * _EdgeLight) * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
