// The track maps: R = pressed down, G = pushed-up rim, B = snow carried along by wheels and boots, A = height of the track + 100, 0 without one. Pass 0 scrolls and refills one, pass 1 stamps into it.
Shader "Hidden/WhiteChristmas/Track"
{
    HLSLINCLUDE
    #pragma target 4.5
    #include "UnityCG.cginc"
    #include "Noise.hlsl"
    float4 ClipFromUv(float2 uv) { return float4(uv.x * 2 - 1, 1 - uv.y * 2, 0.5, 1); }
    ENDHLSL

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "Scroll"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            sampler2D _MainTex;
            sampler2D _WC_Wider;
            float4 _WC_Scroll;    // xy = shift in uv, z = snow that fell since the last pass, w = 1 when a wider map exists
            float4 _WC_NewRect;   // originX, originZ, size, 1/size after the shift
            float4 _WC_WiderRect;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                v2f o;
                o.pos = ClipFromUv(uv);
                o.uv = uv;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv + _WC_Scroll.xy;
                if (any(uv < 0) || any(uv > 1))
                {
                    // Tracks left behind come back from the wider, coarser map.
                    if (_WC_Scroll.w < 0.5) return 0;
                    float2 w = (_WC_NewRect.xy + i.uv * _WC_NewRect.z - _WC_WiderRect.xy) * _WC_WiderRect.w;
                    return any(w < 0) || any(w > 1) ? 0 : tex2Dlod(_WC_Wider, float4(w, 0, 0));
                }
                float4 v = tex2Dlod(_MainTex, float4(uv, 0, 0));
                v.xyz = max(v.xyz - _WC_Scroll.z, 0);
                return float4(v.xyz, any(v.xyz > 0) ? v.w : 0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Stamp"
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _WC_StampRect; // originX, originZ, size, 1/size
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 data : TEXCOORD1; float3 ws : TEXCOORD2; };
            // vertex = world position, uv = metres from the stamp's centre (shoe) or -1..1 across it,
            // colour: r = kind, g = depth, b = rim, a = metres along a tyre / 64, or how fast a foot moved
            v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, float4 colour : COLOR)
            {
                v2f o;
                o.pos = ClipFromUv((vertex.xz - _WC_StampRect.xy) * _WC_StampRect.w);
                o.uv = uv;
                o.data = colour;
                o.ws = vertex.xyz;
                return o;
            }

            float Segment(float2 p, float2 a, float2 b, float ra, float rb)
            {
                float2 ab = b - a;
                float h = saturate(dot(p - a, ab) / dot(ab, ab));
                return length(p - a - ab * h) - lerp(ra, rb, h);
            }

            float4 frag(v2f i) : SV_Target
            {
                int kind = (int)(i.data.r * 8 + 0.5);
                float2 p = kind == 0 ? i.uv / 1.22 : i.uv;
                float clumps = WC_Noise(i.ws.xz * 17) + 0.5 * WC_Noise(i.ws.xz * 41 + 7);
                float press = 0, rim = 0;
                if (kind == 0)
                {
                    // Boot: heel to ball, then the trough the foot dragged on its way in and the kick on its way out.
                    float run = i.data.a;
                    float sole = Segment(p, float2(0, -0.085), float2(0, 0.085), 0.046, 0.06);
                    float dragLength = 0.16 + 0.26 * run;
                    float wobble = clumps * 0.012;
                    float drag = Segment(p, float2(0, -0.1), float2(0.012, -0.1 - dragLength), 0.05, 0.022) + wobble;
                    float behind = saturate((-0.1 - p.y) / dragLength);
                    float kick = Segment(p, float2(0, 0.1), float2(0, 0.17 + 0.07 * run), 0.05, 0.03) + wobble;
                    float ahead = saturate((p.y - 0.12) / (0.1 + 0.07 * run));

                    press = 1 - smoothstep(-0.012, 0.014, sole);
                    // Lugs of the sole, and the gap in front of the heel.
                    float lugs = step(0.55, frac(p.y * 21 + abs(p.x) * 9)) * 0.1 + 0.16 * (1 - smoothstep(0.008, 0.016, abs(p.y + 0.03)));
                    press *= 1 - lugs;
                    press = max(press, (1 - smoothstep(-0.03, 0.02, drag)) * lerp(0.7, 0.12, behind));
                    press = max(press, (1 - smoothstep(-0.03, 0.02, kick)) * lerp(0.75, 0.2, ahead));

                    float d = min(sole, min(drag, kick));
                    float pile = exp(-max(d - 0.012, 0) * 26) * step(0.0, d + 0.01);
                    float front = smoothstep(0.02, 0.2, p.y);
                    rim = pile * saturate(0.45 + 0.75 * front + clumps * 1.3) * lerp(1, 0.45, behind);
                }
                else if (kind == 1) // tyre
                {
                    float a = abs(p.x) + clumps * 0.05;
                    float along = i.data.a * 64;
                    press = 1 - smoothstep(0.58, 0.72, a);
                    press *= 0.86 + 0.14 * step(0.5, frac(along * 7 + abs(p.x) * 1.6));
                    rim = smoothstep(0.6, 0.78, a) * (1 - smoothstep(0.78, 1.0, a)) * saturate(0.75 + clumps);
                }
                else if (kind == 3) // snow falling off a wheel or a boot
                {
                    float fall = 1 - smoothstep(0.2, 1.0, length(p) + clumps * 0.3);
                    return float4(0, 0, fall * i.data.g, fall > 0.01 ? i.ws.y + 100 : 0);
                }
                else // round dent
                {
                    float d = length(p) + clumps * 0.08;
                    press = 1 - smoothstep(0.35, 0.72, d);
                    rim = smoothstep(0.55, 0.76, d) * (1 - smoothstep(0.76, 1.0, d)) * saturate(0.8 + clumps);
                }
                return float4(press * i.data.g, rim * i.data.b, 0, max(press, rim) > 0.01 ? i.ws.y + 100 : 0);
            }
            ENDHLSL
        }
    }
}
