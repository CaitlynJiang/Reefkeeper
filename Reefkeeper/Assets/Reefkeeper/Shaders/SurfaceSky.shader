// Dusk and night sky above the water for the boat opening. Keeps the clouds painted into the
// daytime panorama (they are the pinker parts) and repaints the sky behind them: a vertical
// gradient, a glow and disc at the main light (sun or moon), and stars.
// _Blend 0 shows the panorama untouched, so day to dusk is a plain fade.
Shader "Reefkeeper/Surface Sky"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Daytime panorama (lat-long)", 2D) = "grey" {}
        _Blend ("Repaint amount", Range(0,1)) = 1
        _Zenith ("Zenith", Color) = (0.3,0.3,0.5,1)
        _Horizon ("Horizon", Color) = (1,0.6,0.35,1)
        _Cloud ("Clouds", Color) = (0.9,0.5,0.45,1)
        _Disc ("Sun or moon", Color) = (1,0.8,0.5,1)
        _Glow ("Glow", Range(0,2)) = 0.6
        _Stars ("Stars", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Zenith, _Horizon, _Cloud, _Disc;
                float _Blend, _Glow, _Stars;
            CBUFFER_END
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 dir:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float Hash(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

            // One star at a random spot in some of the cells of a grid around the viewer.
            float Stars(float3 d)
            {
                float3 p = d * 90.0, cell = floor(p);
                float pick = Hash(cell);
                if (pick < 0.94) return 0;
                float3 centre = cell + 0.3 + 0.4 * float3(Hash(cell + 7.1), Hash(cell + 13.7), Hash(cell + 23.3));
                float size = lerp(0.14, 0.28, Hash(cell + 41.9));
                float twinkle = 0.8 + 0.2 * sin(_Time.y * 1.3 + pick * 900.0);
                return saturate(1.0 - length(p - centre) / size) * twinkle;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                // Same lat-long layout as Skybox/Panoramic, at mip 0 so the wrap has no seam.
                float2 uv = float2(0.5 - atan2(d.z, d.x) / (2.0 * PI), 1.0 - acos(clamp(d.y, -1.0, 1.0)) / PI);
                float3 day = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, uv, 0).rgb;
                float cloud = smoothstep(0.22, 0.50, day.r - day.b) * step(0.0, d.y);

                float up = saturate(d.y);
                float3 sky = lerp(_Horizon.rgb, _Zenith.rgb, 1.0 - exp(-up * 4.5));
                float toLight = saturate(dot(d, _MainLightPosition.xyz));
                float3 glow = _Disc.rgb * (pow(toLight, 6.0) * 0.35 + pow(toLight, 60.0) * 0.5) * _Glow;
                sky += Stars(d) * _Stars * smoothstep(0.03, 0.25, d.y);
                float3 col = lerp(sky, _Cloud.rgb, cloud * 0.75) + glow;
                col = lerp(col, max(col, _Disc.rgb * 1.15), smoothstep(0.9992, 0.9995, toLight));
                return half4(lerp(day, col, _Blend), 1);
            }
            ENDHLSL
        }
    }
}
