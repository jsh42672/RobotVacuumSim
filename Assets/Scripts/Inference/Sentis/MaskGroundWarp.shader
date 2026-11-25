// 추론 프레임의 마스크를 현재 카메라 화면으로 옮겨 그림.
// 액체는 수평면 y=_PlaneY 위에 있다고 보고, 현재 화면 픽셀 → 평면 위 점 → 추론 프레임 화면 좌표(평면 호모그래피)로 마스크를 읽는다.
// 사각형 uv = 화면 좌표(왼쪽 아래 0,0). 화면에 자를 부분이 있으면 RawImage.uvRect 가 그대로 반영된다.
// UI 는 머티리얼의 모든 패스를 그리므로 패스는 하나만 둔다(측정용은 MaskGroundWarpBinary).
Shader "Hidden/MaskGroundWarp"
{
    Properties
    {
        _MainTex ("Mask", 2D) = "black" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "MaskGroundWarp.cginc"
            fixed4 frag(v2f i) : SV_Target { return Sample(i.uv) * i.color; }
            ENDCG
        }
    }
}
