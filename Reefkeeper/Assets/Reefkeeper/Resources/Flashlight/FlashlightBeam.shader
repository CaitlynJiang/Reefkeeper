// Faint additive beam for the dive torch (ReefFlashlight.cs). An open cone mesh:
// uv.y is 0 at the lens and 1 at the far end. No depth texture, no texture reads.
Shader "Reefkeeper/UnderWater/Flashlight Beam"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.93, 0.75, 1)
        _Intensity ("Intensity", Range(0, 1)) = 0.12
        _EdgePower ("Edge softness", Range(0.5, 6)) = 2
        _CameraFade ("Near camera fade (m)", Range(0.05, 2)) = 0.45
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Beam"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity, _EdgePower, _CameraFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float along : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.along = v.uv.y;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 toCam = _WorldSpaceCameraPos - i.positionWS;
                float camDist = length(toCam);
                float edge = pow(abs(dot(normalize(i.normalWS), toCam / max(camDist, 1e-3))), _EdgePower);
                float ends = smoothstep(0.0, 0.08, i.along) * (1.0 - i.along) * (1.0 - i.along);
                float near = saturate(camDist / _CameraFade);
                return half4(_Color.rgb * (_Intensity * edge * ends * near), 1);
            }
            ENDHLSL
        }
    }
}
