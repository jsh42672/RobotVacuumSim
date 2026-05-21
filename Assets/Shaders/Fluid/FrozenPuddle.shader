Shader "Hidden/FrozenPuddle"
{
    Properties
    {
        _FillColor ("Fill Color", Color) = (0.65, 0.82, 1.0, 0.42)
        _EdgeColor ("Edge Color", Color) = (0.78, 0.9, 1.0, 0.24)
        _Opacity ("Opacity", Range(0, 1)) = 0.42
        _SceneColorBlend ("Scene Color Blend", Range(0, 1)) = 0.55
        _RefractionStrength ("Refraction Strength", Range(0, 0.12)) = 0.048
        _NormalStrength ("Normal Strength", Range(0, 1)) = 0.82
        _Smoothness ("Smoothness", Range(0, 1)) = 0.92
        _ShapeParams ("Shape Params", Vector) = (1, 1, 0.14, 0.32)
        _NoiseParams ("Noise Params", Vector) = (0.1, 0.3, 0.3, 2.4)
        _DetailParams ("Detail Params", Vector) = (0, 6, 0.2, 11)
        _TopDownBoost ("Top-Down Visibility Boost", Range(0, 1)) = 0.32

        [HideInInspector] _LiquidLightingTint ("Liquid Lighting Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _LiquidLightingBrightness ("Liquid Lighting Brightness", Float) = 1
        [HideInInspector] _LiquidLightingOpacityMultiplier ("Liquid Lighting Opacity Multiplier", Float) = 1
        [HideInInspector] _LiquidLightingSpecularBoost ("Liquid Lighting Specular Boost", Float) = 1
        [HideInInspector] _LiquidSceneExposure ("Liquid Scene Exposure", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off
        Offset -1, -1

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
            };

            float4 _FillColor;
            float4 _EdgeColor;
            float _Opacity;
            float _SceneColorBlend;
            float _RefractionStrength;
            float _NormalStrength;
            float _Smoothness;
            float4 _ShapeParams;
            float4 _NoiseParams;
            float4 _DetailParams;
            float _TopDownBoost;

            float4 _LiquidLightingTint;
            float _LiquidLightingBrightness;
            float _LiquidLightingOpacityMultiplier;
            float _LiquidLightingSpecularBoost;
            float _LiquidSceneExposure;

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 345.45));
                p += dot(p, p + 34.345);
                return frac(p.x * p.y);
            }

            float noise2d(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);

                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));

                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbm(float2 p)
            {
                float total = 0;
                float amplitude = 0.5;
                for (int i = 0; i < 4; i++) {
                    total += noise2d(p) * amplitude;
                    p = p * 2.03 + float2(17.13, 9.27);
                    amplitude *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);

                output.positionHCS = positionInputs.positionCS;
                output.uv = input.uv;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.positionOS = input.positionOS.xyz;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 centered = input.positionOS.xz * 2.0;

                float rotation = _DetailParams.x;
                float s = sin(rotation);
                float c = cos(rotation);
                centered = float2(
                    centered.x * c - centered.y * s,
                    centered.x * s + centered.y * c
                );

                centered.x /= max(_ShapeParams.x, 0.001);
                centered.y /= max(_ShapeParams.y, 0.001);

                float radial = length(centered);
                float theta = atan2(centered.y, centered.x);
                float2 dir = float2(cos(theta), sin(theta));

                float coarse = fbm(dir * _NoiseParams.w + _NoiseParams.xy * 3.7) * 2.0 - 1.0;
                float medium = fbm(dir * (_NoiseParams.w * 1.9) + _NoiseParams.xy * 7.4 + 4.7) * 2.0 - 1.0;
                float jagged = fbm(dir * _DetailParams.y + _NoiseParams.xy * 11.3 + 12.1) * 2.0 - 1.0;
                jagged = sign(jagged) * pow(abs(jagged), 0.6);
                float spikes = sin(theta * _DetailParams.w + _NoiseParams.x * 6.28318) * 0.5 + 0.5;
                spikes = pow(spikes, 5.0) - 0.08;

                float irregularity = _NoiseParams.z;
                float boundary =
                    1.0 +
                    coarse * irregularity * 0.22 +
                    medium * irregularity * 0.14 +
                    jagged * irregularity * _DetailParams.z +
                    spikes * irregularity * 0.08;

                float normalizedInside = saturate((boundary - radial) / max(boundary, 0.001));
                float edgeMask = smoothstep(0.35, 0.55, normalizedInside);
                float edgeBand = 1.0 - smoothstep(0.08, 0.45, normalizedInside);

                float heightCenter = fbm(input.uv * 3.0 + _Time.y * 0.03);
                float heightX = fbm((input.uv + float2(0.012, 0.0)) * 3.0 + _Time.y * 0.03);
                float heightY = fbm((input.uv + float2(0.0, 0.012)) * 3.0 + _Time.y * 0.03);
                float2 normalOffset = float2(heightCenter - heightX, heightCenter - heightY) * _NormalStrength;

                float3 normalWS = normalize(input.normalWS + float3(normalOffset.x, 0.0, normalOffset.y));
                float3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                Light mainLight = GetMainLight();

                float ndl = saturate(dot(normalWS, mainLight.direction));
                float3 halfDir = SafeNormalize(mainLight.direction + viewDirWS);
                float ndh = saturate(dot(normalWS, halfDir));

                // 하방 카메라 대응: exponent 낮춰 highlight 면적 확대, 강도 대폭 상향
                float specularPower = lerp(18.0, 80.0, _Smoothness);
                float specular = pow(ndh, specularPower) * _Smoothness * _LiquidLightingSpecularBoost;

                float ndv = saturate(dot(normalWS, viewDirWS));
                float fresnel = pow(1.0 - ndv, 2.0);

                float2 screenUv = input.positionHCS.xy / _ScaledScreenParams.xy;
                screenUv += normalOffset * _RefractionStrength * edgeMask;
                float3 sceneColor = SampleSceneColor(saturate(screenUv));

                float3 liquidColor = lerp(_EdgeColor.rgb, _FillColor.rgb, edgeMask);
                liquidColor = lerp(liquidColor, _EdgeColor.rgb, edgeBand * 0.35);
                liquidColor += mainLight.color.rgb * specular * 1.8;
                liquidColor += fresnel * 0.15;

                // LightingManager 연동
                liquidColor *= _LiquidLightingTint.rgb * max(0.0, _LiquidLightingBrightness);

                half4 col;
                col.rgb = lerp(liquidColor, sceneColor, _SceneColorBlend * (1.0 - edgeBand * 0.4));
                col.rgb *= 0.82 + ndl * 0.18;

                // 하방 카메라에서도 보이는 angle-independent 기본 불투명도
                float baseAlpha = edgeMask * _Opacity;
                float topDownAlpha = edgeMask * _TopDownBoost;
                float fresnelAlpha = fresnel * 0.1 * edgeMask;
                col.a = saturate((baseAlpha + topDownAlpha + fresnelAlpha) * max(0.01, _LiquidLightingOpacityMultiplier));

                return col;
            }
            ENDHLSL
        }
    }
}
