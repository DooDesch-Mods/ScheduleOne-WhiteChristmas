namespace WhiteChristmas.Snow;

/// <summary>
/// How thick the snow lies at a spot, for things that are set down on it. The shape of the untouched snow is counted the
/// same way as in the shaders (SnowField.hlsl and Noise.hlsl); what differs there has to change here as well.
/// </summary>
internal static class Bed
{
    /// <summary>Metres of untouched snow in the open.</summary>
    internal static float Untouched(Vector3 at, bool road)
    {
        float depth = road ? SnowField.RoadDepth : SnowField.GroundDepth;
        return depth * (0.6f + 0.8f * Drift(new Vector2(at.x, at.z))) * SnowField.Lying;
    }

    /// <summary>Metres of snow as it lies there now, with tracks and edges. Reads three texels back from the graphics
    /// card, so it is for single moments and not for every frame.</summary>
    internal static float Now(Vector3 at, out bool road)
    {
        road = false;
        if (!SnowField.Ready) return 0f;
        Color ground = SnowField.Texel(SnowField.Map.Ground, at), edge = SnowField.Texel(SnowField.Map.Edge, at), track = Tracks.Pressed(at);
        road = ground.g > 0.5f;
        float deep = Untouched(at, road) * Round(edge.r / 0.17f) * Round(1f - Mathf.Clamp01(edge.g * 1.25f));
        return deep * (1f - Mathf.Clamp01(track.r));
    }

    private static float Round(float x)
    {
        x = 1f - Mathf.Clamp01(x);
        return Mathf.Sqrt(1f - x * x);
    }

    private static float Drift(Vector2 xz)
    {
        Vector2 p = Turn(xz), q = Turn(p * 1.93f + Vector2.one * 11.3f);
        var warp = new Vector2(Noise(p * 0.21f), Noise(p * 0.21f + Vector2.one * 53.7f));
        float swell = Noise(p * 0.13f + warp), dune = Noise(new Vector2(q.x * 0.22f, q.y * 0.6f) + warp * 2f), small = Noise(Turn(q) * 0.9f + warp * 3f);
        return Mathf.Clamp01(0.5f + swell * 0.55f + dune * 0.35f + small * 0.12f);
    }

    private static Vector2 Turn(Vector2 p) => new(0.8f * p.x - 0.6f * p.y, 0.6f * p.x + 0.8f * p.y);

    private static float Hash(float x, float y)
    {
        unchecked
        {
            uint n = ((uint)(int)x * 1597334677u ^ (uint)(int)y * 3812015801u) * 1597334677u;
            n ^= n >> 15; n *= 2246822519u; n ^= n >> 13;
            return n * (1f / 4294967295f);
        }
    }

    private static float Noise(Vector2 p)
    {
        float x = Mathf.Floor(p.x), y = Mathf.Floor(p.y), fx = p.x - x, fy = p.y - y;
        float Corner(int i, int j)
        {
            // The noise of the shaders repeats after 128 cells.
            float a = Hash((int)(x + i) & 127, (int)(y + j) & 127) * 6.2831853f;
            return Mathf.Cos(a) * (fx - i) + Mathf.Sin(a) * (fy - j);
        }
        static float Ease(float f) => f * f * f * (f * (f * 6f - 15f) + 10f);
        float u = Ease(fx);
        return Mathf.Lerp(Mathf.Lerp(Corner(0, 0), Corner(1, 0), u), Mathf.Lerp(Corner(0, 1), Corner(1, 1), u), Ease(fy));
    }
}
