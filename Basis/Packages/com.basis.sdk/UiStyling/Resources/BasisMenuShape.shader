Shader "Hidden/Basis/UI/Shape"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode ("Cull Mode", Int) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _DepthTest ("Depth Test", Int) = 8
    }
    SubShader
    {
        Tags { "Queue" = "Overlay" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull [_CullMode]
        Lighting Off
        ZWrite Off
        ZTest [_DepthTest]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Shape"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float4 place : TEXCOORD0;
                float4 outline : TEXCOORD1;
                float4 finish : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float4 place : TEXCOORD0;
                float4 outline : TEXCOORD1;
                float4 finish : TEXCOORD2;
                float2 canvas : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float4 _ClipRect;

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(Varyings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.place = input.place;
                output.outline = input.outline;
                output.finish = input.finish;
                output.canvas = input.vertex.xy;
                return output;
            }

            float RoundedBox(float2 p, float2 halfSize, float radius)
            {
                float2 q = abs(p) - halfSize + radius;
                return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.place.xy, halfSize = input.place.zw;
                float radius = input.outline.x, ring = input.outline.y, inside = input.outline.z, corners = input.outline.w;
                float soft = input.finish.x, shadow = input.finish.y, rim = input.finish.z;

                // 0 rounds every corner, 1 the bottom two, 2 the top two, 3 the right two.
                float square = step(0.5, corners) * step(corners, 1.5) * step(0.0, p.y) + step(1.5, corners) * step(corners, 2.5) * step(p.y, 0.0) + step(2.5, corners) * step(p.x, 0.0);
                float body = RoundedBox(p, halfSize, radius * (1.0 - saturate(square)));

                float pixel = max(max(length(float2(ddx(p.x), ddy(p.x))), length(float2(ddx(p.y), ddy(p.y)))), 0.0001);
                float shape = saturate(0.5 - body / pixel);
                #ifdef UNITY_UI_ALPHACLIP
                clip(shape - 0.5);
                #endif
                float fill = shape * lerp(1.0, lerp(inside, 1.0, saturate(0.5 + (body + ring) / pixel)), step(0.001, ring));

                float height = p.y / max(halfSize.y, 1.0);
                float3 color = input.color.rgb * (1.0 + rim * 0.22 * height);
                float alpha = fill * input.color.a;
                float lit = saturate(1.0 - abs(body + 1.6) / max(1.6, pixel)) * (0.3 + 0.7 * smoothstep(-0.6, 1.0, height));

                // Most shapes have no shadow, and one that has it shows it outside its outline only.
                float dropped = 0.0;
                UNITY_BRANCH
                if (soft >= 0.001 && shape < 1.0)
                {
                    float shade = saturate(1.0 - max(RoundedBox(p + float2(0.0, soft * 0.3), halfSize, radius) / soft, 0.0));
                    dropped = shade * shade * shadow * (1.0 - shape) * input.finish.w;
                }

                float4 result = float4(color * alpha + lit * rim * 0.3 * shape * sqrt(saturate(input.color.a)), alpha + (1.0 - alpha) * dropped);
                #ifdef UNITY_UI_CLIP_RECT
                result *= UnityGet2DClipping(input.canvas, _ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
