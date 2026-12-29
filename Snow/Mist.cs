using Il2Cpp;
using Il2CppScheduleOne.Weather;

namespace WhiteChristmas.Snow;

/// <summary>Winter fog: the fog of the game comes closer, in slow swells. Its colour follows the hour and the weather.</summary>
internal static class Mist
{
    private static readonly int Density = Shader.PropertyToID("_FogDensity");
    private static ScheduleOneFogFeature.Settings? _fog;
    private static float _end, _start, _share;

    internal static void Begin()
    {
        var feature = NetworkSingleton<EnvironmentManager>.InstanceExists ? NetworkSingleton<EnvironmentManager>.Instance._fogFeature : null;
        if (feature == null) { Core.Log.Warning("winter fog: the game draws no fog here, nothing to thicken"); return; }
        _fog = feature._settings;
        _end = _fog.End;
        _start = _fog.Start;
        _share = 0f;
        Core.Log.Msg($"winter fog: the game fog runs from {_start:0} to {_end:0} m, density {Shader.GetGlobalFloat(Density):0.00}");
    }

    /// <summary>Late, because the weather of the game writes its density every frame.</summary>
    internal static void LateTick()
    {
        if (_fog == null) return;
        _share = Mathf.MoveTowards(_share, 1f, Time.deltaTime / 6f);
        float swell = Mathf.PerlinNoise(Time.time * 0.008f, 3.7f);
        // A snowstorm takes the sight: the fog closes in to a few streets.
        float storm = Snowfall.Storm;
        _fog.Start = Mathf.Lerp(_start, Mathf.Lerp(4f, 1f, storm), _share);
        _fog.End = Mathf.Lerp(_end, Mathf.Lerp(Mathf.Lerp(380f, 850f, swell), 55f, storm), _share);
        Shader.SetGlobalFloat(Density, Mathf.Lerp(Shader.GetGlobalFloat(Density), Mathf.Lerp(0.94f, 0.99f, storm), _share));
    }

    internal static void End()
    {
        if (_fog == null) return;
        _fog.Start = _start;
        _fog.End = _end;
        _fog = null;
    }
}
