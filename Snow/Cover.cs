using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>
/// What the height map alone cannot tell, for the square around the camera: the ground under roofs and bridges and how
/// far each spot lies from the open sky, where the snow has an edge, and where something warm melts it.
/// </summary>
internal sealed class Cover
{
    private const int Resolution = 1024, EdgeResolution = 2048;
    /// <summary>Metres under a cover up to which the ground is found; wheels carry snow that far.</summary>
    private const float Reach = 9f;
    private const float GuessRadius = 2.5f;

    internal RenderTexture Low { get; private set; }
    internal RenderTexture Edge { get; }
    private RenderTexture _back;
    private readonly Material _under;

    internal Cover()
    {
        _under = Bundle.Material("Hidden/WhiteChristmas/Under");
        Low = HeightMap.Make("low", Resolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBFloat);
        _back = HeightMap.Make("low back", Resolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBFloat);
        Edge = HeightMap.Make("edge", EdgeResolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
    }

    internal int Capture(HeightMap near, List<HeightMap.Surface> surfaces, Material capture)
    {
        Vector4 rect = near.Rect;
        float texel = rect.z / Resolution;
        var a = HeightMap.Make("guess a", Resolution, 0, FilterMode.Point, RenderTextureFormat.RGFloat);
        var guess = HeightMap.Make("guess", Resolution, 0, FilterMode.Point, RenderTextureFormat.RGFloat);
        var peel = HeightMap.Make("peel", Resolution, 32, FilterMode.Point, RenderTextureFormat.RGFloat);
        var walls = HeightMap.Make("walls", Resolution, 0, FilterMode.Point, RenderTextureFormat.R8);
        var cmd = new CommandBuffer { name = "WC cover" };
        int draws = 0;
        try
        {
            HeightMap.SetArea(cmd, rect, Resolution);
            int r = Mathf.RoundToInt(GuessRadius / texel);
            HeightMap.Filter(cmd, capture, near.Texture, a, 2, new Vector4(r, 1, 0, 0));
            HeightMap.Filter(cmd, capture, a, guess, 2, new Vector4(r, 0, 1, 0));

            cmd.SetGlobalTexture("_WC_Raw", new RenderTargetIdentifier(near.Texture));
            cmd.SetGlobalTexture("_WC_Guess", new RenderTargetIdentifier(guess));
            cmd.SetGlobalVector("_WC_Step", new Vector4(1f / Resolution, texel, 0, 0));

            cmd.SetRenderTarget(new RenderTargetIdentifier(peel));
            cmd.ClearRenderTarget(true, true, new Color(-1000f, 0, 0, 0));
            draws += HeightMap.DrawTerrain(cmd, _under, 1);
            draws += HeightMap.DrawSurfaces(cmd, surfaces, rect, _under, 0, s => s.Carries);

            cmd.SetRenderTarget(new RenderTargetIdentifier(walls));
            cmd.ClearRenderTarget(false, true, Color.clear);
            draws += HeightMap.DrawSurfaces(cmd, surfaces, rect, _under, 2, s => s.Stops);

            cmd.SetGlobalTexture("_WC_Peel", new RenderTargetIdentifier(peel));
            cmd.SetGlobalTexture("_WC_Walls", new RenderTargetIdentifier(walls));
            Pass(cmd, null, Low, 3);
            int steps = Mathf.CeilToInt(Reach / texel);
            for (int i = 0; i < steps; i++) Swap(cmd);
            // Into the wall itself, so that the snow touches it, then flat ground behind it without snow.
            cmd.SetGlobalVector("_WC_Step", new Vector4(1f / Resolution, texel, 1, 0));
            Swap(cmd);
            cmd.SetGlobalVector("_WC_Step", new Vector4(1f / Resolution, texel, 1, 10));
            for (int i = 0; i < 3; i++) Swap(cmd);

            Heat.Publish(cmd, rect);
            Pass(cmd, null, Edge, 5);
            Graphics.ExecuteCommandBuffer(cmd);
        }
        finally
        {
            cmd.Release();
            HeightMap.Drop(a, guess, peel, walls);
        }
        return draws;
    }

    private void Swap(CommandBuffer cmd)
    {
        Pass(cmd, Low, _back, 4);
        (Low, _back) = (_back, Low);
    }

    private void Pass(CommandBuffer cmd, RenderTexture? from, RenderTexture to, int pass)
    {
        cmd.SetRenderTarget(new RenderTargetIdentifier(to));
        if (from != null) cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(from));
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, _under, 0, pass);
    }

    internal void Dispose() => HeightMap.Drop(Low, _back, Edge);
}
