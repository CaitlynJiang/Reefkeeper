Shader "Reefkeeper/Coral harvest dissolve"
{
    Properties
    {
        _BaseMap("Texture", 2D) = "white" {}
        _BaseColor("Color", Color) = (1,1,1,1)
        _Dissolve("Dissolve", Range(0,1)) = 0
        _NoiseScale("Noise cells per object unit", Float) = 90
        _EdgeColor("Edge glow", Color) = (0.7,1,0.85,1)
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
                float _NoiseScale;
                half4 _EdgeColor;
            CBUFFER_END
            float Hash(float3 p) { p=frac(p*.1031); p+=dot(p,p.zyx+31.32); return frac((p.x+p.y)*p.z); }
            // Smooth 3D value noise: organic, sub-millimetre edge instead of visible voxels.
            float ValueNoise(float3 p)
            {
                float3 c=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(lerp(Hash(c),Hash(c+float3(1,0,0)),f.x),lerp(Hash(c+float3(0,1,0)),Hash(c+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(Hash(c+float3(0,0,1)),Hash(c+float3(1,0,1)),f.x),lerp(Hash(c+float3(0,1,1)),Hash(c+float3(1,1,1)),f.x),f.y),f.z);
            }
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
                float3 p=i.local*_NoiseScale;
                float noise=ValueNoise(p)*.62+ValueNoise(p*2.7+17.3)*.28+ValueNoise(p*7.1+5.1)*.10;
                noise=saturate((noise-.18)/.64);
                float cut=_Dissolve*1.08;
                clip(noise-cut);
                half3 color=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_BaseColor.rgb*i.light;
                // Thin bright rim with a softer halo behind it.
                half d=noise-cut;
                half rim=(_Dissolve>.001) ? (1-smoothstep(0,.025,d))+.45*(1-smoothstep(.025,.11,d)) : 0;
                color=lerp(color,_EdgeColor.rgb*1.7,saturate(rim));
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
    }
}
