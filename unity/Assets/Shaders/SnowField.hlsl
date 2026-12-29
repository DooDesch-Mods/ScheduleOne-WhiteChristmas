#ifndef WC_SNOWFIELD_INCLUDED
#define WC_SNOWFIELD_INCLUDED

#include "Noise.hlsl"

// Globals set by the mod (Snow/SnowField.cs, Snow/Tracks.cs). Rects are (originX, originZ, size, 1/size) in world metres.
TEXTURE2D(_WC_HeightFar);
TEXTURE2D(_WC_HeightNear);
TEXTURE2D(_WC_SkyFar);     // height of whatever is highest, buildings and props included
TEXTURE2D(_WC_SkyNear);
TEXTURE2D(_WC_LowNear);    // ground under covers: height, road, m from the open sky, the same or -1 below a bridge deck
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
float4 _WC_Yellow[16]; // yellow patches near the camera: x, z, radius, seed
float _WC_YellowCount;

#define WC_EDGE_RANGE 0.4  // m, the farthest an edge is looked for
#define WC_LIP 0.17        // m over which snow rounds off towards a drop
#define WC_STRIP 0.45      // m that the snow below a deck goes on under the open snow next to it
#define WC_UNDER 1.4       // m that wind blows snow in under a cover
#define WC_COVERED_MAX 9.5 // m under a cover up to which the ground is known

#define WC_SAMPLE(tex, uv) SAMPLE_TEXTURE2D_LOD(tex, sampler_linear_clamp_wc, uv, 0)

bool WC_Inside(float4 rect, float2 xz, float margin)
{
    float2 p = xz - rect.xy;
    return all(p > margin) && all(p < rect.z - margin);
}

bool WC_IsNear(float2 xz) { return _WC_Texel.w > 0.5 && WC_Inside(_WC_NearRect, xz, 1.0); }

// x = height of the topmost ground, y = 1 on roads. Buildings and props are not in it.
float2 WC_Ground(float2 xz)
{
    if (WC_IsNear(xz)) return WC_SAMPLE(_WC_HeightNear, (xz - _WC_NearRect.xy) * _WC_NearRect.w).xy;
    return WC_SAMPLE(_WC_HeightFar, (xz - _WC_FarRect.xy) * _WC_FarRect.w).xy;
}

// The ground a layer lies on: 0 = the topmost one, 1 = the one below bridges.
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

// Metres to the open sky for ground of a layer, 10 when there is no way out.
float WC_Covered(float2 xz, float layer)
{
    if (WC_IsNear(xz))
    {
        float2 uv = (xz - _WC_NearRect.xy) * _WC_NearRect.w;
        float4 s = WC_SAMPLE(_WC_LowNear, uv);
        if (layer > 0.5) return s.z;
        // A slot in a deck shows the ground below as the top one. Blended with the open deck beside it, it would pass for
        // open at the rims and collect snow in two lines, so the texels themselves count too.
        float covered = max(s.w, 0);
        float texel = 1.0 / 1024; // Cover.Resolution
        for (int i = 0; i < 4; i++)
            covered = max(covered, SAMPLE_TEXTURE2D_LOD(_WC_LowNear, sampler_point_clamp_wc, uv + float2(i & 1 ? texel : -texel, i & 2 ? texel : -texel), 0).w);
        return covered;
    }
    float2 uv = (xz - _WC_FarRect.xy) * _WC_FarRect.w;
    return WC_SAMPLE(_WC_SkyFar, uv).x > WC_SAMPLE(_WC_HeightFar, uv).x + 0.6 ? 10 : 0;
}

// True where nothing is above a point; one texel of tolerance keeps the edges of the object itself open.
bool WC_Open(float3 ws)
{
    bool near_ = WC_IsNear(ws.xz);
    float4 rect = near_ ? _WC_NearRect : _WC_FarRect;
    float t = (near_ ? _WC_Texel.y : _WC_Texel.x) * 0.8, sky = 1e6;
    [unroll] for (int k = 0; k < 4; k++)
    {
        float2 uv = (ws.xz + float2((k & 1) ? t : -t, (k & 2) ? t : -t) - rect.xy) * rect.w;
        sky = min(sky, near_ ? SAMPLE_TEXTURE2D_LOD(_WC_SkyNear, sampler_point_clamp_wc, uv, 0).x : SAMPLE_TEXTURE2D_LOD(_WC_SkyFar, sampler_point_clamp_wc, uv, 0).x);
    }
    return sky < ws.y + (near_ ? 0.22 : 0.6);
}

// Height of whatever is highest at a spot.
float WC_Sky(float2 xz)
{
    if (WC_IsNear(xz)) return SAMPLE_TEXTURE2D_LOD(_WC_SkyNear, sampler_point_clamp_wc, (xz - _WC_NearRect.xy) * _WC_NearRect.w, 0).x;
    return SAMPLE_TEXTURE2D_LOD(_WC_SkyFar, sampler_point_clamp_wc, (xz - _WC_FarRect.xy) * _WC_FarRect.w, 0).x;
}

float WC_GroundTexel(float2 xz) { return WC_IsNear(xz) ? _WC_Texel.y : _WC_Texel.x; }

