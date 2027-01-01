// The little paper shapes and the ring around a card that appears or leaves. Opaque, and moved by the vertex shader alone.
// POSITION: the shape and in z which one: 0 dot, 1 glint, 2 streak, 3 bead. TEXCOORD0: 1 on its outline, which of three colors, two random numbers, TEXCOORD1: its number, its share of the whole, two random numbers.
// Tiles of the card are color 5, with their place on it in TEXCOORD1. The ring is color 4, with its direction in TEXCOORD1 and its two sides in TEXCOORD0.
Shader "Basis/Share Card/Bits"
{
    Properties
    {
        _Tint("Kind Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _Picture("Picture", 2D) = "black" {}
        _Crop("Picture Crop", Vector) = (1, 1, 0, 0)
        _Pictured("Has A Picture", Float) = 0
        _Clock("Seconds", Float) = 0
        _Move("Kind Of Motion, Seconds, Size, Seconds To Live", Vector) = (0, 0, 0, 1)
        _From("Start Sideways, Start Upwards, Speed, Gravity", Vector) = (0, 0, 1, 0)
        _Ring("Open Sideways, Open Upwards, Radius, Width", Vector) = (0, 0, 0, 0)
        _Lift("Ring Height, Bits Height", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Off
        HLSLINCLUDE
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "BasisShareCard.hlsl"
            TEXTURE2D(_Picture); SAMPLER(sampler_Picture);
            CBUFFER_START(UnityPerMaterial)
            float4 _Crop, _Move, _From, _Ring, _Lift;
            half4 _Tint;
            float _Pictured, _Clock;
            CBUFFER_END
            struct A { float3 os : POSITION; float4 a : TEXCOORD0; float4 b : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; half3 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            static const float2 Extent = float2(0.24, 0.31);

            float Pulled(float t) { return t * t * (2.7 * t - 1.7); }
            // Springs in, stays, and shrinks away.
            float Life(float t, float last) { return t <= 0 || t >= last ? 0 : (1 - Pulled(1 - saturate(t / 0.12))) * (1 - Pulled(saturate((t / last - 0.45) / 0.55))); }

            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = 0;
                half3 rich = max(lerp(dot(_Tint.rgb, half3(0.2126, 0.7152, 0.0722)).xxx, _Tint.rgb, 1.35), 0) * 0.72, c = rich;
                if (i.a.y > 3.5 && i.a.y < 4.5)
                {
                    p = float3(i.os.xy * _Ring.xy + i.b.xy * max(_Ring.z - i.a.x * _Ring.w, 0), 0.012);
                    p.y += _Lift.x;
                    if (_Ring.w <= 0) p = 0;
                    c = lerp(c, 1.2, 0.12);
                }
                else
                {
                    int kind = (int)(_Move.x + 0.5);
                    float t = _Move.y, number = i.b.x, even = frac(number * 0.618), turn = i.b.y * TWO_PI + 0.16 * (i.a.w - 0.5);
                    bool glint = i.os.z == 1, streak = i.os.z == 2;
                    // A few glints, many fine dots, and streaks that are fast and gone first.
                    float size = _Move.z * (glint ? 0.95 + 0.6 * even : streak ? 0.85 + 0.3 * even : i.os.z == 3 ? 0.35 + 0.35 * i.b.w : 0.17 + 0.25 * i.b.w * i.b.w);
                    float last = _Move.w * (streak ? 0.55 : 0.68 + 0.32 * i.a.z), far = glint ? 0.60 + 0.18 * i.b.z : streak ? 1.15 + 0.2 * i.b.z : 0.45 + 0.75 * even;
                    float2 rush = 0;
                    float2 way = float2(cos(turn), sin(turn));
                    float slow = (1 - exp(-5 * max(t, 0))) / 5, fall = 0.5 * _From.w * t * t;
                    bool crumb = i.a.y > 4.5;
                    if (crumb != (kind == 3)) size = 0;
                    if (kind == 0) // thrown outwards, from behind the card to in front of it
                    {
                        p = float3(way * _From.xy + way * _From.z * far * slow, 0.03);
                        p.y -= fall;
                        // Comes forward only beside the card, never over what it shows.
                        float beside = max(abs(p.x) / Extent.x, abs(p.y) / Extent.y);
                        p.z -= _From.z * 0.5 * i.a.z * slow * smoothstep(1.1, 1.5, beside);
                        size *= Life(t, last);
                        rush = way * _From.z * far * exp(-5 * t) - float2(0, _From.w * t);
                    }
                    else if (kind == 1) // winding in to the middle
                    {
                        float u = saturate((t - 0.35 * _Move.w * frac(number * 0.382)) / (0.65 * _Move.w)), left = 1 - u * u * (1.6 * u - 0.6);
                        float around = turn + 2.4 * (1 - left);
                        p = float3(float2(cos(around), sin(around)) * (_From.xy + 0.10 * even) * left, -0.02 + 0.10 * (i.a.w - 0.5) * left);
                        size *= u <= 0 || u >= 1 ? 0 : saturate(u * 5) * (0.35 + 0.65 * left);
                        float pull = max(4.8 * u * u - 1.2 * u, 0.05) * _From.x / (0.65 * _Move.w);
                        rush = pull * (2.4 * left * float2(-sin(around), cos(around)) - float2(cos(around), sin(around)));
                    }
                    else if (kind == 2) // left behind by a card that flies up
                    {
                        float own = i.b.y, since = t - own * 0.16;
                        p = float3((even - 0.5) * _From.x * (1.2 - own) * (1 + since), own * _From.y - 0.08 * since - fall, 0.05 * (i.b.z - 0.5));
                        size *= Life(since, last) * (1.1 - 0.5 * own);
                        rush = float2(0, 1.9 * exp(-4 * since));
                    }
                    else if (kind == 3) // the card itself, in little tiles
                    {
                        float2 home = i.b.xy;
                        float since = t - 0.16 * (1 - home.y) - 0.07 * home.x - 0.05 * i.a.z, go = max(since, 0);
                        p = float3((home - 0.5) * 2 * Extent, 0);
                        p.xy += (home - 0.5) * float2(0.9, 0.5) * go + float2(0.05 * (sin(go * 9 + i.a.w * 6.28) - sin(i.a.w * 6.28)), 0.9 * go * go * (0.6 + i.a.z));
                        p.z -= (i.a.w - 0.3) * 0.5 * go;
                        float gone = saturate(go / last);
                        size = _Move.z * (1 - gone * gone) * step(gone, 0.999);
                        turn = (i.a.w - 0.5) * 12 * go;
                        float2 on = (home - 0.5) * 2 * Extent;
                        half3 shown = SAMPLE_TEXTURE2D_LOD(_Picture, sampler_Picture, (float2(on.x, on.y - 0.05) / (2 * float2(0.218, 0.238)) + 0.5) * _Crop.xy + _Crop.zw, 4).rgb;
                        half3 plain = lerp(half3(0.05, 0.04, 0.10), _Tint.rgb, 0.25 + 0.5 * i.a.z);
                        c = on.y < -0.19 || max(abs(on.x) - 0.215, abs(on.y) - 0.285) > 0 ? lerp(c, 1, 0.25 * i.a.w) : lerp(plain, shown, _Pictured);
                    }
                    else if (kind == 4) // dust along the ground
                    {
                        float sidewards = fmod(number, 2) * 2 - 1, out1 = 1.1 * frac(floor(number * 0.5) * 0.618 + 0.3), hop = streak ? 0.25 : 0.3 + 1.5 * i.b.z * i.b.z;
                        p = float3(sidewards * (_From.x * (0.5 + out1) + _From.z * (0.25 + out1) * slow), _From.y + hop * slow - 0.35 * hop * t * t, 0.02 - 0.12 * slow * i.a.z);
                        size *= Life(t, last);
                        rush = float2(sidewards * _From.z * (0.25 + out1), hop) * 2 * exp(-5 * t);
                    }
                    else if (kind == 5) // slowly around the card
                    {
                        float around = number * 2.0944 + _Clock * 0.9;
                        size = _Move.z * (glint ? 1.3 + 0.25 * sin(_Clock * 3) : 0.34 + 0.10 * number);
                        p = float3(cos(around) * 0.34, 0.16 * sin(around + number * 2.1) + 0.02 * sin(_Clock * 2 + number), -sin(around) * 0.18);
                    }
                    else if (kind == 6) // in all directions, from the skin of a bubble
                    {
                        float high = even * 1.2 - 0.6, flat = sqrt(1 - high * high);
                        float3 out3 = float3(way.x * flat, way.y * flat, high);
                        p = out3 * (_From.x + _From.z * (0.5 + 0.7 * i.a.z) * slow);
                        p.y -= fall;
                        size *= Life(t + 0.08, last);
                    }
                    else // one big twinkle and a few small ones
                    {
                        float u = saturate(t / _Move.w);
                        bool first = number < 0.5;
                        float since = first ? u : saturate((t - 0.10 * i.a.z) / (_Move.w * 0.8));
                        p = first ? float3(0, 0, -0.02) : float3(way * (0.11 + _From.z * slow * (0.5 + i.b.z)), -0.02);
                        size = (first ? _Move.z * 5 : size) * sin(PI * pow(since, 0.6));
                    }
                    float2 q = i.os.xy;
                    if (crumb) { float s, co; sincos(turn, s, co); q = float2(q.x * co - q.y * s, q.x * s + q.y * co); }
                    // Glints stand upright. Streaks follow their way, and are longer the faster they are.
                    else if (glint) q.x *= 0.72;
                    else if (streak)
                    {
                        float fast = length(rush);
                        float2 along = fast > 1e-4 ? rush / fast : float2(0, 1);
                        q = q.x * 0.24 * float2(along.y, -along.x) - q.y * (0.35 + 0.75 * min(fast, 2.5)) * along;
                    }
                    q *= max(size, 0);
                    float tip = crumb ? 2.5 * sin(max(t - 0.2, 0) * (3 + 4 * i.a.z)) * (i.a.w - 0.5) : 0, st, ct;
                    sincos(tip, st, ct);
                    p += float3(q.x * ct, q.y, q.x * st);
                    p.y += _Lift.y;
                    if (!crumb)
                    {
                        c = i.a.y < 0.5 ? rich : i.a.y < 1.5 ? lerp(rich, 1, 0.16) * 1.25 : half3(1.5, 1.5, 1.55);
                        // Glints are white inside. Streaks fade to their tail.
                        if (glint) c = lerp(1.6, kind > 6 && number < 0.5 ? lerp(rich, 1.5, 0.75) : lerp(rich, 1.2, 0.35), i.a.x);
                        else if (streak) c = lerp(lerp(rich, 1.2, 0.3), rich * 0.7, saturate(i.os.y * 0.5 + 0.5));
                    }
                    c *= 0.78 + 0.22 * ct;
                }
                o.cs = TransformObjectToHClip(p);
                o.color = Finish(c);
                return o;
            }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            half4 frag(V i) : SV_Target { return half4(i.color, 1); }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            half4 frag(V i) : SV_Target { return half4(TransformObjectToWorldNormal(half3(0, 0, -1)), 0); }
            ENDHLSL
        }
    }
}
