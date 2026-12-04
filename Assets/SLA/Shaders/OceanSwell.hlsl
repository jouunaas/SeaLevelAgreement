#ifndef SLA_OCEAN_SWELL
#define SLA_OCEAN_SWELL

float4 _SLABridgeSwell, _SLABridgeCross;
float _SLABridgeTime, _SLABridgeSeaLevel;

float SLAOceanHeight(float2 xz)
{
    return _SLABridgeSwell.w * sin(dot(xz, _SLABridgeSwell.xy) - _SLABridgeSwell.z * _SLABridgeTime)
         + _SLABridgeCross.w * sin(dot(xz, _SLABridgeCross.xy) - _SLABridgeCross.z * _SLABridgeTime);
}

#endif