// Track maps at a spot: pressed down, pushed-up rim, carried snow (each 0..1), height of the track + 100.
float4 WC_Track(float2 xz)
{
    float4 v = 0;
    if (WC_Inside(_WC_TrackFarRect, xz, 0.5))
    {
        float2 p = (xz - _WC_TrackFarRect.xy) * _WC_TrackFarRect.w, e = min(p, 1 - p);
        v = WC_SAMPLE(_WC_TrackFar, p);
        v.xyz *= saturate(min(e.x, e.y) * 12.0);
    }
    if (WC_Inside(_WC_TrackNearRect, xz, 0.1))
    {
        float2 p = (xz - _WC_TrackNearRect.xy) * _WC_TrackNearRect.w, e = min(p, 1 - p);
        float4 fine = WC_SAMPLE(_WC_TrackNear, p);
        v = float4(lerp(v.xyz, fine.xyz, saturate(min(e.x, e.y) * 12.0)), max(v.w, fine.w));
    }
    return v;
}

// x = pressed down 0..1, y = pushed-up rim 0..1, z = snow carried here by wheels and boots 0..1
float3 WC_Pressed(float2 xz) { return WC_Track(xz).xyz; }

// The same for snow on things: tracks on another floor do not count.
float3 WC_PressedAt(float3 ws)
{
    float4 v = WC_Track(ws.xz);
    return abs(v.w - 100 - ws.y) < 0.6 ? v.xyz : 0;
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

// 1 where a bridge deck lies within <reach> metres of a spot, 0 further out.
float WC_Deck(float2 xz, float reach)
{
    float deck = 0;
    [unroll] for (int k = 0; k < 8; k++)
    {
        float a = k * 0.78539816;
        deck = max(deck, -WC_SAMPLE(_WC_LowNear, (xz + float2(cos(a), sin(a)) * reach - _WC_NearRect.xy) * _WC_NearRect.w).w);
    }
    return saturate(deck);
}

float WC_Round(float x) { x = 1 - saturate(x); return sqrt(saturate(1 - x * x)); }

// How yellow the snow is, 0..1: a puddle with frayed borders and a trail of drops that leads away from it.
float WC_Yellow(float2 xz)
{
    float most = 0;
    int count = (int)_WC_YellowCount;
    [loop] for (int k = 0; k < count; k++)
    {
        float4 y = _WC_Yellow[k];
        float2 d = xz - y.xy;
        float far_ = length(d) / y.z;
        if (far_ > 3.4) continue;
        float2 way = float2(cos(y.w), sin(y.w));
        float fray = WC_Noise(xz * 7.0) * 0.45 + WC_Noise(xz * 23.0) * 0.22;
        float along = dot(d, way) / y.z, across = dot(d, float2(-way.y, way.x)) / y.z;
        float pool = 1 - smoothstep(0.35, 1.0, length(float2(along * 0.8, across * 1.15)) + fray);
        float drops = (1 - smoothstep(0.1, 0.3, abs(across + 0.35 * sin(along * 3.1 + y.w * 5)) + fray * 0.4))
            * smoothstep(0.12, 0.3, WC_Noise(xz * 15.0 + y.w)) * step(0, along) * saturate(3.0 - along);
        most = max(most, max(pool, drops * 0.75));
    }
    return most;
}

// Snow thickness above a layer's surface. It runs out to nothing at every edge, so the sheet is closed there.
// drift is WC_Drift at the same spot.
float WC_Thickness(float2 xz, float road, float3 pressed, float layer, float drift)
{
    float3 e = WC_Edge(xz);
    float depth = lerp(_WC_Depth.x, _WC_Depth.y, saturate(road)) * (0.6 + 0.8 * drift);
    float carried = 0, covered = WC_Covered(xz, layer);
    if (layer < 0.5)
    {
        depth *= WC_Round(e.x / WC_LIP);
        // Wind heaps snow up against whatever stands in it, and right at its foot there is a small hollow.
        // Warm when it landed: it sank in and left holes.
        if (_WC_YellowCount > 0)
        {
            float sunk = WC_Yellow(xz);
            depth *= 1 - sunk * (0.4 + 0.45 * smoothstep(0.05, 0.35, WC_Noise(xz * 31.0)));
        }
        depth *= 1 + smoothstep(WC_EDGE_RANGE, 0.12, e.z) * (0.45 + 0.5 * WC_Noise(xz * 1.7)) - smoothstep(0.07, 0.0, e.z) * 0.5;
    }
    if (covered > 0)
    {
        // The wind carries less and less snow in, in uneven tongues; wheels and boots bring in lumps of it.
        float tongues = WC_Noise(WC_Turn(xz) * 0.9) * 0.9 + WC_Noise(xz * 3.3) * 0.35;
        float in_ = saturate(covered / WC_UNDER + tongues * saturate(covered * 1.6));
        depth *= (1 - in_) * (1 - in_);
        float lumps = WC_Noise(xz * 9.0) * 0.9 + WC_Noise(xz * 27.0) * 0.6;
        carried = saturate(pressed.z * 1.9 - 0.3 + lumps) * (0.35 + 0.65 * pressed.z) * 0.05 * step(covered, WC_COVERED_MAX);
    }
    float t = depth * (1 - pressed.x) + _WC_Depth.z * pressed.y * (1 - pressed.x) * saturate(depth / 0.03) + carried;
    float melted = saturate(e.y * 1.25 + WC_Noise(xz * 2.7) * 0.35 * e.y);
    return t * WC_Round(1 - melted) * _WC_Amount;
}

float WC_Thickness(float2 xz, float road, float3 pressed, float layer) { return WC_Thickness(xz, road, pressed, layer, WC_Drift(xz)); }

#endif
