Shader "RobotVacuumSim/Liquid/Simple Transparent Plane"
{
    Properties
    {
        _BaseColor ("Water Tint", Color) = (0.85, 0.95, 1.0, 1.0)
        _Alpha ("Alpha", Range(0, 1)) = 0.12
        _Smoothness ("Smoothness", Range(0, 1)) = 0.88
        _RefractionStrength ("Refraction Strength", Range(0, 0.05)) = 0.012
        _NormalStrength ("Normal Strength", Range(0, 1)) = 0.12
        _NoiseScale ("Noise Scale", Range(1, 12)) = 3
        _EdgeSoftness ("Edge Softness", Range(0.01, 0.35)) = 0.14
        _Irregularity ("Irregularity", Range(0, 1)) = 0.25
        _TintStrength ("Tint Strength", Range(0, 1)) = 0.06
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
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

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

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Alpha;
                float _Smoothness;
                float _RefractionStrength;
                float _NormalStrength;
                float _NoiseScale;
                float _EdgeSoftness;
                float _Irregularity;
                float _TintStrength;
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

            float Height(float2 uv)
            {
                return ValueNoise(uv * _NoiseScale);
            }

            float SoftPuddleMask(float2 uv)
            {
                float2 centered = uv - float2(0.5, 0.5);
                float radius = length(centered);
                float edgeNoise = (ValueNoise(uv * (_NoiseScale * 1.25)) - 0.5) * _Irregularity * 0.16;
                float edge = 0.48 + edgeNoise;
                return 1.0 - smoothstep(edge - _EdgeSoftness, edge, radius);
            }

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
                float mask = SoftPuddleMask(input.uv);
                if (mask <= 0.001)
                {
                    discard;
                }

                float2 sampleStep = float2(0.012, 0.012);
                float hL = Height(input.uv - float2(sampleStep.x, 0.0));
                float hR = Height(input.uv + float2(sampleStep.x, 0.0));
                float hD = Height(input.uv - float2(0.0, sampleStep.y));
                float hU = Height(input.uv + float2(0.0, sampleStep.y));
                float2 gradient = float2(hR - hL, hU - hD) / (sampleStep.x + sampleStep.y);
                float3 normalTS = normalize(float3(-gradient.x * _NormalStrength, -gradient.y * _NormalStrength, 1.0));

                float3 normalWSBase = normalize(input.normalWS);
                float3 tangentWS = normalize(input.tangentWS.xyz);
                float3 bitangentWS = normalize(cross(normalWSBase, tangentWS) * input.tangentWS.w);
                float3 normalWS = normalize(
                    tangentWS * normalTS.x +
                    bitangentWS * normalTS.y +
                    normalWSBase * normalTS.z
                );

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                half3 sceneColor = SampleSceneColor(screenUV + normalTS.xy * _RefractionStrength * mask);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionHCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = 0;
                inputData.vertexLighting = half3(0, 0, 0);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = screenUV;
                inputData.shadowMask = half4(1, 1, 1, 1);
                inputData.tangentToWorld = half3x3(tangentWS, bitangentWS, normalWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = lerp(sceneColor, _BaseColor.rgb, _TintStrength);
                surfaceData.specular = half3(0.7, 0.7, 0.7);
                surfaceData.metallic = 0;
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = 1;
                surfaceData.alpha = saturate(mask * _Alpha);
                surfaceData.clearCoatMask = 0;
                surfaceData.clearCoatSmoothness = 1;

                return UniversalFragmentPBR(inputData, surfaceData);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
