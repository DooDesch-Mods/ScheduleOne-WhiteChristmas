using Il2Cpp;
using Il2CppScheduleOne.Weather;

namespace WhiteChristmas.Snow;

/// <summary>The fog of the game. As winter fog, a switch of its own, it comes closer in slow swells. In a snowstorm it
/// always does: it is the snow in the air that is too far off to see as flakes.</summary>
internal static class Mist
{
    private static readonly int Density = Shader.PropertyToID("_FogDensity"), Colour = Shader.PropertyToID("_FogColor");

    // How far one sees in a full storm, in m, between two squalls and within one.
    private const float LullSight = 95f, SquallSight = 38f;

    private static ScheduleOneFogFeature.Settings? _fog;
    private static float _end, _start, _share;
    private static bool _changed;
    // What the game wants and what was written over it, to tell the two apart in a frame without a new value of the game.
    private static float _gameDensity, _ownDensity;
    private static Vector4 _gameColour, _ownColour;

    internal static void Begin()
    {
        var feature = NetworkSingleton<EnvironmentManager>.InstanceExists ? NetworkSingleton<EnvironmentManager>.Instance._fogFeature : null;
        if (feature == null) { Core.Log.Warning("winter fog: the game draws no fog here, nothing to thicken"); return; }
        _fog = feature._settings;
        _end = _fog.End;
        _start = _fog.Start;
        _share = 0f;
        _changed = false;
        _ownDensity = float.NaN;
        _ownColour = new Vector4(float.NaN, 0f, 0f, 0f);
        Core.Log.Msg($"winter fog: the game fog runs from {_start:0} to {_end:0} m, density {Shader.GetGlobalFloat(Density):0.00}, winter fog {(Options.Fog ? "on" : "only in a storm")}");
    }

    /// <summary>Late, because the weather of the game writes its density and colour every frame.</summary>
    internal static void LateTick()
    {
        if (_fog == null) return;
        _share = Mathf.MoveTowards(_share, Options.Fog ? 1f : 0f, Time.deltaTime / 6f);
        float storm = Snowfall.Storm, squall = Snowfall.Squall;
        if (_share <= 0f && storm <= 0f)
        {
            if (_changed) { _fog.Start = _start; _fog.End = _end; }
            _changed = false;
            return;
        }
        _changed = true;

        float swell = Mathf.PerlinNoise(Time.time * 0.008f, 3.7f);
        float start = Mathf.Lerp(_start, 4f, _share), end = Mathf.Lerp(_end, Mathf.Lerp(380f, 850f, swell), _share);
        // A room stays clear, only what is behind its windows sinks into the snow.
        _fog.Start = Mathf.Lerp(start, Mathf.Lerp(14f, 1f, Snowfall.Open), storm);
        // Blended by how thick the air is and not by metres, so that a light storm is seen as well.
        _fog.End = 1f / Mathf.Lerp(1f / Mathf.Max(end, 1f), 1f / Mathf.Lerp(LullSight, SquallSight, squall), storm);

        float density = Shader.GetGlobalFloat(Density);
        if (density != _ownDensity) _gameDensity = density;
        _ownDensity = Mathf.Lerp(_gameDensity, 0.94f, _share);
        _ownDensity = Mathf.Lerp(_ownDensity, Mathf.Max(_ownDensity, 0.97f), storm);
        Shader.SetGlobalFloat(Density, _ownDensity);

        if (storm <= 0f) return;
        // Air full of snow is paler than the rain the game has its fog for, most of all in a squall.
        var colour = Shader.GetGlobalVector(Colour);
        if (colour.x != _ownColour.x || colour.y != _ownColour.y || colour.z != _ownColour.z) _gameColour = colour;
        float pale = 1f + (0.7f + 0.8f * squall) * storm;
        _ownColour = new Vector4(_gameColour.x * pale, _gameColour.y * pale, _gameColour.z * pale, _gameColour.w);
        Shader.SetGlobalVector(Colour, _ownColour);
    }

    internal static void End()
    {
        if (_fog == null) return;
        _fog.Start = _start;
        _fog.End = _end;
        _fog = null;
    }
}
