// UnderwaterOutline for corals that can be bitten: the inverted-hull shell is dropped inside a bite
// (CoralBite.hlsl), otherwise the old silhouette would stay behind as a dark ghost. No shadow pass.
Shader "Reefkeeper/UnderWater/Coral Outline"
{
    Properties { _BaseColor ("Line colour 描边颜色", Color) = (0.29, 0.2, 0.157, 1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
        CBUFFER_END
        #include "CoralBite.hlsl"
        ENDHLSL
        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "UnderwaterCommon.hlsl"
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 positionOS:TEXCOORD1; };
            Varyings vert(float4 positionOS:POSITION)
            {
                Varyings o;
                o.positionOS = positionOS.xyz;
                o.positionWS = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { CoralBiteClip(i.positionOS); return half4(UW_ApplyWater(_BaseColor.rgb * (1.0 - _UW_UnlitDim.rgb), i.positionWS), 1); }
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
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionOS:TEXCOORD0; };
            Varyings vert(float4 positionOS:POSITION) { Varyings o; o.positionOS = positionOS.xyz; o.positionCS = TransformObjectToHClip(positionOS.xyz); return o; }
            half frag(Varyings i) : SV_Target { CoralBiteClip(i.positionOS); return 0; }
            ENDHLSL
        }
    }
}
