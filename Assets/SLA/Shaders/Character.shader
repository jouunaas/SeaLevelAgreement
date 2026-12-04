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
    // (2026-12-03, the premium pass; every new term has its own strength and 0 is the look before it)
    //   - vertex colour g: the lash line on the upper lids' edge, b: the cheeks, a: 1 - the lips' inside (forge masks)
    //   - the eyes (_EyePart): the iris's fibres, rings and lower glow, warm corners on the white, the lids' contact shadow
    //     from their live edges, and two soft catchlights placed from the viewer. The eyes' centres, gaze and lid edges
    //     come per founder each frame (FounderActor.PushLook, property block); without them the eyes keep the old look
    //   - cloth (_Weave): a knit or weave relief and yarn colour from the box UVs (no tangents: a surface-gradient bump),
    //     faded out before its cells get smaller than a pixel; plastics: a clear coat lobe (_Coat)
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
        _Lash("Lash line (vertex 1 - g)", Range(0, 1)) = 0
        _Blush("Cheek blush (vertex 1 - b)", Range(0, 1)) = 0
        _InnerLip("The lips' inside (vertex 1 - a)", Range(0, 1)) = 0
        _EyePart("Eye part (0 none, 1 white, 2 iris, 3 pupil)", Float) = 0
        _IrisDetail("Iris and eye-white detail", Range(0, 1)) = 0
        _LidShadow("The lids' contact shadow on the eye", Range(0, 1)) = 0
        _Catch("Catchlights", Range(0, 2)) = 0
        _Weave("Cloth relief", Range(0, 1)) = 0
        _WeaveKind("Weave (0 pique, 1 plain, 2 rib)", Float) = 0
        _WeaveCells("Weave cells a metre", Float) = 400
        _UVMetre("Box UV units a metre", Float) = 4
        _Heather("Yarn colour variation", Range(0, 1)) = 0
        _Coat("Clear coat", Range(0, 1)) = 0
        [HideInInspector] _EyeRc("Right eye centre, radius", Vector) = (0, 0, 0, 0)
        [HideInInspector] _EyeLc("Left eye centre, radius", Vector) = (0, 0, 0, 0)
        [HideInInspector] _GazeR("Right gaze, upper lid edge", Vector) = (0, 0, 1, 0)
        [HideInInspector] _GazeL("Left gaze, upper lid edge", Vector) = (0, 0, 1, 0)
        [HideInInspector] _HeadUpV("Head up, right lower lid edge", Vector) = (0, 1, 0, 0)
        [HideInInspector] _HeadFwV("Head forward, left lower lid edge", Vector) = (0, 0, 1, 0)
        [HideInInspector] _HeadOcc("Head occluder (world xyz, radius)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MouthC("Mouth (world xyz, radius): its back faces lip red", Vector) = (0, 0, 0, 0)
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
        float _Lash, _Blush, _InnerLip, _EyePart, _IrisDetail, _LidShadow, _Catch, _Weave, _WeaveKind, _WeaveCells, _UVMetre, _Heather, _Coat;
        float4 _EyeRc, _EyeLc, _GazeR, _GazeL, _HeadUpV, _HeadFwV, _MouthC;
        CBUFFER_END
        float _SLA_ShadowDither;
        TEXTURE2D(_PaintMap); SAMPLER(sampler_PaintMap);
        struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 color:COLOR; float2 uv0:TEXCOORD0; float2 uv1:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings
        {
            float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; float4 color:TEXCOORD2; half fog:TEXCOORD3; float2 uv1:TEXCOORD4; float2 uv0:TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings Vert(Attributes i)
        {
            Varyings o; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionWS = TransformObjectToWorld(i.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(i.normalOS);
            o.color = i.color; o.uv1 = i.uv1; o.uv0 = i.uv0;
            o.fog = ComputeFogFactor(o.positionCS.z);
            return o;
        }
        float Hash1(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

        // (2026-12-03) a knit or weave's height (0..1) at q (cells), and a value per stitch for the yarn's colour
        float WeaveHeight(float2 q, float kind, out float yarn)
        {
            if (kind < 0.5)
            {   // pique: little raised cells in offset rows
                float row = floor(q.y); q.x += 0.5 * fmod(abs(row), 2.0);
                float2 id = floor(q); float2 f = frac(q) - 0.5;
                yarn = Hash1(id);
                return 1 - smoothstep(0.12, 0.5, length(f * float2(1.0, 1.25)));
            }
            if (kind < 1.5)
            {   // plain weave: threads over and under
                float2 id = floor(q * 2); yarn = Hash1(id);
                float2 a = abs(frac(q) - 0.5) * 2;
                return 0.5 + 0.5 * (fmod(id.x + id.y, 2) < 0.5 ? (1 - a.x) : (1 - a.y)) * (1 - 0.6 * a.x * a.y);
            }
            {   // rib knit: ribs along v, a V of stitches on each
                float2 id = floor(float2(q.x, q.y * 2)); yarn = Hash1(id);
                float rib = pow(abs(sin(PI * q.x)), 0.6);
                float vee = sin(2 * PI * (q.y * 2 + abs(frac(q.x) - 0.5) * 1.2));
                return saturate(rib * (0.8 + 0.2 * vee));
            }
        }

        // (2026-12-03) the iris's fibres: thin spokes that wander a little outwards, about zero on average. az 0..1 round
        // the gaze, rr 0 at the pupil's edge, 1 at the iris's
        float IrisFibres(float az, float rr)
        {
            float s1 = az * 61.0 + sin(rr * 9.0 + az * 2 * PI * 7) * 0.12;
            float h1 = Hash1(float2(fmod(floor(s1), 61.0), 3.1));
            float l1 = abs(frac(s1) - 0.5) * 2;
            float s2 = az * 113.0 + sin(rr * 13.0 + az * 2 * PI * 11) * 0.18;
            float h2 = Hash1(float2(fmod(floor(s2), 113.0), 7.7));
            float l2 = abs(frac(s2) - 0.5) * 2;
            return (1 - smoothstep(0.0, 0.55, l1)) * (0.4 + h1) * 0.6 + (1 - smoothstep(0.0, 0.5, l2)) * h2 * 0.4 - 0.3;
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

                // ---- (2026-12-03) the lash line and the cheeks, from the skin's own colour (it is tinted per player): the
                // line as deep as the brows (FounderActor.BrowTint), the cheeks a little warmer and rosier
                float lum0 = dot(alb, float3(0.2126, 0.7152, 0.0722));
                // (the masks are stored inverted: white, as a mesh without them reads, means none)
                if (_Lash > 0) alb = lerp(alb, saturate(lerp(lum0.xxx, alb, 1.8)) * 0.12, saturate(1 - i.color.g) * _Lash);
                if (_Blush > 0) alb = lerp(alb, float3(1.0, 0.42, 0.42) * (lum0 * 1.05 + 0.03), saturate(1 - i.color.b) * _Blush);
                if (_InnerLip > 0)
                {
                    float inner = saturate(1 - i.color.a);
                    // the skin's back faces by the mouth are seen only through it: the lips' far side (FounderActor._MouthC)
                    if (!front && _MouthC.w > 0) inner = max(inner, 1 - smoothstep(0.7 * _MouthC.w, _MouthC.w, length(P - _MouthC.xyz)));
                    alb = lerp(alb, float3(0.30, 0.055, 0.06), inner * _InnerLip);   // (as FND_Mouth at the lips)
                }

                // ---- (2026-12-03) cloth: the knit's relief and the yarn's colour, gone before a cell is a pixel
                if (_Weave > 0)
                {
                    float2 q = i.uv0 / max(_UVMetre, 1e-3) * _WeaveCells;
                    float2 fq = fwidth(q);
                    float fade = 1 - smoothstep(0.2, 0.5, max(fq.x, fq.y));
                    float yarn;
                    float h = WeaveHeight(q, _WeaveKind, yarn) * (0.35 / max(_WeaveCells, 1)) * _Weave * fade;   // metres
                    float3 dpdx = ddx(P), dpdy = ddy(P);
                    float hx = ddx(h), hy = ddy(h);
                    float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                    float det = dot(dpdx, r1);
                    float3 grad = (det < 0 ? -1 : 1) * (hx * r1 + hy * r2);
                    float3 nb = abs(det) * n - grad;
                    if (dot(nb, nb) > 1e-20) n = normalize(nb);
                    alb *= 1 + (yarn - 0.5) * 0.16 * _Heather * fade;
                }

                // ---- (2026-12-03) the eyes: which eye (by distance to each ball's surface: they differ in size and
                // overlap), the lids' contact shadow from their live edges, the iris's detail, the white's warm corners
                float eyeOcc = 1;
                if (_EyePart > 0.5 && _EyeRc.w > 0)
                {
                    float dR = abs(length(P - _EyeRc.xyz) - _EyeRc.w), dL = abs(length(P - _EyeLc.xyz) - _EyeLc.w);
                    bool rgt = dR <= dL;
                    float3 C = rgt ? _EyeRc.xyz : _EyeLc.xyz;
                    float4 G = rgt ? _GazeR : _GazeL;
                    float loE = rgt ? _HeadUpV.w : _HeadFwV.w;
                    float3 U = _HeadUpV.xyz, F = _HeadFwV.xyz;
                    float3 p = normalize(P - C);
                    float th = degrees(atan2(dot(p, U), dot(p, F)));             // elevation about the lids' axis
                    float sUp = smoothstep(G.w - 18, G.w, th), sLo = smoothstep(loE + 10, loE, th);
                    eyeOcc = 1 - _LidShadow * (0.6 * sUp * sUp + 0.3 * sLo * sLo);
                    float3 g = normalize(G.xyz);
                    float cg = dot(p, g);
                    float ang = degrees(acos(clamp(cg, -1, 1)));                 // from the gaze: pupil 15, iris 37
                    if (_EyePart > 1.5 && _EyePart < 2.5)
                    {
                        float rr = saturate((ang - 15) / 22);
                        float3 x = normalize(U - g * dot(U, g)), y = cross(g, x);
                        float az = atan2(dot(p, y), dot(p, x)) / (2 * PI) + 0.5;
                        float fibre = IrisFibres(az, rr) * (1 - smoothstep(0.7, 1.6, fwidth(ang)));
                        float3 qd = p - g * cg;
                        float lower = saturate(-dot(qd, U) / max(length(qd), 1e-4));
                        float glow = lower * smoothstep(0.05, 0.6, rr) * (1 - smoothstep(0.8, 1.0, rr));
                        float collar = exp(-pow((rr - 0.2) / 0.08, 2));
                        float limbal = smoothstep(0.7, 1.0, rr);
                        float3 richI = saturate(lerp(dot(alb, float3(0.2126, 0.7152, 0.0722)).xxx, alb, 1.5));
                        float3 iris = lerp(alb, richI, glow) * (1 + 0.7 * glow) * (1 + 0.3 * collar) * (1 - 0.62 * limbal) * (1 + 0.3 * fibre);
                        alb = lerp(alb, iris, _IrisDetail);
                    }
                    else if (_EyePart < 1.5)
                    {
                        float side = abs(dot(p, normalize(cross(U, F))));
                        alb = lerp(alb, alb * float3(1.0, 0.86, 0.84), _IrisDetail * 0.45 * smoothstep(0.45, 0.95, side));
                    }
                }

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
                ao *= contact * eyeOcc;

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
                direct *= eyeOcc; spec *= eyeOcc;
                if (_Coat > 0)
                {   // (2026-12-03) a clear coat on the plastics: a small sharp highlight over the broad one
                    float c2 = 0.0144;   // (roughness 0.12)^2
                    float dc = nh * nh * (c2 * c2 - 1) + 1;
                    spec += sun.color * 0.04 * (c2 * c2 / (PI * dc * dc + 1e-5)) * saturate(ndr) * sun.shadowAttenuation * 0.25 * _Coat;
                }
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
                // ---- (2026-12-03) the eyes' catchlights: two soft windows placed from the viewer (up-left large, down-right
                // small), as bright as the sky and the sun make them (no glow in the dark); the lids shade them too
                if (_Catch > 0 && _EyePart > 0.5)
                {
                    float3 camR = UNITY_MATRIX_V[0].xyz, camU = UNITY_MATRIX_V[1].xyz;
                    float3 L1 = normalize(v * 0.8 + camU * 0.5 - camR * 0.32), L2 = normalize(v * 0.9 - camU * 0.35 + camR * 0.38);
                    float k1 = smoothstep(0.9962, 0.9982, saturate(dot(n, normalize(L1 + v))));
                    float k2 = smoothstep(0.9985, 0.9994, saturate(dot(n, normalize(L2 + v)))) * 0.45;
                    float3 skyC = max(SampleSH(float3(0, 1, 0)), unity_AmbientSky.rgb);
                    col += (skyC * 1.5 + sun.color * 0.3) * (k1 + k2) * _Catch * eyeOcc * eyeOcc;
                }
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
