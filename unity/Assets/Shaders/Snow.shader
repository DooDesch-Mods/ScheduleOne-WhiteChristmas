// The snow on the ground: a grid that lies on the captured height map and writes into the deferred G-buffer,
// so street lamps, headlights, shadows and SSAO reach it like any other surface of the game.
// Buildings and props are not part of it: they stand in the sheet and carry their own snow (Coat.shader).
Shader "WhiteChristmas/Snow"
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
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+20" "UniversalMaterialType" = "Lit" }
        Pass
        {
            Name "GBuffer"
            Tags { "LightMode" = "UniversalGBuffer" }
            ZWrite On
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "SnowSurface.hlsl"
            FragmentOutput Frag(Varyings i)
            {
                float thick;
                FragmentOutput o;
                if (!Shade(i, WC_SOLID, 1e3, thick, o)) discard;
                return o;
            }
            ENDHLSL
        }
    }
}
