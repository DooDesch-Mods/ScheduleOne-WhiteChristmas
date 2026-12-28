using Il2CppScheduleOne.Weather;
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace WhiteChristmas.Snow;

/// <summary>Falling snow around the camera. It takes the place of rain: the game's rain effects stay hidden and silent
/// meanwhile.</summary>
internal static class Snowfall
{
    private const int FlakeCount = 14000;
    private static readonly Vector3 Box = new(36f, 20f, 36f);

    private static GameObject? _flakes;
    private static Vector3 _drift;
    private static float _shown, _nextRainScan;
    private static readonly List<VisualEffect> HiddenRain = new();
    private static readonly List<AudioSource> MutedRain = new();

    /// <summary>How hard it snows right now, 0..1: always a little, and a blizzard when the game would let it rain.</summary>
    internal static float Strength { get; private set; }

    internal static void Begin()
    {
        _flakes = new GameObject("WhiteChristmas Flakes");
        _flakes.AddComponent<MeshFilter>().sharedMesh = Shapes.Flakes(FlakeCount);
        var r = _flakes.AddComponent<MeshRenderer>();
        r.sharedMaterial = Bundle.Material("WhiteChristmas/Flakes");
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        _shown = 0f;
        Shader.SetGlobalVector("_WC_FlakeBox", Box);
        Shader.SetGlobalFloat("_WC_FlakeAmount", 0f);
    }

    internal static void Tick()
    {
        var weather = S1API.Weather.WeatherManager.Current;
        float rain = weather.HasValue ? Mathf.Max(weather.Value.Rainy, weather.Value.Stormy, weather.Value.Sleet, weather.Value.Hail) : 0f;
        float cloud = weather?.Cloudy ?? 0f;
        Strength = Mathf.MoveTowards(Strength, Mathf.Clamp01(0.3f + 0.2f * cloud + 0.7f * rain), Time.deltaTime * 0.1f);

        float gust = 0.5f + 0.5f * Mathf.Sin(Time.time * 0.23f) * Mathf.Sin(Time.time * 0.071f + 1f);
        Vector3 wind = new Vector3(0.9f, 0, 0.45f) * (0.4f + 1.6f * gust * (0.4f + Strength));
        _drift += (wind + Vector3.down * Mathf.Lerp(0.9f, 1.7f, Strength)) * Time.deltaTime;
        Shader.SetGlobalVector("_WC_FlakeDrift", _drift);

        var me = Player.Local;
        Shader.SetGlobalFloat("_WC_FlakeHole", me != null && me.CurrentVehicle != null ? 2.4f : 0f);

        // Without the height map the flakes would fall through roofs.
        _shown = Mathf.MoveTowards(_shown, SnowField.Ready ? Strength * Season.Flakes : 0f, Time.deltaTime * 0.25f);
        Shader.SetGlobalFloat("_WC_FlakeAmount", _shown);

        if (Time.unscaledTime < _nextRainScan) return;
        _nextRainScan = Time.unscaledTime + 1f;
        HideRain();
        MuteRain();
    }

    // Muted rather than stopped: the game sets volume and filters again whenever the player goes indoors or drives.
    private static void MuteRain()
    {
        if (!NetworkSingleton<EnvironmentManager>.InstanceExists) return;
        foreach (var sound in NetworkSingleton<EnvironmentManager>.Instance.GetComponentsInChildren<AudioSource>(true))
        {
            if (sound == null || sound.mute || !IsRain(sound)) continue;
            sound.mute = true;
            MutedRain.Add(sound);
            Core.Log.Msg("snowfall: muted the rain sound " + sound.name);
        }
    }

    // Wind and thunder stay.
    private static bool IsRain(AudioSource sound)
    {
        string name = sound.name.ToLowerInvariant();
        if (name.Contains("wind") || name.Contains("thunder") || name.Contains("lightning")) return false;
        return name.Contains("rain") || name.Contains("hail") || name.Contains("sleet") || name.Contains("drip")
            || sound.GetComponentInParent<RainController>() != null;
    }

    private static void HideRain()
    {
        if (!NetworkSingleton<EnvironmentManager>.InstanceExists) return;
        foreach (var fx in NetworkSingleton<EnvironmentManager>.Instance.GetComponentsInChildren<VisualEffect>(true))
        {
            if (fx == null || !fx.enabled || !fx.HasFloat("RainStrength")) continue;
            fx.enabled = false;
            HiddenRain.Add(fx);
            Core.Log.Msg("snowfall: hid the rain effect " + fx.name);
        }
    }

    internal static void End()
    {
        if (_flakes != null) Object.Destroy(_flakes);
        _flakes = null;
        int back = 0;
        foreach (var fx in HiddenRain) if (fx != null) { fx.enabled = true; back++; }
        if (HiddenRain.Count > 0) Core.Log.Msg($"snowfall: {back} rain effect(s) shown again");
        HiddenRain.Clear();
        foreach (var sound in MutedRain) if (sound != null) sound.mute = false;
        if (MutedRain.Count > 0) Core.Log.Msg($"snowfall: {MutedRain.Count} rain sound(s) audible again");
        MutedRain.Clear();
        Strength = 0f;
    }
}
