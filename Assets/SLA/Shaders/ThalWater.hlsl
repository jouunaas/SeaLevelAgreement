#ifndef THAL_WATER_INCLUDED
#define THAL_WATER_INCLUDED

// Shared water maths for the ocean surface, the underwater fullscreen pass and particles.
// Globals are pushed by Thal.Water.Ocean (waves) and Thal.Presentation.UnderwaterPresentation (optics).

float4 _ThalWaveA[4];   // dir.x, dir.z, k, amplitude
float4 _ThalWaveB[4];   // steepness, phase speed
int _ThalWaveCount;
float _ThalSeaLevel;
float _ThalOceanTime;
float4 _ThalWind;              // xy wind direction (unit, world xz), z speed m/s (OceanSimulation)
float _ThalOvercast;           // 0 clear .. 1 a full grey deck (WeatherDirector): the sun is a diffuse glow, not a disc

float _ThalUnderwater;          // 0..1, camera below the surface (blended)
float3 _ThalWaterExtinction;    // per-channel extinction, 1/m (absorption + out-scatter)
float3 _ThalWaterInscatter;     // colour of in-scattered light at the camera's depth (already depth-darkened)
float _ThalLightDepthFalloff;   // 1/m, how fast sunlight fades with depth below the surface
float3 _ThalSunDir;             // direction TO the sun
float3 _ThalSunColor;           // sun colour * intensity above water
float _ThalShaftIntensity;
float _ThalShaftDistance;       // m
float _ThalShaftFine;           // share of the fine (fast) wave cascade in the shafts near the eye (UnderwaterPresentation.ShaftFine)
float _ThalCausticIntensity;
float _ThalCausticScale;        // m per cell
float _ThalPhaseG;
float3 _ThalWaterScattering;    // sigma_s per channel, 1/m (EnvironmentProfile)
float3 _ThalInscatterLight;     // daylight entering the water column at the surface (in-scatter source)
float3 _ThalWaterEmissive;      // self-lit water (hot vents, bioluminescent bloom)
float3 _ThalWaterAmbient;       // ambient in-scatter floor so the deep never collapses to black
float _ThalMurk;                // drifting murk clouds 0..1
float _ThalHeatHaze;            // screen shimmer 0..1
float _ThalNearSurface;         // 1 while the camera bobs within ~1.3 m of the surface: per-pixel waterline

// Gerstner displacement of the rest point xz.
float3 ThalGerstner(float2 xz, float t, out float3 normal)
{
    float3 d = 0;
    float3 tx = float3(1, 0, 0);
    float3 tz = float3(0, 0, 1);
    int n = min(_ThalWaveCount, 4);
    for (int i = 0; i < n; i++)
    {
        float2 dir = _ThalWaveA[i].xy;
        float k = _ThalWaveA[i].z;
        float a = _ThalWaveA[i].w;
        float c = _ThalWaveB[i].y;
        float q = _ThalWaveB[i].x / max(k * max(a, 1e-4) * n, 1e-4);
        q = min(q, 1.0 / max(k * max(a, 1e-4), 1e-4));
        float f = k * (dot(dir, xz) - c * t);
        float s = sin(f), co = cos(f);
        float qa = q * a;
        d += float3(dir.x * qa * co, a * s, dir.y * qa * co);
        // Analytic partial derivatives of the displaced position.
        float wa = k * a;
        tx += float3(-dir.x * dir.x * q * wa * s, dir.x * wa * co, -dir.x * dir.y * q * wa * s);
        tz += float3(-dir.x * dir.y * q * wa * s, dir.y * wa * co, -dir.y * dir.y * q * wa * s);
    }
    normal = normalize(cross(tz, tx));
    return d;
}

// ---- FFT ocean (Thal.Water.OceanSimulation): three cascades in rest space, world xz / length = uv.
float _ThalOceanFFT;
float4 _ThalOceanLengths;
TEXTURE2D(_ThalOceanDisp0); TEXTURE2D(_ThalOceanDisp1); TEXTURE2D(_ThalOceanDisp2);
TEXTURE2D(_ThalOceanDeriv0); TEXTURE2D(_ThalOceanDeriv1); TEXTURE2D(_ThalOceanDeriv2);
TEXTURE2D(_ThalOceanVar0); TEXTURE2D(_ThalOceanVar1); TEXTURE2D(_ThalOceanVar2);
SAMPLER(sampler_ThalOceanDisp0);
SAMPLER(sampler_ThalOceanDeriv0);
SAMPLER(sampler_thal_trilinear_repeat);   // inline state: valid even when a pass strips the cascade-0 textures

