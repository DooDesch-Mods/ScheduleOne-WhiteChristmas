using DooDesch.Localization;
using Il2CppScheduleOne;
using WhiteChristmas.Net;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// A firework in the hand: a click sets it down in front of the feet and lights the fuse. The host passes it on with a
/// seed, so everybody sees the same shots.
/// </summary>
internal static class Lighting
{
    private const string LightRequest = "fire.light", Lit = "fire.lit";
    private const float Reach = 3.2f, FountainSeconds = 20f, SparklerSeconds = 25f;

    private sealed class Place { public string Id = ""; public float X, Y, Z, Yaw; public int Seed, Peer; }

    private static readonly List<(GameObject Go, float Until)> Standing = new();
    private static GameObject? _held;
    private static string _heldId = "";
    private static float _since, _sparklerUntil;

    /// <summary>The firework or the bell in the hand, null for anything else.</summary>
    internal static string? Held { get; private set; }

    internal static void Begin()
    {
        Bus.HandleOnHost<Place>(LightRequest, (peer, p) =>
        {
            if (Array.IndexOf(Wares.All, p.Id) < 0) { Core.Log.Warning($"fireworks: player {peer} lights something unknown, {p.Id}"); return; }
            p.Peer = peer;
            p.Seed = Random.Range(1, int.MaxValue);
            Core.Log.Msg(FormattableString.Invariant($"fireworks: player {peer} lights {p.Id} at {p.X:0.0} {p.Y:0.0} {p.Z:0.0}"));
            Bus.ToEveryone(Lit, p);
        });
        Bus.HandleEverywhere<Place>(Lit, p => { if (Options.Fireworks) Burn(p); });
#if DEBUG
        NewYear.Commands();
#endif
    }

    internal static void Tick()
    {
        Held = null;
        if ((Options.Fireworks || Options.Santa) && Hands.CanUseHands())
        {
            var bag = PlayerSingleton<PlayerInventory>.Instance;
            string? id = bag.EquippingEnabled && bag.EquippedSlotIndex != -1 ? bag.equippedSlot?.ItemInstance?.ID : null;
            if (id == Wares.Bell ? Options.Santa && Season.Active : id != null && Options.Fireworks && Array.IndexOf(Wares.All, id) >= 0) Held = id;
            // A burning sparkler stays in the hand after the last one has left the bag.
            if (id == null && Time.time < _sparklerUntil) Held = Wares.Sparkler;
            if (id != null && id != Wares.Sparkler) _sparklerUntil = 0f;
        }
        ShowHeld();
        // In winter the hands show the keys, together with those for the snow.
        if (!Season.Active) Controls.Set(Held != null ? Controls.Show.Firework : Controls.Show.Nothing, KeyCode.None);
        Stunts.Tick();
        if (Held != null && _since > 0.25f && GameInput.GetButtonDown(GameInput.ButtonCode.PrimaryClick)) Use();
        for (int i = Standing.Count - 1; i >= 0; i--)
        {
            if (Time.time < Standing[i].Until && Standing[i].Go != null) continue;
            if (Standing[i].Go != null)
            {
                Effects.Burst("StepPuff", Standing[i].Go.transform.position + Vector3.up * 0.1f, Vector3.up, 2f);
                Object.Destroy(Standing[i].Go);
            }
            Standing.RemoveAt(i);
        }
    }

    private static void ShowHeld()
    {
        _since += Time.deltaTime;
        if (Held == null) { PutAway(); return; }
        if (_held == null || _heldId != Held)
        {
            PutAway();
            _heldId = Held;
            _held = Wares.Model(Held, false, LayerMask.NameToLayer("Viewmodel"));
            _held.transform.SetParent(PlayerSingleton<PlayerCamera>.Instance.transform, false);
            _since = 0f;
        }
        // Comes up from below and sways with the steps.
        float up = 1f - Mathf.Pow(1f - Mathf.Clamp01(_since / 0.22f), 3f), walk = Mathf.Clamp01(Player.Local.VelocityCalculator.Velocity.magnitude / 5f);
        var ware = Wares.Find(_heldId);
        Vector3 at = ware?.Hand ?? new Vector3(0.17f, -0.2f, 0.42f);
        at += new Vector3(Mathf.Sin(Time.time * 6f) * 0.006f, Mathf.Abs(Mathf.Cos(Time.time * 6f)) * 0.01f, 0f) * walk;
        _held.transform.localPosition = at + Vector3.down * (0.35f * (1f - up));
        _held.transform.localRotation = ware != null ? Quaternion.Euler(ware.Turn) : Quaternion.Euler(-10f, 0f, -8f + Santa.HandBell.Swing);
        _held.transform.localScale = Vector3.one * (ware?.Scale ?? 1f);
    }

