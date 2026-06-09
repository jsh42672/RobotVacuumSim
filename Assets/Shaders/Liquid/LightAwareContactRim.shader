Shader "RobotVacuumSim/Liquid/Light Aware Contact Rim"
{
    Properties
    {
        _ShadowColor ("Shadow Rim Color", Color) = (0.025, 0.03, 0.035, 1.0)
        _HighlightColor ("Light Side Rim Color", Color) = (0.78, 0.9, 1.0, 1.0)
        _BaseShadowAlpha ("Base Shadow Alpha", Range(0, 1)) = 0.09
        _ShadowDirectionalBoost ("Shadow Directional Boost", Range(0, 1)) = 0.16
        _HighlightAlpha ("Light Side Highlight Alpha", Range(0, 1)) = 0.055
        _LightResponse ("Light Response", Range(0, 2)) = 1.0

        _RimInner ("Rim Inner", Range(0, 1)) = 0.34
        _RimPeak ("Rim Peak", Range(0, 1)) = 0.46
        _RimOuter ("Rim Outer", Range(0, 1)) = 0.56
        _BoundaryNoiseStrength ("Boundary Noise Strength", Range(0, 0.2)) = 0.025
        _BoundaryNoiseScale ("Boundary Noise Scale", Range(0.2, 8)) = 2.0
        [HideInInspector] _LiquidLightingTint ("Liquid Lighting Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _LiquidLightingBrightness ("Liquid Lighting Brightness", Float) = 1
        [HideInInspector] _LiquidLightingOpacityMultiplier ("Liquid Lighting Opacity Multiplier", Float) = 1
        [HideInInspector] _LiquidSceneExposure ("Liquid Scene Exposure", Float) = 1
        _DarkVisibilityBias ("Dark Visibility Bias", Range(0, 1)) = 0.16
        _DarkColorPower ("Dark Color Power", Range(0.5, 6)) = 3.0
        _DarkAlphaPower ("Dark Alpha Power", Range(0.5, 6)) = 2.6
        _DirectLightVisibilityScale ("Direct Light Visibility Scale", Range(0, 2)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "LightAwareContactRim"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 centerWS : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _ShadowColor;
                float4 _HighlightColor;
                float _BaseShadowAlpha;
                float _ShadowDirectionalBoost;
                float _HighlightAlpha;
                float _LightResponse;
                float _RimInner;
                float _RimPeak;
                float _RimOuter;
                float _BoundaryNoiseStrength;
                float _BoundaryNoiseScale;
                float4 _LiquidLightingTint;
                float _LiquidLightingBrightness;
                float _LiquidLightingOpacityMultiplier;
                float _LiquidSceneExposure;
                float _DarkVisibilityBias;
                float _DarkColorPower;
                float _DarkAlphaPower;
                float _DirectLightVisibilityScale;
            CBUFFER_END

            float Luma(float3 color)
            {
                return dot(color, float3(0.2126, 0.7152, 0.0722));
            }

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
                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.centerWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 centeredUv = input.uv - float2(0.5, 0.5);
                float boundaryNoise = (ValueNoise(input.uv * _BoundaryNoiseScale) - 0.5) * _BoundaryNoiseStrength;
                float radial = length(centeredUv) + boundaryNoise;

                // Constant-width rim band: lighting changes intensity, not the band width.
                float rimIn = smoothstep(_RimInner, _RimPeak, radial);
                float rimOut = 1.0 - smoothstep(_RimPeak, _RimOuter, radial);
                float rimBand = saturate(rimIn * rimOut);

                float2 edgeDir = input.positionWS.xz - input.centerWS.xz;
                edgeDir = dot(edgeDir, edgeDir) > 1e-5 ? normalize(edgeDir) : normalize(centeredUv);

                float2 accumulatedLightDir = 0.0;
                float3 accumulatedLightColor = 0.0;
                float accumulatedStrength = 0.0;
                float additionalVisibilityStrength = 0.0;

                Light mainLight = GetMainLight();
                float mainStrength = max(0.0, Luma(mainLight.color.rgb)) * mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                accumulatedLightDir += mainLight.direction.xz * mainStrength;
                accumulatedLightColor += mainLight.color.rgb * mainStrength;
                accumulatedStrength += mainStrength;

                #if defined(_ADDITIONAL_LIGHTS)
                uint additionalLightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < additionalLightCount; ++lightIndex)
                {
                    Light additionalLight = GetAdditionalLight(lightIndex, input.positionWS);
                    float additionalStrength = max(0.0, Luma(additionalLight.color.rgb)) *
                        additionalLight.distanceAttenuation * additionalLight.shadowAttenuation;
                    accumulatedLightDir += additionalLight.direction.xz * additionalStrength;
                    accumulatedLightColor += additionalLight.color.rgb * additionalStrength;
                    accumulatedStrength += additionalStrength;
                    additionalVisibilityStrength += additionalStrength;
                }
                #endif

                float2 lightDir = dot(accumulatedLightDir, accumulatedLightDir) > 1e-5
                    ? normalize(accumulatedLightDir)
                    : float2(0.0, -1.0);
                float lightStrength = saturate(accumulatedStrength * _LightResponse);
                float3 lightColor = accumulatedStrength > 1e-5
                    ? accumulatedLightColor / max(accumulatedStrength, 1e-5)
                    : float3(1.0, 1.0, 1.0);

                float facing = dot(edgeDir, lightDir);
                float shadowSide = saturate(-facing);
                float lightSide = saturate(facing);

                float shadowAlpha = rimBand * (_BaseShadowAlpha + _ShadowDirectionalBoost * shadowSide) * (0.35 + lightStrength * 0.65);
                float highlightAlpha = rimBand * _HighlightAlpha * lightSide * lightStrength;
                float sceneExposure = saturate(_LiquidSceneExposure);
                float indirectExposure = saturate(max(sceneExposure * (0.35 + sceneExposure * 0.65), lightStrength * 0.35));
                float sceneColorVisibility = pow(indirectExposure, max(0.01, _DarkColorPower)) *
                    lerp(_DarkVisibilityBias, 1.0, indirectExposure);
                float sceneAlphaVisibility = pow(indirectExposure, max(0.01, _DarkAlphaPower)) *
                    lerp(_DarkVisibilityBias, 1.0, indirectExposure);
                float directVisibility = saturate(additionalVisibilityStrength * _LightResponse * _DirectLightVisibilityScale);
                float colorVisibility = saturate(max(sceneColorVisibility, directVisibility));
                float alphaVisibility = saturate(max(sceneAlphaVisibility, directVisibility));
                float rawAlpha = shadowAlpha + highlightAlpha;
                float totalAlpha = saturate(rawAlpha * alphaVisibility * max(0.0, _LiquidLightingOpacityMultiplier));

                float highlightMix = saturate(highlightAlpha / max(rawAlpha, 1e-5));
                float3 rimColor = lerp(_ShadowColor.rgb, _HighlightColor.rgb * lightColor, highlightMix);
                rimColor *= _LiquidLightingTint.rgb * max(0.0, _LiquidLightingBrightness) * colorVisibility;

                return half4(rimColor, totalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
