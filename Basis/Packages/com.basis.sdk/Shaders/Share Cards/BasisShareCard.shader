// A card in the style of the menu: its moving background, lines lit from above, and a window.
// The window shows a picture, an icon, a camera track or a switch, all drawn flat on the card.
// TEXCOORD0: place on the card in metres, which way it faces (-1 front, 1 back), and 1 on the colored edge.
Shader "Basis/Share Card/Card"
{
    Properties
    {
        [NoScaleOffset] _Picture("Picture", 2D) = "black" {}
        _Crop("Picture Crop", Vector) = (1, 1, 0, 0)
        _Pictured("Has A Picture", Float) = 1
        _Mark("Shows Its Icon", Float) = 1
        _Halo("Kind Color In The Window", Float) = 1
        _Clear("Picture Has See Through Parts", Float) = 0
        _Value("Switch Is On", Float) = 1
        [HDR] _Glow("Track Color", Color) = (0.03, 0.48, 0.80, 1)
        _Focus("Pointed At", Float) = 0
        [NoScaleOffset] _Icons("Icons", 2D) = "black" {}
        // While it appears or leaves: how far the card is open from a dot, how much it is one flat color, and how big what is on it is.
        _Open("Open Sideways, Open Upwards, Flat Color, Shine", Vector) = (1, 1, 0, 0)
        _Pop("Window Size, Icon Size", Vector) = (1, 1, 0, 0)
        _Tint("Kind Color", Color) = (1, 1, 1, 1)
        _Size("Width, Height, Corner, Menu Pixel", Vector) = (0.48, 0.62, 0.042, 0.0024)
        _Photo("Picture Height On Card, Half Size, Corner", Vector) = (0.05, 0.218, 0.238, 0.022)
        _Tile("Icon Tile Place, Half Size, Corner", Vector) = (0, 0, 0, 0)
        _IconUv("Icon On The Sheet", Vector) = (0, 0, 1, 1)
        // The same names as in Basis/UI/Background, so the player's own colors can be copied over.
        _BaseTex("Base Layer", 2D) = "white" {}
        _AccentTex1("Accent Layer 1", 2D) = "white" {}
        _AccentTex2("Accent Layer 2", 2D) = "white" {}
        _AccentTex3("Accent Layer 3", 2D) = "white" {}
        _BlendFactor("Accent Amount", Float) = 0.2
        _AccentSoftness("Accent Softness", Float) = 1.75
        _AccentFeather("Accent Feather", Float) = 1
        _GradientStrength("Brand Gradient", Float) = 1
        _GradientCycle("Brand Gradient Seconds", Float) = 15
        _TimeScale("Time Scale", Float) = 1
        _SheenStrength("Sheen", Float) = 0.135
        _GroundColor("Ground Color", Color) = (0, 0, 0, 0)
        _GlowColor1("Glow Color 1", Color) = (0.9389, 0.03824, 0.20392, 1)
        _GlowColor2("Glow Color 2", Color) = (0.58137, 0.18628, 0.92039, 1)
        _GlowColor3("Glow Color 3", Color) = (0.22054, 0.51422, 0.96608, 1)
        _GlowColor4("Glow Color 4", Color) = (0.95834, 0.23783, 0.36801, 1)
        _Vignette("Vignette", Float) = 0.4
        _Exposure("Exposure", Float) = 0.84
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        HLSLINCLUDE
        #pragma target 3.5
        #pragma multi_compile_instancing
        #include "BasisShareCard.hlsl"
        // The icons of all kinds, as distances to their outlines.
        TEXTURE2D(_Icons); SAMPLER(sampler_Icons);
        TEXTURE2D(_Picture); SAMPLER(sampler_Picture);
        TEXTURE2D(_BaseTex); SAMPLER(sampler_BaseTex);
        TEXTURE2D(_AccentTex1); SAMPLER(sampler_AccentTex1);
        TEXTURE2D(_AccentTex2);
        TEXTURE2D(_AccentTex3);
        CBUFFER_START(UnityPerMaterial)
        float4 _Crop, _Open, _Pop, _Size, _Photo, _Tile, _IconUv, _BaseTex_ST, _AccentTex1_ST, _AccentTex2_ST, _AccentTex3_ST;
        half4 _Tint, _Glow, _GroundColor, _GlowColor1, _GlowColor2, _GlowColor3, _GlowColor4;
        float _Pictured, _Mark, _Halo, _Clear, _Value, _Focus, _BlendFactor, _AccentSoftness, _AccentFeather, _GradientStrength, _GradientCycle, _TimeScale, _SheenStrength, _Vignette, _Exposure;
        CBUFFER_END
        struct A { float4 os : POSITION; half3 n : NORMAL; float4 on : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
        // The corners stay round at any size, down to a dot.
        float2 Corner(float2 p) { return clamp(p, _Size.z - _Size.xy * 0.5, _Size.xy * 0.5 - _Size.z); }
        // The loop inside the edge moves in with distance, so the edge never gets thinner than a pixel.
        float4 Placed(inout A i, out float3 ws)
        {
            float2 middle = Corner(i.on.xy), away = i.on.xy - middle;
            i.os.xy = middle * _Open.xy + away;
            float out1 = length(away), pixel = abs(TransformObjectToHClip(i.os.xyz).w) * 2 / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
            if (abs(i.on.z) > 0.5 && out1 > 1e-4 && out1 < _Size.z - 1e-4) away *= (_Size.z - clamp(pixel * 1.2, 1.5 * _Size.w, 5 * _Size.w)) / out1;
            i.os.xy = i.on.xy = middle * _Open.xy + away;
            ws = TransformObjectToWorld(i.os.xyz);
            return TransformWorldToHClip(ws);
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _WINDOW_TRACK _WINDOW_SWITCH
            struct V { float4 cs : SV_POSITION; float4 on : TEXCOORD0; half3 n : TEXCOORD1; float3 ws : TEXCOORD2; nointerpolation float2 ball : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            half3 Ramp(float t) { float s = saturate(t) * 3; half3 c = lerp(_GlowColor1.rgb, _GlowColor2.rgb, saturate(s)); c = lerp(c, _GlowColor3.rgb, saturate(s - 1)); return lerp(c, _GlowColor4.rgb, saturate(s - 2)); }
            float Wave(float x) { return 1 - abs(1 - 2 * frac(x * 0.5)); }
            half3 Screen(half3 a, half3 b) { return 1 - (1 - a) * (1 - saturate(b)); }
            float Feather(float2 uv) { float r = saturate(1 - length(uv - 0.5) * 2); return lerp(1, r * r * (3 - 2 * r), _AccentFeather); }
            half3 Accent(half3 c, half4 accent, float2 uv, float t)
            {
                float mask = pow(abs(saturate(accent.a) * Feather(uv)), _AccentSoftness) * _BlendFactor;
                return Screen(c, lerp(accent.rgb, Ramp(Wave(t)), _GradientStrength) * mask);
            }
            half3 Ground(float2 uv)
            {
                half3 c = lerp(SAMPLE_TEXTURE2D(_BaseTex, sampler_BaseTex, TRANSFORM_TEX(uv, _BaseTex)).rgb, _GroundColor.rgb, _GroundColor.a);
                float sweep = 0.5 - 0.5 * cos(_Time.y * _TimeScale * TWO_PI / max(_GradientCycle, 0.01)), axis = saturate((uv.x + uv.y) * 0.5), at = saturate(axis * 0.7 + sweep * 0.3);
                float2 a = TRANSFORM_TEX(uv, _AccentTex1), b = TRANSFORM_TEX(uv, _AccentTex2), d = TRANSFORM_TEX(uv, _AccentTex3);
                c = Accent(c, SAMPLE_TEXTURE2D(_AccentTex1, sampler_AccentTex1, a), a, at + 0.15);
                c = Accent(c, SAMPLE_TEXTURE2D(_AccentTex2, sampler_AccentTex1, b), b, at + 0.55);
                c = Accent(c, SAMPLE_TEXTURE2D(_AccentTex3, sampler_AccentTex1, d), d, at + 0.95);
                float band = saturate(1 - abs(axis - sweep) * 3.2);
                c = Screen(c, Ramp(at) * (band * band * (3 - 2 * band) * _SheenStrength));
                c = lerp(dot(c, half3(0.2126, 0.7152, 0.0722)).xxx, c, 0.78);
                return c * (1 - _Vignette * smoothstep(0.12, 0.75, length(uv - 0.5) * 1.41421356)) * _Exposure;
            }

            // A soft light from above, for the sides of the card.
            half3 Sky(float3 d) { return lerp(half3(0.05, 0.05, 0.07), half3(0.22, 0.24, 0.32), smoothstep(-0.3, 0.9, d.y)) + 1.2 * smoothstep(0.55, 0.95, d.y); }

            #define COVER(d) saturate(0.5 - (d) / pixel)
            #define LINE(d, w) saturate(1 - abs((d) + (w)) / max(w, pixel))

            #if defined(_WINDOW_TRACK)
            // The picture holds the distance to the track and to its points, and how far along the track this is, as a direction.
            // Its lowest four rows hold the places along the track, for the ball.
            float2 Ball(float time) { return SAMPLE_TEXTURE2D_LOD(_Picture, sampler_Picture, float2((0.5 + frac(time * 0.08) * 191) / 192, 2.0 / 196), 0).xy; }
            half3 Window(half3 well, float2 q, float2 ball, float pixel, float time)
            {
                float2 at = saturate(q / (2 * _Photo.yz) + 0.5);
                float4 field = SAMPLE_TEXTURE2D_LOD(_Picture, sampler_Picture, float2(at.x, (4 + clamp(at.y * 192, 0.5, 191.5)) / 196), 0);
                float behind = frac(time * 0.08 - atan2(field.w, field.z) / TWO_PI + 1), near = length(q - ball);
                half trail = pow(1 - behind, 7), soft = trail * smoothstep(0, 0.10, behind);
                half3 pale = lerp(_Glow.rgb, 1, 0.75);
                well += _Glow.rgb * ((0.10 + 0.30 * soft) * exp(-field.x / 0.010) + 0.45 * exp(-max(near - 0.0145, 0) / 0.011));
                well = lerp(well, lerp(_Glow.rgb * 0.62, pale, trail), COVER(field.x - 0.0030));
                well = lerp(well, pale * 0.80, COVER(field.y - 0.0095));
                return lerp(well, 1, COVER(near - 0.0145));
            }
            #elif defined(_WINDOW_SWITCH)
            half3 Window(half3 well, float2 q, float2 ball, float pixel, float time)
            {
                q.y -= 0.045;
                float rail = RoundBox(q, float2(0.095, 0.050), 0.050), knob = length(q - float2(lerp(-0.045, 0.045, _Value), 0)) - 0.038;
                half3 face = lerp(half3(0.012, 0.012, 0.022), half3(0.191, 0.207, 0.645), _Value) * (1 + 1.2 * q.y / 0.050 * 0.15);
                well = lerp(well, face, COVER(rail));
                well += LINE(rail, 0.0028) * 0.12 * (0.65 + 0.35 * q.y / 0.050) * COVER(rail);
                return lerp(well, 0.90 + 0.05 * q.y / 0.038, COVER(knob));
            }
            #endif

            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.cs = Placed(i, o.ws);
                o.n = TransformObjectToWorldNormal(i.n);
                o.on = float4(i.on.z > 0.5 ? -i.on.x : i.on.x, i.on.yzw);
                #if defined(_WINDOW_TRACK)
                o.ball = Ball(_Time.y);
                #else
                o.ball = 0;
                #endif
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.on.xy, extent = _Size.xy * 0.5;
                float unit = _Size.w, pixel = max(max(length(float2(ddx(p.x), ddy(p.x))), length(float2(ddx(p.y), ddy(p.y)))), 1e-6);
                half3 c = Ground(p / _Size.xy + 0.5);
                float height = p.y / extent.y, high = 0.3 + 0.7 * smoothstep(-0.6, 1, height);
                c *= 1 + 0.18 * height;

                float2 pop = max(_Pop.xy, 1e-3), q = (p - float2(0, _Photo.x)) / pop.x;
                float photo = RoundBox(q, _Photo.yz, _Photo.w) * pop.x, on = COVER(photo) * step(0.01, _Pop.x);
                half3 pale = lerp(_Tint.rgb, 1, 0.62);
                float2 big = q / (_Photo.y * 1.05), small = (p - _Tile.xy) / max(_Tile.z * 1.35 * pop.y, 1e-4);
                float2 mark = _Tile.z > 0 && p.y < _Photo.x - _Photo.z ? small : big;
                float scale = _Tile.z > 0 && p.y < _Photo.x - _Photo.z ? max(_Tile.z * 1.35 * pop.y, 1e-4) : _Photo.y * 1.05 * pop.x;
                half icon = SAMPLE_TEXTURE2D_GRAD(_Icons, sampler_Icons, _IconUv.xy + mark * _IconUv.zw, ddx(p) / scale * _IconUv.zw, ddy(p) / scale * _IconUv.zw).r;
                float across = pixel / scale * 7.5;
                icon = saturate((icon - 0.5) / max(across, 0.02) + 0.5) * step(max(abs(mark.x), abs(mark.y)), 0.6);

                half3 well = c * lerp(0.26, 0.42, _Halo) + _Tint.rgb * 0.16 * _Halo * exp(-dot(q, q) / (_Photo.y * _Photo.y) * 1.8);
                well = lerp(well, pale, icon * (i.on.z < -0.5 ? _Mark : 1));
                #if !defined(_WINDOW_TRACK) && !defined(_WINDOW_SWITCH)
                half4 picture = SAMPLE_TEXTURE2D(_Picture, sampler_Picture, (q / (2 * _Photo.yz) + 0.5) * _Crop.xy + _Crop.zw);
                well = lerp(well, picture.rgb, _Pictured * step(i.on.z, -0.5) * lerp(1, picture.a, _Clear));
                #else
                [branch] if (i.on.z < -0.5 && on > 0) well = Window(well, q, i.ball, pixel / pop.x, _Time.y);
                #endif
                c = lerp(c, well, on);
                c += LINE(photo, 1.2 * unit) * 0.10 * high * on;

                if (_Tile.z > 0)
                {
                    float tile = RoundBox((p - _Tile.xy) / pop.y, _Tile.zz, _Tile.w) * pop.y, in1 = COVER(tile) * step(0.01, _Pop.y);
                    half3 face = lerp(c, half3(0.152, 0.141, 0.288), 0.45) + _Tint.rgb * 0.07;
                    c = lerp(c, lerp(face, pale, icon), in1);
                    c += LINE(tile, 1.2 * unit) * 0.10 * high * in1;
                }

                half3 ring = _Tint.rgb * (0.62 + 0.38 * high) * (1 + 0.6 * _Focus) + 0.10 * high;
                c = lerp(c, ring, i.on.w);
                float side = 1 - abs(i.on.z);
                [branch] if (side > 0.01)
                {
                    half3 N = normalize(i.n), view = normalize(GetCameraPositionWS() - i.ws);
                    half3 rim = _Tint.rgb * (0.14 + 0.26 * (N.y * 0.5 + 0.5)) * (1 + 0.6 * _Focus) + Sky(reflect(-view, N)) * (0.05 + 0.25 * pow(1 - saturate(dot(N, view)), 4));
                    c = lerp(c, rim, side);
                }
                float shine = (p.x + p.y * 0.45 - lerp(-0.62, 0.62, _Open.w)) / 0.075;
                c += lerp(_Tint.rgb, 1, 0.5) * (exp(-shine * shine) * (0.16 + 0.5 * i.on.w) * step(1e-3, _Open.w));
                c = lerp(c, lerp(_Tint.rgb, 1, 0.07) * (0.72 + 0.14 * height), _Open.z);
                c += frac(52.9829189 * frac(dot(i.cs.xy, float2(0.06711056, 0.00583715)))) * 0.002;
                return half4(Finish(c * (1 + 0.10 * _Focus)), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 vert(A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(float3(i.os.xy + Corner(i.on.xy) * (_Open.xy - 1), i.os.z)), TransformObjectToWorldNormal(i.n), _LightDirection))); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct V { float4 cs : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i) { V o; float3 ws; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.cs = Placed(i, ws); return o; }
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct V { float4 cs : SV_POSITION; half3 n : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i) { V o; float3 ws; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); o.cs = Placed(i, ws); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 frag(V i) : SV_Target { return half4(NormalizeNormalPerPixel(i.n), 0); }
            ENDHLSL
        }
    }
}
