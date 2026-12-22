using DooDesch.Localization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Audio;
using Il2CppScheduleOne.FX;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.UI;
using UnityEngine.UI;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// A nose full of snow: brain freeze, and after yellow snow a bad trip. Everything here is seen and heard by the local
/// player only, hurts nobody and is not saved.
/// </summary>
internal static class Sniff
{
    private const float FreezeSeconds = 6f, TripSeconds = 45f, FadeIn = 2f, FadeOut = 5f, HeadSeconds = 6f, SnowmanSeconds = 20f;
    private const string Label = "whitechristmas trip";

    private sealed class Parcel
    {
        internal Transform Body = null!;
        internal float Ground, Speed, Spin;
    }

    private static GameObject? _overlay;
    private static Image? _vignette;
    private static AudioSource? _snort;
    private static float _frozen = -100f, _nextBreath;

    private static bool _tripping, _ownsScreen, _distorted;
    private static float _tripTime, _nextGag;
    private static int _gag;
    private static float _baseChroma, _baseSaturation, _baseBloom;
    private static Quaternion _cameraRest;
    private static PsychedelicFullScreenFeature.MaterialProperties? _screen;
    private static float _screenRest, _screenFull;

    private static readonly List<NPC> Heads = new();
    private static float _headsUntil;
    private static GameObject? _snowman;
    private static float _snowmanUntil;
    private static bool _snowmanSeen;
    private static readonly List<Parcel> Parcels = new();
    private static Material? _wrap, _ribbon;

    /// <summary>The local player sniffed a ball; true for a yellow one.</summary>
    internal static event Action<bool>? Sniffed;

    /// <summary>A trip ran to its end with the player still standing.</summary>
    internal static event Action? Survived;

    internal static bool Tripping => _tripping;

    internal static void Begin()
    {
        _frozen = -100f;
        _tripping = false;
    }

    /// <summary>Takes the ball up the nose. The hands play the movement before this.</summary>
    internal static void Take(bool yellow)
    {
        var cam = PlayerSingleton<PlayerCamera>.Instance;
        Transform view = cam.transform;
        Snort();
        Player.Local.SendAnimationTrigger("Snort");
        Effects.Burst("Scoop", view.position + view.forward * 0.3f - view.up * 0.08f, view.up, 0.3f);
        cam.StartCameraShake(0.5f, 0.8f);
        _frozen = Time.time;
        _nextBreath = Time.time + 0.7f;
        Feedback.Say(yellow ? L10n.T("That was not lemon.") : L10n.T("Brain freeze!"));
        Core.Log.Msg($"sniff: took {(yellow ? "yellow" : "white")} snow");
        if (yellow) StartTrip();
        Sniffed?.Invoke(yellow);
    }

    // The game's own snort, which every NPC carries for using cocaine.
    private static void Snort()
    {
        if (_snort == null)
        {
            AudioClip? clip = null;
            var all = NPCManager.NPCRegistry;
            for (int i = 0; i < all.Count && clip == null; i++)
            {
                var sound = all[i]?.Behaviour?.ConsumeProductBehaviour?.SnortSound;
                if (sound != null) clip = sound.Clip;
            }
            if (clip == null)
            {
                Core.Log.Warning("sniff: the game's snort sound was not found, using the scoop sound");
                Sounds.Play("scoop", null, 0.8f, 1.4f);
                return;
            }
            _snort = Sounds.Source("WhiteChristmas snort");
            _snort.spatialBlend = 0f;
            _snort.clip = clip;
        }
        _snort.volume = Sounds.GameVolume();
        _snort.Play();
    }

    internal static void Tick()
    {
        float frozen = Time.time - _frozen;
        bool cold = frozen < FreezeSeconds;
        if (cold && _nextBreath > 0 && Time.time >= _nextBreath)
        {
            _nextBreath = frozen < 4f ? Time.time + 1.6f : 0f;
            Transform view = PlayerSingleton<PlayerCamera>.Instance.transform;
            Effects.Burst("Breath", view.position + view.forward * 0.35f - view.up * 0.12f, view.forward);
        }
        Vignette(cold ? Mathf.Clamp01(frozen / 0.25f) * Mathf.Clamp01((FreezeSeconds - frozen) / 2f) : 0f);
        if (_tripping) Trip();
    }

