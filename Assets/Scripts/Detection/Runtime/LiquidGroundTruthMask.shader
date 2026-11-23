Shader "Hidden/LiquidGroundTruthMask"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }

        Pass
        {
            ZTest Off
            ZWrite Off
            Cull Off
            ColorMask RGBA

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // 플랫 액체용: 드로우 직전 cmd.SetGlobalTexture / cmd.SetGlobalFloat 로 주입
            TEXTURE2D(_GTMaskTex); SAMPLER(sampler_GTMaskTex);
            float _GTUseMask;   // 0=Metaball(흰색 전체), 1=FlatLiquid(마스크 클립)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv         = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                if (_GTUseMask > 0.5)
                {
                    // 액체 셰이더의 clip 임계값(0.02)과 동일하게 맞춤
                    float maskAlpha = SAMPLE_TEXTURE2D(_GTMaskTex, sampler_GTMaskTex, input.uv).r;
                    clip(maskAlpha - 0.02);
                }
                return half4(1.0h, 1.0h, 1.0h, 1.0h);
            }
            ENDHLSL
        }
    }
}
