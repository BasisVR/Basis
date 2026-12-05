// A large icon of the menu (UI/Widgets/FreehandBigIcons.cs): a square that shows a picture sent by a prop, with its transparency. Drawn over everything like the local menu's texts.
Shader "Hidden/HaiVr/FreehandMenuIcon" {

Properties {
	_MainTex ("Picture", 2D) = "white" {}
}

SubShader {

	Tags
	{
		"Queue"="Overlay"
		"IgnoreProjector"="True"
		"RenderType"="Transparent"
	}

	Cull Off
	ZWrite Off
	Lighting Off
	Fog { Mode Off }
	ZTest Always
	Blend SrcAlpha OneMinusSrcAlpha

	Pass {
		CGPROGRAM
		#pragma target 3.5
		#pragma vertex VertShader
		#pragma fragment PixShader
		#include "UnityCG.cginc"

		sampler2D _MainTex;

		struct vertex_t
		{
			UNITY_VERTEX_INPUT_INSTANCE_ID
			float4	position		: POSITION;
			float2	uv				: TEXCOORD0;
		};

		struct pixel_t
		{
			UNITY_VERTEX_INPUT_INSTANCE_ID
			UNITY_VERTEX_OUTPUT_STEREO
			float4	position		: SV_POSITION;
			float2	uv				: TEXCOORD0;
		};

		pixel_t VertShader(vertex_t input)
		{
			pixel_t output;
			UNITY_INITIALIZE_OUTPUT(pixel_t, output);
			UNITY_SETUP_INSTANCE_ID(input);
			UNITY_TRANSFER_INSTANCE_ID(input, output);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
			output.position = UnityObjectToClipPos(input.position);
			output.uv = input.uv;
			return output;
		}

		fixed4 PixShader(pixel_t input) : SV_Target
		{
			UNITY_SETUP_INSTANCE_ID(input);
			fixed4 c = tex2D(_MainTex, input.uv);
			if (c.a <= 0.003) discard;
			return c;
		}
		ENDCG
	}
}

Fallback Off
}
