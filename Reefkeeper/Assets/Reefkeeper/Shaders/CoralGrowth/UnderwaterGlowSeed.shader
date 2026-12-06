// Glow kelp seed bunch, opaque part: the thin stalks and the glowing core inside each bulb.
// (The clear skin around the cores is "Glow Seed Shell".) No texture: UV0.x says what a vertex is
// (0 = stalk, 0.5 = core), UV0.y runs from the node (0) to the bulb tip (1).
// Stalks: dark plant stem, no glow. Cores: warm orange at the edge, pale yellow where they face you, breathing slowly, brighter at night;
// the glow cuts through the water haze a little.
Shader "Reefkeeper/UnderWater/Glow Seed"
{
    Properties
    {
        _StalkColor ("Stalks 果柄颜色", Color) = (0.2, 0.19, 0.08, 1)
        _GlowColor ("Core edge 核心边缘", Color) = (1, 0.5, 0.08, 1)
        _CoreColor ("Core centre 核心中心", Color) = (1, 0.92, 0.5, 1)
        _Glow ("Glow by day 白天亮度", Range(0, 3)) = 1.4
        _NightBoost ("Extra at night 夜间增强", Range(1, 3)) = 1.7
        _Pulse ("Breathing 呼吸闪烁", Range(0, 1)) = 0.2
        _PulseSpeed ("Breathing speed 呼吸速度", Range(0, 4)) = 0.9
        _Haze ("Glow through haze 穿透水雾", Range(0, 1)) = 0.4
        _PodWobble ("Bulb swing 果实晃动 (m)", Range(0, 0.06)) = 0.025

        [Header(Set by GlowKelpSeed from the stipe)]
        _SwayAmount ("Sway distance at the tip (m)", Range(0,0.4)) = 0.08
        _SwaySpeed ("Sway speed", Range(0,4)) = 1.1
        _Flutter ("Flutter (m)", Range(0,0.05)) = 0.012
        _SwayDir ("Current direction (xz)", Vector) = (0.35, 0.2, 0, 0)
        _SwayHeight ("Typical height (m)", Float) = 0.5
        _SwayWeight ("Height on the stipe (0..1)", Range(0,1)) = 0.8
        _SwayPhase ("Stipe phase", Float) = 0
        _SwayRoot ("Stipe root (world)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _StalkColor, _GlowColor, _CoreColor, _SwayDir, _SwayRoot;
            float _Glow, _NightBoost, _Pulse, _PulseSpeed, _Haze, _PodWobble;
            float _SwayAmount, _SwaySpeed, _Flutter, _SwayHeight, _SwayWeight, _SwayPhase;
        CBUFFER_END

        #include "GlowSeedSway.hlsl"

        struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; float2 sway:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../UnderWater/UnderwaterCommon.hlsl"

            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float2 code:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = GlowSeedWS(v.positionOS.xyz, v.sway.x);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.code = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float facing = saturate(dot(n, v));
                float core = step(0.25, i.code.x);
                float breathe = 1.0 + _Pulse * sin(_Time.y * _PulseSpeed + _SwayPhase * 6.2831 + i.positionWS.y * 3.0);
                float strength = _Glow * lerp(1.0, _NightBoost, _UW_NightGlow) * breathe;

                // stalk: plain dark stem, lit like the kelp; it does not glow
                Light sun = GetMainLight();
                float wrap = saturate((dot(n, sun.direction) + 0.6) / 1.6);
                float3 stalk = _StalkColor.rgb * (UW_Ambient(n) + sun.color * wrap * 0.6 * UW_SunDepthAttenuation(i.positionWS.y));

                // core: bright, hottest low in the bulb and where it faces you
                float3 glow = lerp(_GlowColor.rgb, _CoreColor.rgb, saturate(pow(facing, 1.2) * 0.8 + i.code.y * 0.35));
                float3 col = lerp(stalk, glow * strength * 1.8, core);
                float3 fogged = UW_ApplyWater(col, i.positionWS);
                return half4(lerp(fogged, col, _Haze * core), 1);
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
            #pragma multi_compile_instancing
            float4 vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformWorldToHClip(GlowSeedWS(v.positionOS.xyz, v.sway.x)); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
