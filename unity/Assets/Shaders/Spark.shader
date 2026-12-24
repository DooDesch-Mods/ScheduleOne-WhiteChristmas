// Fireworks. One mesh holds many stars, each a ribbon that the vertex shader bends along the way the star has taken, so
// a whole shell is one draw call and costs the processor one number per frame. vertex = direction of the star times its
// share of the speed, uv = (side -1..1, place on the tail 0..1), uv2 = (random number, moment of birth in a loop 0..1).
// uv2.y tells the other kinds apart: -1 the flash in the middle (position = corner of a quad), 2..3 a glitter spark that
// the star sheds on its way (y - 2 = when), -3..-2 a cloud of smoke (position = place in the ball, uv = corner).
// The colour is premultiplied: by day the sparks also cover the bright sky behind them, or they would vanish in it.
Shader "WhiteChristmas/Spark"
{
    Properties
    {
        _ColA ("Colour", Color) = (1, 0.8, 0.4, 1)
        _ColB ("Second colour", Color) = (1, 0.8, 0.4, 1)
        _Intensity ("Intensity", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+40" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Noise.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _ColA, _ColB;
            float4 _Centre;  // where it starts
            float4 _Vel;     // the source moves by _Vel t + _Bend t^2
            float4 _Bend;
            float4 _Turn;    // rotation of the whole shape
            float _Intensity, _Age, _Speed, _Drag, _Gravity, _Life, _Vary, _Trail, _Size;
            float _Mix;      // 0 fades from one colour to the other, 1 gives every star one of them
            float _Twinkle, _Pop, _Loop, _Stop, _Flash;
            float _Stay;     // metres of the shape that are there from the start, for a figure that does not burst
            float _Ember;    // seconds a glitter spark glows on
            float _Smoke;    // size of the smoke in metres, 0 for none
            float _SmokeLife;
            float _Rays;     // 1 gives the flash rays
            CBUFFER_END
            struct A { float3 pos : POSITION; float2 uv : TEXCOORD0; float2 extra : TEXCOORD1; };
            // uv.z: 0..1 a star and how white its middle is, 2 the flash, 3 smoke. more = random pair and age of the smoke.
            struct V { float4 pos : SV_POSITION; half4 colour : COLOR; float3 uv : TEXCOORD0; float3 more : TEXCOORD1; };

            float Hash(float n) { return frac(sin(n * 91.345) * 47453.5453); }
            float3 Turned(float3 v) { return v + 2 * cross(_Turn.xyz, cross(_Turn.xyz, v) + _Turn.w * v); }

            // The way of a star that air slows down and that falls.
            float3 Way(float3 start, float3 push, float a)
            {
                float eased = (1 - exp(-_Drag * a)) / _Drag;
                return start + push * eased - float3(0, _Gravity * (a - eased) / _Drag, 0);
            }

            V Vert(A v)
            {
                V o;
                o.uv = float3(v.uv, 0);
                o.colour = 0;
                o.more = 0;
                o.pos = float4(0, 0, -10, 1);
                float kind = v.extra.y;
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                if (kind <= -2)
                {
                    float f = -2 - kind, own = v.extra.x, born = f * _Stop;
                    float a = _Age - born, life = _SmokeLife * (0.6 + 0.4 * Hash(own + 2.3));
                    if (_Smoke <= 0 || a <= 0 || a >= life) return o;
                    float q = a / life, out1 = 1 - exp(-a * 2.6);
                    float3 at = _Centre.xyz + _Vel.xyz * born + _Bend.xyz * born * born + v.pos * _Smoke * (0.25 + 0.75 * out1);
                    // It drifts off with the wind and rises a little.
                    at += float3(0.9, 0.35, 0.5) * a * (0.6 + 0.8 * Hash(own + 5.1));
                    float big = _Smoke * (0.22 + 0.2 * Hash(own + 8.7)) * (0.5 + 0.5 * out1 + 0.7 * q);
                    float spin = own * 6.2832 + a * (Hash(own + 1.9) - 0.5) * 0.5;
                    float2 c = float2(v.uv.x * cos(spin) - v.uv.y * sin(spin), v.uv.x * sin(spin) + v.uv.y * cos(spin));
                    o.pos = TransformWorldToHClip(at + (right * c.x + up * c.y) * big);
                    o.uv = float3(v.uv, 3);
                    o.more = float3(own * 61, Hash(own) * 47, q);
                    half3 light = SampleSH(half3(0, 1, 0)) + _MainLightColor.rgb * 0.35;
                    // Lit from inside by the burst, then only by the sky.
                    half3 lit = lerp(_ColA.rgb, 1, 0.25) * (2.6 * exp(-a * 4.5) + 0.35 * exp(-a * 1.1));
                    o.colour = half4(light * 1.1 + lit, 0.32 * saturate(a * 9) * pow(1 - q, 1.6));
                    return o;
                }
                if (kind < 0)
                {
                    float glow = exp(-_Age * 7) * step(_Age, 0.8);
                    if (_Flash <= 0 || glow < 0.01) return o;
                    float3 at = _Centre.xyz + (right * v.pos.x + up * v.pos.y) * _Flash * (0.6 + 0.6 * saturate(_Age * 8));
                    o.pos = TransformWorldToHClip(at);
                    o.uv = float3(v.pos.xy, 2);
                    o.more = float3(_Centre.x + _Centre.z, 0, _Rays);
                    o.colour = half4(lerp(_ColA.rgb, 1, 0.45) * _Intensity * 0.55 * glow, _Rays * glow);
                    return o;
                }
                float r = v.extra.x, r2 = Hash(r + 3.1), r3 = Hash(r + 7.7);
                bool glitter = kind >= 2;
                float life = _Life * (1 - _Vary * r2), birth = 0, age = _Age;
                if (_Loop > 0.5)
                {
                    float round = floor(_Age / _Life - kind);
                    birth = (round + kind) * _Life;
                    age = _Age - birth;
                    if (birth < 0 || birth > _Stop) return o;
                    r2 = Hash(r2 + round * 0.37);
                }
                float3 start = _Centre.xyz + _Vel.xyz * birth + _Bend.xyz * birth * birth + Turned(v.pos) * _Stay;
                float3 push = Turned(v.pos) * _Speed * (0.8 + 0.2 * r3);
                float3 tint = lerp(_ColA.rgb, _ColB.rgb, _Mix > 0.5 ? step(0.5, r2) : 0);
                if (glitter)
                {
                    float f = kind - 2, g = Hash(f * 13.7 + r), g2 = Hash(g + 4.4), g3 = Hash(g + 9.2);
                    float shed = life * 0.95 * f * sqrt(f), glows = _Ember * (0.35 + 0.9 * g * g);
                    float a = age - shed;
                    if (a <= 0 || a >= glows) return o;
                    float q = a / glows, eased = (1 - exp(-2.6 * a)) / 2.6;
                    float3 loose = (float3(g, g2, g3) - 0.5) * _Speed * 0.1;
                    float3 drift = push * exp(-_Drag * shed) * 0.3 + loose;
                    float3 ws = Way(start, push, shed) + drift * eased - float3(0, 1.5 * _Gravity * (a - eased) / 2.6, 0);
                    float3 speed = drift * exp(-2.6 * a) - float3(0, 0.6 * _Gravity * (1 - exp(-2.6 * a)), 0);
                    float3 toCam = _WorldSpaceCameraPos - ws;
                    float dist = length(toCam), size = _Size * (0.3 + 0.3 * g3) * (1 - 0.5 * q), wide = max(size, dist * 0.0015);
                    float fast = length(speed);
                    float3 along = fast > 1e-3 ? speed / fast : float3(0, 1, 0);
                    float3 side = cross(along, toCam / max(dist, 0.01));
                    side /= max(length(side), 0.05);
                    ws += side * v.uv.x * wide + along * (v.uv.y * 2 - 1) * max(wide, fast * 0.022);
                    // Every spark winks for itself, and more so the colder it gets.
                    float wink = 0.35 + 1.3 * pow(0.5 + 0.5 * sin(_Age * (22 + 30 * g2) + g * 40), 3);
                    float bright = pow(1 - q, 1.3) * lerp(1, wink, saturate(0.4 + q)) * saturate(size / wide * 1.5);
                    float3 hot = lerp(lerp(tint, float3(1, 0.78, 0.42), 0.55), float3(1, 0.3, 0.06), smoothstep(0.25, 0.9, q));
                    float crack = _Pop * step(0.82, g3) * step(0.55, q) * step(q, 0.7);
                    hot = lerp(hot, 1, crack);
                    o.colour = half4(hot * _Intensity * (bright * 1.15 + crack * 2.5), saturate(bright * 1.4));
                    o.uv = float3(v.uv.x, 0.3, 0.5);
                    o.pos = TransformWorldToHClip(ws);
                    return o;
                }
                if (age >= life) return o;
                float q = age / life;
                float a = max(0, age - v.uv.y * _Trail);
                float3 ws = Way(start, push, a);
                float3 along = Way(start, push, a + 0.02) - Way(start, push, max(0, a - 0.02));
                float3 toCam = _WorldSpaceCameraPos - ws;
                float dist = length(toCam);
                float len = length(along);
                along = len > 1e-4 ? along / len : float3(0, 1, 0);
                float3 side = cross(along, toCam / max(dist, 0.01));
                side /= max(length(side), 0.05);

                float bright = 1 - smoothstep(0.5, 1, q);
                float flick = Hash(r + floor(_Age * 17) * 0.131) > 0.5 ? 1.9 : 0.05;
                bright *= lerp(1, flick, _Twinkle * smoothstep(0.35, 0.6, q));
                float size = _Size * (1 - 0.45 * q);
                // At the end of its life a crackling star bursts in a tiny flash of its own.
                float when = (q - 0.6 - 0.36 * r3) / 0.05;
                float pop = _Pop * step(0, when) * step(when, 1);
                bright = lerp(bright * (1 - _Pop * step(1, when)), 5, pop);
                size *= 1 + 1.7 * pop;
                // Never thinner than about a pixel, so far stars dim instead of flickering.
                float wide = max(size, dist * 0.0018);
                bright *= saturate(size / wide * 1.4) * pow(saturate(1 - v.uv.y), 1.6);
                // A drop: a round head and a tail that runs out into a point. A star that stands still keeps a body.
                float taper = v.uv.y <= 0 ? 0.12 : lerp(1, 0.2, v.uv.y);
                ws += side * v.uv.x * wide * taper;
                ws += along * wide * (v.uv.y <= 0 ? 1.4 : v.uv.y >= 1 ? -1.4 : 0);

                float3 colour = _Mix > 0.5 ? tint : lerp(_ColA.rgb, _ColB.rgb, smoothstep(0.3, 0.65, q));
                float fresh = 1 - saturate(age / 0.22);
                colour = lerp(colour, float3(1, 0.93, 0.8) * 1.5, fresh * 0.8);
                colour = lerp(colour, 1, pop);
                o.uv.z = saturate(0.75 * (1 - 1.6 * v.uv.y) * (1 - q) + 0.3 * fresh);
                o.colour = half4(colour * _Intensity * bright, saturate(bright * 1.5));
                o.pos = TransformWorldToHClip(ws);
                return o;
            }

            half4 Frag(V i) : SV_Target
            {
                if (i.uv.z > 2.5)
                {
                    float2 p = i.uv.xy, seed = i.more.xy;
                    float r = length(p);
                    float n = WC_Noise(p * 1.5 + seed) * 0.55 + WC_Noise(p * 3.4 + seed.yx) * 0.3 + WC_Noise(p * 7.5 + seed) * 0.15;
                    float body = (1 - r) * 1.1 + n * 1.5, fray = 0.12 + 0.5 * i.more.z;
                    half a = smoothstep(fray, fray + 0.6, body) * saturate((1 - r) * 3) * i.colour.a;
                    return half4(i.colour.rgb * (0.7 + 0.35 * smoothstep(0.2, 0.9, body)) * a, a);
                }
                if (i.uv.z > 1.5)
                {
                    float d = length(i.uv.xy);
                    half soft = saturate(1 - d);
                    half glow = soft * soft * soft * 0.45;
                    // Fine rays of uneven length around a white-hot middle.
                    float way = atan2(i.uv.y, i.uv.x), odd = i.more.x;
                    half rays = pow(saturate(0.5 + 0.5 * sin(way * 19 + odd + 2 * sin(way * 5 + odd))), 5) + 0.7 * pow(saturate(0.5 + 0.5 * sin(way * 31 - odd)), 9);
                    half hot = exp(-d * d * 38) * 2.2 + rays * soft * soft * exp(-d * 3.2) * 0.9;
                    half3 c = i.colour.rgb * (glow + hot * i.more.z);
                    return half4(c, saturate((exp(-d * d * 26) + rays * soft * 0.25) * i.colour.a));
                }
                half d = abs(i.uv.x);
                half soft = saturate(1 - d);
                half core = smoothstep(0.7, 0.05, d);
                half3 c = i.colour.rgb * (soft * soft * soft * 0.35 + core * 0.75);
                // The middle burns white, the colour sits around it.
                half most = max(i.colour.r, max(i.colour.g, i.colour.b));
                c = lerp(c, most * core, smoothstep(0.6, 0.0, d) * i.uv.z * 0.8);
                return half4(c, core * i.colour.a * 0.92);
            }
            ENDHLSL
        }
    }
}
