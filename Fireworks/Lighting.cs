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

    private static readonly List<(GameObject Go, float Until, bool Puffs)> Standing = new();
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
        Placing.Tick(Held);
        Stunts.Tick();
        Trip.Tick();
        if (Held != null && _since > 0.25f && GameInput.GetButtonDown(GameInput.ButtonCode.PrimaryClick)) Use();
        for (int i = Standing.Count - 1; i >= 0; i--)
        {
            if (Time.time < Standing[i].Until && Standing[i].Go != null) continue;
            if (Standing[i].Go != null)
            {
                if (Standing[i].Puffs) Effects.Burst("StepPuff", Standing[i].Go.transform.position + Vector3.up * 0.1f, Vector3.up, 2f);
                Object.Destroy(Standing[i].Go);
            }
            Standing.RemoveAt(i);
        }
    }

    /// <summary>After the camera has turned, so that nothing trails behind the view.</summary>
    internal static void LateTick() => HandSparkler.LateTick();

    /// <summary>The sparkler in the hand of the local player, as it is drawn in front of the camera.</summary>
    internal static Transform? HeldSparkler => _held != null && _heldId == Wares.Sparkler ? _held.transform : null;

    /// <summary>The burnt stick goes; the next one comes up unburnt.</summary>
    internal static void DropHeld() => PutAway();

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
        if (!Placing.Aim(out Vector3 spot, out string? why)) { Feedback.Say(why ?? ""); return; }
        var slot = PlayerSingleton<PlayerInventory>.Instance.equippedSlot;
        var place = new Place { Id = Held, X = spot.x, Y = spot.y, Z = spot.z, Yaw = cam.eulerAngles.y };
        if (!Bus.ToHost(LightRequest, place)) return;
        slot.ChangeQuantity(-1, false);
        _since = 0f;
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
            Standing.Add((body, Time.time + 600f, true));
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
        if (p.Id == Wares.Sparkler) { HandSparkler.Light(mine, by, SparklerSeconds); return; }
        float deep = Bed.Now(at, out bool road);
        at = Placing.OnSnow(at, deep);
        Core.Log.Msg($"fireworks: {p.Id} stands on {deep:0.00} m of snow{(road ? " on a road" : "")}");
        var body = Wares.Model(p.Id, true, LayerMask.NameToLayer("Default"));
        var turn = Quaternion.Euler(0f, p.Yaw, 0f);
        float fuse = ware.Fuse;
        Placing.Land(body, at, turn, ware, p.Id != Wares.Orb);
        // The fuse burns beside the mouth on some models; the effect starts at the mouth.
        Vector3 tip = at + turn * Casts.Point(p.Id, "muzzle", Vector3.up * ware.Height);
        if (p.Id != Wares.Orb)
        {
            Vector3 wick = at + turn * Casts.Point(p.Id, "fuse", Vector3.up * ware.Height);
            Sparks.Later(Placing.LightAfter, () => Sparks.Fuse(wick, fuse - Placing.LightAfter));
        }
        float seconds = p.Id switch
        {
            Wares.Rocket => Rocket(body, tip, fuse, r),
            Wares.Fountain => Fountain(body, tip, fuse, r),
            Wares.Battery => Battery(body, tip, fuse, r),
            Wares.Cracker => Stunts.Cracker(body, at, road, fuse, r),
            Wares.Spinner => Stunts.Spinner(body, at, road, fuse, r),
            Wares.Candle => Stunts.Candle(body, tip, fuse, r),
            Wares.Crate => Stunts.Crate(body, tip, turn, fuse, r),
            Wares.Desert => Stunts.Desert(body, at, fuse, by, mine, r),
            Wares.Thud => Stunts.Thud(body, at, fuse),
            Wares.Orb => Stunts.Orb(body, at, fuse),
            Wares.Dragon => Stunts.Dragon(body, at, turn, fuse, r),
            _ => Stunts.Komodo(body, at, fuse, r),
        };
        Standing.Add((body, Time.time + seconds, true));
    }

    private static float Rocket(GameObject body, Vector3 from, float fuse, System.Random r)
    {
        const float strain = 0.45f;
        Vector3 to = from + new Vector3(Next(r, -7f, 7f), Next(r, 54f, 64f), Next(r, -7f, 7f));
        float climb = Next(r, 1.25f, 1.5f), size = Next(r, 38f, 45f);
        var look = Palette.Any(r);
        var (a, b) = Palette.Pair(r);
        var fire = new Color(1f, 0.6f, 0.22f);
        float tone = Next(r, 0.94f, 1.06f);
        // The jet already burns while the bottle still holds it.
        Sparks.Later(fuse - strain, () => Sparks.Trail(from, Vector3.zero, strain, Color.Lerp(fire, Color.white, 0.4f), fire, 0.011f, 5f, 0.35f));
        Sparks.Later(fuse, () =>
        {
            // Only the bottle stays; the rocket itself flies up in front of its trail.
            if (body != null)
            {
                var flies = new GameObject("WhiteChristmas rocket flies");
                flies.transform.SetPositionAndRotation(from, body.transform.rotation);
                foreach (var part in body.GetComponentsInChildren<MeshRenderer>())
                    if (part.name is not ("bottle" or "neck" or Wares.Rocket + "-ground")) part.transform.SetParent(flies.transform, true);
                Standing.Add((flies, Time.time + climb, false));
                var lean = Quaternion.FromToRotation(Vector3.up, to - from) * flies.transform.rotation;
                Stunts.Run(climb, t =>
                {
                    if (flies == null) return;
                    float x = t / climb;
                    flies.transform.SetPositionAndRotation(from + (to - from) * (2f * x - x * x), lean * Quaternion.Euler(0f, t * 900f, 0f));
                });
            }
            Sparks.Blast(from, 1f, fire);
            Sparks.Climb(from, to, climb, fire, true, 0.3f);
            Sounds.Play("launch", from, 1f, tone, 260f, 7f);
        });
        Sparks.Later(fuse + climb, () =>
        {
            Sparks.Shell(look, to, size, a, b);
            // Behind the coloured stars hangs a curtain of gold that rains down long after they are gone.
            if (look is not (Look.Willow or Look.Palm)) Sparks.Shell(Look.Willow, to, size * 0.8f, Palette.Gold, Palette.Gold, 0, 0f, true);
            if (look == Look.Palm) Sparks.Shell(Look.Peony, to, size * 0.6f, b, b, 0, 0f, true);
            Onlookers.Awe(from, 1);
        });
        // The last stars burst once more, each for itself.
        for (int i = 0; i < 22; i++)
        {
            Vector3 way = new Vector3(Next(r, -1f, 1f), Next(r, -1f, 0.8f), Next(r, -1f, 1f)).normalized * (size * Next(r, 0.45f, 0.95f));
            float wait = Next(r, 1.2f, 2.5f), small = Next(r, 3f, 5.5f);
            var tint = i % 2 == 0 ? b : Palette.Silver;
            string? sound = i % 3 == 0 ? "snap" : null;
            Sparks.Later(fuse + climb + wait, () => Sparks.Pop(to + way + Vector3.down * (wait * wait), small, tint, Color.white, sound, 0.7f, 400f));
        }
        return fuse + 7f;
    }

    private static float Fountain(GameObject body, Vector3 from, float fuse, System.Random r)
    {
        const int parts = 4;
        float each = FountainSeconds / parts;
        for (int i = 0; i < parts; i++)
        {
            bool last = i == parts - 1;
            var (a, b) = i == 0 ? (Palette.Gold, Palette.Gold) : Palette.Pair(r);
            float high = 4.5f + i * 1.2f;
            Sparks.Later(fuse + i * each, () =>
            {
                // Every part begins with a push and shoots higher than the one before.
                Sparks.Blast(from, 0.3f + 0.15f * i, a);
                Stunts.Kick(body, 0.05f);
                Sparks.Fountain(from, high, each, a, b, last);
                if (last) Sparks.Fountain(from, high * 0.6f, each, b, a, false);
                Sparks.Glimmer(from + Vector3.up * 1.6f, Color.Lerp(a, Color.white, 0.2f), 1.6f + 0.5f * i, each);
                if (last) Sparks.Hiss("crackle", from, each, 0.5f, 70f);
            });
        }
        // It goes out with a bang.
        Sparks.Later(fuse + FountainSeconds, () =>
        {
            Sparks.Blast(from, 1f, Palette.Gold);
            Stunts.Kick(body, 0.08f);
            Sparks.Climb(from, from + Vector3.up * 13f, 0.7f, Palette.Gold, false, 0.2f);
        });
        Sparks.Later(fuse + FountainSeconds + 0.7f, () => Sparks.Shell(Look.Crackle, from + Vector3.up * 13f, 10f, Palette.Gold, Palette.Silver));
        Sparks.Later(fuse + 5f, () => Onlookers.Awe(from, 1));
        Sparks.Later(fuse, () => Sparks.Hiss("fountain", from, FountainSeconds, 0.8f, 60f));
        return fuse + FountainSeconds + 4f;
    }

    private static float Battery(GameObject body, Vector3 from, float fuse, System.Random r)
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
            Vector3 to = from + new Vector3(lean + Next(r, -1f, 1f), Next(r, 30f, 38f) + (finale ? 6f : 0f), Next(r, -4f, 4f));
            float climb = Next(r, 0.85f, 1f), size = Next(r, 13f, 17f) + (finale ? 5f : 0f);
            var mine = finale ? Look.Crackle : look;
            Sparks.Later(t, () => { Sparks.Climb(mouth, to, climb, b, false, 0.2f); Sparks.Blast(mouth, 0.22f, Color.Lerp(b, Palette.Gold, 0.5f)); Stunts.Kick(body, 0.04f); });
            Sparks.Later(t + climb, () => Sparks.Shell(mine, to, size, a, b));
            if (i % 6 == 3) Sparks.Later(t + climb, () => Onlookers.Awe(from, 1));
            t += finale ? 0.22f : Next(r, 0.75f, 1.05f);
        }
        // One big golden one hangs over the end.
        Vector3 crown = from + Vector3.up * 46f;
        Sparks.Later(t + 0.5f, () => { Sparks.Climb(from, crown, 1.1f, Palette.Gold, true, 0.3f); Sparks.Blast(from, 0.8f, Palette.Gold); Stunts.Kick(body, 0.08f); });
        Sparks.Later(t + 1.6f, () => { Sparks.Shell(Look.Willow, crown, 32f, Palette.Gold, Palette.Gold); Onlookers.Awe(from, 2); });
        return t + 8f;
    }

    internal static void End()
    {
        PutAway();
        Held = null;
        Controls.End();
        foreach (var (go, _, _) in Standing) if (go != null) Object.Destroy(go);
        Standing.Clear();
        _sparklerUntil = 0f;
        Placing.End();
        HandSparkler.End();
        Trip.End();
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
#if DEBUG
    internal static Look? Forced;
#endif

    internal static Look Any(System.Random r)
    {
        var look = Looks[r.Next(Looks.Length)];
#if DEBUG
        look = Forced ?? look;
#endif
        return look;
    }
}
