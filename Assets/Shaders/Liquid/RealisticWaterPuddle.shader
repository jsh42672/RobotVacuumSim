Shader "Custom/RealisticWaterPuddle"
{
    Properties
    {
        _NormalMap ("Normal Map", 2D) = "bump" {}
        _ShapeMask ("Shape Mask", 2D) = "white" {}
        _NormalMapTile ("Normal Map Tile UV", Float) = 1.0
        _NormalStrength ("Normal Strength", Range(0,1)) = 0.25
        _NormalTiling ("Normal Tiling", Float) = 2.0
        _NormalTiling2 ("Normal Tiling 2", Float) = 6.0
        _NormalStrength2 ("Normal Strength 2", Range(0,1)) = 0.12
        _BaseColor ("Base Color", Color) = (0.88, 0.95, 1.0, 0.06)
        _Alpha ("Alpha", Range(0,1)) = 0.06
        _FresnelStrength ("Fresnel Strength", Range(0,2)) = 0.85
        _FresnelPower ("Fresnel Power", Range(1,8)) = 3.0
        _SpecularStrength ("Specular Strength", Range(0,8)) = 4.5
        _Smoothness ("Smoothness", Range(0,1)) = 0.97
        _RefractionStrength ("Refraction Strength", Range(0,0.1)) = 0.03
        _ChromaticAberration ("Chromatic Aberration", Range(0,0.02)) = 0.008
        _EdgeAlphaBoost ("Edge Alpha Boost", Range(0,1)) = 0.55
        _EdgeSharpness ("Edge Sharpness", Range(1,8)) = 3.0
        _RoughnessMap ("Roughness Map", 2D) = "white" {}
        _RoughnessStrength ("Roughness Strength", Range(0,1)) = 0.4
        _WetColor ("Wet Color", Color) = (0.7, 0.68, 0.65, 1.0)
        _WetStrength ("Wet Strength", Range(0,1)) = 0.20
        _WetEdgeSoftness ("Wet Edge Softness", Range(1,6)) = 4.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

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
                float _NormalMapTile;
                float _NormalStrength;
                float _NormalTiling;
                float _NormalTiling2;
                float _NormalStrength2;
                float4 _BaseColor;
                float _Alpha;
                float _FresnelStrength;
                float _FresnelPower;
                float _SpecularStrength;
                float _Smoothness;
                float _RefractionStrength;
                float _ChromaticAberration;
                float _EdgeAlphaBoost;
                float _EdgeSharpness;
                float4 _RoughnessMap_ST;
                float _RoughnessStrength;
                float4 _WetColor;
                float _WetStrength;
                float _WetEdgeSoftness;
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

            float3 BuildWorldNormal(float2 uv, float3 baseNormalWS)
            {
                float3 normal1 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));
                float3 normal2 = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));

                normal1.xy *= _NormalStrength;
                normal2.xy *= _NormalStrength2;

                float3 normalTS = normalize(float3(
                    normal1.xy + normal2.xy,
                    max(0.05, normal1.z * normal2.z)
                ));

                float3 helperAxis = abs(baseNormalWS.y) > 0.95
                    ? float3(0.0, 0.0, 1.0)
                    : float3(0.0, 1.0, 0.0);
                float3 tangentWS = normalize(cross(helperAxis, baseNormalWS));
                float3 bitangentWS = normalize(cross(baseNormalWS, tangentWS));

                return normalize(tangentWS * normalTS.x + bitangentWS * normalTS.y + baseNormalWS * normalTS.z);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float shapeMask = 1.0 - SAMPLE_TEXTURE2D(_ShapeMask, sampler_ShapeMask, input.rawUV).r;
                if (shapeMask < 0.01)
                {
                    discard;
                }

                float3 baseNormalWS = normalize(input.normalWS);
                baseNormalWS = baseNormalWS.y < 0.0 ? -baseNormalWS : baseNormalWS;

                float2 nrmUV = input.rawUV * _NormalMapTile;
                float3 normalWS = BuildWorldNormal(nrmUV, baseNormalWS);
                float3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));

                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float2 refractionOffset = normalWS.xz * _RefractionStrength;
                float2 chromaticOffset = normalWS.xz * _ChromaticAberration;

                float3 refractedColor;
                refractedColor.r = SampleSceneColor(screenUV + refractionOffset + chromaticOffset).r;
                refractedColor.g = SampleSceneColor(screenUV + refractionOffset).g;
                refractedColor.b = SampleSceneColor(screenUV + refractionOffset - chromaticOffset).b;

                float ndv = saturate(dot(viewDirWS, normalWS));
                float fresnel = pow(1.0 - ndv, _FresnelPower) * _FresnelStrength;

                Light mainLight = GetMainLight(input.shadowCoord);
                float3 lightDirWS = normalize(mainLight.direction);
                float3 halfDirWS = SafeNormalize(lightDirWS + viewDirWS);
                float ndh = saturate(dot(normalWS, halfDirWS));

                float roughnessSample = SAMPLE_TEXTURE2D(
                    _RoughnessMap,
                    sampler_RoughnessMap,
                    TRANSFORM_TEX(input.uv, _RoughnessMap)
                ).r;
                float effectiveSmoothness = saturate(_Smoothness * lerp(1.0, max(0.15, roughnessSample), _RoughnessStrength));
                float specularPower = lerp(32.0, 1024.0, effectiveSmoothness);
                float specular = pow(ndh, specularPower) * _SpecularStrength;
                specular *= mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                float lightIntensity = dot(mainLight.color.rgb, float3(0.299, 0.587, 0.114));
                specular *= lightIntensity;

                float distFromCenter = length(input.rawUV - float2(0.5, 0.5)) * 2.0;
                float edgeMask = pow(saturate(1.0 - distFromCenter), _EdgeSharpness);
                float finalAlpha = saturate((_Alpha + fresnel + edgeMask * _EdgeAlphaBoost) * shapeMask);

                float3 tint = lerp(float3(1.0, 1.0, 1.0), _BaseColor.rgb, 0.12);
                float3 finalColor = refractedColor * tint;
                finalColor += mainLight.color.rgb * specular;

                float wetMask = pow(saturate(1.0 - distFromCenter), _WetEdgeSoftness);
                float wetDarken = _WetStrength * wetMask * 0.25;
                float3 wetTint = lerp(float3(1.0, 1.0, 1.0), _WetColor.rgb, wetDarken);
                finalColor *= wetTint;

                return half4(finalColor, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
