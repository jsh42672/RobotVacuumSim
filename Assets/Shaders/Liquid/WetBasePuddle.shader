Shader "RobotVacuumSim/Liquid/Wet Base Puddle"
{
    Properties
    {
        _WetColor ("Wet Darkening Color", Color) = (0.34, 0.38, 0.42, 1.0)
        _WetAlpha ("Wet Center Alpha", Range(0, 1)) = 0.12
        _EdgeFadeStart ("Edge Fade Start", Range(0, 1)) = 0.32
        _EdgeFadeEnd ("Edge Fade End", Range(0, 1)) = 0.54
        _BoundaryNoiseStrength ("Boundary Noise Strength", Range(0, 0.3)) = 0.045
        _BoundaryNoiseScale ("Boundary Noise Scale", Range(0.2, 8)) = 2.0
        _TileLinePreserve ("Tile Line Preserve", Range(0, 1)) = 0.35
        [HideInInspector] _LiquidLightingTint ("Liquid Lighting Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _LiquidLightingBrightness ("Liquid Lighting Brightness", Float) = 1
        [HideInInspector] _LiquidLightingOpacityMultiplier ("Liquid Lighting Opacity Multiplier", Float) = 1
        [HideInInspector] _LiquidSceneExposure ("Liquid Scene Exposure", Float) = 1
        _DarkVisibilityBias ("Dark Visibility Bias", Range(0, 1)) = 0.12
        _DarkColorPower ("Dark Color Power", Range(0.5, 6)) = 3.4
        _DarkAlphaPower ("Dark Alpha Power", Range(0.5, 6)) = 3.0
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
            Name "WetBase"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _WetColor;
                float _WetAlpha;
                float _EdgeFadeStart;
                float _EdgeFadeEnd;
                float _BoundaryNoiseStrength;
                float _BoundaryNoiseScale;
                float _TileLinePreserve;
                float4 _LiquidLightingTint;
                float _LiquidLightingBrightness;
                float _LiquidLightingOpacityMultiplier;
                float _LiquidSceneExposure;
                float _DarkVisibilityBias;
                float _DarkColorPower;
                float _DarkAlphaPower;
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

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 centeredUv = input.uv - float2(0.5, 0.5);
                float boundaryNoise = (ValueNoise(input.uv * _BoundaryNoiseScale) - 0.5) * _BoundaryNoiseStrength;
                float radial = length(centeredUv) + boundaryNoise;

                // Keep the center subtly dark and fade toward the edge, so the upper water layer can define the rim.
                float centerMask = 1.0 - smoothstep(_EdgeFadeStart, _EdgeFadeEnd, radial);
                float softInterior = lerp(centerMask, sqrt(saturate(centerMask)), _TileLinePreserve);
                float sceneExposure = saturate(_LiquidSceneExposure);
                float indirectExposure = saturate(sceneExposure * (0.35 + sceneExposure * 0.65));
                float colorVisibility = pow(indirectExposure, max(0.01, _DarkColorPower)) *
                    lerp(_DarkVisibilityBias, 1.0, indirectExposure) * max(0.0, _LiquidLightingBrightness);
                float alphaVisibility = pow(indirectExposure, max(0.01, _DarkAlphaPower)) *
                    lerp(_DarkVisibilityBias, 1.0, indirectExposure) * max(0.0, _LiquidLightingBrightness);
                float alpha = saturate(_WetAlpha * softInterior * alphaVisibility * max(0.0, _LiquidLightingOpacityMultiplier));

                return half4(_WetColor.rgb * _LiquidLightingTint.rgb * colorVisibility, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
