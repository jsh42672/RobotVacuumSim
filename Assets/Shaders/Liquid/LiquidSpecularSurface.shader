Shader "Custom/LiquidSpecularSurface"
{
    Properties
    {
        _MaskTex ("Shape Mask (PNG)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (0.88, 0.93, 1.0, 0.08)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.92
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Threshold ("Alpha Threshold", Range(0, 1)) = 0.05
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+1"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Smoothness;
                float _Metallic;
                float _Threshold;
                float4 _MaskTex_ST;
            CBUFFER_END

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MaskTex);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.viewDirWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv).r;
                clip(mask - _Threshold);

                Light mainLight = GetMainLight();
                float3 normalWS = normalize(input.normalWS);
                if (normalWS.y < 0.0)
                {
                    normalWS = -normalWS;
                }

                float3 viewDirWS = normalize(input.viewDirWS);
                float3 halfDirWS = normalize(mainLight.direction + viewDirWS);
                float specPower = pow(2.0, _Smoothness * 10.0 + 1.0);
                float specular = pow(saturate(dot(normalWS, halfDirWS)), specPower) * _Smoothness;

                float3 color = _BaseColor.rgb + specular * mainLight.color.rgb;
                float alpha = _BaseColor.a * mask;
                return float4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
