// Fireworks. One mesh holds many stars, each a ribbon that the vertex shader bends along the way the star has taken, so
// a whole shell is one draw call and costs the processor one number per frame. vertex = direction of the star times its
// share of the speed, uv = (side -1..1, place on the tail 0..1), uv2 = (random number, moment of birth in a loop 0..1).
// A vertex with uv2.y below 0 belongs to the flash in the middle; its position is the corner of a quad.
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
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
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
            CBUFFER_END
            struct A { float3 pos : POSITION; float2 uv : TEXCOORD0; float2 extra : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; half3 colour : COLOR; float3 uv : TEXCOORD0; };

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
                o.pos = float4(0, 0, -10, 1);
                if (v.extra.y < 0)
                {
                    float glow = exp(-_Age * 7) * step(_Age, 0.8);
                    if (_Flash <= 0 || glow < 0.01) return o;
                    float3 at = _Centre.xyz + (UNITY_MATRIX_V[0].xyz * v.pos.x + UNITY_MATRIX_V[1].xyz * v.pos.y) * _Flash * (0.6 + 0.6 * saturate(_Age * 8));
                    o.pos = TransformWorldToHClip(at);
                    o.uv = float3(v.pos.xy, 1);
                    o.colour = lerp(_ColA.rgb, 1, 0.45) * _Intensity * 0.55 * glow;
                    return o;
                }
                float r = v.extra.x, r2 = Hash(r + 3.1), r3 = Hash(r + 7.7);
                float life = _Life * (1 - _Vary * r2), birth = 0, age = _Age;
                if (_Loop > 0.5)
                {
                    float round = floor(_Age / _Life - v.extra.y);
                    birth = (round + v.extra.y) * _Life;
                    age = _Age - birth;
                    if (birth < 0 || birth > _Stop) return o;
                    r2 = Hash(r2 + round * 0.37);
                }
                if (age >= life) return o;
                float q = age / life;
                float3 start = _Centre.xyz + _Vel.xyz * birth + _Bend.xyz * birth * birth + Turned(v.pos) * _Stay;
                float3 push = Turned(v.pos) * _Speed * (0.86 + 0.14 * r3);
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
                float when = (q - 0.6 - 0.36 * r3) / 0.035;
                float pop = _Pop * step(0, when) * step(when, 1);
                bright = lerp(bright * (1 - _Pop * step(1, when)), 5, pop);
                size *= 1 + 4 * pop;
                // Never thinner than about a pixel, so far stars dim instead of flickering.
                float wide = max(size, dist * 0.0015);
                bright *= saturate(size / wide * 1.4) * pow(saturate(1 - v.uv.y), 1.6);
                ws += side * v.uv.x * wide;
                // Rounds off the head and gives a star that stands still a body.
                ws += along * wide * (v.uv.y <= 0 ? 1 : v.uv.y >= 1 ? -1 : 0);

                float3 colour = lerp(_ColA.rgb, _ColB.rgb, _Mix > 0.5 ? step(0.5, r2) : smoothstep(0.25, 0.75, q));
                colour = lerp(lerp(colour, 1, 0.75) * 1.5, colour, saturate(age / 0.16));
                colour = lerp(colour, 1, pop);
                o.colour = colour * _Intensity * bright;
                o.pos = TransformWorldToHClip(ws);
                return o;
            }

            half4 Frag(V i) : SV_Target
            {
                half d = i.uv.z > 0.5 ? length(i.uv.xy) : abs(i.uv.x);
                half soft = saturate(1 - d);
                half core = i.uv.z > 0.5 ? 0 : smoothstep(0.45, 0.05, d);
                return half4(i.colour * (soft * soft * soft * 0.45 + core), 0);
            }
            ENDHLSL
        }
    }
}