    private static void PutAway()
    {
        if (_held != null) Object.Destroy(_held);
        _held = null;
        _heldId = "";
    }

    /// <summary>Sets the firework in the hand down and lights it.</summary>
    internal static void Use()
    {
        if (Held == null) { Core.Log.Msg("fireworks: nothing to light in the hand"); return; }
        if (Held == Wares.Bell) { Santa.HandBell.Use(); return; }
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
        if (Held == Wares.Sparkler)
        {
            if (Time.time < _sparklerUntil) { Core.Log.Msg("fireworks: the sparkler in the hand still burns"); return; }
            var me = Player.Local.PlayerBasePosition;
            if (!Bus.ToHost(LightRequest, new Place { Id = Held, X = me.x, Y = me.y, Z = me.z })) return;
            PlayerSingleton<PlayerInventory>.Instance.equippedSlot.ChangeQuantity(-1, false);
            _sparklerUntil = Time.time + SparklerSeconds + 1f;
            return;
        }
        Vector3 ahead = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        if (ahead.sqrMagnitude < 0.5f) ahead = Player.Local.transform.forward;
        int mask = LayerMask.GetMask("Default", "Terrain");
        // Where the player looks, as long as that is ground close by; otherwise one long step ahead.
        bool found = Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, Reach, mask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.85f;
        if (!found && Physics.Raycast(cam.position, ahead, 1.7f, mask, QueryTriggerInteraction.Ignore)) { Feedback.Say(L10n.T("There is no room for it here")); return; }
        if (!found) found = Physics.Raycast(cam.position + ahead * 1.6f, Vector3.down, out hit, 4f, mask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.85f;
        if (!found) { Feedback.Say(L10n.T("There is no room for it here")); return; }
        if (!Tracks.UnderOpenSky(hit.point)) { Feedback.Say(L10n.T("Only under the open sky")); return; }
        var slot = PlayerSingleton<PlayerInventory>.Instance.equippedSlot;
        var place = new Place { Id = Held, X = hit.point.x, Y = hit.point.y, Z = hit.point.z, Yaw = cam.eulerAngles.y };
        if (!Bus.ToHost(LightRequest, place)) return;
        slot.ChangeQuantity(-1, false);
        _since = 0f;
        Sounds.Play("pack", null, 0.6f, 0.8f);
    }

#if DEBUG
    // For pictures: the tall ones at the back, nothing in front of a label.
    private static readonly (string Id, float Aside, float Ahead, float Turn)[] Group =
    {
        (Wares.Rocket, -1.02f, 2.35f, 0f), (Wares.Crate, -0.36f, 2.3f, 8f), (Wares.Komodo, 0.42f, 2.35f, -6f), (Wares.Desert, 1.1f, 2.2f, -12f), (Wares.Dragon, -0.92f, 1.8f, 12f), (Wares.Candle, 0.86f, 1.85f, 0f),
        (Wares.Sparkler, -0.68f, 1.35f, 0f), (Wares.Thud, -0.42f, 1.45f, 0f), (Wares.Cracker, -0.2f, 1.35f, 0f), (Wares.Spinner, 0.03f, 1.4f, 0f), (Wares.Orb, 0.26f, 1.5f, 0f), (Wares.Battery, 0.62f, 1.5f, -14f), (Wares.Fountain, 1.02f, 1.55f, -10f),
    };

    /// <summary>Stands every firework unlit as a group in front of the player, for ten minutes.</summary>
    internal static void LineUp()
    {
        var me = Player.Local.transform;
        var turn = Quaternion.Euler(0f, me.eulerAngles.y, 0f);
        foreach (var (id, aside, ahead, own) in Group)
        {
            var at = me.position + turn * new Vector3(aside, 0f, ahead);
            if (Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 4f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore)) at = hit.point;
            at.y += Bed.Now(at, out _);
            var body = Wares.Model(id, true, LayerMask.NameToLayer("Default"));
            body.transform.SetPositionAndRotation(at, turn * Quaternion.Euler(0f, own, 0f));
            Standing.Add((body, Time.time + 600f));
        }
        Core.Log.Msg($"fireworks: {Wares.All.Count(Casts.Has)} of {Wares.All.Length} are modelled");
    }
#endif

