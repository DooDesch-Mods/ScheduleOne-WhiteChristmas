using Il2CppScheduleOne.Audio;
using Il2CppScheduleOne.Core.Audio;
using Il2CppScheduleOne.Weather;
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace WhiteChristmas.Snow;

/// <summary>Falling snow around the camera. It takes the place of rain: the game's rain effects stay hidden and silent
/// meanwhile.</summary>
internal static class Snowfall
{
    // Ordinary snowfall uses the first share of the flakes, a storm all of them.
    private const int FlakeCount = 90000;
    private const float CalmShare = 14000f / FlakeCount;
    private static readonly Vector3 Box = new(36f, 20f, 36f);

    private static GameObject? _flakes;
    private static Vector3 _drift;
    private static float _shown, _nextRainScan;
    private static readonly List<VisualEffect> HiddenRain = new();
    private static readonly List<AudioSource> MutedRain = new();

    /// <summary>How hard it snows right now, 0..1: always a little, and a blizzard when the game would let it rain.</summary>
    internal static float Strength { get; private set; }

    /// <summary>0..1: a snowstorm while the game would let it rain hard.</summary>
    internal static float Storm { get; private set; }

    // A second layer close around the camera, only in a storm: this is what makes it thick.
    private static readonly Vector4 NearScale = new(0.45f, 0.6f, 0.45f, 0f);
    private const float NearShare = 0.6f;
    private static GameObject? _near;
    private static Material? _farFlakes, _nearFlakes;

    // The wind twice, the second one deeper.
    private static AudioSource? _howl, _gale;
    private static float _nextHowlSearch;

    internal static void Begin()
    {
        _flakes = new GameObject("WhiteChristmas Flakes");
        _flakes.AddComponent<MeshFilter>().sharedMesh = Shapes.Flakes(FlakeCount);
        var r = _flakes.AddComponent<MeshRenderer>();
        r.sharedMaterial = _farFlakes = Bundle.Material("WhiteChristmas/Flakes");
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;

        _near = new GameObject("WhiteChristmas Near Flakes");
        _near.AddComponent<MeshFilter>().sharedMesh = Shapes.Flakes(FlakeCount);
        var close = _near.AddComponent<MeshRenderer>();
        close.sharedMaterial = _nearFlakes = Bundle.Material("WhiteChristmas/Flakes");
        _nearFlakes.SetVector("_BoxScale", NearScale);
        _nearFlakes.SetFloat("_Share", 0f);
        close.shadowCastingMode = ShadowCastingMode.Off;
        close.receiveShadows = false;
        _shown = 0f;
        Shader.SetGlobalVector("_WC_FlakeBox", Box);
        Shader.SetGlobalFloat("_WC_FlakeAmount", 0f);
    }

    internal static void Tick()
    {
        var weather = S1API.Weather.WeatherManager.Current;
        float rain = Blended(out float blended) ? blended
            : weather.HasValue ? Mathf.Max(weather.Value.Rainy, weather.Value.Stormy, weather.Value.Sleet, weather.Value.Hail) : 0f;
        float cloud = weather?.Cloudy ?? 0f;
        Strength = Mathf.MoveTowards(Strength, Mathf.Clamp01(0.3f + 0.2f * cloud + 0.7f * rain), Time.deltaTime * 0.1f);

        float level = rain <= 0.3f ? rain / 0.3f * 0.4f : Mathf.Lerp(0.4f, 1f, (rain - 0.3f) / 0.7f);
        Storm = Mathf.MoveTowards(Storm, level, Time.deltaTime * 0.1f);

        float gust = 0.5f + 0.5f * Mathf.Sin(Time.time * 0.23f) * Mathf.Sin(Time.time * 0.071f + 1f);
        Vector3 wind = new Vector3(0.9f, 0, 0.45f) * (0.4f + 1.6f * gust * (0.4f + Strength)) * (1f + 3f * Storm);
        _drift += (wind + Vector3.down * Mathf.Lerp(0.9f, 1.7f, Strength) * (1f + 0.6f * Storm)) * Time.deltaTime;
        Howl(gust);
        Shader.SetGlobalVector("_WC_FlakeDrift", _drift);

        var me = Player.Local;
        Shader.SetGlobalFloat("_WC_FlakeHole", me != null && me.CurrentVehicle != null ? 2.4f : 0f);

        // Without the height map the flakes would fall through roofs.
        _shown = Mathf.MoveTowards(_shown, SnowField.Ready ? Strength * Season.Flakes : 0f, Time.deltaTime * 0.25f);
        Shader.SetGlobalFloat("_WC_FlakeAmount", _shown * Mathf.Lerp(CalmShare, 1f, Storm));
        Shader.SetGlobalFloat("_WC_FlakeStreak", Storm);
        _farFlakes?.SetFloat("_Size", 0.022f * (1f + 0.8f * Storm));
        _nearFlakes?.SetFloat("_Size", 0.022f * (1f + 0.4f * Storm));
        _nearFlakes?.SetFloat("_Share", NearShare * Storm);

        if (Time.unscaledTime < _nextRainScan) return;
        _nextRainScan = Time.unscaledTime + 1f;
        HideRain();
        MuteRain();
    }

