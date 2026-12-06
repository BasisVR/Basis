Shader "Hidden/HaiVr/FreehandMenuDepthLine"
{
    // Unlit line shader that RESPECTS the depth buffer (hidden behind objects), using the vertex colour. The line from a prop sub-menu to its position.
    // Its queue is BEFORE the menu texts (TextMeshPro overlay materials are drawn at "Transparent"), so the texts are drawn over the line, never the opposite.
    SubShader
    {
        Tags { "Queue" = "Transparent-100" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                return o;
            }
            float4 frag(v2f i) : SV_Target { return i.color; }
            ENDHLSL
        }
    }
}
