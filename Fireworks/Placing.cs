using DooDesch.Localization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Fireworks;

/// <summary>Setting a firework down: the see-through model that shows where it will stand, and the moment it lands and
/// is lit.</summary>
internal static class Placing
{
    /// <summary>Seconds from the click until the fuse burns.</summary>
    internal const float LightAfter = 0.34f;

    private const float Reach = 4f, Step = 2.4f, Falls = 0.16f, Press = 0.25f;
    private static readonly Color Good = new(0.62f, 0.9f, 1f, 1f), Bad = new(1f, 0.16f, 0.1f, 1f);

    private static GameObject? _ghost;
    private static string _ghostId = "";
    private static Material? _paint;
    private static Vector3 _at, _measured;
    private static float _deep, _still, _read;
    private static bool _road;

    /// <summary>Where the firework in the hand would stand. If that place is no good, the reason to tell the player.</summary>
    internal static bool Aim(out Vector3 spot, out string? why)
    {
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
        Vector3 ahead = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        if (ahead.sqrMagnitude < 0.5f) ahead = Player.Local.transform.forward;
        int mask = LayerMask.GetMask("Default", "Terrain");
        spot = cam.position + ahead * Step + Vector3.down * 1.6f;
        why = L10n.T("There is no room for it here");
        // Where the player looks, as long as that is ground close by; otherwise one long step ahead.
        bool found = Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, Reach, mask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.85f;
        if (!found)
        {
            bool wall = Physics.Raycast(cam.position, ahead, Step + 0.1f, mask, QueryTriggerInteraction.Ignore);
            found = Physics.Raycast(cam.position + ahead * (wall ? 0.6f : Step), Vector3.down, out hit, 4f, mask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.85f;
            if (found) spot = hit.point;
            if (wall || !found) return false;
        }
        spot = hit.point;
        if (!Tracks.UnderOpenSky(spot)) { why = L10n.T("Only under the open sky"); return false; }
        why = null;
        return true;
    }

    /// <summary>It stands on the snow, a little pressed in, and not on the ground below.</summary>
    internal static Vector3 OnSnow(Vector3 ground, float deep) => ground + Vector3.up * Mathf.Max(0.005f, deep * (1f - Press) - 0.005f);

    /// <summary>Shows the preview for what is in the hand.</summary>
    internal static void Tick(string? held)
    {
        if (held == null || held == Wares.Bell || held == Wares.Sparkler) { Hide(); return; }
        bool good = Aim(out Vector3 spot, out _);
        if (_ghost == null || _ghostId != held)
        {
            Hide();
            if (_paint == null) { _paint = Bundle.Material("WhiteChristmas/Ghost"); _paint.name = "WhiteChristmas preview"; }
            _ghost = Wares.Model(held, true, LayerMask.NameToLayer("Default"));
            _ghost.name = "WhiteChristmas preview";
            foreach (var part in _ghost.GetComponentsInChildren<MeshRenderer>())
            {
                var all = new Il2CppReferenceArray<Material>(part.sharedMaterials.Length);
                for (int i = 0; i < all.Length; i++) all[i] = _paint;
                part.sharedMaterials = all;
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                part.receiveShadows = false;
            }
            _ghostId = held;
            _at = spot;
            _deep = Bed.Untouched(spot, _road);
            _measured = Vector3.down * 999f;
        }
        _at = (spot - _at).sqrMagnitude > 4f ? spot : Vector3.Lerp(_at, spot, 1f - Mathf.Exp(-Time.deltaTime * 28f));
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
        _ghost.transform.SetPositionAndRotation(OnSnow(_at, Deep(spot)), Quaternion.Euler(0f, cam.eulerAngles.y, 0f));
        _paint!.SetColor("_Tint", good ? Good : Bad);
    }

    // The real depth has to come back from the graphics card, which stalls the frame. So it is read once when the preview
    // comes to rest; on the way there the depth of untouched snow is close enough.
    private static float Deep(Vector3 spot)
    {
        bool rests = (spot - _at).sqrMagnitude < 0.0004f;
        _still = rests ? _still + Time.deltaTime : 0f;
        float aim = Bed.Untouched(_at, _road);
        if ((spot - _measured).sqrMagnitude < 0.0025f) aim = _read;
        else if (_still > 0.15f) { aim = _read = Bed.Now(spot, out _road); _measured = spot; }
        return _deep = Mathf.Lerp(_deep, aim, 1f - Mathf.Exp(-Time.deltaTime * 14f));
    }

    private static void Hide()
    {
        if (_ghost != null) Object.Destroy(_ghost);
        _ghost = null;
        _ghostId = "";
    }

    /// <summary>It drops into the snow, a lighter clicks, and it trembles more and more while the fuse burns down.</summary>
    internal static void Land(GameObject body, Vector3 at, Quaternion turn, Wares.Ware ware, bool trembles)
    {
        float heavy = Mathf.Clamp(ware.Hole / 0.14f, 0.7f, 3f), fuse = ware.Fuse;
        body.transform.SetPositionAndRotation(at + Vector3.up * 0.5f, turn);
        Stunts.Run(fuse - 0.03f, t =>
        {
            if (body == null) return;
            if (t < Falls)
            {
                float q = t / Falls;
                body.transform.SetPositionAndRotation(at + Vector3.up * (0.5f * (1f - q * q)), turn * Quaternion.Euler(9f * (1f - q), 0f, 0f));
                return;
            }
            // Squashed by the landing, then the charge starts to rattle in its tube.
            float s = t - Falls, squash = 0.16f * Mathf.Exp(-s * 13f) * Mathf.Cos(s * 34f);
            body.transform.localScale = new Vector3(1f + squash * 0.6f, 1f - squash, 1f + squash * 0.6f);
            float rattle = trembles ? Mathf.Pow(Mathf.Clamp01(t / fuse), 4f) : 0f;
            body.transform.SetPositionAndRotation(at + Random.insideUnitSphere * (0.006f * rattle), turn * Quaternion.Euler(Random.Range(-1f, 1f) * 2.5f * rattle, 0f, Random.Range(-1f, 1f) * 2.5f * rattle));
        });
        Sparks.Later(fuse - 0.02f, () =>
        {
            if (body == null) return;
            body.transform.localScale = Vector3.one;
            body.transform.SetPositionAndRotation(at, turn);
        });
        Sparks.Later(Falls, () =>
        {
            Tracks.Dent(at, ware.Hole, Press, 0.4f);
            Effects.Burst("StepPuff", at, Vector3.up, 1.6f * Mathf.Sqrt(heavy));
            Sounds.Play("thud", at, 0.6f + 0.13f * heavy, 1.25f - 0.17f * heavy, 30f, 2.5f);
            float near = 1f - Vector3.Distance(at, PlayerSingleton<PlayerCamera>.Instance.transform.position) / 5f;
            if (near > 0f) PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(0.12f * heavy * near, 0.12f);
        });
        if (trembles) Sparks.Later(LightAfter - 0.1f, () => Sounds.Play("lighter", at, 0.7f, Random.Range(0.95f, 1.08f), 18f, 2f));
    }

    internal static void End()
    {
        Hide();
        if (_paint != null) Object.Destroy(_paint);
        _paint = null;
    }
}
