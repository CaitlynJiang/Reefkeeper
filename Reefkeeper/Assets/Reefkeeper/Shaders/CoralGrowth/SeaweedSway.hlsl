#ifndef REEFKEEPER_SEAWEED_SWAY_INCLUDED
#define REEFKEEPER_SEAWEED_SWAY_INCLUDED

// Current sway shared by the seaweed ("Lit Sway") and what grows on it (glow kelp seeds).
// Declare _SwayAmount, _SwaySpeed, _Flutter, _SwayDir and _SwayHeight before including.
//
// ws:     the vertex's world position before swaying
// origin: world position of the plant's root (sets the phase, so neighbouring plants move out of step)
// h:      sway weight, 0 at the root and 1 at the tip
// phase:  per-plant phase, 0..1
// Returns the world position after the current has pushed it: a slow lean plus a small flutter,
// both growing toward the tip; the tip dips a little so blades keep their length.
float3 SeaweedSwayWS(float3 ws, float3 origin, float h, float phase)
{
    h = saturate(h);
    float t = _Time.y * _SwaySpeed;
    float ph = phase * 6.2831 + dot(origin.xz, float2(0.7, 1.3));
    float2 lean = float2(sin(t + ph), cos(t * 0.83 + ph * 1.3) * 0.6) + _SwayDir.xy * 0.6;
    float flutter = sin(t * 2.7 + h * 5.0 + ph * 3.0);
    float2 off = lean * _SwayAmount * h * h + flutter * _Flutter * h * float2(0.6, 0.8);
    ws.xz += off;
    ws.y -= dot(off, off) * 0.5 / max(_SwayHeight, 0.05);
    return ws;
}

#endif
