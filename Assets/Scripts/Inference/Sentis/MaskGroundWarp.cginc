#include "UnityCG.cginc"
sampler2D _MainTex; fixed4 _Color;
float4x4 _CurInvViewProj, _CapViewProj;
float4 _CurCamPos;
float _PlaneY, _WarpOn;

struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };

v2f vert(appdata v)
{
    v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color * _Color; return o;
}

// uv: 현재 화면 좌표(아래 원점). GL 규약 행렬(Camera.projectionMatrix * worldToCameraMatrix)
fixed4 Sample(float2 uv)
{
    if (_WarpOn < 0.5) return tex2Dlod(_MainTex, float4(uv, 0, 0));
    float4 f = mul(_CurInvViewProj, float4(uv * 2 - 1, 1, 1));
    float3 dir = f.xyz / f.w - _CurCamPos.xyz;
    float dy = _PlaneY - _CurCamPos.y;
    if (abs(dir.y) < 1e-6) return 0;
    float t = dy / dir.y;
    if (t <= 0) return 0;                       // 지평선 위
    float3 p = _CurCamPos.xyz + dir * t;
    float4 c = mul(_CapViewProj, float4(p, 1));
    if (c.w <= 0) return 0;                     // 추론 때 카메라 뒤
    float2 q = c.xy / c.w * 0.5 + 0.5;
    if (any(q < 0) || any(q > 1)) return 0;     // 추론 화면 밖
    return tex2Dlod(_MainTex, float4(q, 0, 0));
}
