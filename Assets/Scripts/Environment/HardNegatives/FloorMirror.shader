// 바닥에 놓인 거울: 로봇 카메라 렌더 중에는 공유 바닥 Planar Reflection 을 흐림 없이 그대로 보여 준다(선명한 반사).
// 그 밖의 카메라는 환경 반사(프로브)를 쓴다
Shader "HardNegative/FloorMirror"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.92, 0.94, 0.93, 1)
        _Dirt ("Dirt", Range(0, 0.3)) = 0.03
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_FloorPlanarReflTex); SAMPLER(sampler_FloorPlanarReflTex);
            float _FloorPlanarReflActive;
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint; float _Dirt;
            CBUFFER_END
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; };
            V vert(A i)
            {
                V o; o.ws = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n); return o;
            }
            half4 frag(V i) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(i.cs);
                float3 n = normalize(i.n), v = GetWorldSpaceNormalizeViewDir(i.ws);
                float3 c = _FloorPlanarReflActive > 0.5
                    ? SAMPLE_TEXTURE2D_LOD(_FloorPlanarReflTex, sampler_FloorPlanarReflTex, uv, 0).rgb
                    : GlossyEnvironmentReflection(reflect(-v, n), i.ws, 0.0h, 1.0h, uv);
                float3 amb = SampleSH(n);
                return half4(lerp(c * _Tint.rgb, amb * 0.5, _Dirt), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint; float _Dirt;
            CBUFFER_END
            float4 vert(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