// Displacement of the point resting at xz. `cell` = local vertex spacing (m): cascades much finer than it are
// filtered down (mip) so coarse rings do not alias. Returns w = foam turbulence of the two big cascades (min).
float4 ThalOceanDisplacementLod(float2 xz, float cell)
{
    float4 d = 0; float turb = 1;
    [unroll] for (int c = 0; c < 3; c++)
    {
        float L = _ThalOceanLengths[c];
        float lod = max(0, log2(cell / (L / 256.0)));
        float4 s = c == 0 ? SAMPLE_TEXTURE2D_LOD(_ThalOceanDisp0, sampler_ThalOceanDisp0, xz / L, lod)
                 : c == 1 ? SAMPLE_TEXTURE2D_LOD(_ThalOceanDisp1, sampler_ThalOceanDisp0, xz / L, lod)
                          : SAMPLE_TEXTURE2D_LOD(_ThalOceanDisp2, sampler_ThalOceanDisp0, xz / L, lod);
        d.xyz += s.xyz;
        if (c < 2) turb = min(turb, s.w);
    }
    d.w = turb;
    return d;
}

// Fragment-rate surface: filtered slopes (anisotropic mips) and the sub-pixel slope variance from the
// variance mips (E[s^2] - E[s]^2), which becomes roughness. Called with the REST position xz.
float2 ThalOceanSlopes(float2 xz, out float variance)
{
    float2 s = 0; variance = 0;
    [unroll] for (int c = 0; c < 3; c++)
    {
        float2 uv = xz / _ThalOceanLengths[c];
        float4 d = c == 0 ? SAMPLE_TEXTURE2D(_ThalOceanDeriv0, sampler_ThalOceanDeriv0, uv)
                 : c == 1 ? SAMPLE_TEXTURE2D(_ThalOceanDeriv1, sampler_ThalOceanDeriv0, uv)
                          : SAMPLE_TEXTURE2D(_ThalOceanDeriv2, sampler_ThalOceanDeriv0, uv);
        float2 v = c == 0 ? SAMPLE_TEXTURE2D(_ThalOceanVar0, sampler_ThalOceanDeriv0, uv).xy
                 : c == 1 ? SAMPLE_TEXTURE2D(_ThalOceanVar1, sampler_ThalOceanDeriv0, uv).xy
                          : SAMPLE_TEXTURE2D(_ThalOceanVar2, sampler_ThalOceanDeriv0, uv).xy;
        s += d.xy;
        variance += max(0, v.x - d.x * d.x) + max(0, v.y - d.y * d.y);
    }
    return s;
}

// Per-pixel foam turbulence (min over the two big cascades), filtered like the normals.
float ThalOceanTurbulence(float2 xz)
{
    float a = SAMPLE_TEXTURE2D(_ThalOceanDisp0, sampler_ThalOceanDisp0, xz / _ThalOceanLengths.x).w;
    float b = SAMPLE_TEXTURE2D(_ThalOceanDisp1, sampler_ThalOceanDisp0, xz / _ThalOceanLengths.y).w;
    return min(a, b);
}

float2 ThalOceanSlopesLod(float2 xz, float lod)
{
    float2 s = 0;
    [unroll] for (int c = 0; c < 3; c++)
    {
        float2 uv = xz / _ThalOceanLengths[c];
        s += c == 0 ? SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv0, sampler_ThalOceanDeriv0, uv, lod).xy
           : c == 1 ? SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv1, sampler_ThalOceanDeriv0, uv, lod).xy
                    : SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv2, sampler_ThalOceanDeriv0, uv, lod).xy;
    }
    return s;
}

