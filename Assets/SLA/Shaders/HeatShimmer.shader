Shader "SLA/HeatShimmer"
{
    Properties { _Strength ("Strength", Range(0, 1)) = 0 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" }
        Pass
        {
            Name "Heat shimmer"
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float distance : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float3 toCamera = GetCameraPositionWS() - origin;
                float3 right = SafeNormalize(float3(toCamera.z, 0, -toCamera.x));
                float width = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                float height = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                float3 position = origin + right * input.positionOS.x * width + float3(0, input.positionOS.y * height, 0);
                output.positionCS = TransformWorldToHClip(position);
                output.uv = input.uv;
                output.distance = length(toCamera);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float edge = saturate(1 - abs(uv.x * 2 - 1));
                float envelope = edge * edge * smoothstep(0, .14, uv.y) * (1 - smoothstep(.45, 1, uv.y));
                float amount = _Strength * envelope * smoothstep(.65, 1.25, input.distance) * (1 - smoothstep(16, 40, input.distance));
                float rise = uv.y * 31 - _Time.y * 5.6;
                float2 ripple = float2(sin(rise + sin(uv.x * 19 + _Time.y * 1.8)) + .45 * sin(rise * 1.7 - uv.x * 28),
                    .62 * cos(rise * .71 + uv.x * 20));
                float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 offset = ripple * (5.5 * amount) / _ScaledScreenParams.xy;
                return half4(SampleSceneColor(saturate(screen + offset)), amount);
            }
            ENDHLSL
        }
    }
}
