// Clear jelly for coral mucus (whitebox): bright rim, faint body, wobbling surface. No refraction.
Shader "Reefkeeper/UnderWater/Mucus"
{
    Properties
    {
        _Color ("Body", Color) = (0.45,0.85,1,0.28)
        _Rim ("Rim", Color) = (0.6,0.9,1,1)
        _Wobble ("Wobble (m)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Color, _Rim; float _Wobble;
            CBUFFER_END
            struct A { float4 p:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 c:SV_POSITION; float3 n:TEXCOORD0; float3 w:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.w = TransformObjectToWorld(v.p.xyz); o.n = TransformObjectToWorldNormal(v.n);
                o.w += o.n * _Wobble * sin(dot(v.n, float3(1.6, 2.2, 1.3)) + _Time.y * 5.0);
                o.c = TransformWorldToHClip(o.w);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 view = normalize(_WorldSpaceCameraPos - i.w), n = normalize(i.n);
                float f = pow(1 - saturate(abs(dot(n, view))), 2.2);
                float spec = pow(saturate(dot(n, normalize(view + float3(0.2, 1, -0.2)))), 50);
                return half4(lerp(_Color.rgb, _Rim.rgb, f) + spec, saturate(_Color.a + f * _Rim.a + spec));
            }
            ENDHLSL
        }
    }
}
