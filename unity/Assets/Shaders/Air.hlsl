#ifndef WC_AIR_INCLUDED
#define WC_AIR_INCLUDED

// What all snow in the air shares: where the wind takes it, how far it gets under a cover, and what light it takes.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "SnowField.hlsl"

// Globals set by the mod (Snow/Snowfall.cs, Snow/Mist.cs, Snow/StormLamps.cs).
float4 _WC_FlakeBox;    // extent xyz of the box around the camera
float4 _WC_FlakeDrift;  // how far wind and gravity have carried the flakes
float _WC_FlakeHole;    // m around the camera without flakes, the inside of a car
float _WC_FlakeStorm;   // 0 ordinary snowfall .. 1 full storm
float4 _WC_FlakeGust;   // xyz how far the storm has carried the flakes on top of that
float4 _WC_FlakeAir;    // xyz wind in m/s, w = 0 lull .. 1 squall
float4 _WC_FlakeFly;    // xyz the same as seen from the moving camera
float4 _WC_FlakeRoll;   // xy m the veils of snow have moved along and across the wind
float4 _WC_Haze;        // x = how much of the view a metre of air takes, y = 0 the game draws the fog .. 1 the storm does
float4 _WC_HazeTint;    // rgb of the game's fog
#define WC_LAMPS 12     // StormLamps.Most
float _WC_StormLamps;              // 1 while any lamp burns
float4 _WC_StormLampAt[WC_LAMPS];  // xyz, 1 / range squared; negative: no snow of its own around it
float4 _WC_StormLampHue[WC_LAMPS]; // rgb, cosine of the rim of its cone
float4 _WC_StormLampWay[WC_LAMPS]; // xyz where it points, 1 / width of the soft rim

TEXTURE2D(_WC_RoomNear);   // rooms of the game over a spot: x = their lowest point, negated, y = their highest; zw the same for those below the ground
float4 _WC_Shut[8];        // shafts with a shut lid: xz, height of the lid, 1

// Whether a spot lies inside a room of the game, or down a shaft whose lid is shut. No flake and no haze gets there,
// whatever the height map makes of the walls and the roof.
bool WC_Indoors(float3 ws)
{
    [unroll] for (int k = 0; k < 8; k++)
    {
        float4 s = _WC_Shut[k];
        if (s.w > 0.5 && ws.y < s.z && all(abs(ws.xz - s.xy) < 0.85)) return true;
    }
    if (!WC_IsNear(ws.xz)) return false;
    float4 room = SAMPLE_TEXTURE2D_LOD(_WC_RoomNear, sampler_point_clamp_wc, (ws.xz - _WC_NearRect.xy) * _WC_NearRect.w, 0);
    return ws.y > -room.x && ws.y < room.y || ws.y > -room.z && ws.y < room.w;
}

// Along and across the mean wind. Fixed, as a frame that turned with the gusts would swing the veils around the map.
float2 WC_WindFrame(float2 xz) { return float2(dot(xz, float2(0.8944, 0.4472)), dot(xz, float2(-0.4472, 0.8944))); }

// Where a flake is, seen from the middle of its box. seed = random 0..1.
float3 WC_FlakeAt(float3 seed, float3 box, float3 middle)
{
    float speed = 0.75 + 0.5 * frac(seed.x * 71.3);
    // Whole eighths: the mod wraps the way of the storm, and only then does a flake stay where it is.
    float pull = (5 + floor(frac(seed.z * 57.1) * 6)) / 8;
    float3 p = seed * box + _WC_FlakeDrift.xyz * float3(1, speed, 1) + _WC_FlakeGust.xyz * pull;
    p.x += sin(_Time.y * (0.6 + seed.z) + seed.y * 40) * 0.35;
    p.z += cos(_Time.y * (0.5 + seed.x) + seed.z * 40) * 0.35;
    float3 rel = p - middle;
    return rel - box * floor(rel / box + 0.5);
}

// 0..1, how thick the snow is in the veils that the wind drives over the map. Flakes and haze use the same ones.
float WC_Veil(float2 xz)
{
    float2 roll = WC_WindFrame(xz) - _WC_FlakeRoll.xy;
    return saturate(0.5 + 1.15 * WC_Noise(roll / float2(16, 32)) + 0.5 * WC_Noise(roll / float2(8, 16) + 31.7));
}

// 0..1, streams of powder that run low over the ground: long along the wind, narrow across it, winding.
float WC_Snake(float2 xz)
{
    float2 roll = WC_WindFrame(xz) - _WC_FlakeRoll.xy;
    roll.y += sin(roll.x * 0.3497477) * 0.8;
    float streams = WC_Noise(roll / float2(8, 1)) + 0.6 * WC_Noise(roll / float2(16, 2) + 57.3);
    // Each stream is made of fine threads.
    return smoothstep(-0.05, 0.75, streams + 0.45 * WC_Noise(roll / float2(4, 0.25) + 11.9));
}

float2 WC_Downwind() { return _WC_FlakeAir.xz * rsqrt(max(dot(_WC_FlakeAir.xz, _WC_FlakeAir.xz), 0.01)); }

