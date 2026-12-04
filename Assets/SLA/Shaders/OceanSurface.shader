// Ocean surface for SLA.Water.Ocean. Ported unchanged from Thalassophobia Assets/Thal/Shaders/OceanSurface.shader (2026-12-02) except this name.
// Shape: GPU FFT ocean (Thal.Water.OceanSimulation, three cascades) displaced on a camera-centred LOD grid; Gerstner
// waves as the fallback. Shading, seen from above (underwater the fog pass draws the surface and this one discards):
//   normals + roughness   filtered FFT slopes; sub-pixel slope variance from the variance mips becomes GGX roughness
//   reflection            screen-space reflection of the world above the water, the sky probe where it misses
//   sun                   GGX through the sun disc, shadowed by the boat (receives main-light shadows)
//   body                  refraction of what is below with absorption, caustics on the seabed, upwelling blue,
//                         and turquoise light through the thin, high parts of waves facing the sun
//   foam                  FFT turbulence (persists, decays into trails) shaped by a bubbly procedural pattern,
//                         plus contact foam where geometry pierces the surface
Shader "SLA/OceanSurface"
{
    Properties
    {
        _ShallowColor ("Light through waves", Color) = (0.03, 0.62, 0.56, 1)
        _DeepColor ("Deep upwelling", Color) = (0.004, 0.075, 0.15, 1)
        _Clarity ("Clarity distance (m)", Float) = 9
        _RefractionStrength ("Refraction strength", Float) = 0.05
        _DetailStrength ("Detail normal strength (Gerstner fallback)", Float) = 0.35
        _Smoothness ("Smoothness", Range(0, 1)) = 0.96
        _SunSpecular ("Sun specular", Float) = 1
        _FoamColor ("Foam", Color) = (0.92, 0.97, 0.97, 1)
        _FoamBias ("Foam threshold (Jacobian)", Range(0, 1.5)) = 0.82
        _FoamAmount ("Foam amount", Range(0, 4)) = 1.6
        _SSS ("Subsurface strength", Range(0, 4)) = 1.4
        _SSR ("Screen-space reflection", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
        Pass
        {
            Name "Ocean"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off ZWrite On ZTest LEqual Blend Off   // depth-sorted against itself: a crest hides the water behind it
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "ThalWater.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor, _DeepColor, _FoamColor;
                float4 _SLASwell, _SLACrossSwell, _SLASeaMist, _SLAHull, _SLAWings;
                float4x4 _SLAHullToLocal;
                float _Clarity, _RefractionStrength, _DetailStrength, _Smoothness, _SunSpecular, _FoamBias, _FoamAmount, _SSS, _SSR;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 stitch : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;    // Gerstner fallback only
                float4 screenPos : TEXCOORD2;
                float4 rest : TEXCOORD3;        // xy rest position, z height above sea level, w foam turbulence
            };

            // Height and its two spatial derivatives for the long waves felt by the raft.
            float3 Swell(float4 wave, float2 xz)
            {
                float sn, cs;
                sincos(dot(wave.xy, xz) - wave.z * _ThalOceanTime, sn, cs);
                return wave.w * float3(sn, cs * wave.xy);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                float dist = length(world.xz - _WorldSpaceCameraPos.xz);
                float fade = saturate(1 - (dist - 900) / 1800);        // swells flatten toward the horizon
                float3 d; float3 n = float3(0, 1, 0); float turb = 1;
                if (_ThalOceanFFT > 0.5)
                {
                    // Vertex spacing of the LOD ring (0.5 m out to 48 m, doubling per ring) picks the cascade mip.
                    float cell = max(0.5, dist / 96.0);
                    float4 s = any(v.stitch != 0)   // T-junction vertex: sit on the coarse neighbour edge (Ocean.AddRing)
                        ? 0.5 * (ThalOceanDisplacementLod(world.xz + v.stitch, cell) + ThalOceanDisplacementLod(world.xz - v.stitch, cell))
                        : ThalOceanDisplacementLod(world.xz, cell);
                    d = s.xyz; turb = s.w;
                    // Coarse distant vertices cannot follow choppy crests: ease the horizontal push so crests do not fold
                    // into saw teeth (the per-pixel normals keep the sharp look).
                    d.xz *= lerp(1.0, 0.35, saturate((dist - 60.0) / 320.0));
                }
                else if (any(v.stitch != 0))
                {
                    float3 na, nb;
                    d = 0.5 * (ThalGerstner(world.xz + v.stitch, _ThalOceanTime, na) + ThalGerstner(world.xz - v.stitch, _ThalOceanTime, nb));
                    n = normalize(na + nb);
                }
                else d = ThalGerstner(world.xz, _ThalOceanTime, n);
                d.y += ThalDisturbHeight(world.xz);   // creatures, the boat and divers breaking the surface
                float2 displaced = world.xz + d.xz * fade;
                d.y += Swell(_SLASwell, displaced).x + Swell(_SLACrossSwell, displaced).x;
                o.rest = float4(world.xz, d.y, turb);
                world += d * fade;
                o.normalWS = normalize(lerp(float3(0, 1, 0), n, fade));
                o.positionWS = world;
                o.positionCS = TransformWorldToHClip(world);
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            float ThalGGX(float nh, float a2)
            {
                float d = nh * nh * (a2 - 1) + 1;
                return a2 / (PI * d * d);
            }

            float2 ToScreenUV(float3 p, out float eye)
            {
                float4 cs = TransformWorldToHClip(p);
                float4 sp = ComputeScreenPos(cs);
                eye = cs.w;
                return sp.xy / sp.w;
            }

            // March the reflected ray against the depth buffer (the water itself is not in it). Returns rgb + hit weight.
            float4 ScreenSpaceReflection(float3 p, float3 R, float jitter)
            {
                float t = 0.25 + jitter * 0.35, stepLen = 0.45;
                float prevT = 0;
                [loop] for (int i = 0; i < 28; i++)
                {
                    float3 q = p + R * t;
                    float rayEye;
                    float2 uv = ToScreenUV(q, rayEye);
                    if (any(uv < 0) || any(uv > 1) || rayEye <= 0) return 0;
                    float sceneEye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                    float diff = rayEye - sceneEye;
                    if (diff > 0 && diff < max(0.4, stepLen * 2.5))
                    {
                        // Binary refine between the last miss and this hit.
                        float a = prevT, b = t;
                        [unroll] for (int k = 0; k < 4; k++)
                        {
                            float m = 0.5 * (a + b);
                            float e; float2 u2 = ToScreenUV(p + R * m, e);
                            if (e - LinearEyeDepth(SampleSceneDepth(u2), _ZBufferParams) > 0) b = m; else a = m;
                        }
                        float e2; float2 uvh = ToScreenUV(p + R * b, e2);
                        // A reflected ray leaves the surface upward: anything it "hits" below the water is the seabed seen
                        // through the water in the depth buffer, not a reflection (pale saw-toothed streaks on wave backs).
                        float3 hitP = p + R * b;
                        if (hitP.y < _ThalSeaLevel - 0.2) return 0;
                        float2 edge = saturate(min(uvh, 1 - uvh) * 8);
                        float w = edge.x * edge.y * saturate(1 - t / 120);
                        w *= saturate(R.y * 6.0);   // grazing rays are unreliable: let the sky take over
                        return float4(SampleSceneColor(uvh), w);
                    }
                    prevT = t;
                    t += stepLen;
                    stepLen *= 1.22;
                }
                return 0;
            }

            float FoamPattern(float2 p, float t)
            {
                // Soft bubbly patches: three octaves of drifting value noise, sharpened by the coverage threshold.
                float n = ThalNoise3(float3(p * 0.55, t * 0.04)) * 0.5
                        + ThalNoise3(float3(p * 1.7 + 3.1, t * 0.07)) * 0.3
                        + ThalNoise3(float3(p * 5.3 - 1.7, t * 0.11)) * 0.2;
                return n;
            }

            float4 _ThalWaterRegion;   // xMin, zMin, xMax, zMax: water only inside (the lobby pool)

            half4 Frag(Varyings i) : SV_Target
            {
                if (any(i.positionWS.xz < _ThalWaterRegion.xy) || any(i.positionWS.xz > _ThalWaterRegion.zw)) discard;
                // No water inside the boat: waves and wakes must not wash over the deck or show through the cabin floor.
                float hullContact = 0;
                if (_SLAHull.w > 0.5)
                {
                    float3 hl = mul(_SLAHullToLocal, float4(i.positionWS, 1)).xyz;
                    float edge = length(max(abs(hl.xz) - _SLAHull.xy, 0));
                    hullContact = (1 - smoothstep(.015, .24, edge)) * smoothstep(-_SLAHull.z - .04, -_SLAHull.z + .07, hl.y);
                    bool hull = abs(hl.x) < _SLAHull.x && abs(hl.z) < _SLAHull.y;
                    // Extension decks sit on two separate buoyancy tanks. Keep water visible in the gap below each deck.
                    bool wing = hl.x > -_SLAWings.x && hl.x < _SLAWings.y && abs(hl.z) < _SLAWings.z;
                    if ((hull && hl.y > -_SLAHull.z) || (wing && hl.y > -.10)) discard;
                }
                // Pixels whose near-plane point is under the water belong to the underwater pass (which draws the
                // surface from below); while bobbing at the surface this is decided per pixel (the waterline).
                {
                    float2 suv = i.screenPos.xy / i.screenPos.w;
                    float3 nearP = ComputeWorldSpacePosition(suv, UNITY_NEAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                    bool under = _ThalNearSurface > 0.5 ? nearP.y < ThalSurfaceHeightApprox(nearP.xz) : _ThalUnderwater > 0.5;
                    if (under) discard;
                }
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float dist = length(_WorldSpaceCameraPos - i.positionWS);
                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float shadow = lerp(1, sun.shadowAttenuation, saturate(1 - dist / 140));
                float3 L = sun.direction;

                // ---- normal + roughness
                float variance = 0;
                float3 N;
                if (_ThalOceanFFT > 0.5)
                {
                    float2 s = ThalOceanSlopes(i.rest.xy, variance);
                    float far = saturate((dist - 900) / 1800);
                    N = normalize(float3(-s.x * (1 - far), 1, -s.y * (1 - far)));
                    variance = variance * (1 - far) + far * 0.02;
                }
                else N = i.normalWS;
                float3 swell = Swell(_SLASwell, i.positionWS.xz) + Swell(_SLACrossSwell, i.positionWS.xz);
                N = normalize(N - float3(swell.y, 0, swell.z) * N.y * saturate(1 - (dist - 250) / 650));
                // Disturbance slopes (rings, mounds) on top of the waves, near the camera only.
                float dfoam = 0;
                if (_ThalDisturbCount > 0 && dist < 150)
                {
                    const float e = 0.12;
                    float h0 = ThalDisturb(i.rest.xy, dfoam);
                    float hx = ThalDisturbHeight(i.rest.xy + float2(e, 0)), hz = ThalDisturbHeight(i.rest.xy + float2(0, e));
                    N = normalize(N + float3(-(hx - h0) / e, 0, -(hz - h0) / e));
                }
                if (dot(N, V) < 0.02) N = normalize(N + V * (0.02 - dot(N, V)));   // no back-facing micro normals at grazing angles
                float NdotV = saturate(dot(N, V));
                // Roughness floor: keeps a glint path without per-pixel sparkle noise at 1080p.
                float a2 = max(Pow4(1 - _Smoothness), 0.0022) + variance;
                float alpha = sqrt(a2);

                // ---- reflection
                float fresnel = (0.02 + 0.98 * pow(1 - NdotV, 5)) * lerp(0.85, 0.6, saturate(alpha * 1.5));
                float3 R = reflect(-V, N);
                float3 Rs = normalize(float3(R.x, max(R.y, 0.03), R.z));
                float3 sky = GlossyEnvironmentReflection(Rs, saturate(sqrt(alpha) * 1.2), 1);
                // Art direction (Subnautica): the reflected sky picks up a little of the water's own teal.
                sky = lerp(sky, sky * float3(0.62, 1.0, 1.0), 0.35);
                float3 reflection = sky;
                if (_SSR > 0 && dist < 160)
                {
                    float jitter = InterleavedGradientNoise(i.positionCS.xy, 0);
                    float4 ssr = ScreenSpaceReflection(i.positionWS + N * 0.05, Rs, jitter);
                    reflection = lerp(sky, ssr.rgb, ssr.a * _SSR * saturate(1 - alpha * 3));
                }

                // ---- sun
                float3 H = normalize(L + V);
                float nh = saturate(dot(N, H)), nl = saturate(dot(N, L));
                float aSun = a2 + 0.00022 + _ThalOvercast * 0.03;            // the sun is a disc, not a point; behind cloud a broad glow
                float vis = 0.5 / max(NdotV * sqrt(aSun + (1 - aSun) * nl * nl) + nl * sqrt(aSun + (1 - aSun) * NdotV * NdotV), 1e-4);
                float sunF = 0.02 + 0.98 * pow(1 - saturate(dot(H, V)), 5);
                float3 specular = sun.color * shadow * ThalGGX(nh, aSun) * vis * nl * sunF * _SunSpecular * (1 - 0.6 * _ThalOvercast);

                // ---- what is under the surface
                float surfEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                // Gentle up close and through thin water (Subnautica 2: the seabed below the boat reads clearly). At full
                // strength the ripple detail bent the floor seen from the rail into a psychedelic smear (water3/09).
                float th0 = max(LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams) - surfEye, 0);
                float2 offset = N.xz * _RefractionStrength * saturate(1 - dist / 80) * lerp(0.45, 1, saturate(dist / 25)) * saturate(th0 / 5);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV + offset), _ZBufferParams);
                if (sceneEye < surfEye) { offset = 0; sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams); }
                float thickness = max(sceneEye - surfEye, 0);
                float3 below = SampleSceneColor(screenUV + offset);
                // Caustics on the seabed seen from above (the underwater pass only runs below the surface).
                float3 rayDir = -V;
                float3 floorWS = _WorldSpaceCameraPos + rayDir * (sceneEye / max(dot(rayDir, -UNITY_MATRIX_V[2].xyz), 0.05));
                float floorDepth = max(_ThalSeaLevel - floorWS.y, 0);
                float3 Tfloor = exp(-_ThalWaterExtinction * floorDepth);
                float causticFar = lerp(1, 0.3, saturate((dist - 20) / 60));   // soft far away, as underwater
                // Peaks capped: through the refracting surface the full-contrast net read as scattered white squiggles
                // over the shallow floor seen from the rail (above1/03); the pattern stays, the hot spots go.
                if (_ThalOceanFFT > 0.5) below *= lerp(1, min(ThalCausticsFFT(floorWS, 1), 1.8), saturate(_ThalCausticIntensity * 0.7 * Tfloor.g * shadow * causticFar) * step(thickness, 200));
                else below += below * ThalCaustics(floorWS) * _ThalCausticIntensity * 1.6 * Tfloor * shadow * step(thickness, 200);
                float3 T = exp(-_ThalWaterExtinction * thickness * 1.1);

                // Upwelling body: deep blue from straight down, brighter turquoise through thin, sunlit crests.
                float lightAmt = saturate(L.y) * 0.85 + 0.15;
                float3 ambientSky = SampleSH(float3(0, 1, 0));
                float3 body = _DeepColor.rgb * (sun.color * lightAmt + ambientSky * 0.6);
                float3 Lh = normalize(float3(L.x, 0, L.z) + 1e-4);
                float height = saturate(i.rest.z / 0.9 + 0.35);
                float backlit = pow(saturate(dot(-V, Lh) * 0.5 + 0.5), 3);
                float facing = saturate(dot(N.xz, -V.xz) * 2.0);              // wave faces tilted at the viewer are thin
                // Light through the thin upper part of every wave: strongest backlit, but always some, so wave faces read
                // turquoise rather than as a navy wall from the waterline (AAA ocean; Subnautica 2 surface shots).
                float sss = (backlit * 0.9 + 0.35) * (height * height * 0.75 + 0.15) * (0.5 + facing) * _SSS * saturate(1 - dist / 450);
                float3 water = below * T + body * (1 - T);
                water += float3(.006, .055, .043) * (1 - T) * saturate(_SLASeaMist.z * 5) * shadow;
                water += _ShallowColor.rgb * (sun.color * shadow * lightAmt + ambientSky * 0.3) * sss * 0.55;

                float3 c = lerp(water, reflection, fresnel) + specular;
                // A broken ribbon of sky light along the wind-facing upper shoulder of a swell.
                float shoulder = smoothstep(.055, .20, swell.x) * smoothstep(.002, .037, -swell.y);
                float ripple = smoothstep(.01, .11, -N.x + N.z * .35);
                c += float3(.075, .14, .14) * shoulder * ripple * shadow * saturate(1 - dist / 170);

                // ---- foam
                float t = _ThalOceanTime;
                float coverage = 0;
                if (_ThalOceanFFT > 0.5) coverage = saturate((_FoamBias - ThalOceanTurbulence(i.rest.xy)) * _FoamAmount);   // per pixel, not per vertex
                float contact = saturate(1 - thickness / 0.35) * step(0.001, thickness) * saturate(1 - dist / 60);
                coverage = saturate(coverage + contact * 0.8);
                coverage = saturate(coverage + dfoam);
                // Windrows: faint foam lines laid down the wind (Langmuir streaks), broken along their length; more
                // with wind, near the eye only (far they would alias into a grey sheen).
                float2 wd = dot(_ThalWind.xy, _ThalWind.xy) > 0.01 ? normalize(_ThalWind.xy) : float2(1, 0);
                float2 wuv = float2(dot(i.rest.xy, wd), dot(i.rest.xy, float2(-wd.y, wd.x)));
                float across = ThalNoise3(float3(wuv.y / 6.5, wuv.x / 70, t * 0.015));
                float row = pow(saturate(1 - abs(across * 2 - 1) * 4), 3);
                float broken = saturate(ThalNoise3(float3(wuv.x / 9, wuv.y / 3, t * 0.05)) * 2.2 - 0.7);
                coverage = saturate(coverage + row * broken * (0.06 + saturate((_ThalWind.z - 1.5) / 5) * 0.3) * saturate(1 - dist / 260));
                float pattern = FoamPattern(i.rest.xy, t);
                float detail = saturate(1 - dist / 150);
                // Near: patches where the noise clears the coverage threshold; far: the average coverage.
                float foam = lerp(coverage * 0.5, smoothstep(1 - coverage, 1 - coverage + 0.25, pattern), detail);
                foam = max(foam, hullContact * smoothstep(.38, .69, pattern) * .78);
                float3 foamLit = _FoamColor.rgb * (sun.color * shadow * (saturate(dot(N, L)) * 0.7 + 0.3) + ambientSky * 0.8);
                c = lerp(c, foamLit, foam);

                // ---- distance: melt into the sky's horizon so the grid edge never shows
                float3 haze = GlossyEnvironmentReflection(normalize(float3(-V.x, 0.03, -V.z)), 0.5, 1);
                // Aerial perspective: the far sea takes on the sky near the horizon (no dark band, no seam).
                c = lerp(c, haze, saturate((dist - 450) / 2600) * 0.85 * step(_SLASeaMist.z, 0));
                if (_SLASeaMist.z > 0)
                {
                    float mist = _SLASeaMist.z * (1 - exp(-max(0, dist - _SLASeaMist.x) / max(1, _SLASeaMist.y)));
                    c = lerp(c, unity_FogColor.rgb, mist);
                }
                else c = MixFog(c, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
