#ifndef BASIS_TRACE_CUTOUTS_INCLUDED
#define BASIS_TRACE_CUTOUTS_INCLUDED

// The alpha test for rays against an acceleration structure whose cutouts BasisTraceCutouts keeps.
//
// Include this instead of TraceRayAndQueryHit.hlsl: the any hit function has to be known when TraceRay.hlsl is read.
// TraceRayClosestHit and TraceRayAnyHit still treat everything as solid, the BasisTrace pair below is what tests alpha.

#define UNIFIED_RT_ANYHIT_FUNC BasisTraceCutoutAnyHit
#include "Packages/com.unity.render-pipelines.core/Runtime/UnifiedRayTracing/TraceRayAndQueryHit.hlsl"

struct BasisTraceCutout
{
    uint firstCorner;
    uint triangles;
    // The mask's slice, and whether the texture clamps along u (bit 30) and v (bit 31) instead of repeating.
    uint slice;
    // Zero while the texture coordinates or the mask are not there yet, and the triangle is solid.
    float cutoff;
    float4 scaleOffset;
};

StructuredBuffer<BasisTraceCutout> _BasisTraceCutoutInstances;
StructuredBuffer<uint> _BasisTraceCutoutUvs;
Texture2DArray<float> _BasisTraceCutoutMasks;
int _BasisTraceCutoutCount;

float2 BasisTraceCutoutCorner(uint index)
{
    uint packed = _BasisTraceCutoutUvs[index];
    return float2(packed & 0xffffu, packed >> 16) * (1.0 / 65535.0);
}

bool BasisTraceCutoutSolid(uint instanceID, uint primitiveIndex, float2 barycentrics)
{
    BasisTraceCutout cutout = _BasisTraceCutoutInstances[instanceID];
    if (cutout.cutoff <= 0.0 || primitiveIndex >= cutout.triangles) { return true; }

    uint corner = cutout.firstCorner + primitiveIndex * 3u;
    float2 uv = BasisTraceCutoutCorner(corner) * (1.0 - barycentrics.x - barycentrics.y)
        + BasisTraceCutoutCorner(corner + 1u) * barycentrics.x
        + BasisTraceCutoutCorner(corner + 2u) * barycentrics.y;
    uv = uv * cutout.scaleOffset.xy + cutout.scaleOffset.zw;

    uint width, height, slices;
    _BasisTraceCutoutMasks.GetDimensions(width, height, slices);
    uv = float2((cutout.slice & 0x40000000u) != 0u ? saturate(uv.x) : frac(uv.x), (cutout.slice & 0x80000000u) != 0u ? saturate(uv.y) : frac(uv.y));
    uint2 texel = min(uint2(uv * float2(width, height)), uint2(width - 1u, height - 1u));
    return _BasisTraceCutoutMasks.Load(int4(texel, cutout.slice & 0xffffu, 0)) >= cutout.cutoff;
}

uint BasisTraceCutoutAnyHit(UnifiedRT::HitContext hitContext, inout UnifiedRT::Hit payload)
{
    return BasisTraceCutoutSolid(hitContext.InstanceID(), hitContext.PrimitiveIndex(), hitContext.UvBarycentrics()) ? UnifiedRT::kAcceptHit : UnifiedRT::kIgnoreHit;
}

// Without a single cutout in the structure the rays ask for solid triangles only, and the test is never reached.
uint BasisTraceCutoutFlags()
{
    return _BasisTraceCutoutCount > 0 ? UnifiedRT::kRayFlagNone : UnifiedRT::kRayFlagForceOpaque;
}

UnifiedRT::Hit BasisTraceClosestHit(UnifiedRT::DispatchInfo dispatchInfo, UnifiedRT::RayTracingAccelStruct accelStruct, uint instanceMask, UnifiedRT::Ray ray, uint rayFlags)
{
    UnifiedRT::Hit hit = UnifiedRT::Hit::Invalid();
    UnifiedRT::TraceRay(dispatchInfo, accelStruct, instanceMask, ray, rayFlags | BasisTraceCutoutFlags(), hit);
    return hit;
}

bool BasisTraceAnyHit(UnifiedRT::DispatchInfo dispatchInfo, UnifiedRT::RayTracingAccelStruct accelStruct, uint instanceMask, UnifiedRT::Ray ray, uint rayFlags)
{
    UnifiedRT::Hit hit = UnifiedRT::Hit::Invalid();
    UnifiedRT::TraceRay(dispatchInfo, accelStruct, instanceMask, ray, rayFlags | BasisTraceCutoutFlags() | UnifiedRT::kRayFlagAcceptFirstHitAndEndSearch, hit);
    return hit.IsValid();
}

#endif
