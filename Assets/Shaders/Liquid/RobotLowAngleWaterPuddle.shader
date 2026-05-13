Shader "RobotVacuumSim/Liquid/Robot Low Angle Water Puddle"
{
    Properties
    {
        _NormalMap ("Normal Map", 2D) = "bump" {}
        _ShapeMask ("Shape Mask", 2D) = "black" {}
        _UseShapeMask ("Use Shape Mask", Range(0, 1)) = 0
        _ShapeMaskInvert ("Invert Shape Mask", Range(0, 1)) = 0

        _NormalMapTile ("Normal Map Tile UV", Float) = 1.0
        _NormalTiling ("Primary Normal Tiling", Float) = 1.2
        _NormalTiling2 ("Micro Normal Tiling", Float) = 5.5
        _NormalStrength ("Primary Normal Strength", Range(0, 1)) = 0.14
        _NormalStrength2 ("Micro Normal Strength", Range(0, 1)) = 0.035

        _BaseColor ("Base Color", Color) = (0.90, 0.97, 1.0, 1.0)
        _ReflectionColor ("Grazing Reflection Tint", Color) = (0.92, 0.98, 1.0, 1.0)
        _Alpha ("Center Alpha", Range(0, 1)) = 0.055
        _EdgeAlphaBoost ("Edge Alpha Boost", Range(0, 1)) = 0.22
        _RimStart ("UV Rim Start", Range(0, 1.5)) = 0.60
        _RimEnd ("UV Rim End", Range(0, 1.5)) = 0.92

        _FresnelStrength ("Fresnel Strength", Range(0, 2)) = 0.68
        _FresnelPower ("Fresnel Power", Range(1, 8)) = 3.6
        _GrazingAlphaBoost ("Grazing Alpha Boost", Range(0, 1)) = 0.34
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.32

        _SpecularStrength ("Specular Strength", Range(0, 8)) = 2.4
        _SpecularAlphaBoost ("Specular Alpha Boost", Range(0, 1)) = 0.14
        _Smoothness ("Smoothness", Range(0, 1)) = 0.975
        _RoughnessMap ("Roughness Map", 2D) = "white" {}
        _RoughnessStrength ("Roughness Strength", Range(0, 1)) = 0.18

        _IOR ("Water IOR", Range(1, 1.6)) = 1.33
        _RefractionStrength ("Refraction Strength", Range(0, 0.1)) = 0.025
        _ChromaticAberration ("Chromatic Aberration", Range(0, 0.02)) = 0.003
        _EdgeRefractionBoost ("Edge Refraction Boost", Range(0, 2)) = 0.55

        _WetColor ("Wet Color", Color) = (0.68, 0.68, 0.65, 1.0)
        _WetStrength ("Wet Strength", Range(0, 1)) = 0.08

        [HideInInspector] _LiquidLightingTint ("Liquid Lighting Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _LiquidLightingBrightness ("Liquid Lighting Brightness", Float) = 1
        [HideInInspector] _LiquidLightingOpacityMultiplier ("Liquid Lighting Opacity Multiplier", Float) = 1
        [HideInInspector] _LiquidLightingSpecularBoost ("Liquid Lighting Specular Boost", Float) = 1
        [HideInInspector] _LiquidSceneExposure ("Liquid Scene Exposure", Float) = 1
        _DarkVisibilityBias ("Dark Visibility Bias", Range(0, 1)) = 0.18
        _DarkColorPower ("Dark Color Power", Range(0.5, 6)) = 3.2
        _DarkAlphaPower ("Dark Alpha Power", Range(0.5, 6)) = 2.7
        _DirectLightVisibilityScale ("Direct Light Visibility Scale", Range(0, 2)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+1"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);
            TEXTURE2D(_ShapeMask);
            SAMPLER(sampler_ShapeMask);
            TEXTURE2D(_RoughnessMap);
            SAMPLER(sampler_RoughnessMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _NormalMap_ST;
                float4 _RoughnessMap_ST;
                float _UseShapeMask;
                float _ShapeMaskInvert;
                float _NormalMapTile;
                float _NormalTiling;
                float _NormalTiling2;
                float _NormalStrength;
                float _NormalStrength2;
                float4 _BaseColor;
                float4 _ReflectionColor;
                float _Alpha;
                float _EdgeAlphaBoost;
                float _RimStart;
                float _RimEnd;
                float _FresnelStrength;
                float _FresnelPower;
                float _GrazingAlphaBoost;
                float _ReflectionStrength;
                float _SpecularStrength;
                float _SpecularAlphaBoost;
                float _Smoothness;
                float _RoughnessStrength;
                float _IOR;
                float _RefractionStrength;
                float _ChromaticAberration;
                float _EdgeRefractionBoost;
                float4 _WetColor;
                float _WetStrength;
                float4 _LiquidLightingTint;
                float _LiquidLightingBrightness;
                float _LiquidLightingOpacityMultiplier;
                float _LiquidLightingSpecularBoost;
                float _LiquidSceneExposure;
                float _DarkVisibilityBias;
                float _DarkColorPower;
                float _DarkAlphaPower;
                float _DirectLightVisibilityScale;
            CBUFFER_END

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
                float4 screenPos : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                float2 rawUV : TEXCOORD5;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.uv = input.uv;
                output.rawUV = input.uv;
                output.screenPos = ComputeScreenPos(positionInputs.positionCS);
                output.shadowCoord = TransformWorldToShadowCoord(positionInputs.positionWS);
                return output;
            }

            float ResolveShapeMask(float2 uv)
            {
                float sampleValue = SAMPLE_TEXTURE2D(_ShapeMask, sampler_ShapeMask, uv).r;
                float masked = lerp(sampleValue, 1.0 - sampleValue, step(0.5, _ShapeMaskInvert));
                return lerp(1.0, saturate(masked), saturate(_UseShapeMask));
            }

            float3 BuildWorldNormal(float2 uv, float3 baseNormalWS)
            {
                float2 baseUv = uv * _NormalMapTile;
                float2 uv1 = baseUv * max(0.001, _NormalTiling);
                float2 uv2 = baseUv * max(0.001, _NormalTiling2) + float2(0.173, 0.419);

                float3 normal1 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv1));
                float3 normal2 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv2));

                normal1.xy *= _NormalStrength;
                normal2.xy *= _NormalStrength2;

                float3 normalTS = normalize(float3(
                    normal1.xy + normal2.xy,
                    max(0.08, normal1.z * normal2.z)
                ));

                float3 helperAxis = abs(baseNormalWS.y) > 0.95
                    ? float3(0.0, 0.0, 1.0)
                    : float3(0.0, 1.0, 0.0);
                float3 tangentWS = normalize(cross(helperAxis, baseNormalWS));
                float3 bitangentWS = normalize(cross(baseNormalWS, tangentWS));

                return normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + baseNormalWS * normalTS.z);
            }

            float3 SampleRefractedScene(float2 screenUV, float2 offset, float2 chromaticOffset)
            {
                float3 color;
                color.r = SampleSceneColor(screenUV + offset + chromaticOffset).r;
                color.g = SampleSceneColor(screenUV + offset).g;
                color.b = SampleSceneColor(screenUV + offset - chromaticOffset).b;
                return color;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float shapeMask = ResolveShapeMask(input.rawUV);
                if (shapeMask < 0.01)
                {
                    discard;
                }

                float3 baseNormalWS = normalize(input.normalWS);
                baseNormalWS = baseNormalWS.y < 0.0 ? -baseNormalWS : baseNormalWS;

                float3 normalWS = BuildWorldNormal(input.rawUV, baseNormalWS);
                float3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));

                float ndv = saturate(dot(viewDirWS, normalWS));
                float grazing = pow(saturate(1.0 - ndv), _FresnelPower);
                float fresnel = saturate(grazing * _FresnelStrength);

                float radial = length(input.rawUV - float2(0.5, 0.5)) * 2.0;
                float uvRim = smoothstep(_RimStart, _RimEnd, radial);
                float maskRim = 1.0 - smoothstep(0.08, 0.36, shapeMask);
                float edgeBand = saturate(max(uvRim, maskRim) * shapeMask);

                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float iorScale = saturate((_IOR - 1.0) / 0.6);
                float refractionScale = (0.45 + iorScale * 0.55) * (1.0 + edgeBand * _EdgeRefractionBoost + fresnel * 0.35);
                float2 refractionOffset = normalWS.xz * _RefractionStrength * refractionScale * shapeMask;
                float2 chromaticOffset = normalWS.xz * _ChromaticAberration * (0.5 + edgeBand);
                float3 refractedColor = SampleRefractedScene(screenUV, refractionOffset, chromaticOffset);
                float refractedLuma = dot(refractedColor, float3(0.299, 0.587, 0.114));

                Light mainLight = GetMainLight(input.shadowCoord);
                float3 lightDirWS = normalize(mainLight.direction);
                float3 halfDirWS = SafeNormalize(lightDirWS + viewDirWS);
                float ndh = saturate(dot(normalWS, halfDirWS));
                float mainLightStrength = saturate(dot(mainLight.color.rgb, float3(0.299, 0.587, 0.114)) *
                    mainLight.distanceAttenuation * mainLight.shadowAttenuation);

                float roughnessSample = SAMPLE_TEXTURE2D(
                    _RoughnessMap,
                    sampler_RoughnessMap,
                    TRANSFORM_TEX(input.uv, _RoughnessMap)
                ).r;

                float effectiveSmoothness = saturate(_Smoothness * lerp(1.0, max(0.2, roughnessSample), _RoughnessStrength));
                float specularPower = lerp(48.0, 1024.0, effectiveSmoothness);
                float specular = pow(ndh, specularPower) * _SpecularStrength * _LiquidLightingSpecularBoost;
                specular *= mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                specular *= dot(mainLight.color.rgb, float3(0.299, 0.587, 0.114));

                float additionalSpecularAlpha = 0.0;
                float3 additionalSpecularColor = 0.0;
                float additionalLightStrength = 0.0;

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < additionalLightCount; ++lightIndex)
                {
                    Light additionalLight = GetAdditionalLight(lightIndex, input.positionWS);
                    float3 additionalLightDirWS = normalize(additionalLight.direction);
                    float3 additionalHalfDirWS = SafeNormalize(additionalLightDirWS + viewDirWS);
                    float additionalNdh = saturate(dot(normalWS, additionalHalfDirWS));
                    float additionalAttenuation = additionalLight.distanceAttenuation * additionalLight.shadowAttenuation;
                    float additionalLuma = dot(additionalLight.color.rgb, float3(0.299, 0.587, 0.114));
                    float additionalSpecular = pow(additionalNdh, specularPower) * _SpecularStrength * _LiquidLightingSpecularBoost * additionalAttenuation;
                    additionalSpecularAlpha += additionalSpecular * additionalLuma;
                    additionalSpecularColor += additionalLight.color.rgb * additionalSpecular;
                    additionalLightStrength += additionalLuma * additionalAttenuation;
                }
                #endif

                float sceneExposure = saturate(_LiquidSceneExposure);
                float exposureFromSlider = saturate(sceneExposure * (0.35 + sceneExposure * 0.65));
                float perceivedSurfaceLight = saturate(max(refractedLuma * 1.15, mainLightStrength * 0.28));
                float indirectExposure = saturate(max(exposureFromSlider, perceivedSurfaceLight * 0.65));
                float sceneColorVisibility = pow(indirectExposure, max(0.01, _DarkColorPower)) *
                    lerp(_DarkVisibilityBias, 1.0, indirectExposure);
                float sceneAlphaVisibility = pow(indirectExposure, max(0.01, _DarkAlphaPower)) *
                    lerp(_DarkVisibilityBias, 1.0, indirectExposure);
                float directVisibility = saturate(additionalLightStrength * _DirectLightVisibilityScale);
                float colorVisibility = saturate(max(sceneColorVisibility, directVisibility));
                float alphaVisibility = saturate(max(sceneAlphaVisibility, directVisibility));

                float3 tint = lerp(float3(1.0, 1.0, 1.0), _BaseColor.rgb, 0.08);
                float3 reflectionTint = _ReflectionColor.rgb * (0.35 + fresnel * _ReflectionStrength + edgeBand * 0.12);
                float3 finalColor = refractedColor * tint;
                finalColor = lerp(finalColor, reflectionTint, saturate(fresnel * _ReflectionStrength * 0.22 + edgeBand * 0.05));
                finalColor *= colorVisibility;
                finalColor += mainLight.color.rgb * specular * colorVisibility * (0.65 + fresnel * 0.35) + additionalSpecularColor;
                finalColor += SampleSH(normalWS) * _BaseColor.rgb * 0.08 * sceneColorVisibility;

                float wetDarken = _WetStrength * saturate(1.0 - edgeBand) * 0.18;
                finalColor *= lerp(float3(1.0, 1.0, 1.0), _WetColor.rgb, wetDarken);
                finalColor *= _LiquidLightingTint.rgb * max(0.0, _LiquidLightingBrightness);

                float alpha = _Alpha * (0.72 + edgeBand * 0.28);
                alpha += edgeBand * _EdgeAlphaBoost;
                alpha += fresnel * _GrazingAlphaBoost * (0.35 + edgeBand * 0.65);
                alpha += saturate(specular + additionalSpecularAlpha) * _SpecularAlphaBoost;
                alpha = saturate(alpha * shapeMask * alphaVisibility * max(0.0, _LiquidLightingOpacityMultiplier));

                return half4(finalColor, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
