// The plate of the knocked-out bookmark (the bookmark of the page the player is on, in the bookmarks bar): a rounded rectangle of the label's colour, drawn wherever the knocked-out label did
// not write the stencil (FreehandMenuKnock*.shader, bit 128), so the label is punched out of it. Like FreehandMenuRect*.shader it is a text of 24 dots that the shader turns into a strip of
// 24 cells, so the rectangle is bent onto the sphere the menu lies on exactly like the label (a single quad would only have its four corners on the sphere).
//  - Size: the object's scale is (width, height, sphere radius) in metres. The origin is the centre of the rectangle, -z points at the player.
//  - Colour: the vertex colour (the text's colour) holds the plate's colour in rgb and the corner radius, as a fraction of the height, in alpha.
Shader "Hidden/HaiVr/FreehandMenuPlateRect" {

Properties {
	_MainTex ("Font Atlas", 2D) = "white" {}
	[HideInInspector] _Fade ("Fade of the menu (set by the menu)", Range(0,1)) = 1
}

SubShader {

	Tags
	{
		"Queue"="Overlay+1"
		"IgnoreProjector"="True"
		"RenderType"="Transparent"
	}

	Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp NotEqual Pass Keep }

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
		#define FREEHAND_FADE
		#include "FreehandMenuPlateRect.cginc"
		ENDCG
	}
}

Fallback Off
}
