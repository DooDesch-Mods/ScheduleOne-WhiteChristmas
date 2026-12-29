// The air of a snowstorm: bright haze that hides houses layer by layer, thicker near the ground and in the veils that the
// wind drives past, clear in rooms, with the light of the lamps in it. It lies over the finished picture like the fog of
// the game, which it replaces during a storm, and below the flakes of StormFlakes.shader.
Shader "WhiteChristmas/StormHaze"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+800" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha, Zero One
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Air.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            #define STEPS 7
            #define LAMP_STEPS 4
            #define NEAR_AIR 100.0   // m that are looked at step by step; the air behind is even
            #define FAR_AIR 400.0
            #define TOP 45.0         // m up to the clouds

            // The mesh is a single flake: its corners -1..1 are those of the picture.
            struct A { float3 seed : POSITION; float2 corner : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; half3 haze : TEXCOORD0; half3 snow : TEXCOORD1; };

            V Vert(A v)
            {
                V o;
                // A map or a plan drawn from above has no air in between.
                o.pos = unity_OrthoParams.w > 0.5 || _WC_Haze.y <= 0 ? float4(2, 2, 2, 1) : float4(v.corner, 0.5, 1);
                o.haze = WC_HazeColour();
                o.snow = WC_SnowLight() * 1.5;
                return o;
            }

            // How thick the air is at a spot, 1 on average.
            float Thickness(float3 p)
            {
                float sky = WC_Sky(p.xz), high = p.y - sky, in_ = 1;
                if (high < -0.1 && WC_IsNear(p.xz)) in_ = saturate(1 - WC_Shelter(p, WC_Low(p.xz), sky) / WC_COVERED_MAX);
                if (WC_Indoors(p)) in_ = 0;
                float veil = lerp(0.35, 1.7, WC_Veil(p.xz + p.y * float2(0.5, 0.25)));
                return in_ * lerp(1, veil * (0.8 + 0.9 * exp(-max(high, 0) * 0.35)), _WC_FlakeStorm);
            }

            // The light of the lamps that the haze throws towards the camera.
            float3 LampAir(float3 cam, float3 dir, float far_, float jitter)
            {
                float3 sum = 0;
                if (_WC_StormLamps < 0.5) return sum;
                [loop] for (int k = 0; k < WC_LAMPS; k++)
                {
                    float4 at = _WC_StormLampAt[k];
                    if (at.w == 0 || WC_Indoors(at.xyz)) continue;
                    float3 to = at.xyz - cam;
                    float middle = dot(to, dir), off2 = dot(to, to) - middle * middle, range2 = 1 / abs(at.w);
                    if (off2 >= range2) continue;
                    float half_ = sqrt(range2 - off2), from = max(middle - half_, 0), till = min(middle + half_, far_);
                    if (till <= from) continue;
                    // The steps lie closest where the look passes the lamp.
                    float h = sqrt(max(off2, 0.4)), a0 = atan((from - middle) / h), a1 = atan((till - middle) / h);
                    float3 one = 0;
                    [unroll] for (int s = 0; s < LAMP_STEPS; s++)
                    {
                        float x = tan(lerp(a0, a1, (s + jitter) / LAMP_STEPS)), t = middle + h * x;
                        one += WC_OneLamp(k, cam + dir * t, dir) * ((1 + x * x) * exp(-_WC_Haze.x * t));
                    }
                    // A torch in the hand would otherwise blind its owner.
                    sum += one * (h * (a1 - a0) / LAMP_STEPS * (at.w < 0 ? 0.4 : 1));
                }
                return sum * _WC_Haze.x;
            }

            half4 Frag(V i) : SV_Target
            {
                float raw = SampleSceneDepth(i.pos.xy / _ScaledScreenParams.xy);
                float3 cam = _WorldSpaceCameraPos, end = ComputeWorldSpacePosition(i.pos.xy / _ScaledScreenParams.xy, raw, UNITY_MATRIX_I_VP);
                float3 dir = end - cam;
                float dist = max(length(dir), 0.01);
                dir /= dist;
                #if UNITY_REVERSED_Z
                bool sky = raw <= 0.000001;
                #else
                bool sky = raw >= 0.999999;
                #endif
                float far_ = min(sky ? FAR_AIR : dist, TOP / max(dir.y, TOP / FAR_AIR));
                float near_ = min(far_, NEAR_AIR);
                float jitter = frac(52.9829189 * frac(dot(i.pos.xy, float2(0.06711056, 0.00583715))));

                // Short steps before the eyes, long ones far off.
                float way = 0, last = 0;
                [loop] for (int s = 0; s < STEPS; s++)
                {
                    float edge = (s + 1.0) / STEPS, at = (s + jitter) / STEPS;
                    edge *= edge * near_;
                    way += Thickness(cam + dir * (at * at * near_)) * (edge - last);
                    last = edge;
                }
                way += far_ - near_;
                float clear_ = exp(-_WC_Haze.x * way);
                // Light from above: the haze is a little brighter up there and before the ground.
                float3 colour = i.haze * (1 + 0.1 * dir.y) * (1 - clear_);

                // Powder that runs in streams over whatever is flat and lies under the open sky.
                float3 face = cross(ddx(end), ddy(end));
                if (!sky && dist < 60 && dir.y < -0.01 && abs(end.y - WC_Sky(end.xz)) < 0.35 && !WC_Indoors(end + float3(0, 0.15, 0)))
                {
                    float flat_ = smoothstep(0.6, 0.85, abs(face.y) * rsqrt(max(dot(face, face), 1e-20)));
                    float stream = WC_Snake(end.xz) * lerp(0.2, 0.5, _WC_FlakeAir.w) * _WC_FlakeStorm * flat_ * saturate(0.3 / max(-dir.y, 0.1)) * saturate(2 - dist / 30);
                    colour += i.snow * stream * clear_;
                    clear_ *= 1 - stream;
                }
                colour += LampAir(cam, dir, far_, jitter) * _WC_FlakeStorm;
                return half4(colour, 1 - clear_) * _WC_Haze.y;
            }
            ENDHLSL
        }
    }
}
