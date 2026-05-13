Shader "RobotVacuumSim/Liquid/Gemini Surface Tension Water"
{
    Properties
    {
        _NormalMap ("Tileable Surface Normal", 2D) = "bump" {}
        _MicroNormalMap ("Micro Normal", 2D) = "bump" {}
        _HeightMap ("Height Map", 2D) = "black" {}
        _RoughnessMap ("Roughness Map", 2D) = "white" {}

        _BaseColor ("Water Tint", Color) = (0.88, 0.97, 1.0, 1.0)
        _ReflectionColor ("Grazing Reflection Tint", Color) = (0.94, 0.99, 1.0, 1.0)
        _Alpha ("Center Alpha", Range(0, 1)) = 0.04
        _ThicknessAlpha ("Thickness Alpha", Range(0, 1)) = 0.13
        _RimAlphaBoost ("Rim Alpha Boost", Range(0, 1)) = 0.34
        _GrazingAlphaBoost ("Grazing Alpha Boost", Range(0, 1)) = 0.42

        _FresnelStrength ("Fresnel Strength", Range(0, 2)) = 1.08
        _FresnelPower ("Fresnel Power", Range(1, 8)) = 2.35
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.48
        _BodyColorBlend ("Body Color Density", Range(0, 1)) = 0

        _NormalTiling ("Normal Tiling", Float) = 0.85
        _NormalStrength ("Normal Strength", Range(0, 1)) = 0.22
        _MicroNormalTiling ("Micro Normal Tiling", Float) = 3.8
        _MicroNormalStrength ("Micro Normal Strength", Range(0, 1)) = 0.012

        _UseHeightMap ("Use Height Map", Range(0, 1)) = 0
        _PomStrength ("Shape Parallax Strength", Range(0, 1)) = 0.55
        _PomDepth ("POM Depth", Range(0, 0.12)) = 0.03
        _PomSteps ("POM Steps", Range(4, 32)) = 18
        _HeightCenter ("Procedural Center Height", Range(0, 1)) = 0.48
        _HeightRim ("Procedural Rim Height", Range(0, 1)) = 0.32
        _HeightDomePower ("Procedural Dome Power", Range(0.2, 6)) = 1.25
        _HeightRimInner ("Height Rim Inner", Range(0, 1.5)) = 0.72
        _HeightRimPeak ("Height Rim Peak", Range(0, 1.5)) = 0.88
        _HeightRimOuter ("Height Rim Outer", Range(0, 1.5)) = 1.0
        _HeightNoiseScale ("Height Noise Scale", Range(0.1, 16)) = 4.2
        _HeightNoiseStrength ("Height Noise Strength", Range(0, 0.2)) = 0.035

        _IOR ("Water IOR", Range(1, 1.6)) = 1.33
        _RefractionStrength ("Refraction Strength", Range(0, 0.12)) = 0.045
        _EdgeRefractionBoost ("Edge Refraction Boost", Range(0, 3)) = 1.25
        _ChromaticAberration ("Chromatic Aberration", Range(0, 0.03)) = 0.004
        _SoftIntersectionDistance ("Soft Intersection Distance", Range(0.001, 0.2)) = 0.035
        _SoftIntersectionStrength ("Soft Intersection Strength", Range(0, 1)) = 0.55

        _SpecularStrength ("Specular Strength", Range(0, 8)) = 3.7
        _SpecularAlphaBoost ("Specular Alpha Boost", Range(0, 1)) = 0.2
        _Smoothness ("Smoothness", Range(0, 1)) = 0.965
        _RoughnessStrength ("Roughness Strength", Range(0, 1)) = 0.12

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
            "Queue" = "Transparent+2"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);
            TEXTURE2D(_MicroNormalMap);
            SAMPLER(sampler_MicroNormalMap);
            TEXTURE2D(_HeightMap);
            SAMPLER(sampler_HeightMap);
            TEXTURE2D(_RoughnessMap);
            SAMPLER(sampler_RoughnessMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _NormalMap_ST;
                float4 _MicroNormalMap_ST;
                float4 _HeightMap_ST;
                float4 _RoughnessMap_ST;
                float4 _BaseColor;
                float4 _ReflectionColor;
                float _Alpha;
                float _ThicknessAlpha;
                float _RimAlphaBoost;
                float _GrazingAlphaBoost;
                float _FresnelStrength;
                float _FresnelPower;
                float _ReflectionStrength;
                float _BodyColorBlend;
                float _NormalTiling;
                float _NormalStrength;
                float _MicroNormalTiling;
                float _MicroNormalStrength;
                float _UseHeightMap;
                float _PomStrength;
                float _PomDepth;
                float _PomSteps;
                float _HeightCenter;
                float _HeightRim;
                float _HeightDomePower;
                float _HeightRimInner;
                float _HeightRimPeak;
                float _HeightRimOuter;
                float _HeightNoiseScale;
                float _HeightNoiseStrength;
                float _IOR;
                float _RefractionStrength;
                float _EdgeRefractionBoost;
                float _ChromaticAberration;
                float _SoftIntersectionDistance;
                float _SoftIntersectionStrength;
                float _SpecularStrength;
                float _SpecularAlphaBoost;
                float _Smoothness;
                float _RoughnessStrength;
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
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                float4 color : TEXCOORD5;
            };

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

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.uv = input.uv;
                output.screenPos = ComputeScreenPos(positionInputs.positionCS);
                output.shadowCoord = TransformWorldToShadowCoord(positionInputs.positionWS);
                output.color = input.color;
                return output;
            }

            float ProceduralHeight(float2 uv)
            {
                float2 centered = uv - float2(0.5, 0.5);
                float radial = length(centered) * 2.0;
                float dome = pow(saturate(1.0 - radial), _HeightDomePower) * _HeightCenter;
                float rim = smoothstep(_HeightRimInner, _HeightRimPeak, radial) *
                    (1.0 - smoothstep(_HeightRimPeak, _HeightRimOuter, radial)) * _HeightRim;
                float noise = (ValueNoise(uv * _HeightNoiseScale) - 0.5) * _HeightNoiseStrength * saturate(rim * 2.0);
                return saturate(dome + rim + noise);
            }

            float SamplePuddleHeight(float2 uv)
            {
                float2 clampedUv = saturate(uv);
                float proceduralHeight = ProceduralHeight(clampedUv);
                float textureHeight = SAMPLE_TEXTURE2D(_HeightMap, sampler_HeightMap, TRANSFORM_TEX(clampedUv, _HeightMap)).r;
                return saturate(lerp(proceduralHeight, max(proceduralHeight, textureHeight), _UseHeightMap));
            }

            void BuildFrame(float3 baseNormalWS, out float3 tangentWS, out float3 bitangentWS)
            {
                float3 helperAxis = abs(baseNormalWS.y) > 0.92
                    ? float3(0.0, 0.0, 1.0)
                    : float3(0.0, 1.0, 0.0);
                tangentWS = normalize(cross(helperAxis, baseNormalWS));
                bitangentWS = normalize(cross(baseNormalWS, tangentWS));
            }

            float2 ShapeAwareParallaxUV(
                float2 uv,
                float3 viewDirWS,
                float3 tangentWS,
                float3 bitangentWS,
                float3 normalWS,
                float vertexHeight,
                float rimBand)
            {
                float3 viewTS = float3(dot(viewDirWS, tangentWS), dot(viewDirWS, bitangentWS), dot(viewDirWS, normalWS));
                float facing = max(0.10, abs(viewTS.z));
                float shapeHeight = saturate(vertexHeight * _HeightCenter + rimBand * _HeightRim);
                float2 offset = viewTS.xy / facing * _PomDepth * shapeHeight;
                return lerp(uv, saturate(uv - offset), _PomStrength);
            }

            float3 BuildWorldNormal(float2 uv, float3 baseNormalWS, float3 tangentWS, float3 bitangentWS)
            {
                float2 normalUv = TRANSFORM_TEX(uv, _NormalMap) * max(0.001, _NormalTiling);
                float2 microUv = TRANSFORM_TEX(uv, _MicroNormalMap) * max(0.001, _MicroNormalTiling) + float2(0.173, 0.419);

                float3 normal1 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, normalUv));
                float3 normal2 = UnpackNormal(SAMPLE_TEXTURE2D(_MicroNormalMap, sampler_MicroNormalMap, microUv));
                normal1.xy *= _NormalStrength;
                normal2.xy *= _MicroNormalStrength;

                float3 normalTS = normalize(float3(
                    normal1.xy + normal2.xy,
                    max(0.08, normal1.z * normal2.z)
                ));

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

            float SoftIntersectionFade(float4 screenPos)
            {
                float2 screenUV = screenPos.xy / screenPos.w;
                float sceneRawDepth = SampleSceneDepth(screenUV);
                float ownRawDepth = screenPos.z / screenPos.w;
                float sceneEyeDepth = LinearEyeDepth(sceneRawDepth, _ZBufferParams);
                float ownEyeDepth = LinearEyeDepth(ownRawDepth, _ZBufferParams);
                float depthDelta = max(0.0, sceneEyeDepth - ownEyeDepth);
                return lerp(1.0, saturate(depthDelta / max(0.0001, _SoftIntersectionDistance)), _SoftIntersectionStrength);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 baseNormalWS = normalize(input.normalWS);
                baseNormalWS = baseNormalWS.y < 0.0 ? -baseNormalWS : baseNormalWS;

                float3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                float3 tangentWS;
                float3 bitangentWS;
                BuildFrame(baseNormalWS, tangentWS, bitangentWS);

                float vertexHeight = saturate(input.color.g);
                float rimBand = saturate(input.color.b);
                float2 pomUv = ShapeAwareParallaxUV(input.uv, viewDirWS, tangentWS, bitangentWS, baseNormalWS, vertexHeight, rimBand);
                float3 normalWS = BuildWorldNormal(pomUv, baseNormalWS, tangentWS, bitangentWS);

                float ndv = saturate(dot(viewDirWS, normalWS));
                float fresnel = saturate(pow(1.0 - ndv, _FresnelPower) * _FresnelStrength);

                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float iorScale = saturate((_IOR - 1.0) / 0.6);
                float refractionScale = (0.45 + iorScale * 0.55) * (1.0 + rimBand * _EdgeRefractionBoost + fresnel * 0.5);
                float2 refractionOffset = normalWS.xz * _RefractionStrength * refractionScale;
                float2 chromaticOffset = normalWS.xz * _ChromaticAberration * (0.4 + rimBand + fresnel);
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
                    TRANSFORM_TEX(pomUv, _RoughnessMap)
                ).r;
                float effectiveSmoothness = saturate(_Smoothness * lerp(1.0, max(0.2, roughnessSample), _RoughnessStrength));
                float specularPower = lerp(48.0, 1200.0, effectiveSmoothness);
                float specular = pow(ndh, specularPower) * _SpecularStrength * _LiquidLightingSpecularBoost;
                specular *= mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                float specularAlpha = specular * dot(mainLight.color.rgb, float3(0.299, 0.587, 0.114));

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
                    float additionalSpecular = pow(additionalNdh, specularPower) *
                        _SpecularStrength * _LiquidLightingSpecularBoost * additionalAttenuation;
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

                float3 waterTint = lerp(float3(1.0, 1.0, 1.0), _BaseColor.rgb, 0.08 + vertexHeight * 0.04);
                float3 translucentColor = refractedColor * waterTint;
                float bodyDensity = saturate(max(_BodyColorBlend, 0.06 + vertexHeight * 0.04 + rimBand * 0.08));
                float3 bodyColor = lerp(refractedColor, _BaseColor.rgb * (0.92 + vertexHeight * 0.12 + rimBand * 0.08), bodyDensity);
                float3 finalColor = lerp(translucentColor, bodyColor, saturate(_BodyColorBlend));
                float3 reflectionTint = _ReflectionColor.rgb * (0.22 + fresnel * _ReflectionStrength + rimBand * 0.16);
                finalColor = lerp(finalColor, reflectionTint, saturate(fresnel * _ReflectionStrength * 0.22 + rimBand * 0.06));
                finalColor *= colorVisibility;
                finalColor += mainLight.color.rgb * specular * colorVisibility * (0.65 + fresnel * 0.35) + additionalSpecularColor;
                finalColor += SampleSH(normalWS) * _BaseColor.rgb * 0.06 * sceneColorVisibility;
                finalColor *= _LiquidLightingTint.rgb * max(0.0, _LiquidLightingBrightness);

                float boundaryFeather = saturate(input.color.r);
                float bodyAlpha = (_Alpha + vertexHeight * _ThicknessAlpha) * lerp(0.35, 1.0, boundaryFeather);
                float edgeAlpha = rimBand * _RimAlphaBoost;
                edgeAlpha += fresnel * _GrazingAlphaBoost * (0.35 + rimBand * 0.65);
                edgeAlpha += saturate(specularAlpha + additionalSpecularAlpha) * _SpecularAlphaBoost;
                float alpha = bodyAlpha + edgeAlpha;
                alpha *= SoftIntersectionFade(input.screenPos);
                alpha = saturate(alpha * alphaVisibility * max(0.0, _LiquidLightingOpacityMultiplier));

                return half4(finalColor, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
