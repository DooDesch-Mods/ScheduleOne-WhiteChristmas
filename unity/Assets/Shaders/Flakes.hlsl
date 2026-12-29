#ifndef WC_FLAKES_INCLUDED
#define WC_FLAKES_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "SnowField.hlsl"

CBUFFER_START(UnityPerMaterial)
float _Size;
float4 _BoxScale;
float _Share;
float _Kind;
float _Inner;
float _Bright;
CBUFFER_END

// Globals set by the mod (Snow/Snowfall.cs, Snow/StormLamps.cs).
float4 _WC_FlakeBox;    // extent xyz of the box around the camera
float4 _WC_FlakeDrift;  // how far wind and gravity have carried the flakes
float _WC_FlakeHole;    // m around the camera without flakes, the inside of a car
float _WC_FlakeStorm;   // 0 ordinary snowfall .. 1 full storm; at 0 nothing of the storm shows
float4 _WC_FlakeGust;   // xyz how far the storm has carried the flakes on top of that
float4 _WC_FlakeAir;    // xyz wind in m/s, w = 0 lull .. 1 squall
float4 _WC_FlakeFly;    // xyz the same as seen from the moving camera
float4 _WC_FlakeRoll;   // xy m the curtains of snow have moved along and across the wind
#define WC_LAMPS 12     // StormLamps.Most
float _WC_StormLamps;              // 1 while any lamp burns
float4 _WC_StormLampAt[WC_LAMPS];  // xyz, 1 / range squared; negative: no snow of its own around it
float4 _WC_StormLampHue[WC_LAMPS]; // rgb, cosine of the rim of its cone
float4 _WC_StormLampWay[WC_LAMPS]; // xyz where it points, 1 / width of the soft rim
float4 _FogColor;                  // the game's fog

// Along and across the mean wind. Fixed, as a frame that turned with the gusts would swing the curtains around the map.
float2 WC_WindFrame(float2 xz) { return float2(dot(xz, float2(0.8944, 0.4472)), dot(xz, float2(-0.4472, 0.8944))); }

// position = random 0..1 per flake, uv = corner -1..1
struct A { float3 seed : POSITION; float2 corner : TEXCOORD0; };
// shape: xy = how the rim runs in and out, z = share of the fog in the rim, w = where the rim begins
struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; half4 shape : TEXCOORD1; };

// What the lamps around throw on a flake; look = from the camera to it.
float3 WC_StormLight(float3 ws, float3 look)
{
    float3 sum = 0;
    if (_WC_StormLamps < 0.5) return sum;
    [loop] for (int k = 0; k < WC_LAMPS; k++)
    {
        float4 at = _WC_StormLampAt[k], hue = _WC_StormLampHue[k], way = _WC_StormLampWay[k];
        float3 to = at.xyz - ws;
        float far2 = dot(to, to), reach = saturate(1 - far2 * abs(at.w));
        to *= rsqrt(max(far2, 0.0025));
        float cone = saturate((-dot(to, way.xyz) - hue.w) * way.w);
        // Snow lets light through: it is brightest in front of the lamp, which gives the lamp its halo.
        float ahead = saturate(dot(to, look));
        ahead *= ahead;
        sum += hue.rgb * (reach * reach * cone / (1 + far2 * 0.08) * (0.7 + 1.5 * ahead * ahead));
    }
    return sum;
}

// All corners in one spot outside the picture: nothing to draw.
V WC_NoFlake()
{
    V o = (V)0;
    o.pos = float4(2, 2, 2, 1);
    return o;
}

