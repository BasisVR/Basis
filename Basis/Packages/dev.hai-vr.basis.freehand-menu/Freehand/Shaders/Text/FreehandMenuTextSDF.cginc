// The text pass shared by FreehandMenuText, FreehandMenuTextGhost, FreehandMenuKnock and FreehandMenuKnockGhost (a TextMeshPro distance-field text bent onto the menu's sphere).
// Each .shader keeps its Properties, queue, ZTest and stencil, sets its #pragma lines, then defines what it needs and includes this file:
//  - FREEHAND_KNOCK: the knocked-out label of the current bookmark (only the glyph's inside is drawn, its face is invisible; see FreehandMenuKnock.shader)
//  - FREEHAND_FADE: multiply by _Fade, set by the menu while it fades (the local menu's knock; the vertex alpha of those means something else)
#include "UnityCG.cginc"
#include "UnityUI.cginc"
#include "Packages/com.basis.textmeshpro/Shaders/TMPro_Properties.cginc"
#include "Packages/com.basis.textmeshpro/Shaders/TMPro.cginc"

#ifdef FREEHAND_FADE
float _Fade;
#endif

struct vertex_t
{
	UNITY_VERTEX_INPUT_INSTANCE_ID
	float4	position		: POSITION;
	float3	normal			: NORMAL;
	fixed4	color			: COLOR;
	float4	texcoord0		: TEXCOORD0;
	float2	texcoord1		: TEXCOORD1;
};

struct pixel_t
{
	UNITY_VERTEX_INPUT_INSTANCE_ID
	UNITY_VERTEX_OUTPUT_STEREO
	float4	position		: SV_POSITION;
	fixed4	color			: COLOR;
	float2	atlas			: TEXCOORD0;		// Atlas
	float4	param			: TEXCOORD1;		// alphaClip, scale, bias, weight
	float4	mask			: TEXCOORD2;		// Position in object space(xy), pixel Size(zw)
	float3	viewDir			: TEXCOORD3;

    #if (UNDERLAY_ON || UNDERLAY_INNER)
	float4	texcoord2		: TEXCOORD4;		// u,v, scale, bias
	fixed4	underlayColor	: COLOR1;
    #endif

	float4 textures			: TEXCOORD5;
};

// Used by Unity internally to handle Texture Tiling and Offset.
uniform float	_Curve;
uniform float4	_FaceTex_ST;
uniform float4	_OutlineTex_ST;
uniform float	_UIMaskSoftnessX;
        uniform float	_UIMaskSoftnessY;
        uniform int     _UIVertexColorAlwaysGammaSpace;

pixel_t VertShader(vertex_t input)
{
	pixel_t output;

	UNITY_INITIALIZE_OUTPUT(pixel_t, output);
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input,output);
	UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

	float bold = step(input.texcoord0.w, 0);

	float4 vert = input.position;
	vert.x += _VertexOffsetX;
	vert.y += _VertexOffsetY;

	// Curved text: the menu texts lie on the inside of a sphere. The object origin is on it, the object's -z points at the player, and the object's z scale holds the
	// sphere radius in metres (x and y scales are the text size). The flat glyphs are wrapped onto that sphere, keeping the arc length.
	{
		float rw = length(float3(unity_ObjectToWorld._m02, unity_ObjectToWorld._m12, unity_ObjectToWorld._m22));
		float sw = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
		if (rw > 0.0001 && sw > 0.0001 && _Curve > 0)
		{
			float rl = rw / sw;   // the radius in the units of x and y (the text size)
			float d = length(vert.xy);
			float th = min(d / rl, 1.2);
			float k = th > 0.0001 ? sin(th) / th : 1;
			vert.xy *= lerp(1, k, _Curve);
			vert.z -= lerp(0, 1 - cos(th), _Curve);   // z is in units of the z scale, which IS the radius: R * (1 - cos) metres
		}
	}

	float4 vPosition = UnityObjectToClipPos(vert);

	float2 pixelSize = vPosition.w;
	pixelSize /= float2(_ScaleX, _ScaleY) * abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
	float scale = rsqrt(dot(pixelSize, pixelSize));
	scale *= abs(input.texcoord0.w) * _GradientScale * (_Sharpness + 1);
	if (UNITY_MATRIX_P[3][3] == 0) scale = lerp(abs(scale) * (1 - _PerspectiveFilter), scale, abs(dot(UnityObjectToWorldDir(input.normal.xyz), normalize(WorldSpaceViewDir(vert)))));

	float weight = lerp(_WeightNormal, _WeightBold, bold) / 4.0;
	weight = (weight + _FaceDilate) * _ScaleRatioA * 0.5;

	float bias =(.5 - weight) + (.5 / scale);

	float alphaClip = (1.0 - _OutlineWidth*_ScaleRatioA - _OutlineSoftness*_ScaleRatioA);

    #if GLOW_ON
	alphaClip = min(alphaClip, 1.0 - _GlowOffset * _ScaleRatioB - _GlowOuter * _ScaleRatioB);
    #endif

	alphaClip = alphaClip / 2.0 - ( .5 / scale) - weight;

    #if (UNDERLAY_ON || UNDERLAY_INNER)
	float4 underlayColor = _UnderlayColor;
	underlayColor.rgb *= underlayColor.a;

	float bScale = scale;
	bScale /= 1 + ((_UnderlaySoftness*_ScaleRatioC) * bScale);
	float bBias = (0.5 - weight) * bScale - 0.5 - ((_UnderlayDilate * _ScaleRatioC) * 0.5 * bScale);

	float x = -(_UnderlayOffsetX * _ScaleRatioC) * _GradientScale / _TextureWidth;
	float y = -(_UnderlayOffsetY * _ScaleRatioC) * _GradientScale / _TextureHeight;
	float2 bOffset = float2(x, y);
    #endif

	// Generate UV for the Masking Texture
	float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
	float2 maskUV = (vert.xy - clampedRect.xy) / (clampedRect.zw - clampedRect.xy);

	// Support for texture tiling and offset
	float2 textureUV = input.texcoord1;
	float2 faceUV = TRANSFORM_TEX(textureUV, _FaceTex);
	float2 outlineUV = TRANSFORM_TEX(textureUV, _OutlineTex);


            if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
            {
                input.color.rgb = UIGammaToLinear(input.color.rgb);
            }
	output.position = vPosition;
	output.color = input.color;
	output.atlas =	input.texcoord0;
	output.param =	float4(alphaClip, scale, bias, weight);
	const half2 maskSoftness = half2(max(_UIMaskSoftnessX, _MaskSoftnessX), max(_UIMaskSoftnessY, _MaskSoftnessY));
	output.mask = half4(vert.xy * 2 - clampedRect.xy - clampedRect.zw, 0.25 / (0.25 * maskSoftness + pixelSize.xy));
	output.viewDir =	mul((float3x3)_EnvMatrix, _WorldSpaceCameraPos.xyz - mul(unity_ObjectToWorld, vert).xyz);
	#if (UNDERLAY_ON || UNDERLAY_INNER)
	output.texcoord2 = float4(input.texcoord0 + bOffset, bScale, bBias);
	output.underlayColor =	underlayColor;
	#endif
	output.textures = float4(faceUV, outlineUV);

	return output;
}


