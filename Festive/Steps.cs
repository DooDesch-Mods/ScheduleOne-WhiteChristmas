using HarmonyLib;
using Il2CppScheduleOne.Audio;
using WhiteChristmas.Snow;

namespace WhiteChristmas.Festive;

/// <summary>What feet and tyres do in the snow: crunches, puffs, spray, and quieter footsteps of the game.</summary>
internal static class Steps
{
    private const float HearRange = 20f, SprayRange = 40f, SpraySpeed = 5f;
    /// <summary>Share of the game's footstep volume that is left on snow.</summary>
    private const float Muted = 0.15f;

    private static readonly PuffPool Puffs = new("StepPuff", 12, 1.5f);
    private static readonly List<(Vector3 At, float Until)> Sprayed = new();
    private static GameObject? _spray;
    private static ParticleSystem[] _systems = Array.Empty<ParticleSystem>();
    private static bool _on, _failed;

    internal static void Begin()
    {
        _on = true;
        _failed = false;
        Tracks.Stepped += OnStep;
        Tracks.Rolled += OnRoll;
    }

    private static float CameraDistance(Vector3 at) => (PlayerSingleton<PlayerCamera>.Instance.transform.position - at).sqrMagnitude;

    // The handlers run inside the tracks' update, so an error here must not reach it.
    private static void OnStep(Vector3 at, bool local)
    {
        if (_failed) return;
        try
        {
            if (CameraDistance(at) > HearRange * HearRange || !Tracks.UnderOpenSky(at)) return;
            Crunch(at, local);
            Puffs.Play(at + Vector3.up * 0.03f, Vector3.up, local ? 0.55f : 0.7f);
        }
        catch (Exception e) { Fail("step", e); }
    }

    internal static void Crunch(Vector3 at, bool local)
    {
        float loud = Season.StepVolume;
        if (loud > 0f) Sounds.PlayAny("crunch", 8, at, (local ? 0.175f : 0.1f) * loud, 1f, HearRange, near: 2f);
    }

    // Called for every tyre in every frame, so sprays are spaced out by place and time.
    private static void OnRoll(Vector3 at, Vector3 direction, float speed)
    {
        if (_failed || speed < SpraySpeed) return;
        try
        {
            if (CameraDistance(at) > SprayRange * SprayRange) return;
            Sprayed.RemoveAll(s => Time.time >= s.Until);
            foreach (var s in Sprayed)
                if ((s.At - at).sqrMagnitude < 1f) return;
            if (Sprayed.Count >= 16 || !Tracks.UnderOpenSky(at)) return;
            Sprayed.Add((at, Time.time + 0.06f));

            if (_spray == null)
            {
                _spray = Object.Instantiate(Bundle.Prefab("WheelSpray"));
                _systems = _spray.GetComponentsInChildren<ParticleSystem>();
            }
            _spray.transform.SetPositionAndRotation(at + Vector3.down * 0.2f - direction * 0.25f, Quaternion.LookRotation(Vector3.up * 0.6f - direction));
            int count = Mathf.Clamp(Mathf.RoundToInt(speed * 0.25f), 1, 5);
            foreach (var system in _systems) if (system != null) system.Emit(count);
        }
        catch (Exception e) { Fail("spray", e); }
    }

    private static void Fail(string what, Exception e)
    {
        _failed = true;
        Core.Log.Error($"steps: {what} failed, snow steps are off until the next load: {e}");
    }

    internal static void End()
    {
        _on = false;
        Tracks.Stepped -= OnStep;
        Tracks.Rolled -= OnRoll;
        Puffs.Clear();
        Sprayed.Clear();
        if (_spray != null) Object.Destroy(_spray);
        _spray = null;
        _systems = Array.Empty<ParticleSystem>();
    }

    // The game plays the surface under the snow (asphalt, grass), which would sound over the crunch. It has no event
    // or API to change that, so the volume is lowered on the way in.
    [HarmonyPatch(typeof(SFXManager), nameof(SFXManager.PlayFootstepSound))]
    private static class FootstepPatch
    {
        private static bool _logged;

        private static void Prefix(ref float __1, Vector3 __2)
        {
            if (!_on || _failed) return;
            try
            {
                if (SnowField.Ready && Tracks.UnderOpenSky(__2)) __1 *= Muted;
            }
            catch (Exception e)
            {
                if (!_logged) Core.Log.Error($"steps: the game's footsteps cannot be muted: {e}");
                _logged = true;
            }
        }
    }
}
