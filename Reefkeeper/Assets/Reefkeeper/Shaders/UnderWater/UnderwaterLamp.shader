// A lit lamp, drawn over the toon model it belongs to (ShopNightLights): a slightly swollen copy of the
// lamp's surface, added on top. Brightest where it faces the viewer, like light through paper.
Shader "Reefkeeper/UnderWater/Lamp"
{
    Properties
    {
        _BaseMap ("Baked colour", 2D) = "white" {}
        _Color ("Light", Color) = (1,0.72,0.36,1)
        _Core ("Hot core 中心", Color) = (1,0.93,0.72,1)
        _Strength ("Strength", Range(0,3)) = 1
        _Intensity ("On", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "UnderwaterCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST, _Color, _Core;
                float _Strength, _Intensity;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float facing = saturate(abs(dot(normalize(i.normalWS), GetWorldSpaceNormalizeViewDir(i.positionWS))));
                float3 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                float3 col = lerp(_Color.rgb, _Core.rgb, facing * facing) * (0.25 + 0.75 * paint);
                float carry = 1.0 - UW_FogAmount(i.positionWS) * 0.7;
                return half4(col * _Strength * _Intensity * carry, 1);
            }
            ENDHLSL
        }
    }
}
