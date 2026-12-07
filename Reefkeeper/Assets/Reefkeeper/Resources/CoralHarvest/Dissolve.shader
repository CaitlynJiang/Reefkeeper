Shader "Reefkeeper/Coral harvest dissolve"
{
    Properties
    {
        _BaseMap("Texture", 2D) = "white" {}
        _BaseColor("Color", Color) = (1,1,1,1)
        _Dissolve("Dissolve", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="AlphaTest" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _Dissolve;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 local:TEXCOORD0; float2 uv:TEXCOORD1; half3 light:TEXCOORD2; half fog:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(input.positionOS.xyz);
                o.local=input.positionOS.xyz;
                o.uv=TRANSFORM_TEX(input.uv,_BaseMap);
                float3 n=TransformObjectToWorldNormal(input.normalOS);
                Light main=GetMainLight();
                o.light=SampleSH(n)+main.color*(.25+.75*saturate(dot(n,main.direction)));
                o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 cell=floor(i.local*90);
                float noise=frac(sin(dot(cell,float3(12.9898,78.233,37.719)))*43758.5453);
                clip(noise-_Dissolve);
                half3 color=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_BaseColor.rgb*i.light;
                half edge=(_Dissolve>.001) ? 1-smoothstep(0,.08,noise-_Dissolve) : 0;
                color=lerp(color,half3(.7,1,.85)*1.6,edge);
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