// Caustic irradiance from the real FFT surface (mean ~1): sunlight refracted at slope s lands 0.25 * depth * s
// further along, so the irradiance is 1 / |1 + 0.25 depth lap(h)| (crests converge light, troughs spread it).
// The sun's 0.5 deg disc and the finite depth blur small ripples out: the mip follows depth. Returns per-channel
// (a little dispersion: red refracts less than blue).
float ThalCaustics(float3 worldPos);

// `pixel` = the screen pixel's footprint on the surface (m): far away one pixel covers many ripples, so the field
// is filtered to it (the web melts into its mean) instead of point-sampled into shimmering noise.
float3 ThalCausticsFFT(float3 p, float blur, float pixel)
{
    float depth = max(_ThalSeaLevel - p.y, 0.05);
    float2 xz = p.xz - _ThalSunDir.xz / max(_ThalSunDir.y, 0.25) * depth;   // where this light crossed the surface
    float footprint = 0.04 + depth * 0.009 * blur;                           // sun disc + sharpness control
    float e = max(max(footprint, 0.06), pixel);
    float lap = 0;
    #define THAL_LAP(TEX, L) { float lod = max(0, log2(e / ((L) / 256.0))); \
        float sx1 = SAMPLE_TEXTURE2D_LOD(TEX, sampler_thal_trilinear_repeat, (xz + float2(e, 0)) / (L), lod).x; \
        float sx0 = SAMPLE_TEXTURE2D_LOD(TEX, sampler_thal_trilinear_repeat, (xz - float2(e, 0)) / (L), lod).x; \
        float sz1 = SAMPLE_TEXTURE2D_LOD(TEX, sampler_thal_trilinear_repeat, (xz + float2(0, e)) / (L), lod).y; \
        float sz0 = SAMPLE_TEXTURE2D_LOD(TEX, sampler_thal_trilinear_repeat, (xz - float2(0, e)) / (L), lod).y; \
        lap += (sx1 - sx0 + sz1 - sz0) / (2 * e); }
    if (depth > 6) THAL_LAP(_ThalOceanDeriv0, _ThalOceanLengths.x)   // long swells focus deep down
    THAL_LAP(_ThalOceanDeriv1, _ThalOceanLengths.y)
    THAL_LAP(_ThalOceanDeriv2, _ThalOceanLengths.z)
    #undef THAL_LAP
    float3 k = 0.25 * depth * float3(0.985, 1.0, 1.02);
    float3 J = 1 + k * lap;
    // Smooth focus: the sun disc and the depth soften the singular lines into a bright web (eps grows with depth).
    float eps = 0.18 + depth * 0.012 * blur;
    float3 I = 1 / sqrt(J * J + eps * eps);
    I = min(I * (1 + eps * 0.6), 3);   // re-normalise so the mean stays ~1; capped: calm long waves focus into blown-out blobs
    // Capillary ripples the cascades cannot hold draw the thin bright net over it (mean ~1), blurring out with depth.
    // Split per channel (the net disperses more the deeper it lands) and faded with distance, where it would alias.
    float3 sp = float3(0.6, 0, 0.35) * (0.02 + depth * 0.004);
    float3 net = float3(ThalCaustics(p + sp), ThalCaustics(p), ThalCaustics(p - sp));
    float3 fine = 0.68 + net * 2.4;
    float far = saturate(1.4 - length(p - _WorldSpaceCameraPos) / 45) * saturate(1.5 - pixel / 0.08);
    return I * lerp(1, fine, saturate(1 - depth / 28) * blur * far);
}
float3 ThalCausticsFFT(float3 p, float blur) { return ThalCausticsFFT(p, blur, 0); }

