Shader "Hidden/HaiVr/FreehandMenuGlow"
{
    // The faint background of the menu: a radial gradient, most opaque at the centre and fully transparent at its edge, and a smaller one that follows the cursor; the opacity of a pixel
    // is the sum of both, never above the background's own peak opacity, and the whole is then multiplied by up to 2 (the player's Background opacity). It covers the world (no depth test) and is drawn before everything of the menu itself (the queue is under that of the rectangles behind the
    // texts, Overlay-1).
    // The mesh is a flat grid (-0.5 .. 0.5) wrapped here onto the sphere the menu lies on, keeping the arc length (as FreehandMenuRect.shader does): the object's scale is
    // (width, width, sphere radius) in metres, its origin is the centre of the background and -z points at the player. The grid is stretched to cover both circles.
    Properties
    {
        _Color ("Colour (alpha: opacity at the centre, at half Background opacity)", Color) = (0, 0, 0, 0.425)
        _CursorOpacity ("Opacity at the cursor", Range(0, 1)) = 0.3
        [HideInInspector] _Strength ("The Background opacity option (0 .. 1), set by the menu", Range(0, 1)) = 1
        [HideInInspector] _Cursor ("Cursor: place (x, y) and radius (z), in widths of the background; set by the menu", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Overlay-2" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Color;
            float _CursorOpacity;
            float _Strength;
            float4 _Cursor;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 p : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float W = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
                float R = length(float3(unity_ObjectToWorld._m02, unity_ObjectToWorld._m12, unity_ObjectToWorld._m22));
                // the square that covers the background's circle and the cursor's
                float2 lo = float2(-0.5, -0.5), hi = float2(0.5, 0.5);
                if (_Cursor.z > 0.0)
                {
                    lo = min(lo, _Cursor.xy - _Cursor.z);
                    hi = max(hi, _Cursor.xy + _Cursor.z);
                }
                float2 m = lerp(lo, hi, v.vertex.xy + 0.5);                                // place on the unrolled sphere, in widths of the background
                float th = min(length(m) * W / max(R, 0.0001), 3.0);                       // the angle at the centre of the sphere
                float k = th > 0.0001 ? sin(th) / th : 1.0;
                o.pos = UnityObjectToClipPos(float4(m * k, -(1.0 - cos(th)), 1.0));
                o.p = m;
                return o;
            }
            // the opacity of one shade at t (1 at its centre, 0 at its edge), `peak` at its centre
            float Shade(float peak, float t)
            {
                t = saturate(t);
                float ease = t * t * t * (t * (t * 6.0 - 15.0) + 10.0);                    // ease in, ease out: flat at the centre and at the edge
                #ifdef UNITY_COLORSPACE_GAMMA
                return peak * ease;
                #else
                // blending is done on linear colours, which bends the curve as it is seen: the curve is applied to the darkening on screen
                float seen = 1.0 - pow(max(1.0 - peak, 0.0), 1.0 / 2.2);                   // the darkening on screen at the centre
                return 1.0 - pow(1.0 - seen * ease, 2.2);
                #endif
            }
            float4 frag(v2f i) : SV_Target
            {
                float alpha = Shade(_Color.a, 1.0 - length(i.p) * 2.0);
                if (_Cursor.z > 0.0) alpha += Shade(_CursorOpacity, 1.0 - length(i.p - _Cursor.xy) / _Cursor.z);
                alpha = min(alpha, _Color.a) * (_Strength * 2.0);                          // the ceiling (no darker than the centre of the background), then the player's Background opacity: 100% is twice that
                // a little noise, under one step of an 8-bit colour, so that so faint a gradient does not show rings
                float noise = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));
                if (alpha > 0.0) alpha = saturate(alpha + (noise - 0.5) / 255.0);
                return float4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