    internal static void LateTick()
    {
        if (!_tripping || !PlayerSingleton<PlayerCamera>.InstanceExists) return;
        float roll = Envelope() * (Mathf.Sin(_tripTime * 1.1f) * 7f + Mathf.Sin(_tripTime * 2.7f) * 2f);
        PlayerSingleton<PlayerCamera>.Instance.Camera.transform.localRotation = _cameraRest * Quaternion.Euler(0, 0, roll);
    }

    private static float Envelope() => Mathf.Clamp01(_tripTime / FadeIn) * Mathf.Clamp01((TripSeconds - _tripTime) / FadeOut);

    private static void StartTrip()
    {
        if (_tripping)
        {
            // A second dose starts the time over without fading in again.
            _tripTime = Mathf.Min(_tripTime, FadeIn);
            return;
        }
        if (!Singleton<PostProcessingManager>.InstanceExists) { Core.Log.Warning("sniff: no post processing, there is no trip"); return; }
        var post = Singleton<PostProcessingManager>.Instance;
        _tripping = true;
        _tripTime = 0;
        _nextGag = 3f;
        _gag = Random.Range(0, 4);
        _baseChroma = post.ChromaticAberrationController.CurrentValue;
        _baseSaturation = post.SaturationController.CurrentValue;
        _baseBloom = post.BloomController.CurrentValue;
        _cameraRest = PlayerSingleton<PlayerCamera>.Instance.Camera.transform.localRotation;

        var rest = post.GetPsychedelicEffectDataPreset("Default");
        var full = post.GetPsychedelicEffectDataPreset("Active");
        _ownsScreen = false;
        if (rest == null || full == null) Core.Log.Warning("sniff: the game's psychedelic presets are missing, the trip runs without them");
        // A blend above the resting one means the game already uses the effect.
        else if (post.GetActivePsychedelicEffectProperties().Blend > rest.Blend + 0.001f)
            Core.Log.Msg("sniff: the psychedelic screen effect is in use, the trip leaves it alone");
        else
        {
            _screenRest = rest.Blend;
            _screenFull = full.Blend;
            _screen = full.ConvertToMaterialProperties();
            _screen.Blend = _screenRest;
            post.SetPsychedelicEffectProperties(_screen);
            post.SetPsychedelicEffectActive(true);
            _ownsScreen = true;
        }
        if (Singleton<AudioManager>.InstanceExists && Singleton<MusicManager>.InstanceExists && !Player.Local.Schizophrenic)
        {
            Singleton<AudioManager>.Instance.SetDistorted(true);
            Singleton<MusicManager>.Instance.SetMusicDistorted(true);
            _distorted = true;
        }
        Core.Log.Msg("sniff: the trip begins");
    }

    private static void Trip()
    {
        var p = Player.Local;
        if (p == null || !p.Health.IsAlive || p.IsSleeping || p.IsArrested)
        {
            StopTrip("the player died, sleeps or was arrested");
            return;
        }
        _tripTime += Time.deltaTime;
        if (_tripTime >= TripSeconds)
        {
            StopTrip("it wore off");
            Survived?.Invoke();
            return;
        }
        float strength = Envelope(), t = _tripTime, wave = 0.65f + 0.35f * Mathf.Sin(t * 1.7f);
        if (Singleton<PostProcessingManager>.InstanceExists)
        {
            var post = Singleton<PostProcessingManager>.Instance;
            post.ChromaticAberrationController.AddOverride(Mathf.Lerp(_baseChroma, wave, strength), 9, Label);
            post.SaturationController.AddOverride(Mathf.Lerp(_baseSaturation, 55f + 55f * Mathf.Sin(t * 1.3f), strength), 9, Label);
            post.BloomController.AddOverride(_baseBloom + strength * wave * 2.5f, 9, Label);
            post.ColorFilterController.AddOverride(Color.Lerp(Color.white, Color.HSVToRGB(Mathf.Repeat(t * 0.07f, 1f), 0.5f, 1f), strength), 9, Label);
            if (_ownsScreen && _screen != null) _screen.Blend = Mathf.Lerp(_screenRest, _screenFull, strength * wave);
        }
        PlayerSingleton<PlayerCamera>.Instance.FoVChangeSmoother.AddOverride(strength * Mathf.Sin(t * 2.1f) * 14f, 9, Label);

        if (t >= _nextGag && t < TripSeconds - FadeOut)
        {
            _nextGag = t + Random.Range(4f, 6f);
            switch (_gag++ % 4)
            {
                case 0: OddHeads(); break;
                case 1: Snowman(); break;
                case 2: Sounds.Play("carol", null, 0.3f, 0.5f); break;
                default: RainParcels(); break;
            }
        }
        if (Heads.Count > 0 && Time.time >= _headsUntil) ResetHeads();
        WatchSnowman();
        Fall();
    }