// Laplacian of one cascade's surface around xz, filtered to footprint e (shared by the shaft focus terms).
float ThalLapCascade(float2 xz, float e, float L, int c)
{
    float lod = max(0, log2(e / (L / 256.0)));
    float sx1, sx0, sz1, sz0;
    if (c == 1)
    {
        sx1 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv1, sampler_thal_trilinear_repeat, (xz + float2(e, 0)) / L, lod).x;
        sx0 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv1, sampler_thal_trilinear_repeat, (xz - float2(e, 0)) / L, lod).x;
        sz1 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv1, sampler_thal_trilinear_repeat, (xz + float2(0, e)) / L, lod).y;
        sz0 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv1, sampler_thal_trilinear_repeat, (xz - float2(0, e)) / L, lod).y;
    }
    else
    {
        sx1 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv2, sampler_thal_trilinear_repeat, (xz + float2(e, 0)) / L, lod).x;
        sx0 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv2, sampler_thal_trilinear_repeat, (xz - float2(e, 0)) / L, lod).x;
        sz1 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv2, sampler_thal_trilinear_repeat, (xz + float2(0, e)) / L, lod).y;
        sz0 = SAMPLE_TEXTURE2D_LOD(_ThalOceanDeriv2, sampler_thal_trilinear_repeat, (xz - float2(0, e)) / L, lod).y;
    }
    return (sx1 - sx0 + sz1 - sz0) / (2 * e);
}

// For the volumetric march: where the waves focus light into sheets (mean ~1). The medium cascade gives the broad
// shafts; near the eye (nearW 1) the small cascade cuts them into the thin, crisp streaks you see in clear water.
// Contrast is raised (focus^1.45, renormalised) so beams read as beams instead of an even glow.
float ThalShaftFocusFFT(float3 p, float nearW)
{
    float depth = max(_ThalSeaLevel - p.y, 0.05);
    float2 xz = p.xz - _ThalSunDir.xz / max(_ThalSunDir.y, 0.25) * depth;
    float e = 0.35 + depth * 0.02;
    float f = min(1 / max(abs(1 + 0.25 * depth * ThalLapCascade(xz, e, _ThalOceanLengths.y, 1)), 0.15), 5);
    if (nearW > 0.01)
    {
        float e2 = 0.12 + depth * 0.01;
        float f2 = min(1 / max(abs(1 + 0.25 * depth * ThalLapCascade(xz, e2, _ThalOceanLengths.z, 2)), 0.2), 4);
        f *= lerp(1, f2, _ThalShaftFine * nearW);
    }
    return pow(f, 1.45) * 0.82;
}

// ---- Surface disturbances (Thal.Water.WaterDisturbances): bodies breaking the surface and the rings they send out.
// A: x, z, radius (m), lift (m, + = water mounds up)   B: age (s), ring speed (m/s, 0 = body), foam 0..1, life (s)
#define THAL_DISTURB_MAX 64
float4 _ThalDisturbA[THAL_DISTURB_MAX];
float4 _ThalDisturbB[THAL_DISTURB_MAX];
int _ThalDisturbCount;

// Overlapping foam: mostly the strongest one, plus a little of the rest. A trail of dozens of overlapping rings
// (a boat at speed) stays broken, patchy white instead of adding up to a solid sheet.
float ThalFoamAdd(float foam, float x) { return max(foam, x) + min(foam, x) * 0.2 * (1 - max(foam, x)); }

float ThalDisturb(float2 xz, out float foam)
{
    float h = 0; foam = 0;
    [loop] for (int i = 0; i < _ThalDisturbCount; i++)
    {
        float4 a = _ThalDisturbA[i], b = _ThalDisturbB[i];
        float2 dxz = xz - a.xy;
        float r2 = dot(dxz, dxz);
        float reach = max(a.z, 0.4) * 3.0 + b.y * b.x;   // 3 widths: a nearer cutoff leaves a height step the slopes draw as a bright line
        if (r2 > reach * reach) continue;
        float r = sqrt(r2);
        float fade = saturate(1 - b.x / max(b.w, 0.01));
        if (b.y <= 0)
        {
            // A body at the surface: a mound of displaced water, churned white at its rim.
            float g = exp(-r2 / (a.z * a.z));
            h += a.w * g * fade;
            float rim = saturate(1 - abs(r - a.z * 0.85) / (a.z * 0.45));
            foam = ThalFoamAdd(foam, saturate(b.z * saturate(g * 1.5 + rim * 0.8) * fade));
        }
        else
        {
            // An expanding ring: one crest and trough travelling outward, spreading thinner.
            float front = b.y * b.x;
            float w = max(a.z, 0.4);
            float x = r - front;
            float env = exp(-x * x / (w * w)) * fade * rsqrt(1 + front / w);
            h += a.w * cos(x * 3.14159 / w) * env;
            foam = ThalFoamAdd(foam, saturate(b.z * env * saturate(1.5 - b.x / max(b.w * 0.5, 0.01))));
        }
    }
    foam = saturate(foam);
    return h;
}

