#ifndef REEFKEEPER_GLOW_SEED_SWAY_INCLUDED
#define REEFKEEPER_GLOW_SEED_SWAY_INCLUDED

// Motion of a glow kelp seed bunch: each bulb swings a little on its own stalk (UV2.x = 0 at the
// node .. 1 at the bulb tip), then the whole bunch rides the stipe's sway at the height where it
// hangs. GlowKelpSeed sets _SwayWeight, _SwayPhase, _SwayRoot and copies the stipe's sway settings.
// Declare those, _PodWobble and the SeaweedSway.hlsl properties before including.
#include "SeaweedSway.hlsl"

float3 GlowSeedWS(float3 positionOS, float swing)
{
    float3 ws = TransformObjectToWorld(positionOS);
    float3 node = TransformObjectToWorld(float3(0, 0, 0));
    float3 d = ws - node;
    // each bulb gets its own beat from its direction off the node
    float own = _Time.y * 1.6 + _SwayPhase * 6.2831 + atan2(d.z, d.x) * 2.0;
    float s = saturate(swing);
    ws.xz += float2(sin(own), cos(own * 1.17 + 0.6)) * _PodWobble * s * s;
    return SeaweedSwayWS(ws, _SwayRoot.xyz, _SwayWeight, _SwayPhase);
}

#endif
