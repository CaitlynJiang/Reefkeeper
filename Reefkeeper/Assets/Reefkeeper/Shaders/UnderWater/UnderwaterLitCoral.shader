// UnderwaterLit for corals, reacting to their neighbours (CoralColony sets the per-coral values
// through a MaterialPropertyBlock; with none set, it renders exactly like UnderwaterLit):
// - the coral leans away from its neighbours, more toward the top (_ColonyLean);
// - the parts that reach into a neighbour's footprint are pushed back out;
// - the side facing a neighbour slowly takes on some of its colour.
// CoralGrowth.Bite adds up to 4 bites to the same block (CoralBite.hlsl): a clean concave scoop showing
// creamy, finely pitted skeleton with a pale rim; CoralGrowth.Tug bends it. With neither, nothing is added.
Shader "Reefkeeper/UnderWater/Lit Coral"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1,1,1,1)
        _BaseMap ("Texture", 2D) = "white" {}
        _Wrap ("Wrap lighting (soft shading)", Range(0,1)) = 0.6
        _CausticsAmount ("Caustics amount 焦散强度", Range(0,2)) = 0.7
        _NeighbourTint ("Neighbour colour bleed 邻居染色强度", Range(0,1)) = 0.7
        _TintReach ("Colour bleed reach 染色范围 (m)", Range(0.02,0.4)) = 0.22
        _PushStrength ("Push out of neighbours 挤开强度", Range(0,1)) = 0.45
        [Header(Bioluminescence. Follows the time of day)]
        [Toggle(_NIGHT_GLOW)] _NightGlow ("Glows at night 夜间发光", Float) = 0
        _GlowWarm ("Glow of pink and violet parts 粉紫部分", Color) = (0.72, 0.20, 1, 1)
        _GlowCool ("Glow of aqua parts 青色部分", Color) = (0.05, 0.82, 1, 1)
        _GlowStrength ("Glow strength 发光强度", Range(0,3)) = 1
        _GlowPulse ("Light travelling up 光脉冲", Range(0,1)) = 0.6
        _GlowPulseSpeed ("Pulse speed 脉冲速度", Range(0,4)) = 1.1
        _GlowSpots ("Bright spots 亮斑", Range(0,1)) = 0.6
        [HideInInspector] _Cutoff ("Cutoff", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma shader_feature_local_fragment _NIGHT_GLOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "UnderwaterCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _BaseMap_ST;
                float _Wrap, _CausticsAmount, _NeighbourTint, _TintReach, _PushStrength, _Cutoff;
                float4 _GlowWarm, _GlowCool;
                float _GlowStrength, _GlowPulse, _GlowPulseSpeed, _GlowSpots;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            // Per coral (MaterialPropertyBlock). Unused neighbour slots have weight 0.
            float4 _ColonyBase;            // xyz: centre of the coral's base, w: its height
            float4 _ColonyLean;            // xz: lean at the top (m)
            float4 _ColonyNeighbour[4];    // xyz: neighbour's base centre, w: its footprint radius
            float4 _ColonyColour[4];       // rgb: neighbour colour (linear), a: link weight 0..1

            #include "CoralBite.hlsl"

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2; float height:TEXCOORD3; float3 positionOS:TEXCOORD4; float3 normalOS:TEXCOORD5; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(CoralBiteCut(v.positionOS.xyz) + CoralTug(v.positionOS.xyz));
                float tall = max(_ColonyBase.w, 0.05);
                float h = saturate((ws.y - _ColonyBase.y) / tall);

                // Lean, bending more toward the top; the top dips a little so the coral keeps its length.
                float2 lean = _ColonyLean.xz * h * h;
                ws.xz += lean;
                ws.y -= dot(lean, lean) * 0.5 / tall;

                // Whatever reaches into a neighbour's footprint is pushed back toward its own side.
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float w = _ColonyColour[i].a;
                    float4 n = _ColonyNeighbour[i];
                    float2 d = ws.xz - n.xz;
                    float dist = length(d) + 1e-4;
                    float inside = saturate(1.0 - dist / max(n.w, 1e-3));
                    ws.xz += d / dist * inside * n.w * _PushStrength * w * (0.4 + 0.6 * h);
                }

                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.height = h;
                o.positionOS = v.positionOS.xyz;   // before the bite, so its edge stays sharp
                o.normalOS = v.normalOS;
                return o;
            }

        #if defined(_NIGHT_GLOW)
            // The painted gradient says where the light is: dark roots stay dark, pale tips shine,
            // pink parts glow violet and aqua parts glow cyan.
            float3 NightGlow(float3 own, Varyings i, float3 n)
            {
                float lum = dot(own, float3(0.3, 0.59, 0.11));
                float tip = smoothstep(0.02, 0.60, lum);
                float cool = smoothstep(-0.04, 0.10, own.g - own.r);
                float3 neon = lerp(_GlowWarm.rgb, _GlowCool.rgb, cool);

                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float wave = 0.5 + 0.5 * sin(_Time.y * _GlowPulseSpeed - i.positionOS.y * 13.0 + dot(origin.xz, float2(3.1, 2.3)) + cool * 1.7);
                float pulse = lerp(1.0, wave * wave * 1.5, _GlowPulse * 0.6);

                float3 q = i.positionOS * float3(150.0, 120.0, 150.0);
                float spots = smoothstep(0.45, 0.75, sin(q.x) * sin(q.y + 1.3) * sin(q.z + 2.1)) * _GlowSpots;

                float rim = 1.0 - saturate(abs(dot(n, GetWorldSpaceNormalizeViewDir(i.positionWS))));
                float body = 0.03 + tip * (0.34 + 0.40 * rim * rim);
                float3 glow = neon * (body * pulse + spots * (0.15 + tip) * (0.35 + 0.65 * wave) * 0.55);
                glow += own * tip * tip * tip * 0.25;   // the very tips stay pale, like a hot core
                return glow * _GlowStrength;
            }
        #endif

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 biteNormal = i.normalOS;
                float2 bitten = CoralBiteMask(i.positionOS, biteNormal);
                if (bitten.x > 0) n = TransformObjectToWorldNormal(biteNormal);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float wrap = saturate((dot(n, sun.direction) + _Wrap) / (1.0 + _Wrap));
                float3 albedo = _BaseColor.rgb * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;

            #if defined(_NIGHT_GLOW)
                float3 ownColour = albedo;
            #endif

                // Colour bleed: strongest at the base and right next to the neighbour, in soft blotches.
                float bleed = 0;
                float3 bleedColour = 0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float w = _ColonyColour[k].a;
                    float4 nb = _ColonyNeighbour[k];
                    float gap = length(i.positionWS.xz - nb.xz) - nb.w;
                    float t = w * (1.0 - smoothstep(0.0, _TintReach, gap)) * lerp(1.0, 0.35, i.height);
                    bleedColour += _ColonyColour[k].rgb * t;
                    bleed += t;
                }
                if (bleed > 1e-4)
                {
                    float3 p = i.positionWS * 38.0;
                    float blotch = 0.65 + 0.35 * sin(p.x + sin(p.y * 1.3)) * sin(p.z * 1.1 + sin(p.x * 0.7));
                    float3 target = bleedColour / bleed * (0.6 + 0.6 * dot(albedo, float3(0.3, 0.59, 0.11)));
                    albedo = lerp(albedo, target, saturate(bleed) * blotch * _NeighbourTint);
                }

                if (bitten.y > 0)
                {
                    float3 q = i.positionOS * 420.0;
                    float pits = smoothstep(0.2, 0.7, sin(q.x) * sin(q.y + 1.3) * sin(q.z + 2.1));
                    float3 skeleton = float3(0.60, 0.47, 0.30) * (1.0 - 0.25 * pits);
                    albedo = lerp(albedo, skeleton, max(bitten.x, bitten.y * 0.7));
                }

                float3 direct = sun.color * wrap * sun.shadowAttenuation * UW_SunDepthAttenuation(i.positionWS.y);
                float3 caustics = sun.color * sun.shadowAttenuation * UW_Caustics(i.positionWS, n) * _CausticsAmount;
                float3 ambient = UW_Ambient(n) * lerp(_UW_ShadowTint.rgb, 1.0, wrap * sun.shadowAttenuation);
                float3 glowLight = UW_GlowLighting(i.positionWS, n);
            #if defined(_NIGHT_GLOW)
                glowLight *= 0.15;   // mostly its own light: the surface already glows
            #endif
                float3 col = albedo * (ambient + direct + caustics + glowLight);
                col = UW_ApplyWater(col, i.positionWS);
            #if defined(_NIGHT_GLOW)
                // Added after the fog: its own light carries further through dark water.
                float carry = 1.0 - UW_FogAmount(i.positionWS) * 0.8;
                col += NightGlow(ownColour, i, n) * (1.0 - bitten.x) * carry * _UW_NightGlow;
            #endif
                return half4(col, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
