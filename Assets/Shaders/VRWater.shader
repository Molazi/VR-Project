Shader "Custom/VRWater"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.18, 0.45, 0.50, 0.55)
        _DeepColor    ("Deep Color", Color)    = (0.02, 0.10, 0.16, 0.92)
        _SkyColor     ("Sky Tint", Color)      = (0.55, 0.70, 0.80, 1)
        _FoamColor    ("Foam Color", Color)    = (0.92, 0.96, 0.97, 1)
        _ShoreFadeDepth ("Shore Fade (m)", Float) = 0.06
        _FoamWidth    ("Foam Width (m)", Float) = 0.08
        _FoamStrength ("Foam Strength", Range(0,1)) = 0.85
        _DepthDensity ("Depth Density", Float) = 0.7
        _WaveScale    ("Wave Scale", Float) = 1.4
        _WaveSpeed    ("Wave Speed", Float) = 0.7
        _WaveStrength ("Wave Strength", Range(0,1)) = 0.5
        _Smoothness   ("Smoothness", Range(0,1)) = 0.85
        _FresnelPower ("Fresnel Power", Float) = 5.0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "Water"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor, _DeepColor, _SkyColor, _FoamColor;
                float _ShoreFadeDepth, _FoamWidth, _FoamStrength, _DepthDensity;
                float _WaveScale, _WaveSpeed, _WaveStrength, _Smoothness, _FresnelPower;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs vpi = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = vpi.positionCS;
                o.positionWS = vpi.positionWS;
                o.screenPos = ComputeScreenPos(vpi.positionCS);
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = hash21(i), b = hash21(i + float2(1,0));
                float c = hash21(i + float2(0,1)), d = hash21(i + float2(1,1));
                return lerp(lerp(a,b,f.x), lerp(c,d,f.x), f.y);
            }
            float2 waveGrad(float2 p, float t)
            {
                float2 g = 0;
                g += 0.060 * 1.7 * float2( 0.80, 0.60) * cos(dot(p, float2( 0.80, 0.60)) * 1.7 + t * 1.3);
                g += 0.040 * 3.1 * float2(-0.50, 0.90) * cos(dot(p, float2(-0.50, 0.90)) * 3.1 + t * 1.9);
                g += 0.020 * 6.3 * float2( 0.30,-0.95) * cos(dot(p, float2( 0.30,-0.95)) * 6.3 + t * 2.6);
                return g;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.screenPos.xy / input.screenPos.w;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float waterDepth = max(sceneEye - input.screenPos.w, 0.0);

                float2 p = input.positionWS.xz * _WaveScale;
                float t = _Time.y * _WaveSpeed;
                float2 g = waveGrad(p, t);
                float3 n = normalize(float3(-g.x * _WaveStrength, 1.0, -g.y * _WaveStrength));

                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                float fres = pow(1.0 - saturate(dot(n, viewDir)), _FresnelPower);
                float depthT = 1.0 - exp(-waterDepth * _DepthDensity);

                float4 col = lerp(_ShallowColor, _DeepColor, depthT);
                col.rgb = lerp(col.rgb, _SkyColor.rgb, fres * 0.6);
                float alpha = lerp(_ShallowColor.a, _DeepColor.a, depthT);
                alpha = max(alpha, fres * 0.5);

                // Пена — узкая кромка, считается ДО освещения
                float foamBand = 1.0 - saturate(waterDepth / max(_FoamWidth, 1e-4));
                float2 fp = input.positionWS.xz;
                float foamNoise = vnoise(fp * 3.0 + float2(t * 0.6, -t * 0.4)) * 0.65
                                + vnoise(fp * 7.0 - float2(t * 1.3, t * 0.9)) * 0.35;
                float foamMask = saturate(foamBand * (0.75 + 0.65 * foamNoise));
                float foam = smoothstep(0.35, 0.75, foamMask) * _FoamStrength;
                foam *= saturate(waterDepth / 0.015);
                col.rgb = lerp(col.rgb, _FoamColor.rgb, foam);

                // Блик волн поверх пены — рябь видна даже на кромке
                Light mainLight = GetMainLight();
                float3 h = normalize(mainLight.direction + viewDir);
                float spec = pow(saturate(dot(n, h)), 64.0) * _Smoothness;
                col.rgb += spec * mainLight.color;

                // Мягкий берег гасит тело воды, но не пену
                alpha *= saturate(waterDepth / max(_ShoreFadeDepth, 1e-4));
                alpha = max(alpha, foam);

                return half4(col.rgb, alpha);
            }
            ENDHLSL
        }
    }
}