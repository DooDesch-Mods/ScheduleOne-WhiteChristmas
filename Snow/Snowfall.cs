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
    // From this much storm on none of the flakes of ordinary snowfall is left between those of the storm.
    private const float CalmGone = 0.35f;
    private static readonly Vector3 Box = new(36f, 20f, 36f);

    // Way after which every layer looks the same again, so that the numbers stay small enough for smooth motion: a multiple
    // of the box of each layer, and eight times that for the storm, which moves the flakes at speeds in steps of 1/8.
    private const float DriftWrap = 72f, GustWrap = 8f * DriftWrap, GustWrapY = 8f * 180f;
    // The noise behind the veils repeats after 128 cells, the widest of which is 32 m.
    private const float RollWrap = 4096f;

    // The mean wind; WC_WindFrame in Air.hlsl uses the same direction.
    private static readonly Vector3 Downwind = new(0.8944f, 0f, 0.4472f), Crosswind = new(-0.4472f, 0f, 0.8944f);

    private sealed class Layer
    {
        internal GameObject Body = null!;
        internal MeshRenderer Renderer = null!;
        internal Material Paint = null!;

        internal void Show(float share)
        {
            bool on = share > 0f;
            if (Renderer.enabled != on) Renderer.enabled = on;
            if (on) Paint.SetFloat("_Share", share);
        }
    }

    // Falling is the ordinary snowfall. The others only exist in a storm: fine specks that the wind drives, in three layers
    // one behind the other, a few large soft flakes right before the eyes, powder that runs low over streets and roofs, and
    // what swirls in the light of the lamps.
    private static Layer? _falling, _near, _driven, _deep, _close, _low, _lamps;
    private static Vector3 _drift, _gustDrift, _eye, _eyeSpeed;
    private static Vector2 _roll;
    private static float _shown, _nextRainScan;
    private static readonly List<VisualEffect> HiddenRain = new();
    private static readonly List<AudioSource> MutedRain = new();

    /// <summary>How hard it snows right now, 0..1: always a little, and a blizzard when the game would let it rain.</summary>
    internal static float Strength { get; private set; }

    /// <summary>0..1: a snowstorm while the game would let it rain hard.</summary>
    internal static float Storm { get; private set; }

    /// <summary>0 in a lull of the storm, 1 in a squall: wind, snow and sight come and go together.</summary>
    internal static float Squall { get; private set; }

#if DEBUG
    /// <summary>Holds the storm at one point between lull and squall.</summary>
    internal static float? Held;
