// REQUIRES: URP Asset -> Opaque Texture: ON, HDR: ON
Shader "MetaballLiquid/Cheap Water URP"
{
    Properties
    {
        _WaterColor       ("Water Tint",           Color) = (0.88, 0.90, 0.90, 1)
        _TintStrength     ("Tint Strength",        Range(0,0.8)) = 0.045
        _WaterDarkening   ("Wet Darkening",        Range(0.25,1)) = 0.72
        _Smoothness       ("Smoothness",           Range(0,1)) = 0.99
        _SpecularStrength ("Specular Strength",    Range(0,10)) = 5.0
        _GrazingHighlight ("Grazing Highlight",    Range(0,4)) = 1.2
        _FresnelPower     ("Fresnel Power",        Range(1,8)) = 1.15
        _FresnelMin       ("Alpha Min (center)",   Range(0,0.45)) = 0.08
        _FresnelMax       ("Alpha Max (edge)",     Range(0,0.9)) = 0.42
        _NormalSmoothing  ("Normal Vertical Bias", Range(0,1)) = 0.62
        _NormalNoiseStr   ("Surface Ripple Str",   Range(0,0.08)) = 0.028
        _NormalNoiseScale ("Surface Ripple Scale", Float) = 5.8
        _MicroRippleStr   ("Micro Ripple Str",     Range(0,0.06)) = 0.024
        _MicroRippleScale ("Micro Ripple Scale",   Float) = 22.0
        _RefractionStr    ("Refraction Strength",  Range(0,0.05)) = 0.034
        _ReflectionStr    ("Reflection Strength",  Range(0,5)) = 2.7
        _ReflectionColorSaturation ("Reflection Color Saturation", Range(0,1)) = 0.38
        _EdgeAlphaBoost   ("Edge Alpha Boost",     Range(0,0.35)) = 0.12
        _LightVisibilityThreshold ("Light Visibility Threshold", Range(0,5)) = 0.55
        _LightVisibilitySoftness  ("Light Visibility Softness",  Range(0.1,8)) = 1.2
        _DarkAlphaScale           ("Dark Alpha Scale",           Range(0,1)) = 0.08
        _VisibilityBoost          ("Visibility Boost",           Range(0,2)) = 0.9
        _AlphaCompensation        ("Alpha Compensation",         Range(0,0.5)) = 0.025
        _BackgroundContrast       ("Background Contrast",        Range(0,0.8)) = 0.12
        _BrightSceneDarkening     ("Bright Scene Darkening",     Range(0,0.8)) = 0.06
        _SilhouetteStrength       ("Silhouette Strength",        Range(0,0.8)) = 0.1
        _CenterFade               ("Center Fade",                Range(0,1)) = 0.62
        _RimDarkStrength          ("Rim Dark Strength",          Range(0,1)) = 0.22
        _TopDownBoost             ("Top-Down Visibility Boost",  Range(0,0.6)) = 0.0

        [HideInInspector] _LiquidLightingTint                ("Liquid Lighting Tint",               Color) = (1, 1, 1, 1)
        [HideInInspector] _LiquidLightingBrightness          ("Liquid Lighting Brightness",          Float) = 1
        [HideInInspector] _LiquidLightingOpacityMultiplier   ("Liquid Lighting Opacity Multiplier",  Float) = 1
        [HideInInspector] _LiquidLightingSpecularBoost       ("Liquid Lighting Specular Boost",      Float) = 1
        [HideInInspector] _LiquidSceneExposure               ("Liquid Scene Exposure",               Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "RenderPipeline"="UniversalPipeline"
        }

        Pass
        {
            Name "ForwardCheapWater"
            Tags { "LightMode"="UniversalForward" }

            Blend One Zero
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ENVIRONMENTREFLECTIONS_OFF
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _WaterColor;
                float _TintStrength;
                float _WaterDarkening;
                float _Smoothness;
                float _SpecularStrength;
                float _GrazingHighlight;
                float _FresnelPower;
                float _FresnelMin;
                float _FresnelMax;
                float _NormalSmoothing;
                float _NormalNoiseStr;
                float _NormalNoiseScale;
                float _MicroRippleStr;
                float _MicroRippleScale;
                float _RefractionStr;
                float _ReflectionStr;
                float _ReflectionColorSaturation;
                float _EdgeAlphaBoost;
                float _LightVisibilityThreshold;
                float _LightVisibilitySoftness;
                float _DarkAlphaScale;
                float _VisibilityBoost;
                float _AlphaCompensation;
                float _BackgroundContrast;
                float _BrightSceneDarkening;
                float _SilhouetteStrength;
                float _CenterFade;
                float _RimDarkStrength;
                float _TopDownBoost;
                float4 _LiquidLightingTint;
                float _LiquidLightingBrightness;
                float _LiquidLightingOpacityMultiplier;
                float _LiquidLightingSpecularBoost;
                float _LiquidSceneExposure;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS    : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 viewDirWS   : TEXCOORD2;
                float4 positionNDC : TEXCOORD3;
            };

            float3 CheapWaterSafeNormalize(float3 value, float3 fallback)
            {
                float lenSq = dot(value, value);
                return lenSq > 1e-8 ? value * rsqrt(lenSq) : fallback;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionHCS = positionInputs.positionCS;
                output.normalWS = normalInputs.normalWS;
                output.positionWS = positionInputs.positionWS;
                output.viewDirWS = GetWorldSpaceViewDir(positionInputs.positionWS);
                output.positionNDC = ComputeScreenPos(positionInputs.positionCS);
                return output;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. Normal bias toward vertical (Marching Cubes edge fix).
                float3 rawNormal = CheapWaterSafeNormalize(i.normalWS, float3(0, 1, 0));
                float horizontalness = saturate(dot(rawNormal, float3(0, 1, 0)));
                float biasFactor = _NormalSmoothing * (0.5 + 0.5 * horizontalness);
                float3 N = CheapWaterSafeNormalize(lerp(float3(0, 1, 0), rawNormal, biasFactor), float3(0, 1, 0));

                float noiseU = sin(i.positionWS.x * _NormalNoiseScale + i.positionWS.z * 0.7);
                float noiseV = cos(i.positionWS.z * _NormalNoiseScale + i.positionWS.x * 0.5);
                N = CheapWaterSafeNormalize(N + float3(noiseU, 0, noiseV) * _NormalNoiseStr, float3(0, 1, 0));

                float microU = sin(i.positionWS.x * _MicroRippleScale + i.positionWS.z * 1.73);
                float microV = cos(i.positionWS.z * _MicroRippleScale * 0.83 - i.positionWS.x * 1.19);
                N = CheapWaterSafeNormalize(N + float3(microU, 0, microV) * _MicroRippleStr, float3(0, 1, 0));

                // 2. View direction and Fresnel alpha.
                float3 V = CheapWaterSafeNormalize(i.viewDirWS, float3(0, 0, 1));
                float NdotV = saturate(dot(N, V));
                float fresnel = pow(1.0 - NdotV, _FresnelPower);
                float alpha = lerp(_FresnelMin, _FresnelMax, fresnel);
                alpha += (1.0 - horizontalness) * _EdgeAlphaBoost;
                // Angle-independent boost so liquid stays visible from top-down camera
                alpha += _TopDownBoost;
                alpha = saturate(alpha);

                // 3. Light gate: every visible water effect must depend on direct scene lights.
                Light mainLight = GetMainLight();
                float3 mainLightColor = mainLight.color.rgb * mainLight.shadowAttenuation;
                float directLum = dot(
                    mainLightColor,
                    float3(0.299, 0.587, 0.114));

                float specPow = pow(2.0, _Smoothness * 10.0 + 1.0);
                float3 H = CheapWaterSafeNormalize(mainLight.direction + V, N);
                float NdotH = saturate(dot(N, H));
                float broadSpecPow = max(8.0, specPow * 0.055);
                float spec = (pow(NdotH, specPow) + pow(NdotH, broadSpecPow) * 0.22) * _SpecularStrength;
                float3 specularColor = spec * mainLightColor;

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < additionalLightCount; lightIndex++)
                {
                    Light additionalLight = GetAdditionalLight(lightIndex, i.positionWS);
                    float3 additionalLightColor = additionalLight.color.rgb
                        * additionalLight.distanceAttenuation
                        * additionalLight.shadowAttenuation;
                    directLum += dot(
                        additionalLightColor,
                        float3(0.299, 0.587, 0.114));

                    float3 additionalH = CheapWaterSafeNormalize(additionalLight.direction + V, N);
                    float additionalNdotH = saturate(dot(N, additionalH));
                    float additionalSpec = (pow(additionalNdotH, specPow) + pow(additionalNdotH, broadSpecPow) * 0.22) * _SpecularStrength;
                    specularColor += additionalSpec * additionalLightColor;
                }
                #endif

                float visibilityGate = smoothstep(
                    _LightVisibilityThreshold,
                    _LightVisibilityThreshold + _LightVisibilitySoftness,
                    directLum);
                // Prevent complete suppression in dim scenes when top-down boost is active
                visibilityGate = max(visibilityGate, _TopDownBoost * 0.85);
                float edgeSignal = saturate((1.0 - horizontalness) * 1.35 + fresnel * 0.55);
                float centerFade = lerp(saturate(1.0 - _CenterFade), 1.0, edgeSignal);
                float visibleAlpha = alpha * centerFade * lerp(_DarkAlphaScale, 1.0, visibilityGate);

                float3 reflDir = CheapWaterSafeNormalize(reflect(-V, N), float3(0, 1, 0));
                float3 envRefl = GlossyEnvironmentReflection(
                    reflDir, i.positionWS, 1.0 - _Smoothness, 1.0);
                float envReflLum = dot(envRefl, float3(0.299, 0.587, 0.114));
                envRefl = lerp(envReflLum.xxx, envRefl, _ReflectionColorSaturation);

                // 4. Scene color refraction.
                float2 screenUV = i.positionNDC.xy / i.positionNDC.w;
                float3 baseSceneColor = SampleSceneColor(screenUV).rgb;
                float2 refractOffset = N.xz * _RefractionStr * saturate(visibleAlpha * 2.0 + edgeSignal * 0.25);
                float3 sceneColor = SampleSceneColor(screenUV + refractOffset).rgb;
                float sceneLum = dot(sceneColor, float3(0.299, 0.587, 0.114));
                float sceneBrightness = saturate(sceneLum / max(0.001, sceneLum + 0.65));
                float silhouette = saturate(fresnel * 0.75 + (1.0 - horizontalness) * 0.55);
                float adaptiveAlpha = _AlphaCompensation
                    * lerp(0.55, 1.25, sceneBrightness)
                    * (0.2 + silhouette * 0.8)
                    * visibilityGate;
                visibleAlpha = saturate(visibleAlpha * _VisibilityBoost + adaptiveAlpha);

                // LightingManager opacity multiplier
                visibleAlpha = saturate(visibleAlpha * max(0.01, _LiquidLightingOpacityMultiplier));

                // 5. Specular: gated by light, never emissive.
                specularColor *= visibilityGate * max(0.0, _LiquidLightingSpecularBoost);
                float grazingSpec = pow(saturate(fresnel), 1.35)
                    * saturate(0.35 + (1.0 - horizontalness) * 0.65)
                    * _GrazingHighlight
                    * visibilityGate
                    * saturate(directLum);
                specularColor += grazingSpec * mainLight.color.rgb;

                // 6. Reflection: gated by light and Fresnel. No brightness lift.
                float reflectionWeight = saturate(fresnel * 1.15 + visibleAlpha * 0.35 + edgeSignal * 0.35);
                envRefl = saturate(envRefl * 1.55);
                envRefl *= reflectionWeight * _ReflectionStr * visibilityGate;

                // 7. Final color: scene color is the base.
                float wetMask = saturate(visibleAlpha * 1.25 + edgeSignal * 0.24 * visibilityGate);
                float brightSceneDarkening = _BrightSceneDarkening * sceneBrightness * saturate(wetMask * 1.6);
                float edgeContrast = _BackgroundContrast * silhouette * saturate(visibleAlpha * 1.8)
                    + _RimDarkStrength * edgeSignal * visibilityGate;
                float waterDarkening = saturate(_WaterDarkening - brightSceneDarkening - edgeContrast);
                float3 refractedBase = lerp(baseSceneColor, sceneColor, saturate(wetMask * 1.8));
                float3 darkenedScene = refractedBase * lerp(1.0, waterDarkening, saturate(wetMask + edgeSignal * 0.25));
                float3 tint = _WaterColor.rgb * _TintStrength * visibleAlpha * (0.25 + edgeSignal * 0.75) * visibilityGate;
                float3 highlight = min(specularColor * 0.55 + envRefl * 0.45, float3(0.55, 0.55, 0.55));
                float3 finalColor = lerp(baseSceneColor, darkenedScene + tint, wetMask) + highlight;
                finalColor = lerp(finalColor, finalColor * (1.0 - _SilhouetteStrength * sceneBrightness * silhouette), wetMask);
                // LightingManager tint and brightness
                finalColor *= _LiquidLightingTint.rgb * max(0.0, _LiquidLightingBrightness);

                return float4(finalColor, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
