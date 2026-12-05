Shader "Hidden/HaiVr/FreehandMenuDot"
{
    // The cursor of a hand (and the desktop pointer): a white ring with a soft black shadow, drawn on top of everything (another player's: _ZTest LessEqual, hidden by what is in front).
    // A ring half its size trails it, and the outline is stretched around both like an elastic band (the outline of the convex hull of the two circles). While the trailing circle is
    // inside the ring, it is just the ring.
    // The mesh is a flat grid (-0.5 .. 0.5) wrapped here onto the sphere the menu lies on, keeping the arc length (as FreehandMenuGlow.shader does): the object is at the cursor with
    // -z toward the centre of the sphere, its scale is (width, width, distance to the centre) in metres. Both rings are drawn on that surface.
    // _Cursor (set for each cursor): xy = the trailing circle, from the cursor along the unrolled sphere; z = the radius of the ring (metres).
    Properties
    {
        [HideInInspector] _Cursor ("Trail (xy) and radius (z)", Vector) = (0, 0, 0.009, 0)
        [HideInInspector] _ZTest ("Depth test", Float) = 8
    }
    SubShader
    {
        Tags { "Queue" = "Overlay+100" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Cull Off ZWrite Off ZTest [_ZTest]
        Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 _Cursor;
            struct v2f { float4 pos : SV_POSITION; float2 p : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float W = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
                float R = length(float3(unity_ObjectToWorld._m02, unity_ObjectToWorld._m12, unity_ObjectToWorld._m22));
                float2 m = v.vertex.xy;                                                    // place on the unrolled sphere, in widths of the grid
                float th = min(length(m) * W / max(R, 0.0001), 3.0);                       // the angle at the centre of the sphere
                float k = th > 0.0001 ? sin(th) / th : 1.0;
                o.pos = UnityObjectToClipPos(float4(m * k, -(1.0 - cos(th)), 1.0));
                o.p = m * W;                                                               // metres from the cursor, along the surface
                return o;
            }
            // Signed distance to the convex hull of two circles: radius r1 at the origin, radius r2 (smaller) at b.
            float hull(float2 p, float2 b, float r1, float r2)
            {
                float h = length(b);
                if (h <= (r1 - r2) * 1.001) return length(p) - r1;                          // the small one is inside the big one
                float2 up = b / h;
                float2 q = float2(abs(p.x * up.y - p.y * up.x), dot(p, up));              // x: from the axis, y: along it
                float s = (r1 - r2) / h;
                float c = sqrt(saturate(1.0 - s * s));
                float k = dot(q, float2(-s, c));
                if (k < 0.0) return length(q) - r1;
                if (k > c * h) return length(q - float2(0.0, h)) - r2;
                return dot(q, float2(c, s)) - r1;
            }
            float4 frag(v2f i) : SV_Target
            {
                float r = _Cursor.z;
                float d = abs(hull(i.p, _Cursor.xy, r, r * 0.5));                           // metres from the middle of the outline
                float halfWidth = r * 0.16;
                float aa = max(fwidth(d), 0.000001);
                float white = saturate((halfWidth - d) / aa + 0.5);                        // the outline, edges smoothed over one pixel
                float e = (d - halfWidth) / (r * 0.55);                                     // 0 at the edge of the outline, 1 at the end of the shadow (on both sides)
                float layers = clamp(5.5 - 5.0 * e, 0.0, 5.0);                              // the shadow: how many of five 20 % black layers cover this point
                float glow = 1.0 - pow(0.8, layers);
                float alpha = white + (1.0 - white) * glow;
                return float4(white, white, white, alpha);                                  // premultiplied: white over black shadow
            }
            ENDHLSL
        }
    }
}
