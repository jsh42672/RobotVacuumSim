Shader "RobotVacuumSim/Liquid/River Adapted Thin Puddle"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.88, 0.95, 1.0, 1.0)
        _Alpha ("Center Alpha", Range(0, 1)) = 0.055
        _EdgeAlphaBoost ("Edge Alpha Boost", Range(0, 1)) = 0.12
        _SideAlphaBoost ("Side Thickness Alpha", Range(0, 1)) = 0.10
        _Smoothness ("Smoothness", Range(0, 1)) = 0.97
        _SpecularStrength ("Specular Strength", Range(0, 4)) = 1.65
        _SpecularAlphaBoost ("Specular Alpha Boost", Range(0, 1)) = 0.22
        _FresnelStrength ("Fresnel Strength", Range(0, 1)) = 0.18
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 4.0
        _NormalStrength ("Procedural Undulation", Range(0, 0.3)) = 0.025
        _NoiseScale ("Procedural Noise Scale", Range(0.2, 8)) = 1.35
        _ThicknessTint ("Thickness Tint", Range(0, 1)) = 0.18

        [NoScaleOffset] _ReflectionTex ("Imported River Reflection", 2D) = "black" {}
        [NoScaleOffset] _SurfaceTex ("Imported Water Surface Detail", 2D) = "white" {}
        _ReflectionStrength ("Imported Reflection Strength", Range(0, 1)) = 0.22
        _SurfaceDetailStrength ("Imported Detail Normal Strength", Range(0, 0.3)) = 0.045
        _SurfaceTiling ("Imported Detail Tiling", Range(0.1, 12)) = 2.75
        _SurfaceFlowSpeed ("Imported Detail Flow Speed", Range(0, 0.2)) = 0.015
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+1"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_ReflectionTex);
            SAMPLER(sampler_ReflectionTex);
            TEXTURE2D(_SurfaceTex);
            SAMPLER(sampler_SurfaceTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Alpha;
                float _EdgeAlphaBoost;
                float _SideAlphaBoost;
                float _Smoothness;
                float _SpecularStrength;
                float _SpecularAlphaBoost;
                float _FresnelStrength;
                float _FresnelPower;
                float _NormalStrength;
                float _NoiseScale;
                float _ThicknessTint;
                float _ReflectionStrength;
                float _SurfaceDetailStrength;
                float _SurfaceTiling;
                float _SurfaceFlowSpeed;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float HeightNoise(float2 worldXZ)
            {
                return ValueNoise(worldXZ * _NoiseScale);
            }

            float SurfaceDetail(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_SurfaceTex, sampler_SurfaceTex, uv).r;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.uv = input.uv;
                output.shadowCoord = TransformWorldToShadowCoord(positionInputs.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                normalWS = normalWS.y < 0.0 ? -normalWS : normalWS;

                // Keep the puddle physically flat, but add a tiny surface detail from the river package.
                float2 sampleStep = float2(0.08, 0.08);
                float hL = HeightNoise(input.positionWS.xz - float2(sampleStep.x, 0.0));
                float hR = HeightNoise(input.positionWS.xz + float2(sampleStep.x, 0.0));
                float hD = HeightNoise(input.positionWS.xz - float2(0.0, sampleStep.y));
                float hU = HeightNoise(input.positionWS.xz + float2(0.0, sampleStep.y));
                float2 gradient = float2(hR - hL, hU - hD) / (sampleStep.x + sampleStep.y);

                float2 detailUv = input.uv * _SurfaceTiling + _Time.y * _SurfaceFlowSpeed * float2(0.07, 0.031);
                float detailC = SurfaceDetail(detailUv);
                float detailX = SurfaceDetail(detailUv + float2(0.018, 0.0));
                float detailY = SurfaceDetail(detailUv + float2(0.0, 0.018));
                float2 detailGradient = float2(detailX - detailC, detailY - detailC);

                normalWS = normalize(normalWS
                    + float3(-gradient.x, 0.0, -gradient.y) * _NormalStrength
                    + float3(-detailGradient.x, 0.0, -detailGradient.y) * _SurfaceDetailStrength);

                float3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                Light mainLight = GetMainLight(input.shadowCoord);
                float3 lightDirWS = normalize(mainLight.direction);

                float ndl = saturate(dot(normalWS, lightDirWS));
                float3 halfDirWS = SafeNormalize(lightDirWS + viewDirWS);
                float ndh = saturate(dot(normalWS, halfDirWS));
                float ndv = saturate(dot(normalWS, viewDirWS));

                float specPower = lerp(64.0, 720.0, _Smoothness);
                float specular = pow(ndh, specPower) * _SpecularStrength;
                specular *= mainLight.distanceAttenuation * mainLight.shadowAttenuation;

                float additionalDiffuse = 0.0;
                float additionalSpecularAlpha = 0.0;
                float3 additionalSpecularColor = 0.0;

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < additionalLightCount; ++lightIndex)
                {
                    Light additionalLight = GetAdditionalLight(lightIndex, input.positionWS);
                    float3 additionalLightDirWS = normalize(additionalLight.direction);
                    float additionalNdl = saturate(dot(normalWS, additionalLightDirWS));
                    float3 additionalHalfDirWS = SafeNormalize(additionalLightDirWS + viewDirWS);
                    float additionalNdh = saturate(dot(normalWS, additionalHalfDirWS));
                    float additionalAttenuation = additionalLight.distanceAttenuation * additionalLight.shadowAttenuation;
                    float additionalSpecular = pow(additionalNdh, specPower) * _SpecularStrength * additionalAttenuation;

                    additionalDiffuse += additionalNdl * additionalAttenuation;
                    additionalSpecularAlpha += additionalSpecular;
                    additionalSpecularColor += additionalLight.color.rgb * additionalSpecular;
                }
                #endif

                float fresnel = pow(1.0 - ndv, _FresnelPower) * _FresnelStrength;

                float radial = length(input.uv - float2(0.5, 0.5));
                float edgeFactor = smoothstep(0.36, 0.52, radial);
                float sideFactor = 1.0 - saturate(abs(normalWS.y));
                float thicknessFactor = saturate(edgeFactor * 0.65 + sideFactor);

                float3 baseColor = _BaseColor.rgb;
                float3 thicknessColor = lerp(baseColor, float3(0.92, 0.98, 1.0), _ThicknessTint);
                float3 litColor = lerp(baseColor, thicknessColor, thicknessFactor);
                float3 ambient = SampleSH(normalWS);
                litColor = litColor * (0.50 + ndl * 0.23 + saturate(additionalDiffuse) * 0.08) + ambient * baseColor * 0.12;

                // Reuse the imported river reflection softly so the small puddle keeps indoor readability.
                float2 reflectionUv = input.uv * 0.72 + float2(0.14, 0.14);
                float3 importedReflection = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, reflectionUv).rgb;
                float reflectionMask = saturate(_ReflectionStrength * (0.20 + fresnel * 1.4 + specular * 0.35 + edgeFactor * 0.25));
                litColor = lerp(litColor, importedReflection, reflectionMask);

                litColor += mainLight.color.rgb * specular;
                litColor += additionalSpecularColor;
                litColor += float3(0.92, 0.98, 1.0) * fresnel * 0.30;

                float alpha = _Alpha * _BaseColor.a;
                alpha += edgeFactor * _EdgeAlphaBoost;
                alpha += sideFactor * _SideAlphaBoost;
                alpha += fresnel * 0.16;
                alpha += saturate(specular + additionalSpecularAlpha) * _SpecularAlphaBoost;
                alpha += reflectionMask * 0.018;
                alpha = saturate(alpha);

                return half4(litColor, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
