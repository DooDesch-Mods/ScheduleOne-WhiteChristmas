// Draws the map from above into a height texture: R = world height, G = 1 on roads.
Shader "Hidden/WhiteChristmas/Capture"
{
    HLSLINCLUDE
    #pragma target 4.5
    #include "UnityCG.cginc"
    #define WC_NOISE_COUNTED
    #include "Noise.hlsl"

    float4 _WC_CapRect;   // originX, originZ, size, 1/size
    float4 _WC_CapY;      // lowest, highest height
    float _WC_CapRoad;
    sampler2D _MainTex;
    float4 _WC_CapTexel;  // 1/resolution

    float4 ClipFromUv(float2 uv, float depth) { return float4(uv.x * 2 - 1, 1 - uv.y * 2, depth, 1); }
    float DepthOf(float y) { return saturate((y - _WC_CapY.x) / (_WC_CapY.y - _WC_CapY.x)); }

    struct FullIn { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
    struct FullOut { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    FullOut FullVert(FullIn v) { FullOut o; o.pos = ClipFromUv(v.uv, 0.5); o.uv = v.uv; return o; }
    ENDHLSL

    SubShader
    {
        Cull Off

        Pass // 0: any mesh renderer
        {
            Name "Mesh"
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct v2f { float4 pos : SV_POSITION; float y : TEXCOORD0; };
            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1)).xyz;
                o.pos = ClipFromUv((w.xz - _WC_CapRect.xy) * _WC_CapRect.w, DepthOf(w.y));
                o.y = w.y;
                return o;
            }
            float4 frag(v2f i) : SV_Target { return float4(i.y, _WC_CapRoad, 0, 1); }
            ENDHLSL
        }

        Pass // 1: terrain, read from its own height map
        {
            Name "Terrain"
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            sampler2D _WC_TerrainHeight;
            sampler2D _WC_TerrainHoles;  // 0 where the ground is dug away
            float4 _WC_TerrainPos;   // position
            float4 _WC_TerrainSize;  // size, w = height map resolution
            float4 frag(FullOut i, out float depth : SV_Depth) : SV_Target
            {
                float2 xz = _WC_CapRect.xy + i.uv * _WC_CapRect.z;
                float2 t = (xz - _WC_TerrainPos.xz) / _WC_TerrainSize.xz;
                if (any(t < 0) || any(t > 1)) discard;
                if (tex2Dlod(_WC_TerrainHoles, float4(t, 0, 0)).r < 0.5) discard;
                float res = _WC_TerrainSize.w;
                float2 uv = (t * (res - 1) + 0.5) / res;
                float h = tex2Dlod(_WC_TerrainHeight, float4(uv, 0, 0)).r * _WC_TerrainSize.y * (65535.0 / 32766.0) + _WC_TerrainPos.y;
                depth = DepthOf(h);
                return float4(h, 0, 0, 1);
            }
            ENDHLSL
        }

        Pass // 2: lowest height nearby; removes lamps, wires and rails thinner than the kernel
        {
            Name "Erode"
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            float4 _WC_CapKernel; // x = radius in texels, yz = direction, w = 1 on the last pass
            float4 frag(FullOut i) : SV_Target
            {
                float4 c = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                int r = (int)_WC_CapKernel.x;
                for (int k = -r; k <= r; k++)
                {
                    float4 s = tex2Dlod(_MainTex, float4(i.uv + k * _WC_CapKernel.yz * _WC_CapTexel.x, 0, 0));
                    if (s.x < c.x) c = s;
                }
                return c;
            }
            ENDHLSL
        }

        Pass // 3: highest eroded height nearby, gives wide shapes their full size back
        {
            Name "Dilate"
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            float4 _WC_CapKernel;
            sampler2D _WC_CapRaw;
            float4 frag(FullOut i) : SV_Target
            {
                float4 c = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                int r = (int)_WC_CapKernel.x;
                for (int k = -r; k <= r; k++)
                {
                    float4 s = tex2Dlod(_MainTex, float4(i.uv + k * _WC_CapKernel.yz * _WC_CapTexel.x, 0, 0));
                    if (s.x > c.x) c = s;
                }
                if (_WC_CapKernel.w < 0.5) return c;
                // Where nothing thin stood, the untouched capture is sharper than the filtered one.
                float4 raw = tex2Dlod(_WC_CapRaw, float4(i.uv, 0, 0));
                return raw.x - c.x < 0.12 ? raw : c;
            }
            ENDHLSL
        }

        Pass // 4: fills the corner at the foot of low steps, so that a sheet of snow runs over a kerb without a gap
        {
            Name "Bank"
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            #define HIGHEST 0.42
            float4 frag(FullOut i) : SV_Target
            {
                float4 c = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                float y = c.x;
                for (int d = 0; d < 16; d++)
                {
                    float a = d * 0.39269908;
                    float2 dir = float2(cos(a), sin(a));
                    for (int k = 1; k <= 8; k++)
                    {
                        float m = k * 0.055;
                        float s = tex2Dlod(_MainTex, float4(i.uv + dir * m * _WC_CapRect.w, 0, 0)).x;
                        if (s - c.x > 0.02 && s - c.x < HIGHEST) y = max(y, s - max(m - 0.05, 0) * 1.1);
                    }
                }
                return float4(y, c.yzw);
            }
            ENDHLSL
        }

        Pass // 5: the noise all shaders read
        {
            Name "Noise"
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            float4 frag(FullOut i) : SV_Target { return WC_NoiseExact(i.uv * WC_NOISE_CELLS); }
            ENDHLSL
        }
    }
}
