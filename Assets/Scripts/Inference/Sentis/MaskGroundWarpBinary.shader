// MaskGroundWarp 와 같은 위치 보정, 출력은 0/1 (검증 측정용 Blit)
Shader "Hidden/MaskGroundWarpBinary"
{
    Properties { _MainTex ("Mask", 2D) = "black" {} _Color ("Tint", Color) = (1, 1, 1, 1) }
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "MaskGroundWarp.cginc"
            fixed4 frag(v2f i) : SV_Target { return Sample(i.uv).a > 0.004 ? 1 : 0; }
            ENDCG
        }
    }
}
