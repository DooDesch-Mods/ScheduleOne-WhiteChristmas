// The flakes of a snowstorm: very many fine specks that the wind draws into thin strokes, powder low over the streets,
// what swirls in the light of the lamps, and a few large soft ones right before the eyes. Truly see-through, which only
// works because StormHaze.shader has taken over the fog by then: the game's would paint over them where the sky is behind.
Shader "WhiteChristmas/StormFlakes"
{
    Properties
    {
        _Size ("Flake size", Float) = 0.007
        _BoxScale ("Share of the box around the camera", Vector) = (1, 1, 1, 0)
        _Share ("Share of the flakes", Float) = 0
        _Kind ("0 = driven, 1 = blown low over streets and roofs, 2 = around lamps, 3 = right before the eyes", Float) = 0
        _Inner ("m around the camera left to the other layers", Float) = 0
        _Alpha ("Opacity", Float) = 0.9
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+801" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha, Zero One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Air.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float _Size;
            float4 _BoxScale;
            float _Share;
            float _Kind;
            float _Inner;
            float _Alpha;
            CBUFFER_END

            // position = random 0..1 per flake, uv = corner -1..1
            struct A { float3 seed : POSITION; float2 corner : TEXCOORD0; };
            // shape: xy = place of its own in the noise, z = 1 for a large ragged flake
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 colour : COLOR; float3 shape : TEXCOORD1; };

            // All corners in one spot outside the picture: nothing to draw.
            V Nothing()
            {
                V o = (V)0;
                o.pos = float4(2, 2, 2, 1);
                return o;
            }

            V Vert(A v)
            {
                float storm = _WC_FlakeStorm, squall = _WC_FlakeAir.w;
                float3 seed = v.seed, cam = _WorldSpaceCameraPos, box = _WC_FlakeBox.xyz * _BoxScale.xyz;
                bool ground = _Kind > 0.5 && _Kind < 1.5, lamp = _Kind > 1.5 && _Kind < 2.5, close = _Kind > 2.5;
                float luck = frac(seed.x * 13.7 + seed.z * 7.1);
                // The veils below raise the share by up to 1.56.
                if (luck > _Share * 1.56) return Nothing();

                float3 middle = cam;
                if (lamp)
                {
                    int k = min((int)(frac(seed.y * 91.7 + seed.x * 3.3) * WC_LAMPS), WC_LAMPS - 1);
                    if (_WC_StormLampAt[k].w <= 0 || dot(_WC_StormLampHue[k].rgb, 1) <= 0.01) return Nothing();
                    middle = _WC_StormLampAt[k].xyz - float3(0, 1.2, 0);
                }
                float3 rel = WC_FlakeAt(seed, box, middle), ws = middle + rel;
                // Neighbours swirl together, so that whole sheets of snow roll through the air.
                ws += float3(sin(ws.z * 0.41 + _Time.y * 1.3), sin(ws.x * 0.53 + ws.z * 0.37 + _Time.y * 1.9), sin(ws.x * 0.47 - _Time.y * 1.1))
                    * float3(0.35, 0.45, 0.35) * storm;

                // Most flakes lie outside the picture. Blown powder only gets its height below.
                if (!ground)
                {
                    float4 there = TransformWorldToHClip(ws);
                    if (any(abs(there.xy) > there.w * 1.05 + 0.6)) return Nothing();
                }

                float share = _Share, sky = WC_Sky(ws.xz);
                if (ground)
                {
                    // Powder that the wind drives low over streets and roofs. Behind a roof edge it keeps the height of the
                    // roof for a while, each grain for another distance: a plume that thins out. Two readings each skip
                    // poles and cables.
                    float2 blow = WC_Downwind();
                    float leap = frac(seed.y * 43.3), rise = frac(seed.x * 29.9);
                    leap = lerp(0.4, 5.5, leap * leap);
                    float bed = _WC_Depth.x * _WC_Amount * 0.8 + 0.05;
                    float hop = rise * rise * rise * lerp(0.35, 1.3, squall);
                    float4 low = WC_IsNear(ws.xz) ? WC_Low(ws.xz) : 0;
                    if (low.z > 0 && low.z < WC_COVERED_MAX && WC_Bridge(ws.xz))
                    {
                        // Under a bridge it runs on over the ground there.
                        ws.y = low.x + 0.05 + hop;
                        share *= WC_Snake(ws.xz) * lerp(0.45, 1.3, squall);
                    }
                    else
                    {
                        float here = min(sky, WC_Sky(ws.xz - blow * 0.5));
                        float roof = min(WC_Sky(ws.xz - blow * leap), WC_Sky(ws.xz - blow * (leap + 0.5)));
                        bool plume = roof > here + 0.8;
                        ws.y = plume ? roof + bed + (rise - 0.4) * leap * 0.35 : here + bed + hop;
                        float snake = WC_Snake(ws.xz);
                        share *= (plume ? lerp(snake, 1, 0.6) : snake) * lerp(0.45, 1.3, squall);
                    }
                }
                // Between two veils the view opens up, inside one it closes.
                else if (!close) share *= lerp(0.35, 1.35, WC_Veil(ws.xz)) * lerp(0.7, 1.15, squall);
                share *= WC_BlownIn(ws, sky);

                float3 look = ws - cam;
                float dist = max(length(look), 0.001);
                look /= dist;
                float a = lamp ? saturate((1 - length(rel) / (box.x * 0.5)) * 3) : saturate((0.5 - max(max(abs(rel.x) / box.x, abs(rel.z) / box.z), ground ? 0 : abs(rel.y) / box.y)) * 6);
                a *= saturate((dist - max(_WC_FlakeHole, 0.3)) * 1.6);
                if (_Inner > 0) a *= saturate((dist - _Inner) * 0.3);
                // They fade where the share changes instead of popping.
                a *= saturate((share - luck) * 14) * _Alpha;
                if (a <= 0) return Nothing();

                float3 glow = 0;
                if (_WC_StormLamps > 0.5) [loop] for (int k2 = 0; k2 < WC_LAMPS; k2++) glow += WC_OneLamp(k2, ws, look);
                // In the cone of a lamp only: outside it these would be a grey ball.
                if (lamp) a *= saturate(dot(glow, 1) * 1.5);

                // Mostly fine grains, now and then a clump of several.
                float r = frac(seed.y * 31.7), r2 = r * r;
                float size = _Size * (close ? lerp(0.5, 3.2, r2 * r2) : lerp(0.6, 1.1, r) + 1.3 * r2 * r2 * r2 * r2);
                // Out of focus: the closer, the larger and the fainter.
                if (close) { size *= 1 + 0.35 / dist; a /= 1 + 0.8 / (dist * dist); }
                // None gets thinner than a pixel; it gets fainter instead, so that far snow does not sparkle.
                float thinnest = 2.4 * dist / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y), wide = max(size, thinnest);
                a *= size / wide;

                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz, along, across;
                float drawn = 0;
                if (close)
                {
                    // Large flakes tumble and show their narrow side now and then.
                    float spin = seed.x * 40 + _Time.y * lerp(-2.5, 2.5, frac(seed.z * 19.1));
                    along = right * cos(spin) + up * sin(spin);
                    across = (up * cos(spin) - right * sin(spin)) * (0.7 + 0.3 * sin(_Time.y * (1 + 2 * seed.y) + seed.z * 40));
                }
                else
                {
                    // Drawn out by the way a flake goes while the eye catches it, as far as the camera sees that way.
                    // Each one whirls a little its own way: parallel strokes would be rain.
                    float3 fly = _WC_FlakeFly.xyz + (frac(seed.yzx * 37.7) - 0.5) * (1.2 + 0.45 * length(_WC_FlakeAir.xyz));
                    float2 way = float2(dot(right, fly), dot(up, fly));
                    float fast = length(way);
                    way = fast > 0.05 ? way / fast : float2(0, -1);
                    along = right * way.x + up * way.y;
                    across = up * way.x - right * way.y;
                    drawn = min(min(fast * 0.011, 0.14) * lerp(0.4, 1.2, frac(seed.z * 23.3)) * (lamp ? 0.6 : 1), 0.05 * dist);
                    // The same grain spread over a longer stroke.
                    a *= exp2(0.2 * log2(wide / (wide + drawn)));
                }
                ws += along * v.corner.x * (wide + drawn) + across * v.corner.y * wide;

                V o;
                o.pos = TransformWorldToHClip(ws);
                o.uv = v.corner;
                // With the distance they sink into the haze: that is what gives depth.
                float clear_ = exp(-_WC_Haze.x * dist);
                float3 own = WC_SnowLight() * lerp(1.5, 2.3, frac(seed.z * 83.9)) + 0.004 + glow;
                own = lerp(WC_HazeColour(), own, clear_);
                a *= lerp(0.35, 1, clear_);
                o.colour = half4(own, a);
                o.shape = float3(seed.xy * 97, close ? 1 : 0);
                return o;
            }

            half4 Frag(V i) : SV_Target
            {
                float d2 = dot(i.uv, i.uv);
                half a = saturate(1 - d2);
                a *= a;
                [branch] if (i.shape.z > 0.5)
                {
                    // Needles and gaps: noise eats into the soft dot from the rim, each flake at another place in the noise.
                    float rough = WC_Noise(i.uv * 1.6 + i.shape.xy) + 0.6 * WC_Noise(i.uv * 3.7 + i.shape.yx + 13.1);
                    a = smoothstep(0.0, 0.85, sqrt(a) * 1.15 + rough * 0.75 - 0.12) * saturate((1 - d2) * 1.3);
                }
                a *= i.colour.a;
                // It covers less than it shines, so that no flake is a dark stroke before a lamp or a bright sky.
                return half4(i.colour.rgb * a, a * 0.55);
            }
            ENDHLSL
        }
    }
}
