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
            float4 _WC_FrostSize; // texture size, m of tree a texel covers x 1000, unused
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
                float2 texel = 1 / _WC_FrostSize.xy;
                float sky = 0;
                for (int k = 1; k <= 9; k++) sky += 1 - saturate(tex2Dlod(_MainTex, float4(i.uv + float2(0, k * texel.y * 1.6), 0, 0)).a * 1.5);
                float clumps = WC_Noise(i.uv * _WC_FrostSize.xy * 0.09);
                float lies = max(0.62 + clumps * 0.5, smoothstep(0.08, 0.4, sky / 9 + clumps * 0.35));
                c.rgb = dot(c.rgb, 0.333) * float3(0.55, 1.0, 0.75);
                c.rgb = lerp(c.rgb, float3(0.86, 0.90, 0.97) * _WC_FrostSize.w, saturate(lies) * 0.92);
                return c;
            }
            ENDHLSL
        }
    }
}
