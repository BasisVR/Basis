// The pass shared by FreehandMenuPlateRect and FreehandMenuPlateRectGhost (see FreehandMenuPlateRect.shader). Each .shader keeps its own queue and ZTest.
//  - FREEHAND_FADE: multiply by _Fade, set by the menu while it fades (the local menu's plate)
#include "UnityCG.cginc"

#define CELLS 24.0

#ifdef FREEHAND_FADE
float _Fade;
#endif

struct vertex_t
{
	UNITY_VERTEX_INPUT_INSTANCE_ID
	float4	position		: POSITION;
	fixed4	color			: COLOR;
};

struct pixel_t
{
	UNITY_VERTEX_INPUT_INSTANCE_ID
	UNITY_VERTEX_OUTPUT_STEREO
	float4	position		: SV_POSITION;
	float2	local			: TEXCOORD0;		// metres from the centre of the rectangle, flat
	float4	par				: TEXCOORD1;		// width, height, corner radius (metres), 1
	fixed3	col				: TEXCOORD2;		// the colour of the plate
};

pixel_t VertShader(vertex_t input, uint vid : SV_VertexID)
{
	pixel_t output;
	UNITY_INITIALIZE_OUTPUT(pixel_t, output);
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
	UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

	float W = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
	float H = length(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
	float R = length(float3(unity_ObjectToWorld._m02, unity_ObjectToWorld._m12, unity_ObjectToWorld._m22));

	// quad number = cell of the strip; corner of the quad (TMP: 0 bottom-left, 1 top-left, 2 top-right, 3 bottom-right)
	uint cell = vid >> 2;
	uint cn = vid & 3u;
	float cu = (cn == 2u || cn == 3u) ? 1 : 0;
	float cv = (cn == 1u || cn == 2u) ? 1 : 0;
	float2 lp = float2(((float)cell + cu) / CELLS - 0.5, cv - 0.5) * float2(W, H);

	// wrapped onto the sphere, keeping the arc length (as in the text shader): the radius is the z scale
	float d = length(lp);
	float th = min(d / max(R, 0.0001), 1.2);
	float k = th > 0.0001 ? sin(th) / th : 1;
	float2 bent = lp * k;
	float4 vert = float4(bent.x / max(W, 0.00001), bent.y / max(H, 0.00001), -(1 - cos(th)), 1);

	output.position = UnityObjectToClipPos(vert);
	output.local = lp;
	output.par = float4(W, H, input.color.a * H, 1);
	output.col = input.color.rgb;
	return output;
}

fixed4 PixShader(pixel_t input) : SV_Target
{
	UNITY_SETUP_INSTANCE_ID(input);
	float2 half2 = input.par.xy * 0.5;
	float r = min(input.par.z, min(half2.x, half2.y));
	float2 q = abs(input.local) - (half2 - r);
	float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
	float cov = saturate(0.5 - d / max(fwidth(d), 0.000001));
	if (cov <= 0.01) discard;   // outside the corner: it must not write the stencil, or the rectangle next to it would have a notch
	#ifdef FREEHAND_FADE
	return fixed4(input.col * cov, cov) * _Fade;   // premultiplied; opaque unless the menu is fading
	#else
	return fixed4(input.col * cov, cov);   // opaque, premultiplied
	#endif
}
