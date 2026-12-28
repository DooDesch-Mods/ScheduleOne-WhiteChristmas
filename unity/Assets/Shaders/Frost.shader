// Paints snow onto a picture of a tree: every branch whose upper edge is free gets a white top. For distant firs.
Shader "Hidden/WhiteChristmas/Frost"
{
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Noise.hlsl"
            sampler2D _MainTex;
            float4 _WC_FrostSize; // texture size, brightness of the bark (0 = a flat picture without bark), brightness of the snow
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                v2f o;
                o.pos = float4(uv.x * 2 - 1, 1 - uv.y * 2, 0.5, 1);
                o.uv = uv;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 c = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                // The left two thirds of a tree mesh's texture are bark and stay free of snow. Fir.shader splits it the same way.
                if (_WC_FrostSize.z > 0 && i.uv.x < 0.667) return float4(c.rgb * _WC_FrostSize.z, c.a);
                float2 texel = 1 / _WC_FrostSize.xy;
                float sky = 0;
                for (int k = 1; k <= 9; k++) sky += 1 - saturate(tex2Dlod(_MainTex, float4(i.uv + float2(0, k * texel.y * 1.6), 0, 0)).a * 1.5);
                float clumps = WC_Noise(i.uv * _WC_FrostSize.xy * 0.09);
                float lies = max(0.62 + clumps * 0.5, smoothstep(0.08, 0.4, sky / 9 + clumps * 0.35));
                c.rgb = dot(c.rgb, 0.333) * float3(0.55, 1.0, 0.75);
                if (_WC_FrostSize.z > 0)
                {
                    // Seen from close by, green shows between larger clumps of snow, like on the tree on the town square.
                    float2 p = i.uv * _WC_FrostSize.xy;
                    lies = smoothstep(-0.3, 0.1, WC_Noise(p * 0.009) + 0.5 * WC_Noise(p * 0.03 + 9) + sky / 9 * 0.6);
                    c.rgb *= float3(0.31, 0.85, 0.33);
                }
                c.rgb = lerp(c.rgb, float3(0.86, 0.90, 0.97) * _WC_FrostSize.w, saturate(lies) * 0.92);
                return c;
            }
            ENDHLSL
        }
    }
}
