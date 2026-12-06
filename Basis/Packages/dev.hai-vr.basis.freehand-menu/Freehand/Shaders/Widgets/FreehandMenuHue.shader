// The OKLch colour picker of the menu (UI/Widgets/FreehandColorPickerWidget.cs; Options > Appearance > Text colour is one): a thin ring of OKLch colours (lightness 0.7875, the hue going round it,
// at a fixed chroma: the chosen colour does not change it) with a marker at the chosen hue, and inside it a square. Two forms:
//   0 "ch":  the square has the final colour (the chosen chroma and hue at the given lightness).
//   1 "lch": the square is the lightness / chroma plane of the chosen hue (chroma 0 to 0.32 from left to right, lightness 0 to 1 from bottom to top) with a marker at the chosen colour;
//            the colours sRGB cannot show are drawn dark (their chroma lowered until they fit, then darkened), so the shape of what can be shown is seen.
// Like FreehandMenuRect.shader it is drawn by a TextMeshPro object of 24 dots (24 quads, here a grid of 6 x 4 cells) whose scale is (diameter, diameter, sphere radius), bent onto the sphere.
// The vertex colour holds the colour and the form. Red, green and blue are the three base-58 digits (red the lowest) of N = hue + 360 * (chroma + 201 * form), each stored as the byte
// 140 + 2 * digit (hue in degrees 0-359, chroma in steps of 0.002, 0-200). Alpha is the byte 55 + lightness (in steps of 0.005, 0-200), or 54 for the lightness the menu uses, 0.7875.
// Why digits: in a linear colour space project TextMeshPro converts the red, green and blue bytes of the vertex colour from gamma to linear (TMP_Text, m_ConvertToLinearSpace), which bends
// a plain 0-1 value and loses most of its 256 steps. The bytes from 140 up survive that conversion distinctly, so the shader undoes it and reads each digit back exactly. Alpha is not converted.
Shader "Hidden/HaiVr/FreehandMenuHue" {

Properties {
	_MainTex ("Font Atlas", 2D) = "white" {}
	_Bright ("Text brightness factor (sRGB multiplier applied to the final colour of form 0)", Float) = 1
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
	Blend One OneMinusSrcAlpha

	Pass {
		CGPROGRAM
		#pragma target 3.5
		#pragma vertex VertShader
		#pragma fragment PixShader
		#include "UnityCG.cginc"

		float _Bright;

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
			float2	local			: TEXCOORD0;		// metres from the centre, flat
			float4	par				: TEXCOORD1;		// diameter, chroma, hue (radians), lightness
			float	form			: TEXCOORD2;		// 0 "ch", 1 "lch"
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

			uint cell = vid >> 2;
			uint cn = vid & 3u;
			float cu = (cn == 2u || cn == 3u) ? 1 : 0;
			float cv = (cn == 1u || cn == 2u) ? 1 : 0;
			float col = (float)(cell % 6u);
			float row = (float)(cell / 6u);
			float2 lp = float2((col + cu) / 6.0 - 0.5, (row + cv) / 4.0 - 0.5) * float2(W, H);

			float d = length(lp);
			float th = min(d / max(R, 0.0001), 1.2);
			float k = th > 0.0001 ? sin(th) / th : 1;
			float2 bent = lp * k;
			float4 vert = float4(bent.x / max(W, 0.00001), bent.y / max(H, 0.00001), -(1 - cos(th)), 1);

			output.position = UnityObjectToClipPos(vert);
			output.local = lp;
			float4 c = input.color;
			#ifndef UNITY_COLORSPACE_GAMMA
			// undo TextMeshPro's gamma to linear conversion of the bytes (it truncates: half a step is added back)
			float3 lin3 = (floor(c.rgb * 255.0 + 0.5) + 0.5) / 255.0;
			c.rgb = lin3 <= 0.0031308 ? 12.92 * lin3 : 1.055 * pow(lin3, 1.0 / 2.4) - 0.055;
			#endif
			float3 dg = clamp(round((c.rgb * 255.0 - 140.0) / 2.0), 0, 57);
			float n = dg.r + 58.0 * dg.g + 3364.0 * dg.b;
			float hi = floor((n + 0.5) / 360.0);
			float hueDeg = n - 360.0 * hi;
			float form = floor((hi + 0.5) / 201.0);
			float chroma = (hi - 201.0 * form) * 0.002;
			float ab = round(c.a * 255.0);
			float light = ab < 54.5 ? 0.7875 : saturate((ab - 55.0) * 0.005);
			output.par = float4(W, chroma, hueDeg * 0.017453292, light);
			output.form = form;
			return output;
		}

		float3 OklabToLinear(float L, float a, float b)
		{
			float l = L + 0.3963377774 * a + 0.2158037573 * b;
			float m = L - 0.1055613458 * a - 0.0638541728 * b;
			float s = L - 0.0894841775 * a - 1.2914855480 * b;
			l = l * l * l; m = m * m * m; s = s * s * s;
			return float3(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
			             -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
			             -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
		}

		// The colour of an OKLab lightness / chroma / hue, as the render target wants it (linear in a linear colour space project, where the target does the sRGB encoding itself; sRGB-encoded
		// otherwise); when it does not fit in sRGB the chroma is lowered until it does.
		float3 OklchToSrgb(float L, float C, float h)
		{
			float lo = 0, hi = 1;
			float3 lin = OklabToLinear(L, C * cos(h), C * sin(h));
			if (any(lin < -0.0001) || any(lin > 1.0001))
			{
				for (int i = 0; i < 12; i++)
				{
					float mid = (lo + hi) * 0.5;
					float3 t = OklabToLinear(L, C * mid * cos(h), C * mid * sin(h));
					if (any(t < -0.0001) || any(t > 1.0001)) hi = mid; else lo = mid;
				}
				lin = OklabToLinear(L, C * lo * cos(h), C * lo * sin(h));
			}
			lin = saturate(lin);
			#ifdef UNITY_COLORSPACE_GAMMA
			return lin <= 0.0031308 ? 12.92 * lin : 1.055 * pow(lin, 1.0 / 2.4) - 0.055;
			#else
			return lin;
			#endif
		}

		bool InGamut(float L, float C, float h)
		{
			float3 lin = OklabToLinear(L, C * cos(h), C * sin(h));
			return !(any(lin < -0.0001) || any(lin > 1.0001));
		}

		// premultiplied "over": a layer of colour c and coverage k on top of what is there
		void Over(inout float3 rgb, inout float a, float3 c, float k)
		{
			rgb = c * k + rgb * (1 - k);
			a = k + a * (1 - k);
		}

		fixed4 PixShader(pixel_t input) : SV_Target
		{
			UNITY_SETUP_INSTANCE_ID(input);
			float R = input.par.x * 0.5;
			float Ro = R * 0.96;                                  // a thin ring, from 0.80 R to 0.96 R (the marker needs the room left outside it)
			float Ri = R * 0.80;
			float2 p = input.local;
			float r = length(p);
			float fwr = max(fwidth(r), 0.000001);
			float covRing = saturate(0.5 - (r - Ro) / fwr) * saturate(0.5 + (r - Ri) / fwr);

			// the ring: the hue goes round it, at a fixed chroma (the chosen chroma does not change it); a small white circle, filled with the hue under it, marks the chosen hue
			float hue = atan2(p.y, p.x);
			float3 ringCol = OklchToSrgb(0.7875, 0.15, hue);
			float2 m = float2(cos(input.par.z), sin(input.par.z)) * R * 0.88;
			float dm = length(p - m);
			float fwm = max(fwidth(dm), 0.000001);
			float markOuter = saturate(0.5 - (dm - R * 0.115) / fwm);
			float markInner = saturate(0.5 - (dm - R * 0.08) / fwm);
			float3 chosenRing = OklchToSrgb(0.7875, 0.15, input.par.z);
			float3 col = ringCol;
			col = lerp(col, float3(1, 1, 1), markOuter);
			col = lerp(col, chosenRing, markInner);
			float alphaRing = max(covRing, markOuter);

			// inside the ring: a square with sharp corners (they stay a little inside the ring)
			float hs = 0.52 * R;
			float2 q = abs(p) - hs;
			float dr = max(q.x, q.y);
			float covRect = saturate(0.5 - dr / max(fwidth(dr), 0.000001));
			float3 finalCol = OklchToSrgb(input.par.w, input.par.y, input.par.z);
			// the menu multiplies the sRGB value of all its texts by the Text brightness factor, the hover colour too: the "ch" square shows the colour as it looks when hovered
			if (input.form < 0.5)
			{
				#ifdef UNITY_COLORSPACE_GAMMA
				finalCol *= _Bright;
				#else
				float3 enc = finalCol <= 0.0031308 ? 12.92 * finalCol : 1.055 * pow(max(finalCol, 0.0), 1.0 / 2.4) - 0.055;
				enc *= _Bright;
				finalCol = enc <= 0.04045 ? enc / 12.92 : pow((enc + 0.055) / 1.055, 2.4);
				#endif
			}
			float lch = input.form > 0.5 ? 1 : 0;

			// "lch": the square is the lightness / chroma plane of the chosen hue
			float2 uv = saturate(p / hs * 0.5 + 0.5);
			float pc = uv.x * 0.32;
			float3 planeCol = OklchToSrgb(uv.y, pc, input.par.z);
			if (!InGamut(uv.y, pc, input.par.z)) planeCol *= 0.3;
			float3 sqCol = lerp(finalCol, planeCol, lch);

			// "lch": the marker of the chosen colour, a disc of that colour in a white circle with a dark edge (seen on any colour of the plane)
			float2 ms = clamp((float2(input.par.y / 0.32, input.par.w) * 2 - 1) * hs, -hs, hs);
			float ds = length(p - ms);
			float fws = max(fwidth(ds), 0.000001);

			float3 rgb = col * alphaRing;
			float a = alphaRing;
			Over(rgb, a, sqCol, covRect);
			Over(rgb, a, float3(0, 0, 0), lch * 0.7 * saturate(0.5 - (ds - R * 0.085) / fws));
			Over(rgb, a, float3(1, 1, 1), lch * saturate(0.5 - (ds - R * 0.07) / fws));
			Over(rgb, a, finalCol, lch * saturate(0.5 - (ds - R * 0.048) / fws));
			if (a <= 0.01) discard;
			return fixed4(rgb, a);
		}
		ENDCG
	}
}

Fallback Off
}