    // The rain at the camera as the game itself blends it while a weather front moves in; its events only tell which
    // front you stand in.
    private static bool Blended(out float rain)
    {
        rain = 0f;
        if (!NetworkSingleton<EnvironmentManager>.InstanceExists) return false;
        var sky = NetworkSingleton<EnvironmentManager>.Instance;
        var here = sky._targetWeatherVolume;
        if (here == null || here.WeatherProfile == null) return false;
        rain = Wet(here);
        int next = sky._neighbourWeatherVolumeIndex;
        if (sky._hasWeatherVolumeNeighbour && next >= 0 && next < sky._activeWeatherVolumes.Count)
        {
            var other = sky._activeWeatherVolumes[next];
            if (other != null && other.WeatherProfile != null) rain = Mathf.Lerp(rain, Wet(other), sky._neighbourWeatherBlendValue);
        }
        return true;

        static float Wet(WeatherVolume volume)
        {
            var c = volume.WeatherProfile.Conditions;
            return Mathf.Max(c.Rainy, c.Stormy, c.Sleet, c.Hail);
        }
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

    // The wind of the game itself, a second time and as loud as the storm; indoors it is far off.
    private static void Howl(float gust)
    {
        if (_howl == null)
        {
            if (Storm <= 0f || Time.unscaledTime < _nextHowlSearch) return;
            _nextHowlSearch = Time.unscaledTime + 10f;
            var clip = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(c => c != null && c.name.StartsWith("Monotone_Wind"));
            if (clip == null) { Core.Log.Warning("snowfall: the game holds no wind sound, the storm stays silent"); return; }
            var speaker = new GameObject("WhiteChristmas Storm");
            _howl = Loop(speaker, clip, 1f);
            _gale = Loop(speaker, clip, 0.7f);
            Core.Log.Msg("snowfall: the storm howls with " + clip.name);
        }
        var me = Player.Local;
        bool outside = me != null && me.CurrentVehicle == null && Tracks.UnderOpenSky(me.transform.position);
        float slider = Singleton<AudioManager>.InstanceExists ? Singleton<AudioManager>.Instance.GetVolume(EAudioType.Weather) : 1f;
        float target = Storm * (0.7f + 0.3f * gust) * (outside ? 1f : 0.25f) * slider;
        _howl.volume = Mathf.MoveTowards(_howl.volume, target, Time.deltaTime * 0.5f);
        if (_gale != null) _gale.volume = _howl.volume;
    }

    private static AudioSource Loop(GameObject speaker, AudioClip clip, float pitch)
    {
        var source = speaker.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.pitch = pitch;
        source.Play();
        return source;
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
        if (_howl != null) Object.Destroy(_howl.gameObject);
        _howl = _gale = null;
        if (_near != null) Object.Destroy(_near);
        _near = null;
        _farFlakes = _nearFlakes = null;
        Strength = Storm = 0f;
    }
}