    private static void OddHeads()
    {
        ResetHeads();
        float size = Random.value < 0.5f ? 1.3f : -0.6f;
        Vector3 here = Player.Local.PlayerBasePosition;
        var all = NPCManager.NPCRegistry;
        for (int i = 0; i < all.Count && Heads.Count < 8; i++)
        {
            var npc = all[i];
            if (npc == null || npc.Avatar == null || npc.Avatar.Effects == null || (npc.transform.position - here).sqrMagnitude > 225f) continue;
            npc.Avatar.Effects.HeadSizeBoost.AddOverride(size, 9, Label);
            Heads.Add(npc);
        }
        _headsUntil = Time.time + HeadSeconds;
    }

    private static void ResetHeads()
    {
        foreach (var npc in Heads)
            if (npc != null && npc.Avatar != null && npc.Avatar.Effects != null) npc.Avatar.Effects.HeadSizeBoost.RemoveOverride(Label);
        Heads.Clear();
    }

    // Stands far behind the player. Once seen, it is gone at the next look.
    private static void Snowman()
    {
        if (_snowman != null) return;
        Transform view = PlayerSingleton<PlayerCamera>.Instance.transform;
        Vector3 back = -new Vector3(view.forward.x, 0, view.forward.z).normalized;
        Vector3 at = Player.Local.PlayerBasePosition + back * Random.Range(18f, 26f);
        if (Physics.Raycast(at + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 60f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore))
            at = hit.point;
        _snowman = new GameObject("WhiteChristmas giant snowman");
        _snowman.transform.position = at;
        float height = 0;
        foreach (float radius in new[] { 2.4f, 1.6f, 1.05f })
        {
            var part = Effects.Lump("part", 0).transform;
            part.SetParent(_snowman.transform, false);
            height += radius * 0.85f;
            part.localPosition = Vector3.up * height;
            part.localScale = Vector3.one * radius;
            height += radius * 0.75f;
        }
        _snowmanSeen = false;
        _snowmanUntil = Time.time + SnowmanSeconds;
    }

    private static void WatchSnowman()
    {
        if (_snowman == null) return;
        Vector3 v = PlayerSingleton<PlayerCamera>.Instance.Camera.WorldToViewportPoint(_snowman.transform.position + Vector3.up * 3f);
        bool inView = v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1;
        if (inView) _snowmanSeen = true;
        if ((!_snowmanSeen || inView) && Time.time < _snowmanUntil) return;
        Object.Destroy(_snowman);
        _snowman = null;
    }

    private static void RainParcels()
    {
        Vector3 here = Player.Local.PlayerBasePosition;
        for (int i = 0; i < 18; i++)
        {
            Vector2 side = Random.insideUnitCircle * 9f;
            float size = Random.Range(0.18f, 0.4f);
            var box = Box("WhiteChristmas falling gift", _wrap != null ? _wrap : _wrap = Cloth(new Color(0.85f, 0.08f, 0.1f)), null);
            box.localScale = Vector3.one * size;
            box.position = here + new Vector3(side.x, Random.Range(7f, 13f), side.y);
            var ribbon = _ribbon != null ? _ribbon : _ribbon = Cloth(new Color(1f, 0.82f, 0.25f));
            Box("ribbon", ribbon, box).localScale = new Vector3(1.04f, 1.04f, 0.18f);
            Box("ribbon", ribbon, box).localScale = new Vector3(0.18f, 1.04f, 1.04f);
            Parcels.Add(new Parcel { Body = box, Ground = here.y + size * 0.5f, Speed = Random.Range(2.5f, 4.5f), Spin = Random.Range(-90f, 90f) });
        }
    }

