// 카메라 모델 V5: HDR 렌더 결과(노출·ACES 적용된 선형) → sRGB → 센서 노이즈(휘도 + 약한 색, 밝을수록 σ↑) → 3×3 렌즈 블러
// → sRGB 8bit RT 에 기록(하드웨어가 sRGB 로 인코딩하면서 마지막에 한 번만 8bit 양자화). 노이즈 식은 데이터 생성(ApplySensorNoise)과 같음.
Shader "Hidden/RobotCameraModelV5"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _SensorSigma ("Sensor Noise Sigma (sRGB 0-1)", Float) = 0
        _NoiseSeed ("Noise Seed", Float) = 0
    }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _SensorSigma;
            float _NoiseSeed;

            float3 LinearToSrgb(float3 c)
            {
                c = saturate(c);
                return lerp(1.055 * pow(c, 1.0 / 2.4) - 0.055, c * 12.92, step(c, 0.0031308));
            }
            float3 SrgbToLinear(float3 c)
            {
                c = saturate(c);
                return lerp(pow((c + 0.055) / 1.055, 2.4), c / 12.92, step(c, 0.04045));
            }
            float Hash(float2 p, float k)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031 + k * 0.1137 + _NoiseSeed * 0.0137);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }
            float Gauss(float2 p, float k)
            {
                float u1 = max(1.0 - Hash(p, k), 1e-6);
                float u2 = Hash(p, k + 17.0);
                return sqrt(-2.0 * log(u1)) * cos(6.2831853 * u2);
            }
            float3 Noisy(float2 px)
            {
                float2 uv = (px + 0.5) * _MainTex_TexelSize.xy;
                float3 c = LinearToSrgb(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb);
                if (_SensorSigma <= 0) return c;
                float sig = _SensorSigma * (0.7 + 0.5 * sqrt(saturate(dot(c, float3(0.2126, 0.7152, 0.0722)))));
                float nl = Gauss(px, 1.0) * sig;
                c += nl + float3(Gauss(px, 2.0), Gauss(px, 3.0), Gauss(px, 4.0)) * sig * 0.4;
                return saturate(c);
            }
            // 패스 0: 픽셀마다 노이즈 1회(sRGB 값을 그대로 ARGBHalf 임시 RT 에 저장)
            float4 frag(v2f_img i) : SV_Target
            {
                float2 size = _MainTex_TexelSize.zw;
                float2 px = min(floor(i.uv * size), size - 1);
                return float4(Noisy(px), 1.0);
            }
            ENDCG
        }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _SensorSigma;
            float3 SrgbToLinear(float3 c)
            {
                c = saturate(c);
                return lerp(pow((c + 0.055) / 1.055, 2.4), c / 12.92, step(c, 0.04045));
            }
            // 패스 1: 노이즈 낀 sRGB 에 3×3 렌즈 블러(가장자리 제외) → 선형으로 sRGB 8bit RT 에 기록(여기서 한 번만 양자화)
            float4 frag(v2f_img i) : SV_Target
            {
                float2 size = _MainTex_TexelSize.zw;
                float2 px = min(floor(i.uv * size), size - 1);
                float2 t = _MainTex_TexelSize.xy;
                float2 uv = (px + 0.5) * t;
                float3 s = tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb;
                if (_SensorSigma > 0 && px.x >= 1 && px.y >= 1 && px.x <= size.x - 2 && px.y <= size.y - 2)
                {
                    s = 0;
                    [unroll] for (int y = -1; y <= 1; y++)
                        [unroll] for (int x = -1; x <= 1; x++)
                            s += tex2Dlod(_MainTex, float4(uv + float2(x, y) * t, 0, 0)).rgb * ((x == 0 ? 2.0 : 1.0) * (y == 0 ? 2.0 : 1.0) / 16.0);
                }
                return float4(SrgbToLinear(s), 1.0);
            }
            ENDCG
        }
    }
}
