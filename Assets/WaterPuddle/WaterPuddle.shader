Shader "WaterPuddle/URPThinPuddle"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.85, 0.93, 1.0, 0.38)
        _MaskTex ("Alpha Mask", 2D) = "white" {}
        _NormalTex ("Normal Map", 2D) = "bump" {}
        _Opacity ("Opacity", Range(0, 1)) = 0.38
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _FresnelStrength ("Fresnel Strength", Range(0, 1)) = 0.2
        _RippleNormalStrength ("Ripple Normal Strength", Range(0, 1)) = 0.15
        _NormalTiling ("Normal Tiling", Float) = 2.2
        _NormalScroll ("Normal Scroll", Vector) = (0.03, 0.02, 0, 0)
        _SpecularTint ("Specular Tint", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
            };

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalTex);
            SAMPLER(sampler_NormalTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _MaskTex_ST;
                float4 _NormalTex_ST;
                float4 _NormalScroll;
                float4 _SpecularTint;
                float _Opacity;
                float _Smoothness;
                float _FresnelStrength;
                float _RippleNormalStrength;
                float _NormalTiling;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.tangentWS = float4(normalInputs.tangentWS, input.tangentOS.w);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 maskUv = TRANSFORM_TEX(input.uv, _MaskTex);
                float2 normalUv = TRANSFORM_TEX(input.uv, _NormalTex) * _NormalTiling + _Time.y * _NormalScroll.xy;

                float mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, maskUv).a;
                if (mask <= 0.001)
                {
                    discard;
                }

                float3 normalWSBase = normalize(input.normalWS);
                float3 tangentWS = normalize(input.tangentWS.xyz);
                float3 bitangentWS = normalize(cross(normalWSBase, tangentWS) * input.tangentWS.w);

                float3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalTex, sampler_NormalTex, normalUv), _RippleNormalStrength);
                float3 normalWS = normalize(
                    tangentWS * normalTS.x +
                    bitangentWS * normalTS.y +
                    normalWSBase * normalTS.z
                );

                float3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                Light mainLight = GetMainLight();
                float3 lightDirWS = normalize(mainLight.direction);

                float ndl = saturate(dot(normalWS, lightDirWS));
                float3 halfDir = SafeNormalize(lightDirWS + viewDirWS);
                float ndh = saturate(dot(normalWS, halfDir));

                float specPower = lerp(32.0, 256.0, _Smoothness);
                float specular = pow(ndh, specPower) * _Smoothness;
                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 4.0) * _FresnelStrength;

                float3 baseColor = _BaseColor.rgb;
                float3 edgeTint = lerp(baseColor, float3(1.0, 1.0, 1.0), 0.45);

                float3 color =
                    baseColor * (0.75 + ndl * 0.25) +
                    mainLight.color.rgb * (_SpecularTint.rgb * specular * 0.4) +
                    edgeTint * fresnel * 0.25;

                float alpha = saturate(mask * (_Opacity + fresnel * 0.2)) * _BaseColor.a;

                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
