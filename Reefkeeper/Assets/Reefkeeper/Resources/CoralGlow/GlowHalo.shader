// Soft additive halo around glowing corals (CoralGlowRenderer builds the quads). Turned to each eye
// in the vertex shader and drawn a little in front of its centre, so the ground behind the coral
// doesn't cut it off while things in front still hide it.
Shader "Reefkeeper/UnderWater/Glow Halo"
{
    Properties { _Intensity ("Intensity", Range(0,2)) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" "IgnoreProjector"="True" }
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
            #include "../../Shaders/UnderWater/UnderwaterCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
            CBUFFER_END

            struct Attributes { float4 positionOS:POSITION; float3 corner:TEXCOORD0; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float4 color:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float radius = v.corner.z;
                float3 centre = TransformObjectToWorld(v.positionOS.xyz);
                float3 toEye = _WorldSpaceCameraPos - centre;
                float dist = max(length(toEye), 1e-3);
                float3 forward = toEye / dist;
                // Upright rather than rolled with the head, so it stays still in VR.
                float3 right = normalize(cross(float3(0, 1, 0.001), forward));
                float3 up = cross(forward, right);
                float3 pulled = centre + forward * min(radius, dist * 0.6);
                // Nearer the eye it would look bigger; keep the size it has at the coral.
                float scale = length(_WorldSpaceCameraPos - pulled) / dist;
                o.positionCS = TransformWorldToHClip(pulled + (right * v.corner.x + up * v.corner.y) * radius * scale);
                o.uv = v.corner.xy;
                // Light carries further through the dark water than the fog alone suggests.
                float clear = 1.0 - UW_FogAmount(centre) * 0.8;
                // Faint when the eye is inside it.
                o.color = float4(v.color.rgb * _Intensity * clear * saturate(dist / max(radius * 1.5, 0.05)), v.color.a);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float r = saturate(1.0 - dot(i.uv, i.uv));
                // The big halo (a = 1) thins out downward, so sloping ground never cuts a hard edge into it.
                float low = 1.0 - smoothstep(-0.05, 0.55, -i.uv.y) * i.color.a;
                return half4(i.color.rgb * (r * r * r * low), 1);
            }
            ENDHLSL
        }
    }
}
