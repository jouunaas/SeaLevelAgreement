#ifndef SLA_STYLIZED_OCEAN_BRIDGE
#define SLA_STYLIZED_OCEAN_BRIDGE

#include "Assets/SLA/Shaders/OceanSwell.hlsl"

float4 _SLASeaMist;
float4 _SLABridgeHull, _SLABridgeWings;
float4x4 _SLABridgeToLocal;

float3 SLAOceanOffset(float2 xz, float2 stitch)
{
    if (_SLASeaMist.z <= 0) return 0;
    float d = distance(xz, GetCameraPositionWS().xz);
    float h = any(stitch != 0) ? (SLAOceanHeight(xz + stitch) + SLAOceanHeight(xz - stitch)) * .5 : SLAOceanHeight(xz);
    return float3(0, h * (1 - smoothstep(120, 450, d)), 0);
}

float3 SLAOceanNormal(float3 normal, float2 xz)
{
    if (_SLASeaMist.z <= 0) return normal;
    float2 slope = _SLABridgeSwell.xy * _SLABridgeSwell.w * cos(dot(xz, _SLABridgeSwell.xy) - _SLABridgeTime * _SLABridgeSwell.z)
                 + _SLABridgeCross.xy * _SLABridgeCross.w * cos(dot(xz, _SLABridgeCross.xy) - _SLABridgeTime * _SLABridgeCross.z);
    slope *= 1 - smoothstep(120, 450, distance(xz, GetCameraPositionWS().xz));
    return normalize(normal - float3(slope.x, 0, slope.y));
}

// A crest that touches the pontoon sends a short, broken ripple back across the surface.
// Evaluate the swell at the point and earlier time of contact, so the band travels outwards.
float HullWake(float2 local, float2 xz)
{
    float2 gap = local - clamp(local, -_SLABridgeHull.xy, _SLABridgeHull.xy);
    float dist = length(gap);
    if (dist >= 1.55 || _SLABridgeHull.w == 0) return 0;
    float2 contact = xz - gap;
    float emitted = _SLABridgeTime - dist / .58;
    float2 phase = float2(dot(contact, _SLABridgeSwell.xy), dot(contact, _SLABridgeCross.xy))
                 - emitted * float2(_SLABridgeSwell.z, _SLABridgeCross.z);
    float compression = dot(cos(phase), float2(_SLABridgeSwell.w * _SLABridgeSwell.z,
                                               _SLABridgeCross.w * _SLABridgeCross.z));
    float crest = smoothstep(.10, .25, compression) * (1 - smoothstep(.27, .40, compression));
    float breakup = sin(dot(contact, float2(2.9, 3.8)) + sin(dot(xz, float2(5.1, 3.7))) + emitted * .72);
    return crest * smoothstep(-.65, .60, breakup) * exp(-2.2 * dist);
}

void SLAOceanFinish(inout float3 color, float3 positionWS)
{
    float3 local = mul(_SLABridgeToLocal, float4(positionWS, 1)).xyz;
    bool hull = all(abs(local.xz) < _SLABridgeHull.xy) && local.y > -_SLABridgeHull.z;
    bool wing = local.x > -_SLABridgeWings.x && local.x < _SLABridgeWings.y
        && abs(local.z) < _SLABridgeWings.z && local.y > -.10;
    if (hull || wing) discard;
    float3 eye = GetCameraPositionWS();
    float d = distance(positionWS, eye);
    float mist = _SLASeaMist.z * (1 - exp(-max(0, d - _SLASeaMist.x) / max(1, _SLASeaMist.y)));
    if (eye.y < _SLABridgeSeaLevel + SLAOceanHeight(eye.xz) - .04)
        color = lerp(color, float3(.028, .29, .34), smoothstep(7, 85, d));
    else
    {
        float wake = HullWake(local.xz, positionWS.xz);
        color = lerp(color, float3(.60, .82, .81), wake * .34);
        color = lerp(color, half3(1, 1, 1), mist);
    }
}

#endif
