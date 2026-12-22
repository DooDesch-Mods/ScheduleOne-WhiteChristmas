#ifndef WC_SNOWFIELD_INCLUDED
#define WC_SNOWFIELD_INCLUDED

#include "Noise.hlsl"

// Globals set by the mod (Snow/SnowField.cs, Snow/Tracks.cs). Rects are (originX, originZ, size, 1/size) in world metres.
TEXTURE2D(_WC_HeightFar);
TEXTURE2D(_WC_HeightNear);
TEXTURE2D(_WC_LowNear);    // the same ground carried on under roofs and bridges: height, road, m from the open sky
TEXTURE2D(_WC_EdgeNear);   // m to a drop, melted 0..1, m to something higher
TEXTURE2D(_WC_TrackNear);
TEXTURE2D(_WC_TrackFar);
SAMPLER(sampler_linear_clamp_wc);
SAMPLER(sampler_point_clamp_wc);

float4 _WC_FarRect;
float4 _WC_NearRect;
float4 _WC_TrackNearRect;
float4 _WC_TrackFarRect;
float4 _WC_Texel;      // far texel in m, near texel in m, track texel in m, 1 when the near map is valid
float4 _WC_Depth;      // snow depth on ground, on roads, rim height, unused
float _WC_Amount;      // 0 no snow .. 1 full depth

#define WC_EDGE_RANGE 0.4  // m, the farthest an edge is looked for
#define WC_LIP 0.17        // m over which snow rounds off towards a drop
#define WC_UNDER 1.4       // m that wind blows snow in under a cover
#define WC_COVERED_MAX 9.5 // m under a cover up to which the ground is known

#define WC_SAMPLE(tex, uv) SAMPLE_TEXTURE2D_LOD(tex, sampler_linear_clamp_wc, uv, 0)

bool WC_Inside(float4 rect, float2 xz, float margin)
{
    float2 p = xz - rect.xy;
    return all(p > margin) && all(p < rect.z - margin);
}

bool WC_IsNear(float2 xz) { return _WC_Texel.w > 0.5 && WC_Inside(_WC_NearRect, xz, 1.0); }

// x = height of the open-sky surface, y = 1 on roads
float2 WC_Ground(float2 xz)
{
    if (WC_IsNear(xz)) return WC_SAMPLE(_WC_HeightNear, (xz - _WC_NearRect.xy) * _WC_NearRect.w).xy;
    return WC_SAMPLE(_WC_HeightFar, (xz - _WC_FarRect.xy) * _WC_FarRect.w).xy;
}

// The surface a layer lies on: 0 = everything seen from the sky, 1 = the lower ground that goes on under edges.
float2 WC_Base(float2 xz, float layer)
{
    if (layer > 0.5 && WC_IsNear(xz)) return WC_SAMPLE(_WC_LowNear, (xz - _WC_NearRect.xy) * _WC_NearRect.w).xy;
    return WC_Ground(xz);
}

float3 WC_Edge(float2 xz)
{
    if (!WC_IsNear(xz)) return float3(WC_EDGE_RANGE, 0, WC_EDGE_RANGE);
    return WC_SAMPLE(_WC_EdgeNear, (xz - _WC_NearRect.xy) * _WC_NearRect.w).xyz;
}

float WC_Covered(float2 xz) { return WC_IsNear(xz) ? WC_SAMPLE(_WC_LowNear, (xz - _WC_NearRect.xy) * _WC_NearRect.w).z : 0; }

float WC_GroundTexel(float2 xz) { return WC_IsNear(xz) ? _WC_Texel.y : _WC_Texel.x; }

// x = pressed down 0..1, y = pushed-up rim 0..1, z = snow carried here by wheels and boots 0..1
float3 WC_Pressed(float2 xz)
{
    float3 v = 0;
    if (WC_Inside(_WC_TrackFarRect, xz, 0.5))
    {
        float2 p = (xz - _WC_TrackFarRect.xy) * _WC_TrackFarRect.w, e = min(p, 1 - p);
        v = WC_SAMPLE(_WC_TrackFar, p).xyz * saturate(min(e.x, e.y) * 12.0);
    }
    if (WC_Inside(_WC_TrackNearRect, xz, 0.1))
    {
        float2 p = (xz - _WC_TrackNearRect.xy) * _WC_TrackNearRect.w, e = min(p, 1 - p);
        v = lerp(v, WC_SAMPLE(_WC_TrackNear, p).xyz, saturate(min(e.x, e.y) * 12.0));
    }
    return v;
}

// Wind-blown shape of the untouched snow, about 0..1.
float WC_Drift(float2 xz)
{
    float2 p = WC_Turn(xz), q = WC_Turn(p * 1.93 + 11.3);
    float2 warp = float2(WC_Noise(p * 0.21), WC_Noise(p * 0.21 + 53.7));
    float swell = WC_Noise(p * 0.13 + warp);
    float dune = WC_Noise(q * float2(0.22, 0.6) + warp * 2.0);
    float small = WC_Noise(WC_Turn(q) * 0.9 + warp * 3.0);
    return saturate(0.5 + swell * 0.55 + dune * 0.35 + small * 0.12);
}

float WC_Round(float x) { x = 1 - saturate(x); return sqrt(saturate(1 - x * x)); }

// Snow thickness above a layer's surface. It runs out to nothing at every edge, so the sheet is closed there.
float WC_Thickness(float2 xz, float road, float3 pressed, float layer)
{
    float3 e = WC_Edge(xz);
    float depth = lerp(_WC_Depth.x, _WC_Depth.y, saturate(road)) * (0.6 + 0.8 * WC_Drift(xz));
    float carried = 0, covered = layer > 0.5 ? WC_Covered(xz) : 0;
    if (covered > 0)
    {
        // The wind carries less and less snow in, in uneven tongues; wheels and boots bring in lumps of it.
        float tongues = WC_Noise(WC_Turn(xz) * 0.9) * 0.9 + WC_Noise(xz * 3.3) * 0.35;
        float in_ = saturate(covered / WC_UNDER + tongues * saturate(covered * 1.6));
        depth *= (1 - in_) * (1 - in_);
        float lumps = WC_Noise(xz * 9.0) * 0.9 + WC_Noise(xz * 27.0) * 0.6;
        carried = saturate(pressed.z * 1.5 - 0.45 + lumps) * pressed.z * 0.035 * step(covered, WC_COVERED_MAX);
    }
    else depth *= WC_Round(e.x / WC_LIP);
    float t = depth * (1 - pressed.x) + _WC_Depth.z * pressed.y * (1 - pressed.x) * saturate(depth / 0.03) + carried;
    float melted = saturate(e.y * 1.25 + WC_Noise(xz * 2.7) * 0.35 * e.y);
    return t * WC_Round(1 - melted) * _WC_Amount;
}

#endif
