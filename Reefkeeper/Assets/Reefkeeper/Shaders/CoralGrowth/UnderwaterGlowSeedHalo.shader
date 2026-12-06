// Soft light around a glow kelp seed cluster: one camera-facing quad (the headset renders without
// bloom, so the glow is drawn). The quad's UV is its corner (-1..1); it rides the stalk's sway like
// the pods (values set by GlowKelpSeed). Fades out when the eye is very close.
Shader "Reefkeeper/UnderWater/Glow Seed Halo"
{
    Properties
    {
        _GlowColor ("Halo colour 光晕颜色", Color) = (1, 0.62, 0.16, 1)
        _Size ("Radius 半径 (m)", Range(0.05, 1.5)) = 0.35
        _Strength ("Strength by day 白天强度", Range(0, 2)) = 0.45
        _NightBoost ("Extra at night 夜间增强", Range(1, 4)) = 2.2
        _Softness ("Falloff 衰减", Range(0.5, 4)) = 2.2

        [Header(Set by GlowKelpSeed from the stalk)]
        _SwayAmount ("Sway distance at the tip (m)", Range(0,0.4)) = 0.08
        _SwaySpeed ("Sway speed", Range(0,4)) = 1.1
        _Flutter ("Flutter (m)", Range(0,0.05)) = 0.012
        _SwayDir ("Current direction (xz)", Vector) = (0.35, 0.2, 0, 0)
        _SwayHeight ("Typical height (m)", Float) = 0.5
        _SwayWeight ("Height on the stalk (0..1)", Range(0,1)) = 0.8
        _SwayPhase ("Stalk phase", Float) = 0
        _SwayRoot ("Stalk root (world)", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _GlowColor, _SwayDir, _SwayRoot;
                float _Size, _Strength, _NightBoost, _Softness;
                float _SwayAmount, _SwaySpeed, _Flutter, _SwayHeight, _SwayWeight, _SwayPhase;
            CBUFFER_END
            #include "SeaweedSway.hlsl"
            #include "../UnderWater/UnderwaterCommon.hlsl"

            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float2 corner:TEXCOORD0; float fade:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 centre = SeaweedSwayWS(TransformObjectToWorld(float3(0, 0, 0)), _SwayRoot.xyz, _SwayWeight, _SwayPhase);
                float scale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float3 vs = TransformWorldToView(centre);
                float dist = length(vs);
                vs.xy += v.uv * _Size * scale;
                o.positionCS = TransformWViewToHClip(vs);
                o.corner = v.uv;
                // close up the halo would fill the view; far away the water swallows it
                o.fade = saturate((dist - 0.35) / 0.8) * (1.0 - UW_FogAmount(centre) * 0.75);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float d = length(i.corner);
                float a = pow(saturate(1.0 - d), _Softness);
                float breathe = 0.88 + 0.12 * sin(_Time.y * 0.9 + _SwayPhase * 6.2831);
                float strength = _Strength * lerp(1.0, _NightBoost, _UW_NightGlow) * breathe * i.fade;
                return half4(_GlowColor.rgb * a * strength, 1);
            }
            ENDHLSL
        }
    }
}
