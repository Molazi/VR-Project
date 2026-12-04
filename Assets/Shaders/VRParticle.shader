Shader "Custom/VRParticle"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Softness ("Edge Softness", Range(0.02, 0.6)) = 0.18
        _Ambient ("Ambient", Range(0,1)) = 0.42
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Particle"
            Cull Off
            ZWrite On
            ZTest LEqual
            AlphaToMask On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
            UNITY_INSTANCING_BUFFER_END(Props)

            CBUFFER_START(UnityPerMaterial)
                float _Softness;
                float _Ambient;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 centerWS = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
                float scale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));

                float3 camRight = float3(UNITY_MATRIX_V._m00, UNITY_MATRIX_V._m01, UNITY_MATRIX_V._m02);
                float3 camUp    = float3(UNITY_MATRIX_V._m10, UNITY_MATRIX_V._m11, UNITY_MATRIX_V._m12);

                float3 ws = centerWS
                          + camRight * (input.positionOS.x * scale)
                          + camUp    * (input.positionOS.y * scale);

                o.positionCS = TransformWorldToHClip(ws);
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 d = input.uv * 2.0 - 1.0;
                float r = length(d);
                float alpha = saturate((1.0 - r) / max(_Softness, 1e-3));
                clip(alpha - 0.02);

                float4 c = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);

                // псевдо-сфера: нормаль из UV, свет в view-space
                float3 n = normalize(float3(d.x, d.y, sqrt(saturate(1.0 - r * r))));
                Light mainLight = GetMainLight();
                float3 lightVS = normalize(mul((float3x3)UNITY_MATRIX_V, mainLight.direction));
                float ndl = saturate(dot(n, lightVS));

                float3 col = c.rgb * (_Ambient + (1.0 - _Ambient) * ndl) * mainLight.color;
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}