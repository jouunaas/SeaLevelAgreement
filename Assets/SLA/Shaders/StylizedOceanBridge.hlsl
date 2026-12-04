#ifndef SLA_STYLIZED_OCEAN_BRIDGE
#define SLA_STYLIZED_OCEAN_BRIDGE

float4 _SLABridgeSwell, _SLABridgeCross, _SLASeaMist;
float4 _SLABridgeHull, _SLABridgeWings;
float4x4 _SLABridgeToLocal;
float _SLABridgeTime, _SLABridgeSeaLevel;

float SLAOceanHeight(float2 xz)
{
    return _SLABridgeSwell.w * sin(dot(xz, _SLABridgeSwell.xy) - _SLABridgeSwell.z * _SLABridgeTime)
         + _SLABridgeCross.w * sin(dot(xz, _SLABridgeCross.xy) - _SLABridgeCross.z * _SLABridgeTime);
}

float3 SLAOceanOffset(float2 xz, float2 stitch)
{
    if (_SLASeaMist.z <= 0) return 0;
    float d = distance(xz, GetCameraPositionWS().xz);
    float h = any(stitch != 0) ? (SLAOceanHeight(xz + stitch) + SLAOceanHeight(xz - stitch)) * .5 : SLAOceanHeight(xz);
    return float3(0, h * (1 - smoothstep(120, 450, d)), 0);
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
    float crest = smoothstep(.08, .27, SLAOceanHeight(positionWS.xz));
    color *= lerp(1, 1.15, crest * (1 - smoothstep(25, 115, d)));
    float mist = _SLASeaMist.z * (1 - exp(-max(0, d - _SLASeaMist.x) / max(1, _SLASeaMist.y)));
    if (eye.y < _SLABridgeSeaLevel + SLAOceanHeight(eye.xz) - .04)
        color = lerp(color, float3(.028, .29, .34), smoothstep(7, 85, d));
    else color = lerp(color, half3(1, 1, 1), mist);
}

#endif
