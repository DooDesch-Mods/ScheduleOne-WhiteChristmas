using Il2CppScheduleOne.Audio;
using Il2CppScheduleOne.FX;
using Il2CppScheduleOne.UI;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// What the Komodo does to whoever saw it: the effects the game keeps for its drugs, all at once, that slowly wear off.
/// Everything is given back when it is over; mushrooms the player has eaten keep their own effect.
/// </summary>
internal static class Trip
{
    private const string Label = "wc_komodo";
    private const int Priority = 9;

    private static bool _on, _world;
    private static float _born, _seconds, _most, _nextBlink;

    internal static void Start(float strength, float seconds)
    {
        if (!Singleton<PostProcessingManager>.InstanceExists) { Core.Log.Warning("komodo: no picture effects in this scene"); return; }
        if (_on) End();
        _on = true;
        _born = Time.time;
        _seconds = seconds;
        _most = strength * (Options.Bright ? 1f : 0.4f);
        _nextBlink = 0.6f;
        var picture = Singleton<PostProcessingManager>.Instance;
        // While it is active somebody else, the mushrooms, owns the wobble and the bent sound.
        _world = picture.GetActivePsychedelicEffectProperties().Blend <= picture.GetPsychedelicEffectDataPreset("Default").Blend + 0.0001f;
        if (_world)
        {
            var wobble = picture.GetPsychedelicEffectDataPreset("Active").ConvertToMaterialProperties();
            wobble.Blend = 0f;
            picture.SetPsychedelicEffectProperties(wobble);
            picture.SetPsychedelicEffectActive(true);
            if (Singleton<EnvironmentFX>.InstanceExists) Singleton<EnvironmentFX>.Instance.SetEnvironmentScrollingActive(true);
            if (Singleton<AudioManager>.InstanceExists) Singleton<AudioManager>.Instance.SetDistorted(true, 0.6f);
            if (Singleton<MusicManager>.InstanceExists) Singleton<MusicManager>.Instance.SetMusicDistorted(true, 0.6f);
        }
        Core.Log.Msg(FormattableString.Invariant($"komodo: the eyes go wild for {seconds:0} s at {_most:0.00}, world bends: {_world}"));
    }

    internal static void Tick()
    {
        if (!_on) return;
        float t = Time.time - _born, q = t / _seconds;
        if (q >= 1f || !Singleton<PostProcessingManager>.InstanceExists) { End(); return; }
        // Full at once, then in waves that get weaker.
        float now = _most * Mathf.Clamp01(t / 0.35f) * Mathf.Pow(1f - q * q, 1.3f) * (0.85f + 0.15f * Mathf.Sin(t * 1.7f));
        var picture = Singleton<PostProcessingManager>.Instance;
        picture.ChromaticAberrationController.AddOverride(now, Priority, Label);
        picture.SaturationController.AddOverride(95f * now, Priority, Label);
        picture.BloomController.AddOverride(1f + 5f * now, Priority, Label);
        var hue = Color.HSVToRGB(Mathf.Repeat(t * 0.13f, 1f), 0.75f, 1f);
        picture.ColorFilterController.AddOverride(Color.Lerp(Color.white, hue * 1.25f, 0.5f * now), Priority, Label);
        if (_world)
        {
            picture.GetActivePsychedelicEffectProperties().Blend = picture.GetPsychedelicEffectDataPreset("Active").Blend * 1.4f * now;
            if (Singleton<EnvironmentFX>.InstanceExists) Singleton<EnvironmentFX>.Instance.SetEnvironmentScrollingSpeedByPercentage(now);
        }
        var cam = PlayerSingleton<PlayerCamera>.Instance;
        cam.FoVChangeSmoother.AddOverride(now * 11f * Mathf.Sin(t * 1.25f), Priority, Label);
        cam.SmoothLookSmoother.AddOverride(0.65f * now, Priority, Label);
        if (!Singleton<EyelidOverlay>.InstanceExists) return;
        // Heavy blinks, at first in quick succession.
        bool shut = t > _nextBlink;
        if (t > _nextBlink + 0.22f) _nextBlink = t + Random.Range(0.8f, 1.6f) + 5f * q;
        Singleton<EyelidOverlay>.Instance.OpenMultiplier.AddOverride(shut ? 0.1f : 1f - 0.25f * now, Priority, Label);
    }

    internal static void End()
    {
        if (!_on) return;
        _on = false;
        if (Singleton<PostProcessingManager>.InstanceExists)
        {
            var picture = Singleton<PostProcessingManager>.Instance;
            picture.ChromaticAberrationController.RemoveOverride(Label);
            picture.SaturationController.RemoveOverride(Label);
            picture.BloomController.RemoveOverride(Label);
            picture.ColorFilterController.RemoveOverride(Label);
            if (_world)
            {
                picture.SetPsychedelicEffectProperties(picture.GetPsychedelicEffectDataPreset("Default"));
                picture.SetPsychedelicEffectActive(false);
            }
        }
        if (_world)
        {
            if (Singleton<EnvironmentFX>.InstanceExists)
            {
                Singleton<EnvironmentFX>.Instance.SetEnvironmentScrollingSpeedByPercentage(0f);
                Singleton<EnvironmentFX>.Instance.SetEnvironmentScrollingActive(false);
            }
            if (Singleton<AudioManager>.InstanceExists) Singleton<AudioManager>.Instance.SetDistorted(false, 2f);
            if (Singleton<MusicManager>.InstanceExists) Singleton<MusicManager>.Instance.SetMusicDistorted(false, 2f);
        }
        if (PlayerSingleton<PlayerCamera>.InstanceExists)
        {
            PlayerSingleton<PlayerCamera>.Instance.FoVChangeSmoother.RemoveOverride(Label);
            PlayerSingleton<PlayerCamera>.Instance.SmoothLookSmoother.RemoveOverride(Label);
        }
        if (Singleton<EyelidOverlay>.InstanceExists) Singleton<EyelidOverlay>.Instance.OpenMultiplier.RemoveOverride(Label);
        Core.Log.Msg("komodo: the eyes are back to normal");
    }
}
