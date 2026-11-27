Shader "Hidden/SimulationObjectIdentity"
{
    SubShader
    {
        ZTest LEqual
        ZWrite On
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        float _SimulationObjectId;
        ENDHLSL

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float3 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position); }
            float4 Frag() : SV_Target { return float4(_SimulationObjectId, 0, 0, 1); }
            ENDHLSL
        }

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURE2D(_SimulationSpotCookie);
            SAMPLER(sampler_SimulationSpotCookie);
            float4 _SimulationSpotOrigin;
            float4 _SimulationSpotDirection;
            float4 _SimulationSpotRight;
            float4 _SimulationSpotUp;

            struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; };
            Varyings Vert(uint id : SV_VertexID)
            {
                const float2 corners[6] = { float2(-1,-1), float2(1,-1), float2(1,1), float2(-1,-1), float2(1,1), float2(-1,1) };
                Varyings o;
                o.world = TransformObjectToWorld(float3(corners[id].x, 0, corners[id].y));
                o.clip = TransformWorldToHClip(o.world);
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float3 offset = i.world - _SimulationSpotOrigin.xyz;
                float depth = dot(offset, _SimulationSpotDirection.xyz);
                clip(depth);
                clip(_SimulationSpotOrigin.w - length(offset));
                float2 cone = float2(dot(offset, _SimulationSpotRight.xyz), dot(offset, _SimulationSpotUp.xyz));
                cone /= max(depth * _SimulationSpotDirection.w, 1e-5);
                clip(1 - dot(cone, cone));
                float4 cookie = SAMPLE_TEXTURE2D(_SimulationSpotCookie, sampler_SimulationSpotCookie, cone * 0.5 + 0.5);
                clip(max(max(cookie.r, cookie.g), cookie.b) * cookie.a - 0.02);
                return float4(_SimulationObjectId, 0, 0, 1);
            }
            ENDHLSL
        }
    }
}
