// A rounded rectangle behind a text (Options > Appearance > Text background opacity). It is drawn by a TextMeshPro object whose text is 24 dots (24 quads): the shader ignores the glyphs
// and turns the quads into a strip of 24 cells that makes up the rectangle, so the rectangle can be bent onto the sphere the menu lies on like the texts (FreehandMenuText.shader).
//  - Size: the object's scale is (width, height, sphere radius) in metres. The origin is the centre of the rectangle, -z points at the player.
//  - Colour: the vertex colour (the text's colour) holds the opacity in alpha and the corner radius, as a fraction of the height, in red. The rectangle is black.
//  - Where two rectangles overlap, it is drawn once (stencil bit 64).
Shader "Hidden/HaiVr/FreehandMenuRectGhost" {

Properties {
	_MainTex ("Font Atlas", 2D) = "white" {}
}

SubShader {

	Tags
	{
		"Queue"="Transparent-1"
		"IgnoreProjector"="True"
		"RenderType"="Transparent"
	}

	Stencil { Ref 64 ReadMask 64 WriteMask 64 Comp NotEqual Pass Replace }

	Cull Off
	ZWrite Off
	Lighting Off
	Fog { Mode Off }
	ZTest [unity_GUIZTestMode]
	Blend One OneMinusSrcAlpha

	Pass {
		CGPROGRAM
		#pragma target 3.5
		#pragma vertex VertShader
		#pragma fragment PixShader
		#include "FreehandMenuRect.cginc"
		ENDCG
	}
}

Fallback Off
}
