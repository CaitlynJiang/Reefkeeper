// Clear skin of a glow kelp seed bulb, drawn over its glowing core ("Glow Seed"). Mostly see-through
// in the middle so the core shows; a pale rim where the skin turns away (fresnel), a warm wash of the
// core's light inside it, and a sharp glint of the sun: that is what makes each bulb read as a
// separate, glassy bead. Premultiplied alpha, no depth write. Sways with the core (GlowSeedSway.hlsl).
Shader "Reefkeeper/UnderWater/Glow Seed Shell"
{
    Properties
    {
        _SkinColor ("Skin 外皮颜色", Color) = (1, 0.86, 0.55, 1)
        _RimColor ("Rim 边缘光", Color) = (1, 0.95, 0.8, 1)
        _InnerGlow ("Core light in the skin 内部透光", Color) = (1, 0.62, 0.15, 1)
        _Clear ("Clearness in the middle 中心透明度", Range(0, 1)) = 0.82
        _RimPower ("Rim width 边缘宽度", Range(0.5, 6)) = 2.2
        _Glint ("Sun glint 高光", Range(0, 2)) = 1
        _Glow ("Glow by day 白天亮度", Range(0, 3)) = 1.4
        _NightBoost ("Extra at night 夜间增强", Range(1, 3)) = 1.7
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
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SkinColor, _RimColor, _InnerGlow, _SwayDir, _SwayRoot;
                float _Clear, _RimPower, _Glint, _Glow, _NightBoost, _PodWobble;
                float _SwayAmount, _SwaySpeed, _Flutter, _SwayHeight, _SwayWeight, _SwayPhase;
            CBUFFER_END
            #include "GlowSeedSway.hlsl"
            #include "../UnderWater/UnderwaterCommon.hlsl"

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; float2 sway:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float along:TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = GlowSeedWS(v.positionOS.xyz, v.sway.x);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.along = v.uv.y;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float facing = saturate(dot(n, v));
                float rim = pow(1.0 - facing, _RimPower);
                Light sun = GetMainLight();
                float glint = pow(saturate(dot(n, normalize(sun.direction + v))), 90.0) * _Glint;
                float strength = _Glow * lerp(1.0, _NightBoost, _UW_NightGlow);

                // the core's light fills the lower bulb; the neck stays darker
                float fill = smoothstep(0.35, 0.8, i.along);
                float3 col = _SkinColor.rgb * (UW_Ambient(n) * 0.5 + 0.15)
                           + _InnerGlow.rgb * strength * (0.25 + 0.45 * fill) * (1.0 - rim * 0.5)
                           + _RimColor.rgb * rim * (0.35 + 0.45 * strength)
                           + sun.color * glint * UW_SunDepthAttenuation(i.positionWS.y);
                float a = saturate((1.0 - _Clear) + rim * 0.75 + glint);
                col = UW_ApplyWater(col, i.positionWS);
                return half4(col * a, a);
            }
            ENDHLSL
        }
    }
}