    // ---- what happens then ----

    private static float Next(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();

    private static void Burn(Place p)
    {
        var ware = Wares.Find(p.Id);
        if (ware == null) { Core.Log.Warning("fireworks: this machine does not know " + p.Id); return; }
        var by = Balls.PlayerOf(p.Peer);
        bool mine = p.Peer == Bus.LocalPeer;
        var at = new Vector3(p.X, p.Y, p.Z);
        var r = new System.Random(p.Seed);
        if (p.Id == Wares.Sparkler) { Stunts.Sparkler(mine, by, SparklerSeconds, HandTip); return; }
        // It stands on the snow, a little pressed in, and not on the ground below.
        float deep = Bed.Now(at, out bool road);
        const float press = 0.25f;
        at.y += Mathf.Max(0.005f, deep * (1f - press) - 0.005f);
        Core.Log.Msg($"fireworks: {p.Id} stands on {deep:0.00} m of snow{(road ? " on a road" : "")}");
        var body = Wares.Model(p.Id, true, LayerMask.NameToLayer("Default"));
        var turn = Quaternion.Euler(0f, p.Yaw, 0f);
        body.transform.SetPositionAndRotation(at, turn);
        Tracks.Dent(at, ware.Hole, press, 0.4f);
        float fuse = ware.Fuse;
        // The fuse burns beside the mouth on some models; the effect starts at the mouth.
        Vector3 tip = at + turn * Casts.Point(p.Id, "muzzle", Vector3.up * ware.Height);
        if (p.Id != Wares.Orb) Sparks.Fuse(at + turn * Casts.Point(p.Id, "fuse", Vector3.up * ware.Height), fuse);
        float seconds = p.Id switch
        {
            Wares.Rocket => Rocket(body, tip, fuse, r),
            Wares.Fountain => Fountain(tip, fuse, r),
            Wares.Battery => Battery(tip, fuse, r),
            Wares.Cracker => Stunts.Cracker(body, at, road, fuse, r),
            Wares.Spinner => Stunts.Spinner(body, at, road, fuse, r),
            Wares.Candle => Stunts.Candle(tip, fuse, r),
            Wares.Crate => Stunts.Crate(tip, turn, fuse, r),
            Wares.Desert => Stunts.Desert(body, at, fuse, by, mine, r),
            Wares.Thud => Stunts.Thud(body, at, fuse),
            Wares.Orb => Stunts.Orb(body, at, fuse),
            Wares.Dragon => Stunts.Dragon(body, at, turn, fuse, r),
            _ => Stunts.Komodo(body, at, fuse, r),
        };
        Standing.Add((body, Time.time + seconds));
    }

    // Where the sparkler burns, seen through the eyes of the local player; the glow eats its way down the wire.
    private static Vector3? HandTip(float done) =>
        _held == null || _heldId != Wares.Sparkler ? null : _held.transform.TransformPoint(new Vector3(0f, Mathf.Lerp(0.29f, 0.13f, done), 0f));

    private static float Rocket(GameObject body, Vector3 from, float fuse, System.Random r)
    {
        Vector3 to = from + new Vector3(Next(r, -7f, 7f), Next(r, 46f, 60f), Next(r, -7f, 7f));
        float climb = Next(r, 1.25f, 1.5f), size = Next(r, 20f, 27f);
        var look = Palette.Any(r);
        var (a, b) = Palette.Pair(r);
        Sparks.Later(fuse, () =>
        {
            // Only the bottle stays.
            if (body != null)
                foreach (var part in body.GetComponentsInChildren<MeshRenderer>())
                    if (part.name is not ("bottle" or "neck" or Wares.Rocket + "-ground")) part.enabled = false;
            Effects.Burst("BallBurst", from, Vector3.up, 1.1f);
            Sparks.Climb(from, to, climb, new Color(1f, 0.72f, 0.3f), true, 0.26f);
        });
        Sparks.Later(fuse + climb, () => { Sparks.Shell(look, to, size, a, b); Onlookers.Awe(from, 1); });
        return fuse + 7f;
    }

    private static float Fountain(Vector3 from, float fuse, System.Random r)
    {
        const int parts = 4;
        float each = FountainSeconds / parts;
        for (int i = 0; i < parts; i++)
        {
            bool last = i == parts - 1;
            var (a, b) = i == 0 ? (Palette.Gold, Palette.Gold) : Palette.Pair(r);
            Sparks.Later(fuse + i * each, () =>
            {
                Sparks.Fountain(from, last ? 5.5f : 4f, each, a, b, last);
                Sparks.Glimmer(from + Vector3.up * 1.6f, Color.Lerp(a, Color.white, 0.2f), 1.3f, each);
                if (last) Sparks.Hiss("crackle", from, each, 0.5f, 70f);
            });
        }
        Sparks.Later(fuse + 5f, () => Onlookers.Awe(from, 1));
        Sparks.Later(fuse, () => Sparks.Hiss("fountain", from, FountainSeconds, 0.8f, 60f));
        return fuse + FountainSeconds + 4f;
    }

    private static float Battery(Vector3 from, float fuse, System.Random r)
    {
        const int shots = 25;
        float t = fuse;
        var look = Look.Peony;
        for (int i = 0; i < shots; i++)
        {
            bool finale = i >= shots - 8;
            if (i % 5 == 0) look = Palette.Any(r);
            var (a, b) = Palette.Pair(r);
            // Fans from side to side, the last ones all at once.
            float lean = (i % 5 - 2) * 4.5f;
            Vector3 mouth = from + new Vector3((i % 5 - 2) * 0.062f, 0f, (i / 5 - 2) * 0.062f);
            Vector3 to = from + new Vector3(lean + Next(r, -1f, 1f), Next(r, 27f, 34f) + (finale ? 5f : 0f), Next(r, -4f, 4f));
            float climb = Next(r, 0.85f, 1f), size = Next(r, 9f, 12f) + (finale ? 4f : 0f);
            var mine = finale ? Look.Crackle : look;
            Sparks.Later(t, () => { Sparks.Climb(mouth, to, climb, b, false, 0.16f); Effects.Burst("StepPuff", mouth, Vector3.up, 1.5f); });
            Sparks.Later(t + climb, () => Sparks.Shell(mine, to, size, a, b));
            if (i % 6 == 3) Sparks.Later(t + climb, () => Onlookers.Awe(from, 1));
            t += finale ? 0.22f : Next(r, 0.75f, 1.05f);
        }
        return t + 6f;
    }

    internal static void End()
    {
        PutAway();
        Held = null;
        Controls.End();
        foreach (var (go, _) in Standing) if (go != null) Object.Destroy(go);
        Standing.Clear();
        _sparklerUntil = 0f;
        Stunts.End();
        Onlookers.End();
    }
}

/// <summary>Colours and shapes for shells.</summary>
internal static class Palette
{
    internal static readonly Color Gold = new(1f, 0.62f, 0.18f), Silver = new(0.85f, 0.92f, 1f), Red = new(1f, 0.1f, 0.07f), Green = new(0.15f, 1f, 0.25f),
        Blue = new(0.16f, 0.36f, 1f), Violet = new(0.72f, 0.2f, 1f), Ice = new(0.3f, 0.9f, 1f), Pink = new(1f, 0.25f, 0.6f);

    private static readonly (Color, Color)[] Pairs =
        { (Red, Gold), (Green, Silver), (Blue, Silver), (Violet, Gold), (Ice, Pink), (Gold, Gold), (Red, Green), (Pink, Ice), (Silver, Blue), (Gold, Violet) };

    private static readonly Look[] Looks = { Look.Peony, Look.Twin, Look.Ring, Look.Palm, Look.Willow, Look.Crackle, Look.Strobe, Look.Heart, Look.Flake };

    internal static (Color A, Color B) Pair(System.Random r) => Pairs[r.Next(Pairs.Length)];
    internal static Look Any(System.Random r) => Looks[r.Next(Looks.Length)];
}
