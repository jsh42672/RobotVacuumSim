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

            fixed4 frag(v2f i) : SV_Target
            {
                float3 rgb = tex2D(_MainTex, i.uv).rgb;
                rgb = lerp(rgb, LinearToSrgb(rgb), step(0.5, _ConvertLinearToSrgb));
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
