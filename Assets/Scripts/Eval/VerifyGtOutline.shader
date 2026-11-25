// 검증 오버레이: GT 마스크 RT 의 가장자리만 노랑으로 (CPU 처리 없음)
Shader "Hidden/VerifyGtOutline"
{
    Properties
    {
        _MainTex ("GT", 2D) = "black" {}
        _Color ("Color", Color) = (1, 0.92, 0, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_TexelSize; fixed4 _Color;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 d = _MainTex_TexelSize.xy * 1.5;
                float c = step(0.5, tex2D(_MainTex, i.uv).r);
                float n = step(0.5, tex2D(_MainTex, i.uv + float2(d.x, 0)).r) + step(0.5, tex2D(_MainTex, i.uv - float2(d.x, 0)).r)
                        + step(0.5, tex2D(_MainTex, i.uv + float2(0, d.y)).r) + step(0.5, tex2D(_MainTex, i.uv - float2(0, d.y)).r);
                float edge = (c > 0.5 && n < 3.5) || (c < 0.5 && n > 0.5) ? 1.0 : 0.0;
                return fixed4(_Color.rgb, edge * _Color.a);
            }
            ENDCG
        }
    }
}
