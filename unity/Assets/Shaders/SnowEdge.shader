// The last centimetres where the snow on the ground runs out, blended over the ground in the G-buffer.
// The alpha channels hold material flags, so only colours are written; normals stay those of the ground.
Shader "WhiteChristmas/SnowEdge"
{
    Properties
    {
        _Fresh ("Fresh snow", Color) = (0.86, 0.90, 0.97, 1)
        _Packed ("Packed snow", Color) = (0.66, 0.73, 0.84, 1)
        _Slush ("Road slush", Color) = (0.42, 0.42, 0.44, 1)
        _Layer ("0 topmost ground, 1 below bridges", Float) = 0
        _HasLow ("1 on tiles close to the camera", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+21" "UniversalMaterialType" = "Lit" }
        Pass
        {
            Name "GBuffer"
            Tags { "LightMode" = "UniversalGBuffer" }
            ZWrite Off
            ZTest LEqual
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB 0
            ColorMask 0 1
            ColorMask 0 2
            ColorMask RGB 3
            ColorMask 0 4
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "SnowSurface.hlsl"
            void Frag(Varyings i, out float4 o0 : SV_Target0, out float4 o1 : SV_Target1, out float4 o2 : SV_Target2, out float4 o3 : SV_Target3)
            {
                float thick;
                FragmentOutput s = Shade(i, thick);
                clip(thick - 0.0005);
                clip(WC_SOLID - thick);
                float a = smoothstep(0, 1, saturate(thick / WC_SOLID));
                o0 = float4(s.GBuffer0.rgb, a);
                o1 = 0;
                o2 = 0;
                o3 = float4(s.GBuffer3.rgb, a);
            }
            ENDHLSL
        }
    }
}
