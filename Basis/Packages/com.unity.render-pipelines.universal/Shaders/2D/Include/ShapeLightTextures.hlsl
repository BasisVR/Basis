#ifndef SHAPE_LIGHT_TEXTURES_INCLUDED
#define SHAPE_LIGHT_TEXTURES_INCLUDED

// The 2D lighting buffers have a slice per view only in single-pass XR. Elsewhere they stay plain 2D textures, and are
// sampled as such, because TEXTURE2D_X is an array on most graphics APIs even without XR.
#if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
    #define LIGHT2D_TEXTURES_PER_VIEW 1
    #define TEXTURE2D_LIGHT2D(textureName)                              TEXTURE2D_X(textureName)
    #define SAMPLE_TEXTURE2D_LIGHT2D(textureName, samplerName, coord2)  SAMPLE_TEXTURE2D_X(textureName, samplerName, coord2)
#else
    #define LIGHT2D_TEXTURES_PER_VIEW 0
    #define TEXTURE2D_LIGHT2D(textureName)                              TEXTURE2D(textureName)
    #define SAMPLE_TEXTURE2D_LIGHT2D(textureName, samplerName, coord2)  SAMPLE_TEXTURE2D(textureName, samplerName, coord2)
#endif

#define SHAPE_LIGHT_TEXTURE(index)\
    TEXTURE2D_LIGHT2D(_ShapeLightTexture##index);\
    SAMPLER(sampler_ShapeLightTexture##index);

SHAPE_LIGHT_TEXTURE(0)
SHAPE_LIGHT_TEXTURE(1)
SHAPE_LIGHT_TEXTURE(2)
SHAPE_LIGHT_TEXTURE(3)

#define SAMPLE_SHAPE_LIGHT_TEXTURE(index, uv) SAMPLE_TEXTURE2D_LIGHT2D(_ShapeLightTexture##index, sampler_ShapeLightTexture##index, uv)

// Converts a screen position from ComputeScreenPos() and the perspective divide to a light texture UV.
float2 GetShapeLightUV(float2 positionNDC)
{
    return positionNDC;
}

#endif
