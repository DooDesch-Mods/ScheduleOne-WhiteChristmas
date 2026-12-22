namespace WhiteChristmas.Snow;

/// <summary>Keeps snow from burning out under a clear sky: the stronger the sun, the less of its light the snow returns.</summary>
internal static class Glare
{
    // Sunlight on flat ground up to which snow keeps its full brightness.
    private static float _limit = 0.85f;

    internal static void Tick() => Shader.SetGlobalFloat("_WC_Dim", Dim());

    internal static void End() => Shader.SetGlobalFloat("_WC_Dim", 0f);

    private static float Sun()
    {
        var sun = RenderSettings.sun;
        if (sun == null || !sun.enabled) return 0f;
        return sun.intensity * sun.color.linear.maxColorComponent * Mathf.Max(0f, -sun.transform.forward.y);
    }

    private static float Dim() => 1f - Mathf.Min(1f, _limit / Mathf.Max(Sun(), 0.001f));

#if DEBUG
    internal static string Describe(float limit)
    {
        if (limit > 0f) _limit = limit;
        var sun = RenderSettings.sun;
        return $"sun {Sun():0.00} on the ground (intensity {(sun == null ? 0f : sun.intensity):0.00}), sky {RenderSettings.ambientSkyColor}, limit {_limit:0.00}, dim {Dim():0.00}";
    }
#endif
}