    // A cube without its collider, so nothing bumps into it.
    private static Transform Box(string name, Material material, Transform? parent)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        var collider = go.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        if (parent != null) go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static Material Cloth(Color colour)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WC trip gift", hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", colour);
        return m;
    }

    private static void Fall()
    {
        for (int i = Parcels.Count - 1; i >= 0; i--)
        {
            var p = Parcels[i];
            if (p.Body != null && p.Body.position.y > p.Ground)
            {
                p.Body.position += Vector3.down * p.Speed * Time.deltaTime;
                p.Body.Rotate(0, p.Spin * Time.deltaTime, 0, Space.World);
                continue;
            }
            if (p.Body != null) Object.Destroy(p.Body.gameObject);
            Parcels.RemoveAt(i);
        }
    }

    private static void StopTrip(string why)
    {
        if (!_tripping) return;
        _tripping = false;
        ResetHeads();
        if (_snowman != null) Object.Destroy(_snowman);
        _snowman = null;
        foreach (var p in Parcels) if (p.Body != null) Object.Destroy(p.Body.gameObject);
        Parcels.Clear();
        if (Singleton<PostProcessingManager>.InstanceExists)
        {
            var post = Singleton<PostProcessingManager>.Instance;
            post.ChromaticAberrationController.RemoveOverride(Label);
            post.SaturationController.RemoveOverride(Label);
            post.BloomController.RemoveOverride(Label);
            post.ColorFilterController.RemoveOverride(Label);
            if (_ownsScreen)
            {
                var rest = post.GetPsychedelicEffectDataPreset("Default");
                if (rest != null) post.SetPsychedelicEffectProperties(rest.ConvertToMaterialProperties());
                post.SetPsychedelicEffectActive(false);
            }
        }
        _ownsScreen = false;
        _screen = null;
        if (PlayerSingleton<PlayerCamera>.InstanceExists)
        {
            var cam = PlayerSingleton<PlayerCamera>.Instance;
            cam.FoVChangeSmoother.RemoveOverride(Label);
            cam.Camera.transform.localRotation = _cameraRest;
        }
        if (_distorted && Singleton<AudioManager>.InstanceExists && Singleton<MusicManager>.InstanceExists
            && (Player.Local == null || !Player.Local.Schizophrenic))
        {
            Singleton<AudioManager>.Instance.SetDistorted(false);
            Singleton<MusicManager>.Instance.SetMusicDistorted(false);
        }
        _distorted = false;
        Core.Log.Msg("sniff: the trip ends, " + why);
    }

    private static void Vignette(float alpha)
    {
        if (alpha <= 0f)
        {
            if (_vignette != null && _vignette.enabled) _vignette.enabled = false;
            return;
        }
        if (_overlay == null)
        {
            if (!Singleton<HUD>.InstanceExists) return;
            _overlay = new GameObject("WhiteChristmas brain freeze");
            var rect = _overlay.AddComponent<RectTransform>();
            rect.SetParent(Singleton<HUD>.Instance.canvas.transform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.SetAsFirstSibling();
            _vignette = _overlay.AddComponent<Image>();
            _vignette.sprite = Ring();
            _vignette.raycastTarget = false;
        }
        _vignette!.enabled = true;
        _vignette.color = new Color(0.42f, 0.68f, 1f, alpha);
    }

    // Clear in the middle, frosted towards the corners.
    private static Sprite Ring()
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Il2CppStructArray<Color32>(n * n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                float d = Mathf.Sqrt(u * u + v * v) + (Mathf.PerlinNoise(u * 8f + 3, v * 8f + 11) - 0.5f) * 0.2f;
                pixels[y * n + x] = new Color(1f, 1f, 1f, Mathf.SmoothStep(0, 0.9f, Mathf.Clamp01((d - 0.45f) / 0.75f)));
            }
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    internal static void End()
    {
        StopTrip("winter ends");
        _frozen = -100f;
        if (_overlay != null) Object.Destroy(_overlay);
        _overlay = null;
        _vignette = null;
        if (_snort != null) Object.Destroy(_snort.gameObject);
        _snort = null;
    }
}