#endif

    // The wind twice, the second one deeper.
    private static AudioSource? _howl, _gale;
    private static float _nextHowlSearch;

    internal static void Begin()
    {
        _falling = Make("Flakes", "Flakes", 14000, 24, 0.022f, Vector3.one);
        _near = Storming("Near Flakes", 55000, 30, 0f, 0.0065f, new Vector3(0.5f, 0.5f, 0.5f), 0.9f);
        _driven = Storming("Driven Flakes", 100000, 25, 0f, 0.0105f, Vector3.one, 0.95f);
        _driven.Paint.SetFloat("_Inner", 4f);
        _deep = Storming("Deep Flakes", 70000, 26, 0f, 0.02f, new Vector3(2f, 1.5f, 2f), 0.9f);
        _deep.Paint.SetFloat("_Inner", 12f);
        _close = Storming("Close Flakes", 1500, 29, 3f, 0.016f, new Vector3(0.25f, 0.3f, 0.25f), 0.5f);
        _low = Storming("Blown Snow", 45000, 27, 1f, 0.008f, Vector3.one, 0.8f);
        _lamps = Storming("Lamp Flakes", 24000, 28, 2f, 0.008f, new Vector3(0.25f, 0.45f, 0.25f), 0.9f);
        _shown = 0f;
        _eye = _eyeSpeed = Vector3.zero;
        Shader.SetGlobalVector("_WC_FlakeBox", Box);
        Shader.SetGlobalFloat("_WC_FlakeStorm", 0f);
        StormLamps.Begin();
    }

    // The kinds are those of StormFlakes.shader.
    private static Layer Storming(string name, int count, int salt, float kind, float size, Vector3 boxScale, float alpha)
    {
        var layer = Make(name, "StormFlakes", count, salt, size, boxScale);
        layer.Paint.SetFloat("_Kind", kind);
        layer.Paint.SetFloat("_Alpha", alpha);
        return layer;
    }

    private static Layer Make(string name, string shader, int count, int salt, float size, Vector3 boxScale)
    {
        var body = new GameObject("WhiteChristmas " + name);
        body.AddComponent<MeshFilter>().sharedMesh = Shapes.Flakes(count, salt);
        var r = body.AddComponent<MeshRenderer>();
        var paint = Bundle.Material("WhiteChristmas/" + shader);
        paint.SetFloat("_Size", size);
        paint.SetVector("_BoxScale", boxScale);
        r.sharedMaterial = paint;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.enabled = false;
        return new Layer { Body = body, Renderer = r, Paint = paint };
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

        var me = Player.Local;
        bool driving = me != null && me.CurrentVehicle != null;
        bool outside = driving || Storm <= 0f || me == null || Tracks.UnderOpenSky(me.transform.position);
        Howl(Blow(), outside && !driving);
        Shader.SetGlobalFloat("_WC_FlakeHole", driving ? 2.4f : 0f);

        // Without the height map the flakes would fall through roofs.
        _shown = Mathf.MoveTowards(_shown, SnowField.Ready ? Strength * Season.Flakes : 0f, Time.deltaTime * 0.25f);
        Shader.SetGlobalFloat("_WC_FlakeStorm", Storm);
        _falling?.Show(_shown * Mathf.Clamp01(1f - Storm / CalmGone));
        float stormy = _shown * Storm;
        _near?.Show(stormy);
        _driven?.Show(stormy);
        _deep?.Show(stormy);
        _close?.Show(stormy);
        _low?.Show(stormy);
        _lamps?.Show(StormLamps.Lit ? stormy : 0f);

        if (Time.unscaledTime < _nextRainScan) return;
        _nextRainScan = Time.unscaledTime + 1f;
        HideRain();
        MuteRain();
    }

    // Moves the snow on and returns how hard it blows, 0..1. The storm comes on top of the breeze of ordinary snowfall.
    private static float Blow()
    {
        float t = Time.time, dt = Time.deltaTime;
        float breeze = 0.5f + 0.5f * Mathf.Sin(t * 0.23f) * Mathf.Sin(t * 0.071f + 1f);
        // Squalls roll in about twice a minute; short gusts shake them and turn the wind.
        float flurry = Mathf.PerlinNoise(t * 0.5f, 9.1f);
        float squall = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, Mathf.PerlinNoise(t * 0.06f, 1.3f)));
#if DEBUG
        if (Held is float held) squall = held;
