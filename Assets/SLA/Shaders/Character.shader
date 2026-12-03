Shader "SLA/Character"
{
    // (2026-12-03) The founder's materials (FND_*). SLA/Stylized's light, made for a character:
    //   - a soft terminator: light that carries a little past it, in the surface's own colour, richer (cheap skin scatter)
    //   - the shade keeps its colour: the ambient side is a little more saturated, not greyed
    //   - a rim from the sky and the sun (scaled by the scene's light, so it fades indoors), front faces only
    //   - the head's contact shadow on the collar, shoulders and chest: an analytic sphere occluder (_HeadOcc, world space,
    //     set per founder by FounderActor through property blocks; w = 0: none)
    //   - grime only in the baked creases: no world-space mottling (it would slide over a walking character), no
    //     waterline marks (people are never marked by the start waterline), no interaction highlight
    // Colours come per player (property blocks on _BaseColor), so every tint here is derived from the albedo and the
    // scene's light, never a fixed colour. Property names shared with SLA/Stylized are kept (_BaseColor, _Smoothness,
    // _Metallic, _Grime, _AO, _Wrap, _Sheen, _PaintMap, _Paint, _Cull): the code that sets them works on both.
    // Vertex colour r = baked AO (Tools/CharacterForge: ray-cast, smoothed). The values per material: FounderLook.cs.
    Properties
    {
        _BaseColor("Colour", Color) = (1, 1, 1, 1)
        _Metallic("Metallic", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0.3
        _EmissionColor("Emission (HDR)", Color) = (0, 0, 0, 1)
        _AO("Baked AO strength", Range(0, 1)) = 0.7
        _Grime("Grime in the creases", Range(0, 1)) = 0
        _Wrap("Light wrap", Range(0, 1)) = 0.4
        _Scatter("Scatter past the terminator", Range(0, 1)) = 0.3
        _ShadeSat("Colour kept in the shade", Range(0, 1)) = 0.3
        _Sheen("Soft sheen (cloth)", Range(0, 1)) = 0.2
        _Rim("Sky rim", Range(0, 2)) = 0.4
        _RimPower("Rim width (higher: thinner)", Range(1, 6)) = 3
        _ChinShadow("Head contact shadow", Range(0, 1)) = 0.6
        [HideInInspector] _HeadOcc("Head occluder (world xyz, radius)", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _PaintMap("Paint (UV2: rgb colour, a coverage; the Creator's Paint tab)", 2D) = "white" {}
        _Paint("Paint amount (0: none)", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor, _EmissionColor, _HeadOcc;
        float _Metallic, _Smoothness, _AO, _Grime, _Wrap, _Scatter, _ShadeSat, _Sheen, _Rim, _RimPower, _ChinShadow, _Paint, _Cull;
        CBUFFER_END
        float _SLA_ShadowDither;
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
                float3 alb = _BaseColor.rgb;
                if (_Paint > 0) { half4 pm = SAMPLE_TEXTURE2D(_PaintMap, sampler_PaintMap, i.uv1); alb = lerp(alb, saturate(pm.rgb / max(pm.a, 0.004)), pm.a * _Paint); }   // the Creator's paint layer (see SLA/Stylized)
                float smooth = _Smoothness, metal = _Metallic;
                float aoIn = i.color.r;
                float ao = lerp(1, aoIn, _AO);

                // ---- grime: only where the bake found a crease (anchored to the body, unlike world-space mottling)
                alb = lerp(alb, alb * float3(0.62, 0.56, 0.50), saturate((1 - aoIn) * 1.6) * _Grime * 0.8);

                // ---- the head's contact shadow: how much of this point's sky the head sphere covers (cosine-weighted,
                // I. Quilez's sphere occlusion). On the head itself the normal faces away from the centre: none.
                float occ = 0;
                if (_HeadOcc.w > 0)
                {
                    float3 di = _HeadOcc.xyz - P; float l = max(length(di), 1e-4);
                    float h = max(l / _HeadOcc.w, 1.0);
                    occ = saturate(dot(n, di / l)) / (h * h);
                }
                float contact = 1 - occ * _ChinShadow;
                ao *= contact;

                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ss = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                ao *= lerp(1, ss.indirectAmbientOcclusion, 0.5);   // (half: on a lumpy face the screen-space term reads as dirt)
                #endif

                // ---- colours derived from the albedo (it is tinted per player): the same hue, richer
                float lum = dot(alb, float3(0.2126, 0.7152, 0.0722));
                float3 rich = saturate(lerp(lum.xxx, alb, 1.6));                       // more saturated
                float3 hue = rich / max(max(rich.r, max(rich.g, rich.b)), 0.05);       // its hue at full value
                float3 diffK = 1 - metal * 0.85;
                float3 diffC = alb * diffK;
                float3 specC = lerp(float3(0.04, 0.04, 0.04), alb, metal);

                // ---- light: wrapped sun with shadows, SH + trilight ambient
                float3 tri = n.y > 0 ? lerp(unity_AmbientEquator.rgb, unity_AmbientSky.rgb, n.y) : lerp(unity_AmbientEquator.rgb, unity_AmbientGround.rgb, -n.y);
                float3 amb = max(SampleSH(n), tri) * ao;
                // half the sky's hue: under a blue sky a warm skin in shade turns grey-green otherwise (seen under the lip)
                amb = lerp(dot(amb, float3(0.2126, 0.7152, 0.0722)).xxx, amb, 0.5);
                // the sun's shadow is read a little way toward the light, further at the terminator: the shadow map's
                // texels (2 cm near, 8 cm far) are coarser than the body's lumps, and read at the surface they shadow the
                // skin with its own facets (bands on the chin, the dither's hatch all over the face) and black out the
                // wrap. Shadows from anything a hand's width away or more (a cap's brim, the head on the chest, the
                // world) stay; the nearest contact is the head sphere's and the bake's.
                float3 sunDir = normalize(_MainLightPosition.xyz);
                float ndr = dot(n, sunDir);
                float tz = 1 - saturate(ndr * 2.5);
                Light sun = GetMainLight(TransformWorldToShadowCoord(P + n * 0.02 + sunDir * (0.05 + 0.12 * tz)));
                float ndl = saturate((ndr + _Wrap) / (1 + _Wrap));
                float w2 = _Wrap + 0.45 * _Scatter;
                float wide = saturate((ndr + w2) / (1 + w2));
                float shadow = lerp(0.12, 1, sun.shadowAttenuation);
                float2 pixel = floor(i.positionCS.xy);
                float pattern = frac(52.9829189 * frac(dot(pixel, float2(.06711056, .00583715)))) - .5;
                float penumbra = sun.shadowAttenuation * (1 - sun.shadowAttenuation) * 4;
                shadow = saturate(shadow + pattern * penumbra * _SLA_ShadowDither);
                // light past the terminator comes back out tinted by the surface (a touch warm): the scatter band
                float3 scat = (wide - ndl) * _Scatter * lerp(hue, float3(1.0, 0.72, 0.6), 0.22) * 1.15;
                float3 direct = sun.color * shadow * (ndl + scat);
                float lit = ndl * shadow;
                float rough = max(0.04, 1 - smooth), r2 = rough * rough;
                float3 h3 = normalize(sun.direction + v);
                float nh = saturate(dot(n, h3));
                float d = nh * nh * (r2 * r2 - 1) + 1;
                float ggx = r2 * r2 / (PI * d * d + 1e-5);
                float3 spec = sun.color * specC * ggx * saturate(ndr) * sun.shadowAttenuation * 0.25;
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
                direct *= lerp(1, ao, 0.35);   // (less than a prop: baked shade in full sun reads as dirt on skin)
                // the shade keeps its colour: the ambient term reads a richer albedo where the sun does not reach
                float3 shadeC = lerp(alb, rich, _ShadeSat * (1 - lit)) * diffK;

                float nv = saturate(dot(n, v));
                float fres = pow(1 - nv, 4);
                float3 env = GlossyEnvironmentReflection(reflect(-v, n), rough, ao) * lerp(specC, 1, fres * smooth);
                float sheen = (1 - nv); sheen = sheen * sheen * sheen * _Sheen;
                float3 col = shadeC * amb + diffC * direct + diffC * sheen * (amb + direct * 0.5) + spec + env * lerp(0.12 + 0.5 * smooth, 1, metal);
                // ---- the rim: sky from above and the sides, sun from behind; front faces only (the materials are two-sided:
                // a mouth's inside or a collar's underside must not glow)
                float rimF = pow(1 - nv, _RimPower) * saturate(n.y * 0.55 + 0.6) * (front ? 1 : 0);
                float3 rimL = max(unity_AmbientSky.rgb, SampleSH(float3(0, 1, 0))) * 1.4 + sun.color * sun.shadowAttenuation * saturate(0.35 - ndr * 0.65) * 0.9;
                col += lerp(alb, float3(1, 1, 1), 0.3) * rimL * rimF * _Rim * ao;
                col += _EmissionColor.rgb;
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
