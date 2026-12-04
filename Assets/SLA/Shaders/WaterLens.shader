Shader "SLA/WaterLens"
{
    Properties { _WaterLensState ("Lens state", Vector) = (0, 1, 0, 0) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Assets/SLA/Shaders/OceanSwell.hlsl"

            float4 _WaterLensState; // underwater amount, normalized drop age, splash seed, seconds
            float4 _ThalSunDir;

            half3 Highlight(float2 uv)
            {
                half3 light = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                return light * smoothstep(.55, 1.65, dot(light, half3(.2126, .7152, .0722)));
            }

            half3 Underwater(float2 uv, half3 scene)
            {
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 eye = GetCameraPositionWS();
                float3 sight = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP) - eye;
                float range = max(.001, length(sight));
                float3 ray = sight / range;
                // Looking up, only the segment between the eye and the surface is water.
                float immersion = max(.02, _SLABridgeSeaLevel + SLAOceanHeight(eye.xz) - eye.y);
                float path = min(range, ray.y > .001 ? immersion / ray.y : 80);
                float3 transmission = exp(-min(path, 80) * float3(.19, .092, .072));
                float light = saturate(dot(ray, _ThalSunDir.xyz));
                float overhead = smoothstep(-.35, .85, ray.y);
                float3 scatter = lerp(float3(.012, .094, .123), float3(.075, .32, .35), overhead);
                scatter += float3(.06, .12, .10) * pow(light, 8);
                float2 radius = float2(_ScaledScreenParams.y / _ScaledScreenParams.x, 1) * .007;
                half3 halo = Highlight(uv + radius) + Highlight(uv - radius)
                           + Highlight(uv + float2(radius.x, -radius.y)) + Highlight(uv + float2(-radius.x, radius.y));
                return scene * transmission + scatter * (1 - transmission) + halo * (.012 + .027 * overhead);
            }

            float3 RandomDrop(float id)
            {
                return frac(sin((id + _WaterLensState.z) * float3(91.73, 37.19, 63.53)) * 43758.54);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 offset = 0;
                float rim = 0;
                float age = _WaterLensState.y;
                if (age < 1)
                {
                    float aspect = _ScaledScreenParams.x / _ScaledScreenParams.y;
                    [unroll] for (int i = 1; i <= 8; i++)
                    {
                        float3 noise = RandomDrop(i);
                        float x = (i - .8 + noise.x * .64) / 8;
                        float speed = lerp(.20, .58, noise.z);
                        float y = .18 + .73 * noise.y - speed * age * (.48 + age);
                        float radius = lerp(.004, .011, noise.x);
                        float stretch = lerp(1.05, 2.35, saturate(age * 1.85 + noise.z * .37));
                        float2 p = (uv - float2(x + .012 * age * sin(i * 6.1), y)) *
                            float2(aspect, rcp(stretch)) / radius;
                        float distanceToCenter = length(p);
                        float fade = smoothstep(0, .04, age) * (1 - smoothstep(.5 + .13 * noise.y, .98, age));
                        float lens = 1 - smoothstep(.50, 1, distanceToCenter);
                        offset += p * float2(rcp(aspect), 1) * lens * fade * .012;
                        float edge = smoothstep(.57, .81, distanceToCenter) * (1 - smoothstep(.78, 1.03, distanceToCenter));
                        rim += edge * fade * (.095 * saturate(p.y - .30 * p.x) - .050 * saturate(-p.y));
                    }
                }

                half3 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + offset).rgb;
                if (_WaterLensState.x > .002)
                    scene = lerp(scene, Underwater(uv, scene), _WaterLensState.x);
                return half4(scene + rim, 1);
            }
            ENDHLSL
        }
    }
}
