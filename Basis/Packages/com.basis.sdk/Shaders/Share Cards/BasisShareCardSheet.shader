// Puts up to four pictures together into the one a folder shows.
Shader "Hidden/Basis/Share Card Sheet"
{
    Properties
    {
        _Item0("Item 1", 2D) = "black" {}
        _Item1("Item 2", 2D) = "black" {}
        _Item2("Item 3", 2D) = "black" {}
        _Item3("Item 4", 2D) = "black" {}
        _Icons("Icons", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "BasisShareCard.hlsl"
            TEXTURE2D(_Item0); TEXTURE2D(_Item1); TEXTURE2D(_Item2); TEXTURE2D(_Item3);
            TEXTURE2D(_Icons); SAMPLER(sampler_Icons);
            float4 _Crops[4], _IconUvs[4];
            half4 _Tints[4];
            float4 _Items; // how many, width and height of the window, the gap
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(float3 os : POSITION, float2 uv : TEXCOORD0) { V o; o.cs = TransformObjectToHClip(os); o.uv = uv; return o; }
            half4 frag(V i) : SV_Target
            {
                float2 cell = (_Items.yz - _Items.w * 3) * 0.5, p = (i.uv - 0.5) * _Items.yz;
                int2 at = int2(p.x > 0, p.y < 0);
                int n = at.y * 2 + at.x;
                if (n >= (int)_Items.x) return 0;
                float2 q = p - (float2(at.x, 1 - at.y) - 0.5) * (cell + _Items.w);
                const float line1 = 0.0022;
                float d = RoundBox(q, cell * 0.5, 0.018), pixel = max(fwidth(i.uv.x), 1e-6) * _Items.y;
                half4 tint = _Tints[n];
                float2 mark = q / (cell.y * 0.95);
                half icon = SAMPLE_TEXTURE2D_LOD(_Icons, sampler_Icons, _IconUvs[n].xy + mark * _IconUvs[n].zw, 0).r;
                icon = saturate((icon - 0.5) / (pixel / (cell.y * 0.95) * 7.5) + 0.5) * step(max(abs(mark.x), abs(mark.y)), 0.6);
                half3 c = lerp(tint.rgb * 0.16 + half3(0.012, 0.012, 0.022), lerp(tint.rgb, 1, 0.62), icon);
                float2 uv = (q / cell + 0.5) * _Crops[n].xy + _Crops[n].zw;
                half4 picture = n == 0 ? SAMPLE_TEXTURE2D_LOD(_Item0, sampler_LinearClamp, uv, 0) : n == 1 ? SAMPLE_TEXTURE2D_LOD(_Item1, sampler_LinearClamp, uv, 0) : n == 2 ? SAMPLE_TEXTURE2D_LOD(_Item2, sampler_LinearClamp, uv, 0) : SAMPLE_TEXTURE2D_LOD(_Item3, sampler_LinearClamp, uv, 0);
                c = lerp(c, picture.rgb, tint.a);
                c = lerp(tint.rgb, c, saturate(0.5 - (d + line1) / pixel));
                return half4(c, saturate(0.5 - d / pixel));
            }
            ENDHLSL
        }
    }
}
