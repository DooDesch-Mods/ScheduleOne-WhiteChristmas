// Works out where snow blows in under roofs and bridges. State texture: R = height, G = road, B = metres to the open sky,
// A = 1 for ground below a bridge deck. Open texels start at 0 and pass their snow on to covered neighbours of the same
// level; walls stop it. What is never reached keeps 10: the inside of buildings.
Shader "Hidden/WhiteChristmas/Under"
{
    HLSLINCLUDE
    #pragma target 4.5
    #include "UnityCG.cginc"

    float4 _WC_CapRect;   // originX, originZ, size, 1/size
    float4 _WC_CapY;
    float _WC_CapRoad;
    sampler2D _WC_Raw;    // topmost ground, road
    sampler2D _WC_Sky;    // height of whatever is highest
    sampler2D _WC_Guess;  // lowest open height nearby: about where the ground under a cover is
    sampler2D _WC_Peel;   // the ground under covers
    sampler2D _WC_Walls;
    sampler2D _MainTex;
    float4 _WC_Step;      // 1/resolution, texel in m, 1 = go through walls, distance to write or 0 to add up

    #define WC_HEAT_MAX 64
    float4 _WC_Heat[WC_HEAT_MAX];   // position, radius
    float4 _WC_HeatY[WC_HEAT_MAX];  // lowest and highest ground it reaches, strength
    float _WC_HeatCount;

    #define WC_NOTHING -1000.0

    float4 ClipFromUv(float2 uv, float depth) { return float4(uv.x * 2 - 1, 1 - uv.y * 2, depth, 1); }
    float DepthOf(float y) { return saturate((y - _WC_CapY.x) / (_WC_CapY.y - _WC_CapY.x)); }
    float2 At(sampler2D t, float2 uv) { return tex2Dlod(t, float4(uv, 0, 0)).xy; }

    // The maps are twice as fine as the state. Between two of their texels they would mix a bridge deck with the ground
    // below into a height that belongs to neither and dams the snow.
    float2 Fine(sampler2D t, float2 uv) { return At(t, uv - 0.25 * _WC_Step.x); }

    struct FullIn { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
    struct FullOut { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    FullOut FullVert(FullIn v) { FullOut o; o.pos = ClipFromUv(v.uv, 0.5); o.uv = v.uv; return o; }

    void KeepOnlyCoveredGround(float2 uv, float y)
    {
        if (y > Fine(_WC_Raw, uv).x - 0.2 || y > At(_WC_Guess, uv).x + 1.0) discard;
    }
    ENDHLSL

    SubShader
    {
        Cull Off

        Pass // 0: the ground under a cover, from meshes
        {
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct v2f { float4 pos : SV_POSITION; float3 data : TEXCOORD0; float up : TEXCOORD1; };
            v2f vert(float4 vertex : POSITION, float3 normal : NORMAL)
            {
                v2f o;
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1)).xyz;
                float2 uv = (w.xz - _WC_CapRect.xy) * _WC_CapRect.w;
                o.pos = ClipFromUv(uv, DepthOf(w.y));
                o.data = float3(uv, w.y);
                o.up = UnityObjectToWorldNormal(normal).y;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                if (i.up < 0.2) discard;
                KeepOnlyCoveredGround(i.data.xy, i.data.z);
                return float4(i.data.z, _WC_CapRoad, 0, 1);
            }
            ENDHLSL
        }

        Pass // 1: the ground under a cover, from the terrain
        {
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            sampler2D _WC_TerrainHeight;
            sampler2D _WC_TerrainHoles;  // 0 where the ground is dug away
            float4 _WC_TerrainPos;
            float4 _WC_TerrainSize;
            float4 frag(FullOut i, out float depth : SV_Depth) : SV_Target
            {
                float2 xz = _WC_CapRect.xy + i.uv * _WC_CapRect.z;
                float2 t = (xz - _WC_TerrainPos.xz) / _WC_TerrainSize.xz;
                if (any(t < 0) || any(t > 1)) discard;
                if (tex2Dlod(_WC_TerrainHoles, float4(t, 0, 0)).r < 0.5) discard;
                float res = _WC_TerrainSize.w;
                float h = tex2Dlod(_WC_TerrainHeight, float4((t * (res - 1) + 0.5) / res, 0, 0)).r * _WC_TerrainSize.y * (65535.0 / 32766.0) + _WC_TerrainPos.y;
                KeepOnlyCoveredGround(i.uv, h);
                depth = DepthOf(h);
                return float4(h, 0, 0, 1);
            }
            ENDHLSL
        }

        // The guess is the bottom of a canal or a quay when a house stands beside one, and no wall reaches down there. So
        // each wall is also cut above its own foot. R = cut above the guess, G = cut above the foot.
        Pass // 2: walls, cut at knee height; seen from above they would have no area
        {
            ZWrite Off
            ZTest Always
            BlendOp Min
            Blend One One
            HLSLPROGRAM
            #pragma require geometry
            #pragma vertex vert
            #pragma geometry geom
            #pragma fragment frag
            struct v2g { float3 w : TEXCOORD0; };
            struct g2f { float4 pos : SV_POSITION; float2 cut : TEXCOORD0; };
            v2g vert(float4 vertex : POSITION)
            {
                v2g o;
                o.w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1)).xyz;
                return o;
            }
            void Slice(v2g v[3], float cut, float2 value, inout TriangleStream<g2f> stream)
            {
                float2 centre = (v[0].w.xz + v[1].w.xz + v[2].w.xz) / 3;
                float2 uv = (centre - _WC_CapRect.xy) * _WC_CapRect.w;
                bool draw = all(uv > -0.2) && all(uv < 1.2);
                float2 p[2] = { float2(0, 0), float2(0, 0) };
                int n = 0;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    float3 a = v[k].w, b = v[k == 2 ? 0 : k + 1].w;
                    if ((a.y > cut) != (b.y > cut) && n < 2) { p[n] = lerp(a.xz, b.xz, (cut - a.y) / (b.y - a.y)); n++; }
                }
                float2 along = p[1] - p[0];
                float len = length(along);
                draw = draw && n == 2 && len > 0.02;
                along = len > 0.0001 ? along / len : float2(1, 0);
                float half_ = _WC_Step.y * 0.75;
                float2 side = float2(along.y, -along.x) * half_;
                p[0] -= along * half_; p[1] += along * half_;
                float2 c[4] = { p[0] - side, p[0] + side, p[1] - side, p[1] + side };
                [unroll] for (int j = 0; j < 4; j++)
                {
                    if (!draw) break;
                    g2f o = (g2f)0;
                    o.pos = ClipFromUv((c[j] - _WC_CapRect.xy) * _WC_CapRect.w, 0.5);
                    o.cut = value;
                    stream.Append(o);
                }
                stream.RestartStrip();
            }
            [maxvertexcount(8)]
            void geom(triangle v2g v[3], inout TriangleStream<g2f> stream)
            {
                float2 uv = ((v[0].w.xz + v[1].w.xz + v[2].w.xz) / 3 - _WC_CapRect.xy) * _WC_CapRect.w;
                float knee = At(_WC_Guess, saturate(uv)).x + 0.6, foot = min(v[0].w.y, min(v[1].w.y, v[2].w.y)) + 0.6;
                Slice(v, knee, float2(knee, 1000), stream);
                Slice(v, foot, float2(1000, foot), stream);
            }
            float4 frag(g2f i) : SV_Target { return float4(i.cut, 0, 0); }
            ENDHLSL
        }

        Pass // 3: start
        {
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            float4 frag(FullOut i) : SV_Target
            {
                float2 g = Fine(_WC_Raw, i.uv);
                return float4(g, Fine(_WC_Sky, i.uv).x > g.x + 0.35 ? 10 : 0, 0);
            }
            ENDHLSL
        }

        Pass // 4: one step further in
        {
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            float4 frag(FullOut i) : SV_Target
            {
                float4 me = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                float2 raw = Fine(_WC_Raw, i.uv), under = At(_WC_Peel, i.uv);
                bool through = _WC_Step.z > 0.5;
                float guess = At(_WC_Guess, i.uv).x;
                for (int k = 0; k < 9; k++)
                {
                    if (k == 4) continue;
                    float2 o = float2(k % 3 - 1, k / 3 - 1);
                    float2 uv = i.uv + o * _WC_Step.x;
                    if (any(uv < 0) || any(uv > 1)) continue;
                    float level = me.z <= 0 ? under.x : me.x;
                    float2 wall = At(_WC_Walls, uv) - 0.6;
                    bool lost = abs(guess - level) >= 1.5;
                    if (!through && abs(wall.x - level) < 1.5 || lost && abs(wall.y - level) < 0.7) continue;
                    float4 s = tex2Dlod(_MainTex, float4(uv, 0, 0));
                    float way = _WC_Step.w > 0 ? _WC_Step.w : s.z + length(o) * _WC_Step.y;
                    if (s.z >= 10 && _WC_Step.w <= 0) continue;
                    if (me.z <= 0)
                    {
                        if (raw.x - s.x < 0.22) continue; // open ground, it has its own snow
                        if (through) me = float4(s.xy, way, 1);
                        else if (abs(under.x - s.x) < 0.3) me = float4(under, way, 1);
                    }
                    else if (_WC_Step.w <= 0 && abs(me.x - s.x) < 0.3) me.z = min(me.z, way);
                }
                return me;
            }
            ENDHLSL
        }

        Pass // 5: edges and heat: R = m to a drop, G = melted, B = m to something higher
        {
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            #define RANGE 0.4
            float _WC_Rim; // 1 = the snow rounds off towards floor that is closed off, as it does towards a drop
            float4 frag(FullOut i) : SV_Target
            {
                float h = At(_WC_Raw, i.uv).x, low = RANGE, high = RANGE;
                for (int d = 0; d < 16; d++)
                {
                    float a = d * 0.39269908;
                    float2 dir = float2(cos(a), sin(a));
                    for (int k = 1; k <= 7; k++)
                    {
                        float m = k * RANGE / 7.0;
                        float s = At(_WC_Raw, i.uv + dir * m * _WC_CapRect.w).x;
                        if (h - s > 0.2 + 1.2 * m) low = min(low, m - RANGE / 7.0);
                        float2 there = i.uv + dir * m * _WC_CapRect.w;
                        if (_WC_Rim > 0.5 && abs(s - h) < 0.3 && tex2Dlod(_MainTex, float4(there, 0, 0)).z >= 10) low = min(low, m - RANGE / 7.0);
                        float sky = At(_WC_Sky, there).x;
                        if (sky <= h + 0.12 + m * 0.6) continue;
                        // A roof or a bridge high above, with ground below it that snow can reach, is nothing to lean on.
                        // Right at its edge the map mixes roof and ground, so a spot further in decides.
                        float2 inside = there + dir * 0.35 * _WC_CapRect.w;
                        bool roof = At(_WC_Sky, inside).x > h + 2.5 && tex2Dlod(_MainTex, float4(there, 0, 0)).z < 10 && tex2Dlod(_MainTex, float4(inside, 0, 0)).z < 10;
                        if (!roof) high = min(high, m - RANGE / 7.0);
                    }
                }
                float2 xz = _WC_CapRect.xy + i.uv * _WC_CapRect.z;
                float melted = 0;
                int count = (int)_WC_HeatCount;
                for (int j = 0; j < count; j++)
                {
                    float4 heat = _WC_Heat[j], reach = _WC_HeatY[j];
                    if (h < reach.x || h > reach.y) continue;
                    float r = distance(xz, heat.xz) / heat.w;
                    melted = max(melted, reach.z * saturate(1.4 - r * 1.4));
                }
                return float4(low, melted, high, 1);
            }
            ENDHLSL
        }

        Pass // 6: ready for blending: A = -1 below a deck, elsewhere the same distance as B. The sheet on the deck is open
             // there, and a blend of both sides must not read as covered, or a gap opens along every deck.
        {
            Name "Pack"
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment frag
            float4 frag(FullOut i) : SV_Target
            {
                float4 s = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                return float4(s.xyz, s.w > 0.5 ? -1 : s.z);
            }
            ENDHLSL
        }

        Pass // 7: the floor of one room of the game keeps no way to the sky, as far as it lies within the room's height
        {
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _WC_Room;   // lowest and highest floor of the room
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1)).xyz;
                o.uv = (w.xz - _WC_CapRect.xy) * _WC_CapRect.w;
                o.pos = ClipFromUv(o.uv, 0.5);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 s = tex2Dlod(_MainTex, float4(i.uv, 0, 0));
                if (s.z <= 0 || s.x < _WC_Room.x || s.x > _WC_Room.y) discard;   // open sky is never a room
                s.z = 10;
                return s;
            }
            ENDHLSL
        }

        Pass // 8: how low and how high the rooms over a spot reach, for the air
        {
            ZWrite Off
            ZTest Always
            BlendOp Max
            Blend One One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _WC_Room;   // lowest and highest point of the room
            float4 vert(float4 vertex : POSITION) : SV_POSITION
            {
                float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1)).xyz;
                return ClipFromUv((w.xz - _WC_CapRect.xy) * _WC_CapRect.w, 0.5);
            }
            // Rooms below the ground in zw, the others in xy: one over the other would otherwise close the street between.
            float4 frag() : SV_Target
            {
                float2 room = float2(-_WC_Room.x, _WC_Room.y);
                return _WC_Room.y < -0.3 ? float4(-10000, -10000, room) : float4(room, -10000, -10000);
            }
            ENDHLSL
        }
    }
}
