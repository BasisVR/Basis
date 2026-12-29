Shader "Basis/NamePlate/Panel"
{
    // Unlit, vertex-color, depth-tested transparent panel for the global single-draw nameplate
    // system. The panel color is the per-plate talk-mode color, carried in the vertex color
    // (set from CurrentColor each frame); the shader just renders it with a subtle top sheen.
    // While somebody talks the plate takes the menu's look: how far it is lit comes on top of the
    // resting alpha (GPU and vertex color) or in _Lit (one plate with its own material).
    // Procedural (no texture fetches), one material across every plate, VR single-pass safe.
    Properties
    {
        _Sheen ("Top Sheen", Range(0,0.4)) = 0.08
        _BaseColor ("Color", Color) = (1,1,1,1)
        _Lit ("Lit", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlendAlpha ("Src Blend Alpha", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlendAlpha ("Dst Blend Alpha", Float) = 10
        [ToggleUI] _ZWrite ("ZWrite", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
            "PreviewType"="Plane"
        }

        Cull Off
        Lighting Off
        Fog { Mode Off }
        ZWrite [_ZWrite]
        ZTest LEqual
        Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ BASIS_NAMEPLATE_GPU BASIS_NAMEPLATE_OBJECT

            #include "UnityCG.cginc"

            struct appdata
            {
                float3 vertex : POSITION;
                float4 color  : COLOR;
                float2 uv     : TEXCOORD0;
                float2 plate  : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos   : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv    : TEXCOORD0;
                float2 lit   : TEXCOORD1; // how far it is lit, and 1 in the middle to 0 at the edge
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float _Sheen;
            float4 _BaseColor;
            float _Lit;
            float _BasisNamePlateDepthPull;
            float4 _BasisNamePlateLit;   // the gradient's dark end (linear), and every plate's resting alpha
            float _BasisNamePlateDrift;  // how far the light moves

            float4 PulledClipPos(float3 objectPos)
            {
                float3 worldPos = mul(unity_ObjectToWorld, float4(objectPos, 1.0)).xyz;
                if (unity_OrthoParams.w < 0.5)
                {
                    float3 toPoint = worldPos - _WorldSpaceCameraPos;
                    float dist = max(length(toPoint), 1e-5);
                    float pulled = max(dist - _BasisNamePlateDepthPull, min(dist, max(dist * 0.5, _ProjectionParams.y * 2.0)));
                    worldPos = _WorldSpaceCameraPos + toPoint * (pulled / dist);
                }
                return UnityWorldToClipPos(worldPos);
            }

            #if defined(BASIS_NAMEPLATE_GPU)
                // Per-plate billboard data indexed by the plate id in TEXCOORD1.x. Positions stay
                // plate-local in the mesh; the GPU transforms them so the CPU only pushes these
                // (tiny) buffers each frame instead of the whole vertex buffer. Matrices are stored
                // as 4 columns (float4) per plate, matching Unity's column-major Matrix4x4 memory.
                StructuredBuffer<float4> _PlateMatrices;
                StructuredBuffer<float4> _PlateColors;
            #endif

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

            #if defined(BASIS_NAMEPLATE_GPU)
                int id = (int)(v.plate.x + 0.5);
                int b = id * 4;
                float3 p = (_PlateMatrices[b]     * v.vertex.x
                          + _PlateMatrices[b + 1] * v.vertex.y
                          + _PlateMatrices[b + 2] * v.vertex.z
                          + _PlateMatrices[b + 3]).xyz;
                o.pos = PulledClipPos(p);
                float4 col = _PlateColors[id];
            #elif defined(BASIS_NAMEPLATE_OBJECT)
                o.pos = PulledClipPos(v.vertex);
                float4 col = _BaseColor;
            #else
                o.pos = PulledClipPos(v.vertex);
                float4 col = v.color;
            #endif

                // CurrentColor (talk-mode color) arrives as an sRGB color. In a linear
                // project Unity doesn't auto-convert vertex colors the way it does a material
                // _BaseColor, so convert here or the grey (and every mode color) renders ~2x too
                // bright. Guarded so it's a no-op in gamma projects.
                float3 c = col.rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA) && !defined(BASIS_NAMEPLATE_OBJECT)
                    c = GammaToLinearSpace(c);
                #endif
                #if defined(BASIS_NAMEPLATE_OBJECT)
                    float lit = _Lit;
                #else
                    float lit = max((col.a - _BasisNamePlateLit.a) * 0.5, 0.0); // BasisRemoteNamePlateDriver.LitStep
                    lit = lit > 0.001 ? lit : 0.0;
                    col.a -= lit * 2.0;
                #endif
                o.color = fixed4(c, col.a);
                // The mesh is a fan around its middle, so this falls evenly to 0 at the edge.
                float2 fromMiddle = abs(v.uv - 0.5);
                o.lit = float2(saturate(lit), fromMiddle.x + fromMiddle.y < 0.0001 ? 1.0 : 0.0);

                o.uv = v.uv;
                return o;
            }

            // The menu's plate in the talk mode's color: a soft light over a dark ground and a fine bright edge.
            float4 LitPlate(float3 color, float alpha, float2 uv, float pixelsToEdge, float pixelsHigh)
            {
                float3 deep = color * color;
                float2 fromLight = uv - float2(0.34 + 0.22 * _BasisNamePlateDrift * sin(_Time.y * 0.8), 0.92);
                float light = saturate(1.0 - dot(fromLight * fromLight, float2(2.2, 0.8)));
                light = light * light * (3.0 - 2.0 * light);
                float3 bright = lerp(deep, color, 0.06);
                bright *= min(1.0, 0.25 / max(dot(bright, float3(0.2126, 0.7152, 0.0722)), 1e-4)); // names stay readable on it
                float3 body = lerp(lerp(_BasisNamePlateLit.rgb, deep, 0.12), bright, light);

                float inside = saturate(1.0 - pixelsToEdge / max(pixelsHigh * 0.3, 1.0));
                body += color * (inside * inside * 0.16);
                float edge = saturate(max(pixelsHigh * 0.035, 1.0) + 0.5 - pixelsToEdge) * saturate(pixelsHigh * 0.1);
                edge *= lerp(0.6, 1.0, uv.y);

                float solid = 1.0 - (1.0 - alpha) * (1.0 - alpha) * (1.0 - alpha);
                return float4(lerp(body, lerp(color, 1.0, 0.45), edge), lerp(solid, saturate(solid * 1.3), edge));
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Per-plate talk-mode color with a soft top-down sheen.
                float3 body = i.color.rgb * lerp(1.0 - _Sheen, 1.0 + _Sheen, i.uv.y);
                float4 plate = float4(body, i.color.a);

                float edgeStep = length(float2(ddx(i.lit.y), ddy(i.lit.y)));
                float highStep = length(float2(ddx(i.uv.y), ddy(i.uv.y)));
                UNITY_BRANCH
                if (i.lit.x > 0.0)
                {
                    plate = lerp(plate, LitPlate(i.color.rgb, i.color.a, i.uv, max(i.lit.y, 0.0) / max(edgeStep, 1e-6), 1.0 / max(highStep, 1e-6)), i.lit.x);
                }
                return fixed4(saturate(plate.rgb), plate.a);
            }

            ENDHLSL
        }
    }
}