float ThalDisturbHeight(float2 xz) { float f; return ThalDisturb(xz, f); }

// Surface height and normal above world xz (fullscreen passes): invert the horizontal displacement twice.
float ThalSurfaceHeightNormal(float2 xz, out float3 normal)
{
    if (_ThalOceanFFT > 0.5)
    {
        float4 d = ThalOceanDisplacementLod(xz, 0.25);
        float2 rest = xz - d.xz;
        d = ThalOceanDisplacementLod(rest, 0.25);
        rest = xz - d.xz;
        d = ThalOceanDisplacementLod(rest, 0.25);
        float2 s = ThalOceanSlopesLod(rest, 1);
        normal = normalize(float3(-s.x, 1, -s.y));
        return _ThalSeaLevel + d.y + ThalDisturbHeight(xz);
    }
    float3 n;
    float3 g = ThalGerstner(xz, _ThalOceanTime, n);
    g = ThalGerstner(xz - g.xz, _ThalOceanTime, n);
    normal = n;
    return _ThalSeaLevel + g.y;
}

float ThalSurfaceHeightApprox(float2 xz)
{
    float3 n;
    return ThalSurfaceHeightNormal(xz, n);
}

float2 ThalHash2(float2 p)
{
    p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
    return frac(sin(p) * 43758.5453);
}

// Animated Worley edges: bright thin network like refracted sunlight on the seabed.
float ThalCausticLayer(float2 p, float t)
{
    float2 i = floor(p), f = frac(p);
    float d1 = 8, d2 = 8;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        float2 g = float2(x, y);
        float2 o = ThalHash2(i + g);
        o = 0.5 + 0.5 * sin(t + 6.2831 * o);
        float d = length(g + o - f);
        if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d;
    }
    float edge = d2 - d1;
    return pow(saturate(1 - edge * 2.2), 6);
}

float ThalCaustics(float3 worldPos)
{
    // Project along the sun so patterns line up with the shafts.
    float depth = max(_ThalSeaLevel - worldPos.y, 0);
    float2 p = worldPos.xz - _ThalSunDir.xz / max(_ThalSunDir.y, 0.2) * depth;
    float t = _ThalOceanTime;
    float s = max(_ThalCausticScale, 0.1);
    float c = ThalCausticLayer(p / s, t * 0.9) * ThalCausticLayer(p / (s * 1.37) + 3.1, -t * 0.7 + 1.3);
    return sqrt(c);
}

// Shaft density: low-frequency version of the caustic field, projected along the sun.
float ThalShaftDensity(float3 worldPos)
{
    float depth = max(_ThalSeaLevel - worldPos.y, 0);
    float2 p = worldPos.xz - _ThalSunDir.xz / max(_ThalSunDir.y, 0.2) * depth;
    float t = _ThalOceanTime * 0.35;
    float a = ThalCausticLayer(p / 5.0, t);
    float b = ThalCausticLayer(p / 9.0 + 1.7, -t * 0.8);
    return saturate(a * 0.6 + b * 0.6);
}

float ThalPhaseHG(float cosTheta, float g)
{
    float g2 = g * g;
    return (1 - g2) / (4 * 3.14159265 * pow(max(1 + g2 - 2 * g * cosTheta, 1e-4), 1.5));
}

// Light reaching a point at this depth (0 at the surface).
float ThalDepthLight(float3 worldPos)
{
    return exp(-_ThalLightDepthFalloff * max(_ThalSeaLevel - worldPos.y, 0));
}

// Apply water between the camera and a point `dist` metres away (both underwater): horizontal approximation.
float3 ThalWaterFog(float3 color, float dist)
{
    float3 T = exp(-_ThalWaterExtinction * dist);
    return color * T + _ThalWaterInscatter * (1 - T);
}

