Shader "Basis/NamePlate/Panel"
{
    // Everything on a nameplate but its words: the capsule with its ring and glow, and the rounded box of
    // the chat bubble. Every shape is a distance field, so it stays sharp from arm's
    // length to the far end of a room.
    // The mesh only says which plate a corner belongs to and whether it is a box (TEXCOORD1); sizes come
    // from the plate's look, so nothing is rebuilt when they change.
    // Depth is written, plates are drawn back to front, and a nearer plate covers the name behind it.
    Properties
    {
        _PlateLookA ("Look A", Vector) = (1,1,1,0)
        _PlateLookB ("Look B", Vector) = (0,0,0,0)
        _PlateLookC ("Look C", Vector) = (0,0,0,0)
        _PlateOpacity ("Opacity", Range(0,1)) = 1
        _PlatePull ("Depth Pull", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent-1"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
            "PreviewType"="Plane"
        }

        Cull Off
        Lighting Off
        Fog { Mode Off }
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

        HLSLINCLUDE
            #include "UnityCG.cginc"

            // BasisNamePlateLayout has the same padding.
            #define HALF_HEIGHT 4.5
            #define PADDING 3.7
            #define GLOW 3.5

            #define PART_BODY 0
            #define PART_BOX 1

            struct appdata
            {
                float3 vertex : POSITION;
                float2 plate  : TEXCOORD1; // draw order, part
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 at  : TEXCOORD0;                  // place on the part
                nointerpolation float4 color : TEXCOORD1; // color, opacity
                nointerpolation float4 shape : TEXCOORD2; // half width, ring, lit, pointed at
                nointerpolation float4 extra : TEXCOORD3; // part, half height, progress or typing, level
                UNITY_VERTEX_OUTPUT_STEREO
            };

            struct Look
            {
                float4 a; // color, how much of it the ring shows
                float4 b; // name half width, voice level, 1 + load progress, lit
                float4 c; // pointed at
            };

            float _BasisNamePlateDepthPull;
            float4 _BasisNamePlateGround; // the menu's panel color, how solid it is
            float4 _BasisNamePlateFillStart;
            float4 _BasisNamePlateFillEnd;
            float _BasisNamePlateDrift;   // 0 with reduced motion

            #if defined(BASIS_NAMEPLATE_GPU)
                StructuredBuffer<float4> _PlateMatrices; // 4 columns a plate; w: opacity, -, plate to draw here, -
                StructuredBuffer<float4> _PlateLooks;    // 3 a plate
                #define _PlatePull 1.0
            #else
                float4 _PlateLookA, _PlateLookB, _PlateLookC;
                float _PlateOpacity, _PlatePull;
            #endif

            float4 PulledClipPos(float3 objectPos)
            {
                float3 worldPos = mul(unity_ObjectToWorld, float4(objectPos, 1.0)).xyz;
                if (unity_OrthoParams.w < 0.5)
                {
                    float3 toPoint = worldPos - _WorldSpaceCameraPos;
                    float dist = max(length(toPoint), 1e-5);
                    float pulled = max(dist - _BasisNamePlateDepthPull * _PlatePull, min(dist, max(dist * 0.5, _ProjectionParams.y * 2.0)));
                    worldPos = _WorldSpaceCameraPos + toPoint * (pulled / dist);
                }
                return UnityWorldToClipPos(worldPos);
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                int part = (int)(v.plate.y + 0.5);
                Look look;
                float opacity;
            #if defined(BASIS_NAMEPLATE_GPU)
                int plate = (int)round(_PlateMatrices[(int)(v.plate.x + 0.5) * 4 + 2].w);
                if (plate < 0)
                {
                    return o;
                }
                int row = plate * 4;
                look.a = _PlateLooks[plate * 3];
                look.b = _PlateLooks[plate * 3 + 1];
                look.c = _PlateLooks[plate * 3 + 2];
                opacity = _PlateMatrices[row].w;
            #else
                look.a = _PlateLookA;
                look.b = _PlateLookB;
                look.c = _PlateLookC;
                opacity = _PlateOpacity;
            #endif

                float2 corner = v.vertex.xy;
                float2 size;
                float z = 0;
                o.color = float4(look.a.rgb, opacity);
                o.extra = float4(part, HALF_HEIGHT, look.b.z, look.b.y);

                if (part == PART_BOX)
                {
                    size = look.b.xy + 0.5;
                    o.shape = float4(look.b.xyz, 0.0);
                    o.extra.z = look.b.w;
                }
                else
                {
                    float halfWidth = look.b.x + PADDING;
                    size = float2(halfWidth, HALF_HEIGHT) + GLOW;
                    z = -0.35;
                    o.shape = float4(halfWidth, look.a.w, look.b.w, look.c.x);
                }

                o.at = corner * size;
                float3 local = float3(-o.at.x, o.at.y, z); // the plate's front looks along +z, so its right is on the left

            #if defined(BASIS_NAMEPLATE_GPU)
                local = (_PlateMatrices[row] * local.x + _PlateMatrices[row + 1] * local.y
                       + _PlateMatrices[row + 2] * local.z + _PlateMatrices[row + 3]).xyz;
            #endif
                o.pos = PulledClipPos(local);
                return o;
            }

            float Capsule(float2 p, float halfWidth)
            {
                return length(float2(max(abs(p.x) - (halfWidth - HALF_HEIGHT), 0.0), p.y)) - HALF_HEIGHT;
            }

            float4 Body(v2f i, float pixel)
            {
                float2 p = i.at;
                float halfWidth = i.shape.x, ring = i.shape.y, lit = i.shape.z, hover = i.shape.w;
                float3 color = i.color.rgb;
                float d = Capsule(p, halfWidth);
                float inside = saturate(0.5 - d / pixel);
                float up = saturate(p.y / (HALF_HEIGHT * 2.0) + 0.5);

                float3 body = _BasisNamePlateGround.rgb * lerp(0.6, 1.5, up);
                float2 fromLight = float2(p.x / max(halfWidth, 1.0) + 0.3 - 0.45 * _BasisNamePlateDrift * sin(_Time.y * 0.8), up - 0.95);
                float light = saturate(1.0 - dot(fromLight * fromLight, float2(0.7, 1.1)));
                body += color * (lit * (0.025 + 0.11 * light * light));

                float width = max(lerp(0.3, 0.6, max(ring * (0.5 + 0.5 * lit), hover)), pixel);
                float edge = inside * saturate((d + width) / pixel + 0.5);
                float3 edgeColor = lerp(lerp(1.0, lerp(color, 1.0, 0.18 * lit), ring), 1.0, hover * 0.8);
                float edgeAlpha = max(lerp(lerp(0.1, 0.22, up), 1.0, ring), hover);

                float clear = 1.0 - _BasisNamePlateGround.a;
                float solid = 1.0 - clear * clear * clear;
                float3 plate = lerp(body, edgeColor, edge * edgeAlpha);
                float alpha = lerp(solid, 1.0, edge * edgeAlpha);

                // An avatar that is loading fills the ring, clockwise from the top.
                float progress = i.extra.z - 1.0;
                if (progress >= 0.0)
                {
                    float straight = halfWidth - HALF_HEIGHT, bend = UNITY_PI * HALF_HEIGHT;
                    float total = 4.0 * straight + 2.0 * bend;
                    float along = p.x > straight ? straight + HALF_HEIGHT * atan2(p.x - straight, p.y)
                                : p.x < -straight ? 3.0 * straight + bend + HALF_HEIGHT * atan2(-p.x - straight, -p.y)
                                : p.y < 0.0 ? 2.0 * straight + bend - p.x
                                : p.x < 0.0 ? total + p.x : p.x;
                    float band = inside * saturate((d + max(0.7, pixel)) / pixel + 0.5);
                    float filled = saturate((progress * total - along) / pixel + 0.5);
                    float3 fill = lerp(_BasisNamePlateFillStart.rgb, _BasisNamePlateFillEnd.rgb, saturate(along / total));
                    float shown = band * lerp(0.16, 1.0, filled);
                    plate = lerp(plate, lerp(1.0, fill, filled), shown);
                    alpha = max(alpha, shown);
                }

                return float4(plate, alpha * inside);
            }

            float4 Box(v2f i, float pixel)
            {
                float2 p = i.at;
                float2 halfSize = i.shape.xy;
                float radius = i.shape.z;
                float2 q = abs(p) - halfSize + radius;
                float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
                float inside = saturate(0.5 - d / pixel);
                float up = saturate(p.y / (halfSize.y * 2.0) + 0.5);
                float edge = saturate((d + max(0.2, pixel)) / pixel + 0.5) * lerp(0.1, 0.22, up);

                float clear = 1.0 - _BasisNamePlateGround.a;
                float solid = 1.0 - clear * clear * clear;
                float3 box = lerp(_BasisNamePlateGround.rgb * lerp(0.6, 1.5, up), 1.0, edge);
                float alpha = lerp(solid, 1.0, edge);

                // Somebody is typing: three dots, lit one after the other.
                if (i.extra.z > 0.5)
                {
                    float nth = clamp(round(p.x / 1.35), -1.0, 1.0);
                    float dotted = saturate(0.5 - (length(float2(p.x - nth * 1.35, p.y)) - 0.4) / pixel);
                    float beat = 0.5 + 0.5 * sin(_Time.y * 4.5 - nth * 1.1);
                    dotted *= lerp(0.6, lerp(0.22, 0.8, beat * beat), _BasisNamePlateDrift);
                    box = lerp(box, 1.0, dotted);
                    alpha = lerp(alpha, 1.0, dotted);
                }
                return float4(box, alpha * inside);
            }

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                int part = (int)(i.extra.x + 0.5);
                float pixel = max(length(float2(ddx(i.at.y), ddy(i.at.y))), 1e-4);
                float4 plate = part == PART_BOX ? Box(i, pixel) : Body(i, pixel);
                plate.a = saturate(plate.a) * i.color.a;
                clip(plate.a - 0.004);
                return plate;
            }

            v2f vertGlow(appdata v)
            {
                v2f o = vert(v);
                if ((int)(o.extra.x + 0.5) != PART_BODY || o.shape.z < 0.004)
                {
                    o.pos = 0;
                }
                return o;
            }

            float4 fragGlow(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float pixel = max(length(float2(ddx(i.at.y), ddy(i.at.y))), 1e-4);
                float d = Capsule(i.at, i.shape.x);
                float around = max(d, 0.0);
                float fade = saturate(1.0 - around / GLOW);
                float glow = exp(-around * 0.85) * fade * fade * i.shape.z * (0.3 + 0.4 * i.extra.w) * saturate(0.5 + d / pixel);
                return float4(i.color.rgb, glow * i.color.a);
            }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma multi_compile BASIS_NAMEPLATE_GPU BASIS_NAMEPLATE_OBJECT
            ENDHLSL
        }

        // The light around whoever talks. Apart from the plate, so that it leaves no depth behind.
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vertGlow
            #pragma fragment fragGlow
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma multi_compile BASIS_NAMEPLATE_GPU BASIS_NAMEPLATE_OBJECT
            ENDHLSL
        }
    }
}
