// Coral bites (CoralGrowth.Bite), shared by Lit Coral and Coral Outline. Object space, so a bite rides
// along with the coral. Set per renderer through a MaterialPropertyBlock; radius 0 = unused slot.
#ifndef REEF_CORAL_BITE_INCLUDED
#define REEF_CORAL_BITE_INCLUDED

float4 _CoralBite[4];      // xyz: centre (on the surface), w: radius
float4 _CoralBiteDir[4];   // xyz: into the coral (unit)
float4 _CoralTugPoint;     // xyz: where a beak holds the coral, w: 1 while it is being tugged
float4 _CoralTugOffset;    // xyz: how far that point is pulled

// A tugged coral bends from its base (the origin) toward the held point; the held branch bends most.
float3 CoralTug(float3 p)
{
    if (_CoralTugPoint.w <= 0) return 0;
    float3 grip = _CoralTugPoint.xyz;
    float along = saturate(dot(p, grip) / max(dot(grip, grip), 1e-6));
    float close = saturate(1.2 - length(p - grip) / max(length(grip), 1e-3) * 1.6);
    return _CoralTugOffset.xyz * along * along * lerp(0.55, 1.0, close);
}

// Distance from a bite in radii (below 1 = bitten). The sphere's outer cap is left out: the bitten branch
// has no surface there, only a neighbouring branch could, and it must not be dragged along.
float CoralBiteDistance(float3 p, int i)
{
    float3 q = (p - _CoralBite[i].xyz) / max(_CoralBite[i].w, 1e-5);
    return dot(q, _CoralBiteDir[i].xyz) < -0.4 ? 10.0 : length(q);
}

// Whatever lies inside a bite is pushed inward onto the sphere's far side: a clean concave scoop.
float3 CoralBiteCut(float3 p)
{
    [unroll] for (int i = 0; i < 4; i++)
    {
        float r = _CoralBite[i].w;
        if (r > 0 && CoralBiteDistance(p, i) < 1)
        {
            float3 q = p - _CoralBite[i].xyz;
            float b = dot(q, _CoralBiteDir[i].xyz);
            p += _CoralBiteDir[i].xyz * (sqrt(max(b * b - dot(q, q) + r * r, 0)) - b);
        }
    }
    return p;
}

// For a point of the uncut surface. x: 1 inside a bite, y: 1 on the rim just outside, fading out.
// normalOS becomes the scoop's normal inside a bite.
float2 CoralBiteMask(float3 p, inout float3 normalOS)
{
    float2 mask = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        if (_CoralBite[i].w > 0)
        {
            float d = CoralBiteDistance(p, i);
            if (d < 1)
            {
                mask.x = 1;
                normalOS = normalize(_CoralBite[i].xyz - CoralBiteCut(p) + 1e-5);
            }
            mask.y = max(mask.y, 1 - smoothstep(1.0, 1.18, d));
        }
    }
    return mask;
}

// Outline shells: drop what lies inside a bite. Moving their few vertices would smear the line instead.
void CoralBiteClip(float3 p)
{
    [unroll] for (int i = 0; i < 4; i++)
        if (_CoralBite[i].w > 0) clip(CoralBiteDistance(p, i) - 1);
}
#endif
