using Il2Cpp;
using Il2CppScheduleOne.Weather;
using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>The haze in the air. As winter fog, a switch of its own, the fog of the game comes closer in slow swells. A
/// snowstorm brings its own instead (StormHaze.shader): the game's is dark, knows no rooms, and paints over every
/// see-through flake that has the sky behind it.</summary>
internal static class Mist
{
    private static readonly int Density = Shader.PropertyToID("_FogDensity"), Colour = Shader.PropertyToID("_FogColor"),
        Haze = Shader.PropertyToID("_WC_Haze"), Tint = Shader.PropertyToID("_WC_HazeTint");

    // Share of the view that a metre of a full storm takes, between two squalls and within one: half of it is gone after
    // 32 m and after 15 m.
    private const float LullHaze = 0.022f, SquallHaze = 0.045f;
    // The storm draws the fog from here on. Up to it both share the picture, and the first haze is as thick as the fog.
    private const float TakenOver = 0.15f;

    private static ScheduleOneFogFeature.Settings? _fog;
    private static GameObject? _body;
    private static MeshRenderer? _veil;
    private static Material? _paint;
    private static float _end, _start, _share;
    private static bool _changed;
    // What the game wants and what was written over it, to tell the two apart in a frame without a new value of the game.
    private static float _gameDensity, _ownDensity;

    internal static void Begin()
    {
        _share = 0f;
        _changed = false;
        _ownDensity = float.NaN;
        Shader.SetGlobalVector(Haze, Vector4.zero);

        _body = new GameObject("WhiteChristmas Haze");
        _body.AddComponent<MeshFilter>().sharedMesh = Shapes.Flakes(1, 23);
        _veil = _body.AddComponent<MeshRenderer>();
        _veil.sharedMaterial = _paint = Bundle.Material("WhiteChristmas/StormHaze");
        _veil.shadowCastingMode = ShadowCastingMode.Off;
        _veil.receiveShadows = false;
        _veil.enabled = false;

        var feature = NetworkSingleton<EnvironmentManager>.InstanceExists ? NetworkSingleton<EnvironmentManager>.Instance._fogFeature : null;
        if (feature == null) { Core.Log.Warning("winter fog: the game draws no fog here, only a storm brings haze"); return; }
        _fog = feature._settings;
        _end = _fog.End;
        _start = _fog.Start;
        Core.Log.Msg($"winter fog: the game fog runs from {_start:0} to {_end:0} m, density {Shader.GetGlobalFloat(Density):0.00}, winter fog {(Options.Fog ? "on" : "off")}, a storm brings its own");
    }

    /// <summary>Late, because the weather of the game writes its density and colour every frame.</summary>
    internal static void LateTick()
    {
        _share = Mathf.MoveTowards(_share, Options.Fog ? 1f : 0f, Time.deltaTime / 6f);
        float storm = Snowfall.Storm, over = Mathf.SmoothStep(0f, 1f, storm / TakenOver);
        float usual = Thicken(over);
        if (_veil != null && _veil.enabled != storm > 0f) _veil.enabled = storm > 0f;
        if (storm <= 0f) return;
        float full = Mathf.Lerp(LullHaze, SquallHaze, Snowfall.Squall);
        Shader.SetGlobalVector(Haze, new Vector4(Mathf.Lerp(usual, full, storm), over, 0f, 0f));
        Shader.SetGlobalVector(Tint, Shader.GetGlobalVector(Colour));
    }

    // Sets the fog of the game and returns how much of the view a metre of it takes without the storm.
    private static float Thicken(float over)
    {
        if (_fog == null) return 0f;
        if (_share <= 0f && over <= 0f)
        {
            if (_changed) Restore();
            _changed = false;
            return 0f;
        }
        _changed = true;

        float swell = Mathf.PerlinNoise(Time.time * 0.008f, 3.7f);
        _fog.Start = Mathf.Lerp(_start, 4f, _share);
        _fog.End = Mathf.Lerp(_end, Mathf.Lerp(380f, 850f, swell), _share);
        float density = Shader.GetGlobalFloat(Density);
        if (density != _ownDensity) _gameDensity = density;
        float wanted = Mathf.Lerp(_gameDensity, 0.94f, _share);
        _ownDensity = wanted * (1f - over);
        Shader.SetGlobalFloat(Density, _ownDensity);
        // The game's fog leaves 1 % of the view at its end when the density is 1.
        return wanted * 4.605f / Mathf.Max(_fog.End - _fog.Start, 1f);
    }

    private static void Restore()
    {
        if (_fog == null) return;
        _fog.Start = _start;
        _fog.End = _end;
        // Only where the last value is still the one written here.
        if (Shader.GetGlobalFloat(Density) == _ownDensity) Shader.SetGlobalFloat(Density, _gameDensity);
        _ownDensity = float.NaN;
    }

    internal static void End()
    {
        if (_changed) Restore();
        _fog = null;
        _changed = false;
        Shader.SetGlobalVector(Haze, Vector4.zero);
        if (_body != null) Object.Destroy(_body);
        if (_paint != null) Object.Destroy(_paint);
        _body = null;
        _veil = null;
        _paint = null;
    }
}
