Shader "Basis/Highlight/GenericMask"
{
    // Vanilla object-to-clip silhouette. Used by BasisHighlightFeature as the
    // fallback mask material for any renderer that doesn't ship with its own
    // BasisHighlightMaterialOverride. Renders R=1 over the silhouette, plus how the
    // highlight looks there: G dims it, B is the grab pulse, A the light around the
    // point aimed at. A mask that leaves G, B and A at zero is lit in full.

    SubShader
    {
        Tags
        {
            "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry"
        }
        LOD 100

        Pass
        {
            Name "GenericMask"
            Tags
            {
                "LightMode" = "BasisHighlightMask"
            }

            ZWrite Off
            ZTest LEqual
            Cull Off
            ColorMask RGBA

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _BASIS_HIGHLIGHT_OCCLUSION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #if defined(_BASIS_HIGHLIGHT_OCCLUSION)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #endif

            float4 _BasisHighlightContact;   // xyz point aimed at, w reveal radius (0 = all revealed)
            float4 _BasisHighlightLook;      // x dim, y pulse, z contact light radius, w reveal softness
            float4 _BasisHighlightOcclusion; // x dim where covered, yz depth pixels per mask pixel

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float fromContact = distance(input.positionWS, _BasisHighlightContact.xyz);
                half level = 1.0h - (half)_BasisHighlightLook.x;

                if (_BasisHighlightContact.w > 0.0)
                {
                    level *= 1.0h - (half)smoothstep(_BasisHighlightContact.w - _BasisHighlightLook.w, _BasisHighlightContact.w, fromContact);
                }

                #if defined(_BASIS_HIGHLIGHT_OCCLUSION)
                float sceneDepth = LinearEyeDepth(LoadSceneDepth(uint2(input.positionCS.xy * _BasisHighlightOcclusion.yz)), _ZBufferParams);
                float ownDepth = LinearEyeDepth(input.positionWS, GetWorldToViewMatrix());
                // Steep surfaces change depth a lot within one mask pixel; that is not something in front.
                float tolerance = ownDepth * 0.005 + fwidth(ownDepth) * 2.0;
                half covered = (half)smoothstep(0.01, 0.03, ownDepth - sceneDepth - tolerance);
                level *= 1.0h - covered * (half)_BasisHighlightOcclusion.x;
                #endif

                half light = 0.0h;
                if (_BasisHighlightLook.z > 0.0)
                {
                    light = (half)saturate(1.0 - fromContact / _BasisHighlightLook.z);
                    light *= light * level;
                }

                return half4(1.0h, 1.0h - level, (half)_BasisHighlightLook.y, light);
            }
            ENDHLSL
        }
    }
}