V Vert(A v)
{
    float storm = _WC_FlakeStorm, squall = _WC_FlakeAir.w;
    float3 seed = v.seed, cam = _WorldSpaceCameraPos, box = _WC_FlakeBox.xyz * _BoxScale.xyz;
    bool ground = _Kind > 0.5 && _Kind < 1.5, lamp = _Kind > 1.5;
    float luck = frac(seed.x * 13.7 + seed.z * 7.1);
    // The curtains below raise the share by up to 1.56.
    if (luck > _Share * lerp(1, 1.56, storm)) return WC_NoFlake();

    float3 middle = cam;
    if (lamp)
    {
        int k = min((int)(frac(seed.y * 91.7 + seed.x * 3.3) * WC_LAMPS), WC_LAMPS - 1);
        if (_WC_StormLampAt[k].w <= 0 || dot(_WC_StormLampHue[k].rgb, 1) <= 0.01) return WC_NoFlake();
        middle = _WC_StormLampAt[k].xyz - float3(0, 1.2, 0);
    }

    float speed = 0.75 + 0.5 * frac(seed.x * 71.3);
    // Whole eighths: the mod wraps the way of the storm, and only then does a flake stay where it is.
    float pull = (5 + floor(frac(seed.z * 57.1) * 6)) / 8;
    float3 p = seed * box + _WC_FlakeDrift.xyz * float3(1, speed, 1) + _WC_FlakeGust.xyz * pull;
    p.x += sin(_Time.y * (0.6 + seed.z) + seed.y * 40) * 0.35;
    p.z += cos(_Time.y * (0.5 + seed.x) + seed.z * 40) * 0.35;
    float3 rel = p - middle;
    rel = rel - box * floor(rel / box + 0.5);
    float3 ws = middle + rel;
    // Neighbours swirl together, so that whole sheets of snow roll through the air.
    ws += float3(sin(ws.z * 0.41 + _Time.y * 1.3), sin(ws.x * 0.53 + ws.z * 0.37 + _Time.y * 1.9), sin(ws.x * 0.47 - _Time.y * 1.1))
        * float3(0.35, 0.45, 0.35) * storm;

    float2 roll = WC_WindFrame(ws.xz) - _WC_FlakeRoll.xy;
    float share = _Share, sky = WC_Sky(ws.xz);
    if (ground)
    {
        // Powder that the wind drives low over streets and roofs. Behind a roof edge it keeps the height of the roof for a
        // while, each grain for another distance: a plume that thins out. Two readings each skip poles and cables.
        float2 blow = _WC_FlakeAir.xz * rsqrt(max(dot(_WC_FlakeAir.xz, _WC_FlakeAir.xz), 0.01));
        float leap = frac(seed.y * 43.3), rise = frac(seed.x * 29.9);
        leap = lerp(0.4, 5.5, leap * leap);
        float here = min(sky, WC_Sky(ws.xz - blow * 0.5));
        float roof = min(WC_Sky(ws.xz - blow * leap), WC_Sky(ws.xz - blow * (leap + 0.5)));
        float bed = _WC_Depth.x * _WC_Amount * 0.8 + 0.05;
        bool plume = roof > here + 0.8;
        ws.y = plume ? roof + bed + (rise - 0.4) * leap * 0.35 : here + bed + rise * rise * rise * lerp(0.35, 1.3, squall);
        // Snakes of snow: long along the wind, narrow across it, winding.
        roll.y += sin(roll.x * 0.3497477) * 0.8;
        float snake = WC_Noise(roll / float2(8, 1)) + 0.6 * WC_Noise(roll / float2(16, 2) + 57.3);
        snake = smoothstep(0.0, 0.32, snake);
        share *= (plume ? lerp(snake, 1, 0.6) : snake) * lerp(0.45, 1.3, squall);
    }
    else
    {
        // Curtains: between two of them the view opens up, inside one it closes.
        float curtain = saturate(0.5 + 1.15 * WC_Noise(roll / float2(16, 32)) + 0.5 * WC_Noise(roll / float2(8, 16) + 31.7));
        share *= lerp(1, lerp(0.35, 1.35, curtain) * lerp(0.7, 1.15, squall), storm);
    }

    float3 look = ws - cam;
    float dist = max(length(look), 0.001);
    look /= dist;
    float a = lamp ? saturate((1 - length(rel) / (box.x * 0.5)) * 3) : saturate((0.5 - max(abs(rel.x) / box.x, abs(rel.z) / box.z)) * 6);
    // Right before the eyes a flake of the storm shrinks instead of turning into a grid of dots.
    float hole = max(_WC_FlakeHole, 0.35);
    a *= saturate((dist - hole) * lerp(2.5, 20, storm));
    if (_Inner > 0) a *= saturate((dist - _Inner) * 0.3);
    // Nothing falls under a roof or into the ground.
    a *= step(sky + 0.04, ws.y);
    if (a <= 0) return WC_NoFlake();

    float3 glow = WC_StormLight(ws, look);
    // Flakes grow in and out where the share changes; those of ordinary snowfall are on or off.
    float size = _Size * (0.6 + 0.8 * frac(seed.y * 31.7)) * saturate((share - luck) * lerp(4000, 14, storm));
    // In the cone of a lamp only: outside it these would be a grey ball.
    if (lamp) size *= saturate(dot(glow, 1) * 1.5);
    if (size <= 0) return WC_NoFlake();
    // Far flakes stand for several, and none gets thinner than a pixel.
    if (_Inner > 0) size *= 1 + saturate((dist - _Inner) / 20) * 0.9;
    if (size > _Size * 0.3) size = max(size, storm * 1.6 * dist / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y));
    size *= lerp(1, 1.12 * smoothstep(-0.15, 1.1, dist - hole), storm);

    // Drawn out by the way a flake goes while the eye catches it, as far as the camera sees that way.
    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
    float2 way = float2(dot(right, _WC_FlakeFly.xyz), dot(up, _WC_FlakeFly.xyz));
    float fast = length(way);
    way = fast > 0.05 ? way / fast : float2(0, -1);
    float3 along = right * way.x + up * way.y, across = up * way.x - right * way.y;
    float drawn = min(fast * 0.011, size * (ground ? 6 : 3)) * saturate(storm * 2.5);

    V o;
    ws += along * v.corner.x * (size + drawn) + across * v.corner.y * size;
    o.pos = TransformWorldToHClip(ws);
    o.uv = v.corner;
    float3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
    // In a storm every flake has its own shade, and with the distance they sink into the fog: that is what gives depth.
    float haze = 0.85 * (1 - exp(-max(dist - 2, 0) * lerp(0.02, 0.05, squall)));
    float3 own = light * float3(1.35, 1.42, 1.55) * _Bright * lerp(0.75, 1.2, frac(seed.z * 83.9)) + 0.02;
    own = lerp(own, _FogColor.rgb, haze) + glow * (1 - haze * 0.5);
    o.colour = half4(lerp(light * 1.05 + 0.02, own, storm), a * 0.9);
    o.shape = half4(frac(seed.x * 51.7) * 2 - 1, frac(seed.y * 67.9) * 2 - 1, 0.3 * storm, lerp(0.45, 0.6, storm));
    return o;
}

// The colour of a pixel. As see-through as a soft dot, in a pattern of whole and missing pixels.
half3 WC_Flake(V i)
{
    float2 q = i.uv;
    float d = length(q);
    // A lopsided lump instead of an oval. It only ever cuts away, so the quad never shows its own edge.
    float lump = i.shape.x * (q.x * q.x - q.y * q.y) + i.shape.y * (q.x * q.x * q.x - 3 * q.x * q.y * q.y);
    d *= 1 + i.shape.z * 0.5 * max(0, 1 + 0.7 * lump);
    half a = saturate(i.colour.a * 1.2 * smoothstep(1.0, i.shape.w, d));
    float pattern = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));
    clip(a - max(pattern, 0.01));
    // The rim takes on the fog, which looks soft where dots alone would look torn.
    return lerp(i.colour.rgb, _FogColor.rgb, i.shape.z * smoothstep(0.4, 1.0, d));
}

#endif
