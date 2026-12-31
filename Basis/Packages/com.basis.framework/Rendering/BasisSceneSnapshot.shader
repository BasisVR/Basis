Shader "Hidden/Basis/SceneSnapshot"
{
    Properties
    {
        _Alpha ("Alpha", Range(0, 1)) = 0
        // Declared so that Unity knows it is an array: set on an undeclared property, it is silently not kept.
        [NoScaleOffset] _Snapshot ("Snapshot", 2DArray) = "" {}
    }
    SubShader
    {
        // Over the world, under the menu (Queue=Overlay, 4000). Players and the UI are drawn by an overlay camera
        // afterwards, so they are never behind this.
        Tags { "Queue" = "Transparent+999" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Slices 0-5: the left eye, 6-11: the right eye (the left one again when not stereo).
            // Each face looks along its own axis, 92 degrees wide so that the seams are not sampled.
            TEXTURE2D_ARRAY(_Snapshot);
            SAMPLER(sampler_Snapshot);

            float _Alpha;
            // From the world as it is now to the world as it was when the snapshot was taken.
            float4x4 _PresentToCapture;
            float4 _EyeLeft;
            float4 _EyeRight;
            float _Radius;
            float _Stereo;
            float _FaceHalfTan;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 ndc : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // The quad is given in clip space, so it covers each eye whatever the camera does.
                output.positionCS = float4(input.positionOS.xy, 0.5, 1.0);
                output.ndc = input.positionOS.xy;
                return output;
            }

            // Same table as the C# side: forward and up of each face. Right is cross(up, forward).
            static const float3 FaceForward[6] = { float3(1, 0, 0), float3(-1, 0, 0), float3(0, 1, 0), float3(0, -1, 0), float3(0, 0, 1), float3(0, 0, -1) };
            static const float3 FaceUp[6] = { float3(0, 1, 0), float3(0, 1, 0), float3(0, 0, -1), float3(0, 0, 1), float3(0, 1, 0), float3(0, 1, 0) };

            half3 SampleFaces(float3 direction, int eye)
            {
                float3 magnitude = abs(direction);
                int face;
                if (magnitude.x >= magnitude.y && magnitude.x >= magnitude.z)
                {
                    face = direction.x > 0 ? 0 : 1;
                }
                else if (magnitude.y >= magnitude.z)
                {
                    face = direction.y > 0 ? 2 : 3;
                }
                else
                {
                    face = direction.z > 0 ? 4 : 5;
                }
                float3 forward = FaceForward[face];
                float3 up = FaceUp[face];
                float3 right = cross(up, forward);
                float depth = dot(direction, forward);
                float2 uv = float2(dot(direction, right), dot(direction, up)) / (depth * _FaceHalfTan) * 0.5 + 0.5;
                return SAMPLE_TEXTURE2D_ARRAY_LOD(_Snapshot, sampler_Snapshot, uv, eye * 6 + face, 0).rgb;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if UNITY_REVERSED_Z
                const float farRaw = 0.0;
#else
                const float farRaw = 1.0;
#endif
                float4 farHomogeneous = mul(UNITY_MATRIX_I_VP, float4(input.ndc, farRaw, 1.0));
                float3 cameraWS = GetCameraPositionWS();
                float3 viewWS = normalize(farHomogeneous.xyz / farHomogeneous.w - cameraWS);

                // Where this eye is and where it looks, in the world the snapshot was taken in.
                float3 origin = mul(_PresentToCapture, float4(cameraWS, 1.0)).xyz;
                float3 direction = mul((float3x3)_PresentToCapture, viewWS);

#if defined(USING_STEREO_MATRICES)
                int eye = _Stereo > 0.5 ? (int)unity_StereoEyeIndex : 0;
#else
                int eye = 0;
#endif
                float3 center = eye == 0 ? _EyeLeft.xyz : _EyeRight.xyz;

                // The picture is taken to be on a sphere around where the eye was, so that moving the head
                // moves the picture a little, the way a distant world would.
                float3 fromCenter = origin - center;
                float b = dot(fromCenter, direction);
                float c = dot(fromCenter, fromCenter) - _Radius * _Radius;
                float t = -b + sqrt(max(b * b - c, 0.0));
                float3 lookup = fromCenter + direction * t;

                return half4(SampleFaces(lookup, eye), _Alpha);
            }
            ENDHLSL
        }
    }
}
