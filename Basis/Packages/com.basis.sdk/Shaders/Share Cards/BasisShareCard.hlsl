#ifndef BASIS_SHARE_CARD
#define BASIS_SHARE_CARD
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float RoundBox(float2 p, float2 h, float r) { float2 q = abs(p) - h + r; return min(max(q.x, q.y), 0) + length(max(q, 0)) - r; }

// Tone mapping lowers contrast and colour. This puts both back.
half3 Finish(half3 c)
{
    c = clamp(c, 0, 60);
    half l = dot(c, half3(0.2126, 0.7152, 0.0722));
    c = max(lerp(l.xxx, c, 1.38), 0);
    return c * 1.45 * lerp(0.72, 1, saturate(l * 2.2));
}
#endif
