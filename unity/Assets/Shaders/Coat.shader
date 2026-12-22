// Snow on buildings, walls, stairs, props and cars. It is drawn with the model's own mesh as an extra material:
// every triangle that faces the sky grows a slab of snow with closed sides, so the snow follows the model exactly.
Shader "WhiteChristmas/Coat"
{
    Properties
    {
        _Fresh ("Fresh snow", Color) = (0.86, 0.90, 0.97, 1)
        _Packed ("Packed snow", Color) = (0.66, 0.73, 0.84, 1)
        _Depth ("Thickness in m", Float) = 0.07
        _Flat ("Least height of a normal that carries snow", Float) = 0.58
        _Shed ("Share the wind has blown off", Range(0, 1)) = 0
        _Rides ("1 on a car, whose snow moves with it", Float) = 0
    }
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityGBuffer.hlsl"
    #include "SnowField.hlsl"

    CBUFFER_START(UnityPerMaterial)
    half4 _Fresh;
    half4 _Packed;
    float _Depth;
    float _Flat;
    float _Shed;
    float _Rides;
    CBUFFER_END

    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
    struct Corner { float3 ws : TEXCOORD0; float3 n : TEXCOORD1; };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float2 base : TEXCOORD2; // height of the model below, 0 at the foot of a side .. 1 on top
    };

    // Where a spot lies in the patterns of the snow, in m. On a car they are fixed to the car, or they would slide over it.
    float2 Pattern(float3 ws)
    {
        if (_Rides < 0.5) return ws.xz;
        float3 scale = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
        float3 os = TransformWorldToObject(ws) * scale;
        return float2(os.x + 0.37 * os.y, os.z + 0.73 * os.y);
    }

    // Bumps point along the pattern, so on a car they turn with it.
    float2 Bump(float2 bump)
    {
        if (_Rides < 0.5) return bump;
        float2 ahead = normalize(unity_ObjectToWorld._m02_m22 + unity_ObjectToWorld._m01_m21 + 1e-5);
        return float2(ahead.y, -ahead.x) * bump.x + ahead * bump.y;
    }

    // Height of the trodden snow in m: the print goes down, its rim stands up.
    float Trodden(float3 ws)
    {
        float3 p = WC_PressedAt(ws);
        return 0.045 * p.y - 0.075 * p.x;
    }

    FragmentOutput Shade(Varyings i)
    {
        float3 ws = i.positionWS;
        if (_Shed > 0.001) clip(WC_Left(Pattern(ws), _Shed));
        clip(WC_Open(float3(ws.x, i.base.x, ws.z)) ? 1 : -1);
        float dist = distance(_WorldSpaceCameraPos, ws);
        float2 q = WC_Turn(Pattern(ws));
        float3 n = normalize(i.normalWS);
        float2 dune = float2(WC_Noise(q * 1.3), WC_Noise(q * 1.3 + 31.7)) * 0.14;
        float2 grain = float2(WC_Noise(q * 23.0), WC_Noise(q * 23.0 + 91.7)) * 0.10 * saturate(1 - dist / 18.0);
        n.xz += Bump(dune + grain);
        float press = 0;
        // Cars drive away from under their prints, and only a top is stepped on.
        if (_Rides < 0.5 && i.base.y > 0.5 && dist < 45)
        {
            float3 at = float3(ws.x, i.base.x, ws.z);
            press = saturate(WC_PressedAt(at).x);
            float s = lerp(max(_WC_Texel.z, 0.015), 0.09, saturate(dist / 25.0));
            n.x += clamp((Trodden(at - float3(s, 0, 0)) - Trodden(at + float3(s, 0, 0))) / (2 * s), -2, 2);
            n.z += clamp((Trodden(at - float3(0, 0, s)) - Trodden(at + float3(0, 0, s))) / (2 * s), -2, 2);
        }
        n = normalize(n);
        half3 albedo = WC_Tone(lerp(_Fresh.rgb, _Packed.rgb, smoothstep(0.1, 0.8, press))) * (0.95 + 0.06 * WC_Noise(q * 0.9));
        half smoothness = 0.2;
        float sparkle = step(0.988, WC_Hash(floor(q * 90.0))) * saturate(1 - dist / 14.0) * (1 - press);
        float2 tilt = WC_Hash2(floor(q * 90.0) + 3) - 0.5;
        tilt = Bump(tilt);
        n = normalize(n + float3(tilt.x, 0, tilt.y) * 1.3 * sparkle);
        smoothness = lerp(smoothness, 0.93, sparkle);

        InputData inputData = (InputData)0;
        inputData.positionWS = ws;
        inputData.positionCS = i.positionCS;
        inputData.normalWS = n;
        inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(ws);
        inputData.bakedGI = SampleSH(n);
        inputData.shadowMask = half4(1, 1, 1, 1);
        BRDFData brdf;
        half alpha = 1;
        InitializeBRDFData(albedo, 0, half3(0, 0, 0), smoothness, alpha, brdf);
        half occlusion = lerp(0.75, 1, i.base.y) * (1 - 0.5 * press);
        half3 gi = GlobalIllumination(brdf, inputData.bakedGI, occlusion, ws, n, inputData.viewDirectionWS);
        return BRDFDataToGbuffer(brdf, inputData, smoothness, gi, occlusion);
    }
    ENDHLSL

    SubShader
    {
        // Merged small parts lose their own space, and the pattern of a moving car would run over them.
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+22" "UniversalMaterialType" = "Lit" "DisableBatching" = "True" }
        Pass
        {
            Name "GBuffer"
            Tags { "LightMode" = "UniversalGBuffer" }
            ZWrite On
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma require geometry
            #pragma vertex Vert
            #pragma geometry Geom
            #pragma fragment Frag

            Corner Vert(Attributes v)
            {
                Corner o;
                o.ws = TransformObjectToWorld(v.positionOS);
                o.n = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            Varyings Point_(float3 at, float lift, float3 n, float up)
            {
                Varyings o;
                o.positionWS = at + float3(0, lift, 0);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = n;
                o.base = float2(at.y, up);
                return o;
            }

            // Thicker in the middle of nowhere, thinner where it is steep.
            float Thick(float3 ws, float steep)
            {
                float2 q = Pattern(ws);
                return _Depth * _WC_Amount * steep * (1 - 0.75 * _Shed) * (0.8 + 0.45 * WC_Noise(q * 1.1) + 0.12 * WC_Noise(q * 5.0));
            }

            [maxvertexcount(15)]
            void Geom(triangle Corner v[3], inout TriangleStream<Varyings> stream)
            {
                float3 face = cross(v[1].ws - v[0].ws, v[2].ws - v[0].ws);
                float size = length(face);
                // Mirrored models have their corners in the other order, so the stored normals decide which side is out.
                float3 n = size > 1e-9 ? face / size : float3(0, -1, 0);
                if (dot(n, v[0].n + v[1].n + v[2].n) < 0) n = -n;
                float steep = saturate((n.y - _Flat) / (0.72 - 0.4 * _Flat));
                bool open = steep > 0.01 && (WC_Open(v[0].ws) || WC_Open(v[1].ws) || WC_Open(v[2].ws)
                    || WC_Open((v[0].ws + v[1].ws + v[2].ws) / 3)
                    || WC_Open((v[0].ws + v[1].ws) / 2) || WC_Open((v[1].ws + v[2].ws) / 2) || WC_Open((v[2].ws + v[0].ws) / 2));
                if (!open || _WC_Amount < 0.01 || _Shed > 0.98) return;

                float h[3];
                [unroll] for (int k = 0; k < 3; k++) h[k] = Thick(v[k].ws, steep) + 0.006;
                [unroll] for (int a = 0; a < 3; a++) stream.Append(Point_(v[a].ws, h[a], normalize(lerp(n, v[a].n, 0.5)), 1));
                stream.RestartStrip();
                float3 middle = (v[0].ws + v[1].ws + v[2].ws) / 3;
                [unroll] for (int e = 0; e < 3; e++)
                {
                    int f = e == 2 ? 0 : e + 1;
                    float3 along = v[f].ws - v[e].ws;
                    float3 side = float3(along.z, 0, -along.x);
                    if (dot(side, v[e].ws - middle) < 0) side = -side;
                    side = normalize(side + float3(1e-5, 0, 0));
                    // The normals bend up towards the top, which rounds the rim off in the light.
                    float3 low = normalize(side + float3(0, 0.15, 0)), high = normalize(side * 0.5 + float3(0, 1, 0));
                    // The foot stands out a little. Upright it would lie in one plane with a wall that goes on above, and flicker.
                    float3 foot = side * (0.008 + 0.0004 * distance(middle, _WorldSpaceCameraPos));
                    stream.Append(Point_(v[e].ws + foot, -0.004, low, 0));
                    stream.Append(Point_(v[e].ws, h[e], high, 1));
                    stream.Append(Point_(v[f].ws + foot, -0.004, low, 0));
                    stream.Append(Point_(v[f].ws, h[f], high, 1));
                    stream.RestartStrip();
                }
            }

            FragmentOutput Frag(Varyings i) { return Shade(i); }
            ENDHLSL
        }
    }
}
