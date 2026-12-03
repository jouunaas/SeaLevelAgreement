Shader "SLA/Stylized"
{
    // Every forged prop, the harbour ground and the greybox. Adapted 2026-12-02 from MokkiWeekend Shaders/Stylized.shader
    // (wrapped diffuse, rim sheen, soft gloss, vertex AO, fog) with MoneyBin Shaders/Prop.shader's own shadow / depth /
    // depth-normal passes (no UsePass on URP Lit, whose material buffer differs).
    // Vertex colour rgb = ray-cast AO from Tools/PropForge (white without one). No textures: colour per material slot,
    // procedural grime in world space, and the drained harbour's marks, from globals the game sets each frame:
    //   _SLA_SeaLevel   current mean water level: a wet, darker, glossier band just above it (water just left)
    //   _SLA_StartLevel the level when the contract began: below it everything is silted and algae-tinted, with a pale
    //                   salt line at the old waterline (the "look back up at the original waterline" read)
    Properties
    {
        _BaseColor("Colour", Color) = (1, 1, 1, 1)
        _Metallic("Metallic", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0.3
        _EmissionColor("Emission (HDR)", Color) = (0, 0, 0, 1)
        _AO("Baked AO strength", Range(0, 1)) = 1
        _Grime("Grime amount", Range(0, 1)) = 0.5
        _Wrap("Light wrap", Range(0, 1)) = 0.35
        _Sheen("Rim sheen", Range(0, 1)) = 0.25
        _Marks("Waterline marks (0 = never wet: interior, held items)", Range(0, 1)) = 1
        _Highlight("Interaction highlight", Range(0, 1)) = 0
        _VertexTint("Vertex colour is tint (rgb) + AO (a), for ground and greybox", Range(0, 1)) = 0
        [NoScaleOffset] _PaintMap("Paint (UV2: rgb colour, a coverage; the Creator's Paint tab)", 2D) = "white" {}
        _Paint("Paint amount (0: none)", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor, _EmissionColor; float _Metallic, _Smoothness, _AO, _Grime, _Wrap, _Sheen, _Marks, _Highlight, _Cull, _VertexTint, _Paint;
        CBUFFER_END
        float _SLA_SeaLevel, _SLA_StartLevel, _SLA_ShadowDither;
        TEXTURE2D(_PaintMap); SAMPLER(sampler_PaintMap);
        struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 color:COLOR; float2 uv1:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings
        {
            float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float4 color:TEXCOORD2; half fog:TEXCOORD3; float2 uv1:TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings Vert(Attributes i)
        {
            Varyings o; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            o.color = i.color; o.uv1 = i.uv1;
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }
        // value noise + fbm (hash: Dave Hoskins, "Hash without Sine")
        float SlaHash(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
        float SlaNoise(float3 p)
        {
            float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(SlaHash(i), SlaHash(i + float3(1, 0, 0)), f.x), lerp(SlaHash(i + float3(0, 1, 0)), SlaHash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(SlaHash(i + float3(0, 0, 1)), SlaHash(i + float3(1, 0, 1)), f.x), lerp(SlaHash(i + float3(0, 1, 1)), SlaHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        float SlaFbm(float3 p) { return SlaNoise(p) * 0.55 + SlaNoise(p * 2.03 + 7.1) * 0.3 + SlaNoise(p * 4.11 + 3.7) * 0.15; }
        ENDHLSL
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 n = normalize(i.normalWS); if (!front) n = -n;
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 P = i.positionWS;
                float3 alb = _BaseColor.rgb * lerp(float3(1, 1, 1), i.color.rgb, _VertexTint);
                if (_Paint > 0) { half4 pm = SAMPLE_TEXTURE2D(_PaintMap, sampler_PaintMap, i.uv1); alb = lerp(alb, saturate(pm.rgb / max(pm.a, 0.004)), pm.a * _Paint); }   // the Creator's paint layer (unpainted texels are 0,0,0,0: dividing by the filtered alpha keeps a stroke's edge its own colour, not darkened)
                float smooth = _Smoothness, metal = _Metallic;
                float aoIn = lerp(i.color.r, i.color.a, _VertexTint);
                float ao = lerp(1, aoIn, _AO);

                // ---- grime: broad mottling, darker in the AO creases, a little dust on the tops
                float g = SlaFbm(P * 1.7);
                float crease = 1 - aoIn;
                alb *= lerp(1, lerp(0.86, 1.06, g), _Grime);
                alb = lerp(alb, alb * float3(0.62, 0.56, 0.50), saturate(crease * 1.6) * _Grime * 0.8);
                alb = lerp(alb, float3(0.70, 0.67, 0.60), saturate(n.y) * smoothstep(0.55, 0.8, g) * _Grime * 0.18);
                smooth *= lerp(1, 0.75 + 0.35 * g, _Grime);

                // ---- the drained harbour's marks (Docs/ART_UI_TOOLING.md "Water marks")
                float above = P.y - _SLA_SeaLevel;                 // metres above the water now
                float below = _Marks * smoothstep(0.02, -0.06, P.y - _SLA_StartLevel);   // was under water at the start
                float exposed = below * step(0, above);            // ...and is in the air now
                float n2 = SlaNoise(P * float3(3.1, 9.0, 3.1));
                // silt and algae: greener and darker the deeper it was, mottled
                float depthWas = saturate((_SLA_StartLevel - P.y) / 3.0);
                float3 silt = lerp(float3(0.46, 0.47, 0.36), float3(0.30, 0.34, 0.26), depthWas) * lerp(0.8, 1.1, n2);
                alb = lerp(alb, alb * silt * 1.6, exposed * lerp(0.35, 0.7, depthWas));
                // wet band: just left by the water, darker and glossy, drying upward with a ragged edge
                // (only where the water has actually left: the float's deck sits 0.45 m above the start level and stays dry)
                float wet = below * (1 - smoothstep(0.05, 0.55 + n2 * 0.25, above)) * step(-0.02, above);
                alb *= lerp(1, 0.62, wet);
                smooth = lerp(smooth, 0.86, wet);
                // the salt line: a thin pale band at the starting waterline (only once the water has gone below it)
                float line_ = _Marks * (1 - smoothstep(0.0, 0.035 + n2 * 0.02, abs(P.y - _SLA_StartLevel - 0.02))) * step(0.15, _SLA_StartLevel - _SLA_SeaLevel);
                alb = lerp(alb, float3(0.88, 0.86, 0.78), line_ * 0.75);

                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ss = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                ao *= lerp(1, ss.indirectAmbientOcclusion, 0.85);
                #endif

                // ---- light: wrapped sun with shadows, SH + trilight ambient, glossy environment for smooth/metal
                float3 diffC = alb * (1 - metal * 0.85);
                float3 specC = lerp(float3(0.04, 0.04, 0.04), alb, metal);
                float3 tri = n.y > 0 ? lerp(unity_AmbientEquator.rgb, unity_AmbientSky.rgb, n.y) : lerp(unity_AmbientEquator.rgb, unity_AmbientGround.rgb, -n.y);
                float3 amb = max(SampleSH(n), tri) * ao;
                Light sun = GetMainLight(TransformWorldToShadowCoord(P));
                float ndl = saturate((dot(n, sun.direction) + _Wrap) / (1 + _Wrap));
                float shadow = lerp(0.12, 1, sun.shadowAttenuation);
                float2 pixel = floor(i.positionCS.xy);
                float pattern = frac(52.9829189 * frac(dot(pixel, float2(.06711056, .00583715)))) - .5;
                float penumbra = sun.shadowAttenuation * (1 - sun.shadowAttenuation) * 4;
                shadow = saturate(shadow + pattern * penumbra * _SLA_ShadowDither);
                float3 direct = sun.color * ndl * shadow;
                float rough = max(0.04, 1 - smooth), r2 = rough * rough;
                float3 h = normalize(sun.direction + v);
                float nh = saturate(dot(n, h));
                float d = nh * nh * (r2 * r2 - 1) + 1;
                float ggx = r2 * r2 / (PI * d * d + 1e-5);
                float3 spec = sun.color * specC * ggx * saturate(dot(n, sun.direction)) * sun.shadowAttenuation * 0.25;
                uint count = GetAdditionalLightsCount();
                for (uint lightIndex = 0; lightIndex < count; lightIndex++)   // forward path (the URP asset is not Forward+)
                {
                    Light l = GetAdditionalLight(lightIndex, P, half4(1, 1, 1, 1));
                    float dl = saturate((dot(n, l.direction) + _Wrap) / (1 + _Wrap));
                    float att = l.distanceAttenuation * lerp(0.25, 1, l.shadowAttenuation);
                    direct += l.color * dl * att;
                    float3 hl = normalize(l.direction + v); float nl = saturate(dot(n, hl)); float dd = nl * nl * (r2 * r2 - 1) + 1;
                    spec += l.color * specC * (r2 * r2 / (PI * dd * dd + 1e-5)) * att * 0.25;
                }
                direct *= lerp(1, ao, 0.6);
                float nv = saturate(dot(n, v));
                float fres = pow(1 - nv, 4);
                float3 env = GlossyEnvironmentReflection(reflect(-v, n), rough, ao) * lerp(specC, 1, fres * smooth);
                float rim = (1 - nv); rim = rim * rim * rim * _Sheen;
                float3 col = diffC * (amb + direct) + diffC * rim * (amb + direct * 0.5) + spec + env * lerp(0.35, 1, metal);
                col += _EmissionColor.rgb;
                // interaction highlight: a warm lift and a rim that pulses (the game sets _Highlight on the looked-at item)
                float pulse = 0.65 + 0.35 * sin(_Time.y * 6.0);
                col += _Highlight * (alb * 0.18 + float3(1.0, 0.62, 0.25) * pow(1 - nv, 2.5) * 0.7 * pulse);
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection; float3 _LightPosition;
            Varyings ShadowVert(Attributes i)
            {
                Varyings o = Vert(i);
                float3 dir = _LightDirection;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                dir = normalize(_LightPosition - o.positionWS);
                #endif
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, dir));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE * o.positionCS.w);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE * o.positionCS.w);
                #endif
                return o;
            }
            half4 ShadowFrag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" }
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            half4 DepthFrag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags { "LightMode"="DepthNormals" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            half4 DepthNormalsFrag(Varyings i, bool front : SV_IsFrontFace) : SV_Target { float3 n = NormalizeNormalPerPixel(i.normalWS); return half4(front ? n : -n, 0); }
            ENDHLSL
        }
    }
}
