// A soap bubble, drawn on one quad that faces the camera.
Shader "Basis/Share Card/Bubble"
{
    Properties
    {
        _Tint("Kind Color", Color) = (1, 1, 1, 1)
        _Clock("Seconds", Float) = 0
        _Bubble("Radius, Wobble, Torn Open, Height", Vector) = (0.4, 1, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            Cull Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "BasisShareCard.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Bubble;
            half4 _Tint;
            float _Clock;
            CBUFFER_END
            struct A { float3 os : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float2 q : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 middle = TransformObjectToWorld(float3(0, _Bubble.w, 0)), to = normalize(GetCameraPositionWS() - middle), side = normalize(cross(float3(0, 1, 0), to));
                o.q = i.os.xy * 2.4;
                // Its front skin, so that what is inside never cuts through.
                o.cs = TransformWorldToHClip(middle + to * _Bubble.x * 0.7 + (side * -o.q.x + cross(to, side) * o.q.y) * _Bubble.x);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float a = atan2(i.q.y, i.q.x), t = _Clock;
                float round1 = 1 + _Bubble.y * (0.035 * sin(a * 2 + t * 9) + 0.022 * sin(a * 3 - t * 12)), r = length(i.q) / round1, edge = fwidth(r);
                float in1 = saturate((1 - r) / edge + 0.5), rim = pow(saturate(r), 7);
                half3 film = 0.5 + 0.5 * cos(6.28318 * (float3(0, 0.33, 0.67) + r * 1.1 + 0.16 * sin(a * 2 + t * 1.3) + t * 0.12));
                half3 c = lerp(lerp(_Tint.rgb, 1, 0.3), film, 0.45) * (rim * 0.95 + 0.07);
                float alpha = rim * 0.55 + 0.05;
                float2 light = i.q - float2(-0.42, 0.50);
                light = float2(light.x * 0.77 + light.y * 0.64, light.y * 0.77 - light.x * 0.64);
                float spot = smoothstep(1, 0.75, length(light / float2(0.20, 0.085))) + 0.6 * smoothstep(1, 0.7, length(i.q - float2(0.47, -0.52)) / 0.06);
                c += spot * 0.9;
                alpha = saturate(alpha + spot * 0.8);
                // It tears open in a few places when it pops.
                if (_Bubble.z > 0) in1 *= step(_Bubble.z, 0.5 + 0.5 * sin(a * 5 + 1.3 * sin(a * 3) + 2)) * smoothstep(0.93, 0.96, r);
                return half4(Finish(c) * in1, alpha * in1);
            }
            ENDHLSL
        }
    }
}