// Smooth 3D value noise for murk clouds.
float ThalHash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float ThalNoise3(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(ThalHash3(i), ThalHash3(i + float3(1, 0, 0)), f.x), lerp(ThalHash3(i + float3(0, 1, 0)), ThalHash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(ThalHash3(i + float3(0, 0, 1)), ThalHash3(i + float3(1, 0, 1)), f.x), lerp(ThalHash3(i + float3(0, 1, 1)), ThalHash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Water between the camera and a point `dist` metres along `viewDir`, single scattering integrated exactly:
// daylight at distance t is L0 * exp(-k * depth(t)) with depth(t) = d0 - v.y * t, so
//   in-scatter = sigma_s * L0 * e^(-k d0) * (e^((k v.y - sigma_t) D) - 1) / (k v.y - sigma_t)
// - looking up integrates brighter water, looking down darker: the vertical gradient of real seawater.
// Emissive water and an ambient floor add (1 - T) each. Murk clouds stretch the optical distance locally.
float4 _ThalMie;               // rgb particle (Mie) scattering tint * strength, a = forward anisotropy g
float _ThalNearClear;          // m: the first metres keep their true colours (Subnautica's "no blue cast near the player")

// sunVis: share of the view ray the sun reaches (1 = open water; the underwater pass samples the shadow map, so the
// water in a hull's or an overhang's shade stops glowing toward the sun).
float3 ThalWaterFogRay(float3 color, float dist, float3 viewDir, float3 camPos, float sunVis)
{
    float d0 = max(_ThalSeaLevel - camPos.y, 0);
    // Near clarity: distances under ~NearClear metres are compressed, so near objects keep their colour.
    float nc = max(_ThalNearClear, 0.01);
    float D = max(dist - nc * (1 - exp(-dist / nc)), 0);
    if (_ThalMurk > 0)
    {
        float3 probe = camPos + viewDir * min(dist, 18.0);
        float n = ThalNoise3(probe * 0.07 + float3(0, _ThalOceanTime * 0.02, _ThalOceanTime * 0.015))
                + 0.5 * ThalNoise3(probe * 0.17 - _ThalOceanTime * 0.03);
        D *= 1 + _ThalMurk * (n * 0.67 - 0.5) * 1.4;
    }
    float3 sigT = max(_ThalWaterExtinction, 1e-4);
    float3 T = exp(-sigT * D);
    float k = _ThalLightDepthFalloff;
    float3 a = k * viewDir.y - sigT;                       // per channel
    float3 a2 = abs(a) < 1e-4 ? (a < 0 ? -1e-4 : 1e-4) : a;
    // Shade dims the in-scatter only partly: it is mostly skylight from the whole window, not the sun disc.
    float3 inscatter = _ThalWaterScattering * _ThalInscatterLight * exp(-k * d0) * (exp(a2 * D) - 1) / a2 * lerp(0.6, 1, sunVis);
    // Particles scatter sunlight forward without the water's blue: toward the sun the fog turns warm and bright,
    // away from it it stays saturated blue (what makes Subnautica 2's open water feel directional).
    float g = _ThalMie.a;
    float hg = (1 - g * g) / pow(max(1 + g * g - 2 * g * dot(viewDir, _ThalSunDir), 1e-4), 1.5);
    inscatter += _ThalMie.rgb * hg * _ThalInscatterLight * exp(-k * d0) * (exp(a2 * D) - 1) / a2 * sunVis;
    // Emissive water glows from below (vents, lava on the floor): brighter looking down, dimmer looking up.
    // Layered darkness (Subnautica 2 deeps): the ambient haze is skylight filtered down from the surface, so it is
    // brighter looking up and falls toward black looking down. Uniform, it flattened the deep into an even navy void
    // with nothing to silhouette against (lvl_5 07_deepest). Overhead stays near 1: lifting it to 1.55 turned the
    // deep navy milky grey (Captures/Survey/lvl_5_deep1); the depth comes from darkening below, not brightening above.
    float layer = lerp(0.45, 1.15, smoothstep(-0.65, 0.9, viewDir.y));
    float3 add = inscatter + (_ThalWaterAmbient * layer + _ThalWaterEmissive * (1.1 - 0.9 * viewDir.y)) * (1 - T);
    return color * T + add;
}
float3 ThalWaterFogRay(float3 color, float dist, float3 viewDir, float3 camPos) { return ThalWaterFogRay(color, dist, viewDir, camPos, 1); }

#endif
