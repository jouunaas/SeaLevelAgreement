// Ported unchanged from Thalassophobia Assets/Thal/Shaders/Sky.shader (2026-12-02) except the shader name.
// Noon sky (replaces Unreal Ultra Dynamic Sky at 12:00): physically based single scattering (Rayleigh + Mie, as in
// Nishita / Bruneton-lite) for the atmosphere, a limb-darkened sun, and two layers of domain-warped cumulus lit with
// Beer-powder and fading into the aerial-perspective haze. Used as the skybox, so it also feeds reflections and
// ambient light: the ocean's colour starts here.
Shader "SLA/Sky"
{
    Properties
    {
        _SunIntensity ("Sun intensity", Float) = 22
        _Exposure ("Exposure", Float) = 1.0
        _OpenOcean ("Open ocean", Float) = 0
        _Turbidity ("Haze (Mie scale)", Range(0.2, 4)) = 1.1
        _SunColor ("Sun disc tint", Color) = (1.0, 0.96, 0.9, 1)
        _SunSize ("Sun size", Range(0.0005, 0.02)) = 0.004
        _Cover ("Cloud cover", Range(0, 1)) = 0.42
        _Overcast ("Overcast (grey deck, dim sky)", Range(0, 1)) = 0
        _CloudScale ("Cloud scale", Float) = 0.5
        _CloudSpeed ("Cloud speed", Float) = 0.004
        _CloudBright ("Cloud brightness", Float) = 1.1
        _Ground ("Below horizon", Color) = (0.05, 0.16, 0.22, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/SLA/Shaders/OceanSwell.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SunColor, _Ground;
                float _SunIntensity, _Exposure, _Turbidity, _SunSize, _Cover, _CloudScale, _CloudSpeed, _CloudBright, _Overcast;
                float _OpenOcean;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            V Vert(A i)
            {
                V o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            // ---------------------------------------------------------------- atmosphere
            static const float Rg = 6360e3, Rt = 6420e3;
            static const float3 BetaR = float3(5.8e-6, 13.5e-6, 33.1e-6);
            static const float HR = 7994, HM = 1200;

            float2 RaySphere(float3 o, float3 d, float r)
            {
                float b = dot(o, d), c = dot(o, o) - r * r, disc = b * b - c;
                if (disc < 0) return float2(-1, -1);
                float s = sqrt(disc);
                return float2(-b - s, -b + s);
            }

            float PhaseR(float mu) { return 3.0 / (16.0 * PI) * (1 + mu * mu); }
            float PhaseM(float mu, float g)
            {
                float g2 = g * g;
                return 3.0 / (8.0 * PI) * ((1 - g2) * (1 + mu * mu)) / ((2 + g2) * pow(abs(1 + g2 - 2 * g * mu), 1.5));
            }

            // Radiance arriving along -d at the viewer (1 m above the sea), single scattering, 12 x 6 steps.
            float3 Atmosphere(float3 d, float3 L, out float3 transmittance)
            {
                float3 betaM = 21e-6 * _Turbidity;
                float3 o = float3(0, Rg + 2, 0);
                float tMax = RaySphere(o, d, Rt).y;
                float tg = RaySphere(o, d, Rg).x;
                if (tg > 0) tMax = min(tMax, tg);
                const int STEPS = 12, LSTEPS = 6;
                float seg = tMax / STEPS, odR = 0, odM = 0;
                float3 sumR = 0, sumM = 0;
                for (int i = 0; i < STEPS; i++)
                {
                    float3 p = o + d * (seg * (i + 0.5));
                    float hgt = length(p) - Rg;
                    float hr = exp(-hgt / HR) * seg, hm = exp(-hgt / HM) * seg;
                    odR += hr; odM += hm;
                    float tl = RaySphere(p, L, Rt).y;
                    float segL = tl / LSTEPS, odRL = 0, odML = 0;
                    bool shadowed = false;
                    for (int j = 0; j < LSTEPS; j++)
                    {
                        float3 q = p + L * (segL * (j + 0.5));
                        float hq = length(q) - Rg;
                        if (hq < 0) { shadowed = true; break; }
                        odRL += exp(-hq / HR) * segL; odML += exp(-hq / HM) * segL;
                    }
                    if (shadowed) continue;
                    float3 tau = BetaR * (odR + odRL) + betaM * 1.1 * (odM + odML);
                    float3 att = exp(-tau);
                    sumR += att * hr; sumM += att * hm;
                }
                transmittance = exp(-(BetaR * odR + betaM * 1.1 * odM));
                float mu = dot(d, L);
                return _SunIntensity * (sumR * BetaR * PhaseR(mu) + sumM * betaM * PhaseM(mu, 0.76));
            }

            // ---------------------------------------------------------------- clouds
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }
            float Fbm(float2 p, int oct)
            {
                float v = 0, a = 0.5;
                for (int i = 0; i < oct; i++) { v += a * Noise(p); p = mul(float2x2(1.6, 1.2, -1.2, 1.6), p) + 17.1; a *= 0.5; }
                return v;
            }
            float CloudDensity(float2 uv, float cover)
            {
                float2 w = float2(Fbm(uv * 0.7 + 3.1, 4), Fbm(uv * 0.7 - 7.7, 4));
                float n = Fbm(uv + w * 1.4, 6);
                return saturate((n - (1 - cover)) / max(cover, 0.05) * 1.6);
            }

            half4 Frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                Light sun = GetMainLight();
                float3 L = normalize(sun.direction);
                float3 dh = normalize(float3(d.x, max(d.y, 0.002), d.z));   // the horizon view is reused below it
                float3 trans;
                float3 sky = Atmosphere(dh, L, trans);
                // Multiple scattering (missing from single scattering): grazing paths are hundreds of km long and
                // come out reddish and dim; the real noon horizon is a bright, pale blue-white haze.
                float3 Lz0; float3 zenith = Atmosphere(float3(0, 1, 0), L, Lz0);
                float lum = dot(zenith, float3(0.2126, 0.7152, 0.0722));
                float3 hazeCol = float3(0.78, 0.88, 1.0) * lum * 2.2;
                float horizon = exp(-max(d.y, 0) * 9);
                sky = lerp(sky + zenith * 0.12, hazeCol, horizon * 0.85);
                trans = lerp(trans, float3(1, 1, 1), 0.5);
                // Weather: under a grey deck the gaps show a paler, dimmer, washed-out blue.
                float oc = _Overcast;
                const float3 lumW = float3(0.2126, 0.7152, 0.0722);
                sky = lerp(sky, dot(sky, lumW) * float3(0.9, 0.95, 1.02) * 1.15, oc * 0.6) * (1 - 0.3 * oc);

                // Sun disc, limb-darkened, seen through the atmosphere.
                float mu = dot(d, L);
                float disc = smoothstep(1 - _SunSize, 1 - _SunSize * 0.7, mu);
                float limb = sqrt(saturate((mu - (1 - _SunSize)) / _SunSize));
                float3 col = sky + _SunColor.rgb * trans * disc * (0.6 + 0.4 * limb) * 600;

                // Cumulus on a plane ~1.5 km up, projected along the view ray; two drift layers.
                if (d.y > 0)
                {
                    float t = _Time.y * _CloudSpeed;
                    float2 uv = d.xz / (d.y + 0.06) * _CloudScale;
                    float c1 = CloudDensity(uv + float2(t, t * 0.6), _Cover);
                    float c2 = CloudDensity(uv * 2.3 + float2(-t * 0.7, t * 1.3) + 11.3, _Cover * 0.7) * 0.5;
                    float dens = saturate(c1 + c2 * (1 - c1));
                    // Light march toward the sun: Beer-powder for the dark bases / bright tops.
                    float2 ls = L.xz / max(L.y, 0.2) * 0.08;
                    float od = CloudDensity(uv + float2(t, t * 0.6) + ls, _Cover) + CloudDensity(uv + float2(t, t * 0.6) + ls * 2.5, _Cover) * 0.6;
                    float beer = exp(-od * 1.6), powder = 1 - exp(-dens * 3);
                    float3 sunLit = sun.color * trans * beer * lerp(1, powder, 0.5) * (1 + PhaseM(mu, 0.6) * 4);
                    float3 Lz; float3 ambient = Atmosphere(float3(0, 1, 0), L, Lz) * 1.3 + 0.06;
                    // A thick deck is lit from the grey above, not the blue: neutral, darker undersides, fewer bright tops.
                    ambient = lerp(ambient, dot(ambient, lumW) * float3(0.95, 0.97, 1.0), oc * 0.75) * (1 - 0.4 * oc);
                    float3 cloud = (sunLit * 1.4 * (1 - 0.55 * oc * (1 - beer * 0.5)) + ambient) * _CloudBright;
                    // Aerial perspective: distant clouds sink into the horizon haze.
                    float haze = exp(-d.y * 7);
                    cloud = lerp(cloud, sky * 1.05, haze * 0.85);
                    col = lerp(col, cloud, dens * smoothstep(0.0, 0.06, d.y) * (1 - disc));
                }
                if (d.y < 0)
                    col = lerp(col, _Ground.rgb * (sky.b + 0.2), saturate(-d.y * 8));   // below the horizon: dim sea tint
                float3 clearHorizon = float3(.46, .74, .82);
                col = lerp(col, clearHorizon, _OpenOcean * (1 - smoothstep(.005, .21, d.y)));
                if (_OpenOcean > .5)
                {
                    float3 eye = GetCameraPositionWS();
                    float depth = _SLABridgeSeaLevel + SLAOceanHeight(eye.xz) - eye.y;
                    float submerged = smoothstep(.04, .20, depth);
                    float3 deep = lerp(float3(.025, .24, .28), float3(.028, .29, .34), submerged);
                    float veil = lerp(smoothstep(.02, .22, -d.y), 1 - smoothstep(.04, .23, d.y), submerged);
                    col = lerp(col, deep / _Exposure, veil);
                }
                return half4(col * _Exposure, 1);
            }
            ENDHLSL
        }
    }
}
