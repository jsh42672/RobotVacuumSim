Shader "Hidden/RobotViewOnnxInputPreprocess"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _InputScale ("Input Scale", Vector) = (1, 1, 1, 1)
        _InputBias ("Input Bias", Vector) = (0, 0, 0, 0)
        _ConvertLinearToSrgb ("Convert Linear To sRGB", Float) = 0
        _InputGamma ("Input Gamma", Float) = 1
        _InputContrast ("Input Contrast", Float) = 1
        _UseBgr ("Use BGR", Float) = 0
        _SensorSigma ("Sensor Noise Sigma (sRGB 0-1, 0 = off)", Float) = 0
        _NoiseSeed ("Noise Seed", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _InputScale;
            float4 _InputBias;
            float _ConvertLinearToSrgb;
            float _InputGamma;
            float _InputContrast;
            float _UseBgr;
            float _SensorSigma;
            float _NoiseSeed;
            float4 _MainTex_TexelSize;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            float3 LinearToSrgb(float3 linearRgb)
            {
                linearRgb = saturate(linearRgb);
                float3 low = linearRgb * 12.92;
                float3 high = 1.055 * pow(linearRgb, 1.0 / 2.4) - 0.055;
                float3 useLow = step(linearRgb, float3(0.0031308, 0.0031308, 0.0031308));
                return lerp(high, low, useLow);
            }

            // 데이터 생성 카메라 모델(EvalSetCaptureRunner.CaptureRgbSync + CaptureLightingModel.ApplySensorNoise)과 같은 순서:
            // 선형 8bit RT → sRGB 8bit → 노이즈(휘도 + 약한 색, 밝을수록 σ↑) → 3×3 렌즈 블러 → 8bit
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

            float3 Q8(float3 c) { return round(saturate(c) * 255.0) / 255.0; }

            float3 NoisySrgb(float2 px)
            {
                float2 uv = (px + 0.5) * _MainTex_TexelSize.xy;
                float3 c = Q8(LinearToSrgb(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb));
                float sig = _SensorSigma * (0.7 + 0.5 * sqrt(saturate(dot(c, float3(0.2126, 0.7152, 0.0722)))));
                float nl = Gauss(px, 1.0) * sig;
                c += nl + float3(Gauss(px, 2.0), Gauss(px, 3.0), Gauss(px, 4.0)) * sig * 0.4;
                return saturate(c);   // 데이터 생성도 블러 전에는 양자화하지 않음(float 배열에서 블러 후 RGB24 저장)
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 rgb = tex2D(_MainTex, i.uv).rgb;
                if (_SensorSigma > 0 && _ConvertLinearToSrgb > 0.5)
                {
                    float2 size = _MainTex_TexelSize.zw;
                    float2 px = min(floor(i.uv * size), size - 1);
                    if (px.x < 1 || px.y < 1 || px.x > size.x - 2 || px.y > size.y - 2) rgb = NoisySrgb(px);   // 가장자리는 블러 없음
                    else
                    {
                        float3 s = 0;
                        [unroll] for (int y = -1; y <= 1; y++)
                            [unroll] for (int x = -1; x <= 1; x++)
                                s += NoisySrgb(px + float2(x, y)) * ((x == 0 ? 2.0 : 1.0) * (y == 0 ? 2.0 : 1.0) / 16.0);
                        rgb = Q8(s);
                    }
                }
                else rgb = lerp(rgb, LinearToSrgb(rgb), step(0.5, _ConvertLinearToSrgb));
                rgb = lerp(rgb, rgb.bgr, step(0.5, _UseBgr));
                rgb = pow(saturate(rgb), max(_InputGamma, 0.0001));
                rgb = (rgb - 0.5) * _InputContrast + 0.5;
                rgb = rgb * _InputScale.rgb + _InputBias.rgb;
                return float4(rgb, 1.0);
            }
            ENDCG
        }
    }
}
