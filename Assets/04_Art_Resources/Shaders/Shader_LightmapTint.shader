// 라이트맵에 색을 곱한 사본을 만든다. 맵 경보(MapAlarm)가 구운 조명을 어둡고 붉게 바꿀 때 한 번 쓴다.
Shader "Hidden/Pawntom/Lightmap Tint"
{
    Properties
    {
        _MainTex ("Lightmap", 2D) = "black" {}
        _Tint ("Tint (linear)", Vector) = (1, 1, 1, 1)
    }

    SubShader
    {
        ZTest Always
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Tint;

            float4 Frag(v2f_img input) : SV_Target
            {
                return float4(tex2D(_MainTex, input.uv).rgb * _Tint.rgb, 1);
            }
            ENDHLSL
        }
    }
}
