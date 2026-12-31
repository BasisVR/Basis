// Forked from "TextMeshPro/Mobile/Distance Field" for the global single-draw nameplate text merge.
// Identical SDF rendering, plus a per-plate GPU billboard: each glyph carries its owning plate id in
// TEXCOORD2 and is transformed by that plate's matrix (4 float4 columns) from _PlateMatrices in the
// vertex stage, so the CPU uploads only the small per-plate matrix buffer instead of the whole text
// vertex buffer every frame. Face/outline/underlay match the mobile shader; bevel/glow/env are not
// needed for nameplates.
// How soft an edge is comes from the screen, pixel by pixel. TMP has it from the scale its text was laid
// out at, which says nothing about a baked name on a plate of any size.

Shader "Basis/NamePlate/Text" {

Properties {
	_FaceColor          ("Face Color", Color) = (1,1,1,1)
	_FaceDilate			("Face Dilate", Range(-1,1)) = 0

	_OutlineColor	    ("Outline Color", Color) = (0,0,0,1)
	_OutlineWidth		("Outline Thickness", Range(0,1)) = 0
	_OutlineSoftness	("Outline Softness", Range(0,1)) = 0

	_UnderlayColor	    ("Border Color", Color) = (0,0,0,.5)
	_UnderlayOffsetX 	("Border OffsetX", Range(-1,1)) = 0
	_UnderlayOffsetY 	("Border OffsetY", Range(-1,1)) = 0
	_UnderlayDilate		("Border Dilate", Range(-1,1)) = 0
	_UnderlaySoftness 	("Border Softness", Range(0,1)) = 0

	_WeightNormal		("Weight Normal", float) = 0
	_WeightBold			("Weight Bold", float) = .5

	_ShaderFlags		("Flags", float) = 0
	_ScaleRatioA		("Scale RatioA", float) = 1
	_ScaleRatioB		("Scale RatioB", float) = 1
	_ScaleRatioC		("Scale RatioC", float) = 1

	_MainTex			("Font Atlas", 2D) = "white" {}
	_TextureWidth		("Texture Width", float) = 512
	_TextureHeight		("Texture Height", float) = 512
	_GradientScale		("Gradient Scale", float) = 5
	_ScaleX				("Scale X", float) = 1
	_ScaleY				("Scale Y", float) = 1
	_PerspectiveFilter	("Perspective Correction", Range(0, 1)) = 0.875
	_Sharpness			("Sharpness", Range(-1,1)) = 0

	_VertexOffsetX		("Vertex OffsetX", float) = 0
	_VertexOffsetY		("Vertex OffsetY", float) = 0

	_ClipRect			("Clip Rect", vector) = (-32767, -32767, 32767, 32767)
	_MaskSoftnessX		("Mask SoftnessX", float) = 0
	_MaskSoftnessY		("Mask SoftnessY", float) = 0

	_StencilComp		("Stencil Comparison", Float) = 8
	_Stencil			("Stencil ID", Float) = 0
	_StencilOp			("Stencil Operation", Float) = 0
	_StencilWriteMask	("Stencil Write Mask", Float) = 255
	_StencilReadMask	("Stencil Read Mask", Float) = 255

	_CullMode			("Cull Mode", Float) = 0
	_ColorMask			("Color Mask", Float) = 15

	_PlateOpacity		("Plate Opacity", Range(0,1)) = 1
	_PlatePull			("Plate Depth Pull", float) = 1
}

SubShader {
	Tags
	{
		"Queue"="Transparent"
		"IgnoreProjector"="True"
		"RenderType"="Transparent"
	}


	Stencil
	{
		Ref [_Stencil]
		Comp [_StencilComp]
		Pass [_StencilOp]
		ReadMask [_StencilReadMask]
		WriteMask [_StencilWriteMask]
	}

	Cull [_CullMode]
	ZWrite Off
	Lighting Off
	Fog { Mode Off }
	ZTest [unity_GUIZTestMode]
	Blend One OneMinusSrcAlpha
	ColorMask [_ColorMask]

	Pass {
		CGPROGRAM
		#pragma vertex VertShader
		#pragma fragment PixShader
		#pragma target 4.5
		// multi_compile (not shader_feature): the billboard materials are created at runtime, so the
		// needed variants must ship even though no build-asset material references them.
		#pragma multi_compile __ OUTLINE_ON
		#pragma multi_compile __ UNDERLAY_ON UNDERLAY_INNER

		#pragma multi_compile __ UNITY_UI_CLIP_RECT
		#pragma multi_compile __ UNITY_UI_ALPHACLIP
		#pragma multi_compile __ BASIS_NAMEPLATE_OBJECT

		#include "UnityCG.cginc"
		#include "UnityUI.cginc"
		#include "Packages/com.basis.textmeshpro/Shaders/TMPro_Properties.cginc"

		#if !defined(BASIS_NAMEPLATE_OBJECT)
		// 4 columns (float4) per plate, matching Unity's column-major Matrix4x4 memory. What is left over in
		// them (w) says how visible the plate is and how far its icons push the name aside.
		StructuredBuffer<float4> _PlateMatrices;
		#define _PlatePull 1.0
		#else
		float _PlateOpacity;
		float _PlatePull;
		#endif

		struct vertex_t {
			UNITY_VERTEX_INPUT_INSTANCE_ID
			float4	vertex			: POSITION;
			float3	normal			: NORMAL;
			fixed4	color			: COLOR;
			float4	texcoord0		: TEXCOORD0;
			float2	texcoord1		: TEXCOORD1;
			#if !defined(BASIS_NAMEPLATE_OBJECT)
			float2	plate			: TEXCOORD2;
			#endif
		};

		struct pixel_t {
			UNITY_VERTEX_INPUT_INSTANCE_ID
			UNITY_VERTEX_OUTPUT_STEREO
			float4	vertex			: SV_POSITION;
			fixed4	faceColor		: COLOR;
			fixed4	outlineColor	: COLOR1;
			float4	texcoord0		: TEXCOORD0;			// Texture UV, Mask UV
			float4	param			: TEXCOORD1;			// Weight(x), Outline(y), Underlay weight(z)
			half4	mask			: TEXCOORD2;			// Position in clip space(xy), Softness(zw)
			#if (UNDERLAY_ON | UNDERLAY_INNER)
			float4	texcoord1		: TEXCOORD3;			// Texture UV, alpha, reserved
			#endif
		};

		float _UIMaskSoftnessX;
        float _UIMaskSoftnessY;
        int _UIVertexColorAlwaysGammaSpace;

		float _BasisNamePlateDepthPull;
		float4 _BasisNamePlateGround;

		float4 PulledClipPos(float3 objectPos)
		{
			float3 worldPos = mul(unity_ObjectToWorld, float4(objectPos, 1.0)).xyz;
			if (unity_OrthoParams.w < 0.5)
			{
				float3 toPoint = worldPos - _WorldSpaceCameraPos;
				float dist = max(length(toPoint), 1e-5);
				float pulled = max(dist - _BasisNamePlateDepthPull * _PlatePull, min(dist, max(dist * 0.5, _ProjectionParams.y * 2.0)));
				worldPos = _WorldSpaceCameraPos + toPoint * (pulled / dist);
			}
			return UnityWorldToClipPos(worldPos);
		}

		pixel_t VertShader(vertex_t input)
		{
			pixel_t output;

			UNITY_INITIALIZE_OUTPUT(pixel_t, output);
			UNITY_SETUP_INSTANCE_ID(input);
			UNITY_TRANSFER_INSTANCE_ID(input, output);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

			float bold = step(input.texcoord0.w, 0);

			float4 vert = input.vertex;
			vert.x += _VertexOffsetX;
			vert.y += _VertexOffsetY;

			#if !defined(BASIS_NAMEPLATE_OBJECT)
			// Per-plate GPU billboard: plate-local glyph -> the merge's local space.
			int b = ((int)(input.plate.x + 0.5)) * 4;
			input.color.a *= _PlateMatrices[b].w;
			float3 bp = (_PlateMatrices[b]     * vert.x
			           + _PlateMatrices[b + 1] * vert.y
			           + _PlateMatrices[b + 2] * vert.z
			           + _PlateMatrices[b + 3]).xyz;
			vert = float4(bp, 1.0);
			#else
			input.color.a *= _PlateOpacity;
			#endif

			float4 vPosition = UnityObjectToClipPos(vert);

			float2 pixelSize = vPosition.w;
			pixelSize /= float2(_ScaleX, _ScaleY) * abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));

			float weight = lerp(_WeightNormal, _WeightBold, bold) / 4.0;
			weight = (weight + _FaceDilate) * _ScaleRatioA * 0.5;

            if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
            {
                input.color.rgb = UIGammaToLinear(input.color.rgb);
            }
            float opacity = input.color.a;
			#if (UNDERLAY_ON | UNDERLAY_INNER)
			opacity = 1.0;
			#endif

			fixed4 faceColor = fixed4(input.color.rgb, opacity) * _FaceColor;
			faceColor.rgb *= faceColor.a;

			fixed4 outlineColor = _OutlineColor;
			outlineColor.a *= opacity;
			outlineColor.rgb *= outlineColor.a;

			#if (UNDERLAY_ON | UNDERLAY_INNER)
			float x = -(_UnderlayOffsetX * _ScaleRatioC) * _GradientScale / _TextureWidth;
			float y = -(_UnderlayOffsetY * _ScaleRatioC) * _GradientScale / _TextureHeight;
			float2 layerOffset = float2(x, y);
			#endif

			// Generate UV for the Masking Texture
			float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
			float2 maskUV = (vert.xy - clampedRect.xy) / (clampedRect.zw - clampedRect.xy);

			// Populate structure for pixel shader
			output.vertex = PulledClipPos(vert.xyz);
			output.faceColor = faceColor;
			output.outlineColor = outlineColor;
			output.texcoord0 = float4(input.texcoord0.x, input.texcoord0.y, maskUV.x, maskUV.y);
			output.param = float4(weight, _OutlineWidth * _ScaleRatioA * 0.5, weight + _UnderlayDilate * _ScaleRatioC * 0.5, 0);

			const half2 maskSoftness = half2(max(_UIMaskSoftnessX, _MaskSoftnessX), max(_UIMaskSoftnessY, _MaskSoftnessY));
			output.mask = half4(vert.xy * 2 - clampedRect.xy - clampedRect.zw, 0.25 / (0.25 * maskSoftness + pixelSize.xy));
			#if (UNDERLAY_ON || UNDERLAY_INNER)
			output.texcoord1 = float4(input.texcoord0 + layerOffset, input.color.a, 0);
			#endif

			return output;
		}


		// How much of the pixel is inside, for each of 4 weights: 4 looks at it, as thin strokes far away are finer than a pixel.
		float4 Inside(float2 uv, float2 dx, float2 dy, float scale, float4 weights)
		{
			float4 bias = (0.5 - weights) * scale - 0.5;
			float4 inside = saturate(tex2D(_MainTex, uv + dx * 0.125 + dy * 0.375).a * scale - bias);
			inside += saturate(tex2D(_MainTex, uv - dx * 0.125 - dy * 0.375).a * scale - bias);
			inside += saturate(tex2D(_MainTex, uv + dx * 0.375 - dy * 0.125).a * scale - bias);
			inside += saturate(tex2D(_MainTex, uv - dx * 0.375 + dy * 0.125).a * scale - bias);
			return inside * 0.25;
		}

		// PIXEL SHADER
		float4 PixShader(pixel_t input) : SV_Target
		{
			UNITY_SETUP_INSTANCE_ID(input);

			float2 uv = input.texcoord0.xy;
			float2 dx = ddx(uv), dy = ddy(uv);
			float2 across = dx * float2(_TextureWidth, _TextureHeight), down = dy * float2(_TextureWidth, _TextureHeight);
			float texels = max(sqrt((dot(across, across) + dot(down, down)) * 0.5), 1e-4);
			float edge = 2.0 * _GradientScale * (_Sharpness + 1) / texels;

			float weight = input.param.x, outline = input.param.y;
			float scale = edge / (1 + _OutlineSoftness * _ScaleRatioA * edge);
			float4 inside = Inside(uv, dx, dy, scale, float4(weight, weight - outline, weight + outline, 0));
			float4 c = input.faceColor * inside.x;

			#ifdef OUTLINE_ON
			c = lerp(lerp(input.faceColor, input.outlineColor, sqrt(saturate(outline * scale * 2))), input.faceColor, inside.y);
			c *= inside.z;
			#endif

			#if (UNDERLAY_ON | UNDERLAY_INNER)
			// It is there for names on a see-through plate. On a solid one it is only dirt around the letters.
			float clearPlate = 1 - _BasisNamePlateGround.a;
			float layerScale = edge / (1 + _UnderlaySoftness * _ScaleRatioC * edge);
			float layer = saturate(tex2D(_MainTex, input.texcoord1.xy).a * layerScale - ((0.5 - input.param.z) * layerScale - 0.5));
			float4 layerColor = float4(_UnderlayColor.rgb, 1) * (_UnderlayColor.a * clearPlate * clearPlate * clearPlate);
			#if UNDERLAY_ON
			c += layerColor * layer * (1 - c.a);
			#else
			c += layerColor * (1 - layer) * inside.y * (1 - c.a);
			#endif
			#endif

			// Alternative implementation to UnityGet2DClipping with support for softness.
			#if UNITY_UI_CLIP_RECT
			half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
			c *= m.x * m.y;
			#endif

			#if (UNDERLAY_ON | UNDERLAY_INNER)
			c *= input.texcoord1.z;
			#endif

			#if UNITY_UI_ALPHACLIP
			clip(c.a - 0.001);
			#endif

			return c;
		}
		ENDCG
	}
}
}
