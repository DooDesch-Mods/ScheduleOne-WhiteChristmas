using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Audio;
using Il2CppScheduleOne.Core.Audio;

namespace WhiteChristmas;

/// <summary>The mod's own sounds, played through the game's mixer so its volume sliders apply.</summary>
internal static class Sounds
{
    private const int Voices = 32;
    private static readonly Dictionary<string, AudioClip?> Clips = new();
    private static readonly List<AudioSource> Pool = new();
    private static int _next;

    /// <summary>Plays one of the numbered variants of a sound at a point; null plays it in the player's head.</summary>
    internal static void PlayAny(string name, int variants, Vector3? at, float volume = 1f, float pitch = 1f, float range = 28f, float near = 0f) =>
        Play(name + Random.Range(1, variants + 1), at, volume, pitch * Random.Range(0.92f, 1.08f), range, near);

    /// <summary>Full loudness up to <paramref name="near"/> metres, half of it at twice as far, as the sounds of the game do.
    /// Beyond the range nothing is played.</summary>
    internal static void Play(string name, Vector3? at, float volume = 1f, float pitch = 1f, float range = 28f, float near = 0f)
    {
        if (at is Vector3 there && Beyond(there, range)) return;
        var clip = Clip(name);
        if (clip == null) return;
        var source = Voice();
        source.transform.position = at ?? Vector3.zero;
        source.spatialBlend = at.HasValue ? 1f : 0f;
        Reach(source, range, near);
        source.pitch = pitch;
        source.volume = volume * GameVolume();
        source.clip = clip;
        source.Play();
    }

    /// <summary>How a source gets quieter with distance; without a near distance it follows from the range.</summary>
    internal static void Reach(AudioSource source, float range, float near = 0f)
    {
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = near > 0f ? near : Mathf.Clamp(range * 0.12f, 2f, 30f);
        source.maxDistance = range;
    }

    internal static bool Beyond(Vector3 at, float range) =>
        PlayerSingleton<PlayerCamera>.InstanceExists && Vector3.Distance(at, PlayerSingleton<PlayerCamera>.Instance.transform.position) > range;

    internal static float GameVolume() =>
        Singleton<AudioManager>.InstanceExists ? Singleton<AudioManager>.Instance.GetVolume(EAudioType.FX, true) : 1f;

    private static AudioSource Voice()
    {
        for (int i = 0; i < Pool.Count; i++)
        {
            _next = (_next + 1) % Pool.Count;
            if (Pool[_next] != null && !Pool[_next].isPlaying) return Pool[_next];
        }
        Pool.RemoveAll(s => s == null);
        if (Pool.Count >= Voices) { _next = (_next + 1) % Pool.Count; return Pool[_next]; }
        var made = Source("WhiteChristmas voice " + Pool.Count);
        Pool.Add(made);
        _next = Pool.Count - 1;
        return made;
    }

#if DEBUG
    internal static AudioSource? Latest => _next < Pool.Count ? Pool[_next] : null;
#endif

    internal static AudioSource Source(string name)
    {
        var go = new GameObject(name);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.dopplerLevel = 0f;
        Reach(source, 28f);
        if (Singleton<AudioManager>.InstanceExists) source.outputAudioMixerGroup = Singleton<AudioManager>.Instance.MainGameMixer;
        return source;
    }

    internal static AudioClip? Clip(string name)
    {
        if (Clips.TryGetValue(name, out var known) && (known != null || name.Length == 0)) return known;
        try { return Clips[name] = Read(name); }
        catch (Exception e)
        {
            if (!Clips.ContainsKey(name)) Core.Log.Error($"sounds: {name} cannot be played: {e.Message}");
            return Clips[name] = null;
        }
    }

    // The files come from Assets/sounds.py: one RIFF header of 44 bytes, then mono 16 bit samples.
    private static AudioClip Read(string name)
    {
        byte[] wav = Bundle.Resource("WhiteChristmas.sounds." + name);
        int rate = BitConverter.ToInt32(wav, 24), count = (wav.Length - 44) / 2;
        var samples = new Il2CppStructArray<float>(count);
        for (int i = 0; i < count; i++) samples[i] = BitConverter.ToInt16(wav, 44 + i * 2) / 32768f;
        var clip = AudioClip.Create("WC " + name, count, 1, rate, false);
        clip.SetData(samples, 0);
        clip.hideFlags = HideFlags.HideAndDontSave;
        return clip;
    }

    internal static void End()
    {
        foreach (var s in Pool) if (s != null) Object.Destroy(s.gameObject);
        Pool.Clear();
    }
}