// The ground under a cover, unblended: a mix of a room and the street in front of it would be neither.
float4 WC_Low(float2 xz)
{
    return SAMPLE_TEXTURE2D_LOD(_WC_LowNear, sampler_point_clamp_wc, (xz - _WC_NearRect.xy) * _WC_NearRect.w, 0);
}

// How high the air under a cover is open. The map only knows the lowest floor and the topmost roof. Below a bridge and a
// canopy nothing is in between; in a passage through a taller house there are rooms above it.
float WC_Headroom(float4 low, float sky)
{
    float top = sky - low.x;
    return low.w < 0 || top < 7 || low.z < 0.5 ? top : 3.2;
}

// Whether what covers a spot carries a road on top. Driven snow gets in under bridges only: any other roof belongs to a
// building or a canopy, and many buildings have no room box that would keep it out.
bool WC_Bridge(float2 xz)
{
    return SAMPLE_TEXTURE2D_LOD(_WC_SkyNear, sampler_point_clamp_wc, (xz - _WC_NearRect.xy) * _WC_NearRect.w, 0).y > 0.5;
}

// Metres to the open sky for air below a bridge, 10 under every other cover and in the ground.
float WC_Shelter(float3 ws, float4 low, float sky)
{
    float above = ws.y - low.x;
    return low.z <= 0 || low.z >= WC_COVERED_MAX || above < -0.05 || above > WC_Headroom(low, sky) || !WC_Bridge(ws.xz) ? 10 : low.z;
}

// Metres against the wind to the open sky, -1 when nothing is open within reach or a roof that is no bridge comes first.
float WC_Upwind(float3 ws, float reach)
{
    float2 back = -WC_Downwind();
    int roofed = 0;
    [loop] for (int i = 1; i <= 16; i++)
    {
        float d = i * reach / 16;
        float2 at = ws.xz + back * d;
        if (WC_Sky(at) < ws.y + 0.3) return d;
        // One sample alone is a beam or a joint of the deck.
        roofed = WC_IsNear(at) && !WC_Bridge(at) ? roofed + 1 : 0;
        if (roofed > 1) break;
    }
    return -1;
}

// Share of the driven snow that gets to a spot: all of it under the open sky, less and less under a bridge, none under a
// roof. sky = WC_Sky there.
float WC_BlownIn(float3 ws, float sky)
{
    if (WC_Indoors(ws)) return 0;
    if (ws.y > sky + 0.04) return 1;
    if (!WC_IsNear(ws.xz)) return 0;
    float4 low = WC_Low(ws.xz);
    float inside = WC_Shelter(ws, low, sky);
    if (inside >= WC_COVERED_MAX) return 0;
    // It comes in from the windward side only and thins out on its way: nothing starts again from the lee side.
    float reach = clamp(length(_WC_FlakeAir.xz) * 1.6, 9.0, 13.0);
    float way = WC_Upwind(ws, reach);
    if (way < 0) return 0;
    // Ragged, as the snow on the ground is: gusts carry it further in at one spot than at the next.
    float2 gust = ws.xz + _Time.y * 0.6 * WC_Downwind();
    float ragged = WC_Noise(gust * 0.35 + ws.y * 0.23) + 0.5 * WC_Noise(gust * 1.1 - ws.y * 0.7);
    inside = max(way - 0.8 + ragged * 2.5, 0);
    float share = saturate(1 - inside / reach);
    // It keeps falling on its way in, so the snow under a cover ends in a slope.
    float slope = WC_Headroom(low, sky) + 0.5 - inside * 0.4 - (ws.y - low.x);
    return share * saturate(slope);
}

// The light on snow in the air, paler than the sky it comes from: every flake sees snow all around.
float3 WC_SnowLight()
{
    float3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
    return lerp(light, dot(light, float3(0.3, 0.45, 0.25)), 0.6);
}

// Air full of snow. It is bright, nearly as bright as the snow on the ground: that takes the view, not darkness.
float3 WC_HazeColour()
{
    return lerp(_WC_HazeTint.rgb, WC_SnowLight() * lerp(1.35, 1.5, _WC_FlakeAir.w), saturate(_WC_FlakeStorm * 1.6));
}

// What one lamp throws on snow at a spot; look = from the camera to it.
float3 WC_OneLamp(int k, float3 ws, float3 look)
{
    float4 at = _WC_StormLampAt[k], hue = _WC_StormLampHue[k], way = _WC_StormLampWay[k];
    float3 to = at.xyz - ws;
    float far2 = dot(to, to), reach = saturate(1 - far2 * abs(at.w));
    to *= rsqrt(max(far2, 0.0025));
    float cone = saturate((-dot(to, way.xyz) - hue.w) * way.w);
    // Snow lets light through: it is brightest in front of the lamp, which gives the lamp its halo.
    float ahead = saturate(dot(to, look));
    ahead *= ahead;
    return hue.rgb * (reach * reach * cone / (1 + far2 * 0.08) * (0.7 + 1.5 * ahead * ahead));
}

#endif