fixed4 PixShader(pixel_t input) : SV_Target
{
	UNITY_SETUP_INSTANCE_ID(input);

	float c = tex2D(_MainTex, input.atlas).a;

	#ifdef FREEHAND_KNOCK
	if (input.color.a < 0.75) discard;   // (a plate quad: not ours)
	clip((1 - saturate((input.param.z - c) * input.param.y)) - 0.35);   // inside the glyph only
	#endif

    #ifndef UNDERLAY_ON
	clip(c - input.param.x);
    #endif

	float	scale	= input.param.y;
	float	bias	= input.param.z;
	float	weight	= input.param.w;
	float	sd = (bias - c) * scale;

	float outline = (_OutlineWidth * _ScaleRatioA) * scale;
	float softness = (_OutlineSoftness * _ScaleRatioA) * scale;

	half4 faceColor = _FaceColor;
	half4 outlineColor = _OutlineColor;

	faceColor.rgb *= input.color.rgb;

	faceColor *= tex2D(_FaceTex, input.textures.xy + float2(_FaceUVSpeedX, _FaceUVSpeedY) * _Time.y);
	outlineColor *= tex2D(_OutlineTex, input.textures.zw + float2(_OutlineUVSpeedX, _OutlineUVSpeedY) * _Time.y);

	faceColor = GetColor(sd, faceColor, outlineColor, outline, softness);
	#ifdef FREEHAND_KNOCK
	faceColor = half4(0, 0, 0, 0);   // the face is knocked out; the shadow (underlay) below still shows
	#endif

    #if BEVEL_ON
	float3 dxy = float3(0.5 / _TextureWidth, 0.5 / _TextureHeight, 0);
	float3 n = GetSurfaceNormal(input.atlas, weight, dxy);

	float3 bump = UnpackNormal(tex2D(_BumpMap, input.textures.xy + float2(_FaceUVSpeedX, _FaceUVSpeedY) * _Time.y)).xyz;
	bump *= lerp(_BumpFace, _BumpOutline, saturate(sd + outline * 0.5));
	n = normalize(n- bump);

	float3 light = normalize(float3(sin(_LightAngle), cos(_LightAngle), -1.0));

	float3 col = GetSpecular(n, light);
	faceColor.rgb += col*faceColor.a;
	faceColor.rgb *= 1-(dot(n, light)*_Diffuse);
	faceColor.rgb *= lerp(_Ambient, 1, n.z*n.z);

	fixed4 reflcol = texCUBE(_Cube, reflect(input.viewDir, -n));
	faceColor.rgb += reflcol.rgb * lerp(_ReflectFaceColor.rgb, _ReflectOutlineColor.rgb, saturate(sd + outline * 0.5)) * faceColor.a;
    #endif

    #if UNDERLAY_ON
	float d = tex2D(_MainTex, input.texcoord2.xy).a * input.texcoord2.z;
	faceColor += input.underlayColor * saturate(d - input.texcoord2.w) * (1 - faceColor.a);
    #endif

    #if UNDERLAY_INNER
	float d = tex2D(_MainTex, input.texcoord2.xy).a * input.texcoord2.z;
	faceColor += input.underlayColor * (1 - saturate(d - input.texcoord2.w)) * saturate(1 - sd) * (1 - faceColor.a);
    #endif

    #if GLOW_ON
	float4 glowColor = GetGlowColor(sd, scale);
	faceColor.rgb += glowColor.rgb * glowColor.a;
    #endif

    // Alternative implementation to UnityGet2DClipping with support for softness.
    #if UNITY_UI_CLIP_RECT
	half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
	faceColor *= m.x * m.y;
    #endif

    #if UNITY_UI_ALPHACLIP
	clip(faceColor.a - 0.001);
    #endif

	#ifdef FREEHAND_FADE
	return faceColor * input.color.a * _Fade;
	#else
	return faceColor * input.color.a;
	#endif
}
