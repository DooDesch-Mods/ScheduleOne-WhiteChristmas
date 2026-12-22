// The track map: R = pressed down, G = pushed-up rim. Pass 0 scrolls and refills it, pass 1 stamps into it.
Shader "Hidden/WhiteChristmas/Track"
{
    HLSLINCLUDE
    #pragma target 4.5
    #include "UnityCG.cginc"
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
            float4 _WC_Scroll; // xy = shift in uv, z = snow that fell since the last pass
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
                if (any(uv < 0) || any(uv > 1)) return 0;
                float2 v = tex2Dlod(_MainTex, float4(uv, 0, 0)).xy;
                return float4(max(v - _WC_Scroll.z, 0), 0, 1);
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
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 data : TEXCOORD1; };
            // vertex = world position, uv = -1..1 across the stamp, colour: r = kind, g = depth, b = rim, a = metres along a tyre / 64
            v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, float4 colour : COLOR)
            {
                v2f o;
                o.pos = ClipFromUv((vertex.xz - _WC_StampRect.xy) * _WC_StampRect.w);
                o.uv = uv;
                o.data = colour;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                int kind = (int)(i.data.r * 8 + 0.5);
                float2 p = i.uv;
                float press = 0, rim = 0;
                if (kind == 0) // shoe: ball and heel joined by a narrower arch
                {
                    float ball = length((p - float2(0, 0.28)) / float2(0.58, 0.5));
                    float heel = length((p - float2(0, -0.45)) / float2(0.46, 0.36));
                    float d = min(ball, heel);
                    press = 1 - smoothstep(0.78, 1.0, d);
                    press *= 0.88 + 0.12 * step(0.5, frac(p.y * 5));
                    rim = smoothstep(0.9, 1.05, d) * (1 - smoothstep(1.1, 1.5, d));
                }
                else if (kind == 1) // tyre
                {
                    float a = abs(p.x);
                    float along = i.data.a * 64;
                    press = 1 - smoothstep(0.62, 0.74, a);
                    float tread = step(0.5, frac(along * 9 + a * 1.6));
                    press *= 0.86 + 0.14 * tread;
                    rim = smoothstep(0.66, 0.8, a) * (1 - smoothstep(0.82, 1.0, a));
                }
                else // round dent
                {
                    float d = length(p);
                    press = 1 - smoothstep(0.35, 0.72, d);
                    rim = smoothstep(0.6, 0.78, d) * (1 - smoothstep(0.8, 1.0, d));
                }
                return float4(press * i.data.g, rim * i.data.b, 0, 1);
            }
            ENDHLSL
        }
    }
}
