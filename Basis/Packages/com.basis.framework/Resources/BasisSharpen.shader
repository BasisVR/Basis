Shader "Hidden/Basis/Sharpen"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "BasisSharpen"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // x: how far a pixel moves from its neighbours' average, y: how far past the darkest and brightest of them it may go,
            // as a share of their difference. Both grow with the setting, so every step of the slider shows. zw: the picture's size.
            float4 _BasisSharpen;

            // A range in which bright and dark weigh alike.
            float3 Encode(float3 color)
            {
                return sqrt(color / (1.0 + Max3(color.r, color.g, color.b)));
            }

            float3 Decode(float3 encoded)
            {
                float3 squared = encoded * encoded;
                return squared / max(1.0 - Max3(squared.r, squared.g, squared.b), 1e-4);
            }

            float3 Fetch(int2 pixel, int2 size)
            {
                return max(LOAD_TEXTURE2D_X(_BlitTexture, clamp(pixel, 0, size - 1)).rgb, 0.0);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                int2 pixel = int2(input.positionCS.xy);
                int2 size = int2(_BasisSharpen.zw);
                float4 source = LOAD_TEXTURE2D_X(_BlitTexture, pixel);
                float3 centre = max(source.rgb, 0.0);
                if (!(Max3(centre.r, centre.g, centre.b) <= 1000.0))
                {
                    return source;
                }

                float3 up = Fetch(pixel + int2(0, 1), size), down = Fetch(pixel - int2(0, 1), size);
                float3 left = Fetch(pixel - int2(1, 0), size), right = Fetch(pixel + int2(1, 0), size);
                float3 encoded = Encode(centre), a = Encode(up), b = Encode(down), c = Encode(left), d = Encode(right);
                float3 low = min(min(a, b), min(c, d)), high = max(max(a, b), max(c, d)), room = (high - low) * _BasisSharpen.y;
                float3 sharp = encoded + (encoded - (a + b + c + d) * 0.25) * _BasisSharpen.x;
                sharp = clamp(sharp, min(low, encoded) - room, max(high, encoded) + room);

                float3 brightest = max(centre, max(max(up, down), max(left, right)));
                float3 result = min(Decode(clamp(sharp, 0.0, 0.9999)), max(Max3(brightest.r, brightest.g, brightest.b), 1.0));
                // A single broken neighbour must not spread.
                return AnyIsNaN(result) || AnyIsInf(result) ? source : float4(result, source.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