#endif
        Squall = squall;
        float turn = 60f * (Mathf.PerlinNoise(t * 0.045f, 5.7f) * 2f - 1f) + 10f * (flurry * 2f - 1f);

        Vector3 calm = new Vector3(0.9f, 0, 0.45f) * (0.4f + 1.6f * breeze * (0.4f + Strength)) + Vector3.down * Mathf.Lerp(0.9f, 1.7f, Strength);
        Vector3 storm = (Quaternion.Euler(0f, turn, 0f) * Downwind * (2.5f + 6f * squall + 2.5f * flurry) + Vector3.down * (0.8f + 0.7f * flurry)) * Storm;
        _drift += calm * dt;
        _drift.x = Mathf.Repeat(_drift.x, DriftWrap);
        _drift.z = Mathf.Repeat(_drift.z, DriftWrap);
        _gustDrift += storm * dt;
        _gustDrift = new Vector3(Mathf.Repeat(_gustDrift.x, GustWrap), Mathf.Repeat(_gustDrift.y, GustWrapY), Mathf.Repeat(_gustDrift.z, GustWrap));
        Vector3 air = calm + storm;
        _roll.x = Mathf.Repeat(_roll.x + Vector3.Dot(air, Downwind) * 0.8f * dt, RollWrap);
        _roll.y = Mathf.Repeat(_roll.y + Vector3.Dot(air, Crosswind) * 0.8f * dt, RollWrap);

        // In a moving car the snow comes towards you. A jump across the map is no speed.
        Vector3 eye = PlayerSingleton<PlayerCamera>.InstanceExists ? PlayerSingleton<PlayerCamera>.Instance.transform.position : _eye;
        if (dt > 0f)
        {
            Vector3 speed = (eye - _eye) / dt;
            _eyeSpeed = Vector3.Lerp(_eyeSpeed, speed.sqrMagnitude < 60f * 60f ? speed : Vector3.zero, Mathf.Clamp01(dt * 8f));
        }
        _eye = eye;
        Vector3 fly = air - _eyeSpeed;

        Shader.SetGlobalVector("_WC_FlakeDrift", _drift);
        Shader.SetGlobalVector("_WC_FlakeGust", _gustDrift);
        Shader.SetGlobalVector("_WC_FlakeAir", new Vector4(air.x, air.y, air.z, squall));
        Shader.SetGlobalVector("_WC_FlakeFly", new Vector4(fly.x, fly.y, fly.z, 0f));
        Shader.SetGlobalVector("_WC_FlakeRoll", new Vector4(_roll.x, _roll.y, 0f, 0f));
        StormLamps.Tick(Storm, eye);
        Underground(eye);
        return Mathf.Lerp(breeze, Mathf.Clamp01(0.8f * squall + 0.3f * flurry), Storm);
    }

    private static float _nextUnder;
    private static bool _under;
#if DEBUG
    internal static bool UnderRule = true;
#endif

    /// <summary>It never snows below the ground. A camera under the terrain with something over it is in a cellar, a sewer
    /// or a dig: nothing falls or hazes around it up to well above its head.</summary>
    private static void Underground(Vector3 eye)
    {
        if (Time.unscaledTime >= _nextUnder)
        {
            _nextUnder = Time.unscaledTime + 0.25f;
            bool under = Below(eye) && Physics.Raycast(eye, Vector3.up, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
#if DEBUG
            under &= UnderRule;
#endif
            if (under != _under) Core.Log.Msg(under ? $"snow: the camera is below the ground at {eye}, nothing falls around it" : "snow: the camera is above the ground again");
            _under = under;
        }
        Shader.SetGlobalFloat("_WC_Under", _under ? eye.y + 3f : -100000f);
    }

    private static bool Below(Vector3 eye)
    {
        foreach (var terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null) continue;
            Vector3 from = terrain.transform.position, size = terrain.terrainData.size;
            if (eye.x < from.x || eye.z < from.z || eye.x > from.x + size.x || eye.z > from.z + size.z) continue;
            return eye.y < from.y + terrain.SampleHeight(eye) - 0.4f;
        }
        return false;
    }

    internal static string Describe() =>
        $"{Strength:0.00}, storm {Storm:0.00}, squall {Squall:0.00}, {StormLamps.Describe()}";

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
    private static void Howl(float gust, bool outside)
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
        foreach (var layer in new[] { _falling, _near, _driven, _deep, _close, _low, _lamps })
        {
            if (layer == null) continue;
            if (layer.Body != null) Object.Destroy(layer.Body);
            if (layer.Paint != null) Object.Destroy(layer.Paint);
        }
        _falling = _near = _driven = _deep = _close = _low = _lamps = null;
        StormLamps.End();
        Shader.SetGlobalFloat("_WC_FlakeStorm", 0f);
        int back = 0;
        foreach (var fx in HiddenRain) if (fx != null) { fx.enabled = true; back++; }
        if (HiddenRain.Count > 0) Core.Log.Msg($"snowfall: {back} rain effect(s) shown again");
        HiddenRain.Clear();
        foreach (var sound in MutedRain) if (sound != null) sound.mute = false;
        if (MutedRain.Count > 0) Core.Log.Msg($"snowfall: {MutedRain.Count} rain sound(s) audible again");
        MutedRain.Clear();
        if (_howl != null) Object.Destroy(_howl.gameObject);
        _howl = _gale = null;
        Strength = Storm = Squall = 0f;
    }
}
