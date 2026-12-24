using DooDesch.Localization;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.VoiceOver;
using WhiteChristmas.Gifts;
using WhiteChristmas.Net;
using WhiteChristmas.Snowballs;
using WhiteChristmas.Tree;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// The big show over the town. It starts when the year ends on the host's PC clock, at midnight of every night of the
/// game on December 31 and January 1, and whenever somebody finds the button behind the town hall. The host sends a seed
/// and the second of the show; every machine works out the same shots from it.
/// </summary>
internal static class NewYear
{
    private const string Begins = "year.show", PressRequest = "year.press";
    private const float CountFrom = 10f, Length = 105f, MostDistance = 550f;
    // Behind the town hall, between its back wall and the firs.
    private static readonly Vector3 Button = new(63.35f, 1.35f, 33.4f);
    private static readonly Vector3 Town = new(60f, 0f, 31f);

    private sealed class Show { public int Seed, Year; public float Clock; public bool Party; }

    private static Show? _now;
    private static float _zero, _nextLook, _nextCheer;
    private static int _counted;
    private static GameObject? _box;
    private static Transform? _cap;
    private static float _pressed = -10f;

    private static float Clock => Time.time - _zero;
    private static bool Running => _now != null && Clock < Length;

#if DEBUG
    private static TimeSpan _shift;
    private static DateTime Now => DateTime.Now + _shift;
#else
    private static DateTime Now => DateTime.Now;
#endif

    /// <summary>The PC runs in the player's own time zone, so its clock is midnight where the host lives.</summary>
    private static bool PartyDay(DateTime day) => day is { Month: 12, Day: 31 } or { Month: 1, Day: 1 };

    private static int ComingYear(DateTime day) => day.Month == 12 ? day.Year + 1 : day.Year;

    internal static void Begin()
    {
        _now = null;
        _nextLook = 0f;
        Bus.PeerJoined += Greet;
        Bus.HandleOnHost<int>(PressRequest, (peer, _) =>
        {
            if (!Options.Fireworks) { Core.Log.Msg("fireworks: switched off on the host"); return; }
            if (Running) { Core.Log.Msg($"fireworks: player {peer} pressed the button, but the show is on"); return; }
            Core.Log.Msg($"fireworks: player {peer} pressed the button");
            Start(-2.5f);
        });
        Bus.HandleEverywhere<Show>(Begins, OnBegin);
        if (Options.Fireworks) Build();
    }

    private static void Greet(int peer)
    {
        if (peer == Bus.LocalPeer || !Running) return;
        Bus.ToPeer(peer, Begins, new Show { Seed = _now!.Seed, Year = _now.Year, Party = _now.Party, Clock = Clock });
    }

    // ---- the host ----

    private static void Start(float clock) =>
        Bus.ToEveryone(Begins, new Show { Seed = Random.Range(1, int.MaxValue), Year = ComingYear(Now), Party = PartyDay(Now), Clock = clock });

    private static void Look4Midnight()
    {
        var load = LoadManager.Instance;
        if (load == null || !load.IsGameLoaded || load.IsLoading || !NetworkSingleton<TimeManager>.InstanceExists) return;
        var day = Now;
        if (!PartyDay(day)) return;
        var save = WhiteChristmasGiftSave.Data;
        int year = ComingYear(day);
        // The real turn of the year goes first; whoever loads a few minutes late still gets it.
        float since = (float)(day - new DateTime(year, 1, 1)).TotalSeconds;
        if (since is >= -CountFrom and < 600f)
        {
            if (save.ShowYear == year) return;
            save.ShowYear = year;
            Core.Log.Msg($"fireworks: {year} begins, {day:HH:mm:ss}");
            Start(Mathf.Min(0f, since));
            return;
        }
        // A show in the game's night must not run into the real countdown.
        if (Running || since is > -Length and < 0f) return;
        int time = NetworkSingleton<TimeManager>.Instance.CurrentTime;
        if (time is < 2350 and >= 100) return;
        int night = time >= 2350 ? GiftMorning.Today : GiftMorning.Today - 1;
        if (save.ShowNight == night) return;
        save.ShowNight = night;
        Core.Log.Msg($"fireworks: midnight of night {night}, {time}");
        // A minute of the game is a second.
        Start(time >= 2350 ? time - 2360f : 0f);
    }

    // ---- everybody ----

    private static void OnBegin(Show s)
    {
        if (!Options.Fireworks) return;
        if (_now != null) Sparks.Clear();
        _now = s;
        _zero = Time.time - s.Clock;
        _counted = int.MaxValue;
        _nextCheer = 3f;
        int shots = Plan(s);
        Core.Log.Msg(FormattableString.Invariant($"fireworks: show {s.Seed} from second {s.Clock:0.0}, {shots} shells, party {s.Party}"));
    }

    internal static void Tick()
    {
        if (_cap != null) _cap.localPosition = new Vector3(0f, 0f, Time.time - _pressed < 0.25f ? 0.028f : 0.044f);
        if (Bus.IsHost && Options.Fireworks && Time.realtimeSinceStartup >= _nextLook)
        {
            _nextLook = Time.realtimeSinceStartup + 0.2f;
            Look4Midnight();
        }
        if (_now == null) return;
        if (Clock > Length + 5f) { _now = null; return; }
        if (_now.Party && Clock < 4f)
        {
            int left = Mathf.CeilToInt(-Clock);
            if (left != _counted && left is >= 0 and <= (int)CountFrom)
            {
                _counted = left;
                if (left > 0) { Feedback.Big(left.ToString(), Color.Lerp(Palette.Gold, Color.white, 0.35f), 0.9f); Sounds.Play("ding", null, 0.55f, left <= 3 ? 1.2f : 0.9f); }
                else { Feedback.Big(L10n.T("Happy New Year!"), Color.Lerp(Palette.Gold, Color.white, 0.3f), 3.5f); Sounds.Play("jingle", null, 0.8f); }
            }
        }
        if (Clock > _nextCheer && Clock < Length - 5f) { _nextCheer = Clock + Random.Range(3f, 5f); Cheer(); }
    }

    // Somebody on the street looks up. Each machine picks its own.
    private static void Cheer()
    {
        NPC? one = null;
        int seen = 0;
        var me = Player.Local.PlayerBasePosition;
        for (int i = 0; i < NPCManager.NPCRegistry.Count; i++)
        {
            var n = NPCManager.NPCRegistry[i];
            if (n == null || n.Avatar == null || !n.IsConscious || n.isInBuilding || n.IsInVehicle || (n.Avatar.transform.position - me).sqrMagnitude > 900f) continue;
            if (Random.Range(0, ++seen) == 0) one = n;
        }
        if (one == null) return;
        one.Avatar.EmotionManager.AddEmotionOverride("Happy", "fireworks", 5f, 4);
        one.PlayVO(EVOLineType.Surprised);
        one.DialogueHandler.WorldspaceRend.ShowText(_now!.Party && Random.value < 0.6f ? L10n.T("Happy New Year!") : L10n.T(Cheers[Random.Range(0, Cheers.Length)]), 3f);
    }

    private static readonly string[] Cheers = { "Whoa!", "Look at that!", "Who paid for this?", "My poor dog...", "Best night ever!" };

    // ---- the shots ----

    private static float Next(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();

    // Whoever is far out of town gets the show overhead.
    private static Vector3 Middle()
    {
        var me = Player.Local.PlayerBasePosition;
        return Vector3.ProjectOnPlane(me - Town, Vector3.up).magnitude < MostDistance ? Town : me + new Vector3(40f, -1f, 0f);
    }

    private static int Plan(Show s)
    {
        var r = new System.Random(s.Seed);
        Vector3 middle = Middle();
        float gone = s.Clock;
        int shells = 0;

        // One shell: a mortar on the ground, a comet, the burst at that second of the show.
        void Fire(float at, Vector3 off, Look look, float size, Color a, Color b, bool whistle = false)
        {
            float climb = Next(r, 1.5f, 1.9f), lean = Next(r, -0.25f, 0.25f);
            Vector3 to = middle + off, from = middle + new Vector3(off.x * (0.8f + lean), 9f, off.z * (0.8f - lean));
            shells++;
            if (at < gone) return;
            if (at - climb >= gone) Sparks.Later(at - climb - gone, () => Sparks.Climb(from, to, climb, Color.Lerp(b, Palette.Gold, 0.5f), whistle, 0.42f));
            Sparks.Later(at - gone, () => Sparks.Shell(look, to, look == Look.Year ? size : size * 1.2f, a, b, s.Year));
        }
        Vector3 Sky(float wide, float low, float high) => new(Next(r, -wide, wide), Next(r, low, high), Next(r, -wide, wide));
        (Color, Color) Pair() => Palette.Pair(r);

        // The year in the sky, or a snowflake when it is any other night, with a volley below it.
        Fire(1.2f, new Vector3(0f, 98f, 0f), s.Party ? Look.Year : Look.Flake, s.Party ? 46f : 34f, Palette.Gold, s.Party ? Palette.Silver : Palette.Ice);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Fire(0.1f + i * 0.09f, new Vector3(Mathf.Cos(a) * 55f, 52f, Mathf.Sin(a) * 55f), Look.Peony, 17f, i % 2 == 0 ? Palette.Red : Palette.Green, Palette.Gold, i == 0);
        }
        float t = 5.5f;
        // Opening: one colour after the other.
        for (; t < 22f; t += Next(r, 0.75f, 1.25f))
        {
            var (a, b) = Pair();
            Fire(t, Sky(60f, 58f, 88f), r.Next(3) switch { 0 => Look.Twin, 1 => Look.Ring, _ => Look.Peony }, Next(r, 20f, 32f), a, b, r.Next(4) == 0);
        }
        // Hearts and flakes, two at a time.
        for (; t < 36f; t += 2.3f)
        {
            var (a, b) = Pair();
            var look = r.Next(2) == 0 ? Look.Heart : Look.Flake;
            Fire(t, Sky(48f, 68f, 86f), look, Next(r, 18f, 23f), look == Look.Heart ? Palette.Red : Palette.Ice, look == Look.Heart ? Palette.Pink : Palette.Silver);
            Fire(t + 0.7f, Sky(62f, 54f, 72f), Look.Strobe, 20f, Palette.Silver, a);
            Fire(t + 1.4f, Sky(62f, 50f, 72f), Look.Palm, 24f, b, Palette.Gold);
        }
        // Quiet: golden willows hang over the roofs.
        for (; t < 54f; t += Next(r, 1.7f, 2.2f))
        {
            Fire(t, Sky(55f, 76f, 96f), Look.Willow, Next(r, 30f, 38f), Palette.Gold, r.Next(3) == 0 ? Palette.Silver : Palette.Gold);
            if (r.Next(2) == 0) Fire(t + 0.9f, Sky(60f, 50f, 62f), Look.Ring, 16f, Palette.Blue, Palette.Ice);
        }
        // Whistles and crackles from one side to the other.
        for (int i = 0; t < 72f; i++, t += 0.62f)
        {
            var (a, b) = Pair();
            float side = Mathf.PingPong(i * 0.22f, 2f) - 1f;
            Fire(t, new Vector3(side * 65f, 56f + 14f * Mathf.Abs(side), Next(r, -30f, 30f)), i % 3 == 0 ? Look.Twin : Look.Crackle, Next(r, 15f, 23f), a, b, i % 2 == 0);
        }
        // Everything at once.
        for (t += 1.5f; t < 90f; t += Mathf.Lerp(0.42f, 0.2f, (t - 73f) / 17f))
        {
            var (a, b) = Pair();
            Fire(t, Sky(72f, 48f, 98f), Palette.Any(r), Next(r, 20f, 36f), a, b, r.Next(5) == 0);
        }
        // The last crown.
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f;
            Fire(92.5f, new Vector3(Mathf.Cos(a) * 42f, 84f, Mathf.Sin(a) * 42f), Look.Willow, 40f, Palette.Gold, Palette.Gold);
        }
        Fire(93.2f, new Vector3(0f, 106f, 0f), Look.Willow, 58f, Palette.Gold, Palette.Silver);
        return shells;
    }

    // ---- the button nobody should press ----

    private static void Build()
    {
        _box = new GameObject("WhiteChristmas button");
        _box.transform.SetPositionAndRotation(Button, Quaternion.Euler(0f, 90f, 0f));
        var grey = Make.Lit("button box", new Color(0.2f, 0.21f, 0.22f), 0.4f, 0.4f);
        var red = Make.Lit("button cap", new Color(0.75f, 0.03f, 0.03f), 0f, 0.65f);
        var gold = Make.Lit("button ring", new Color(0.85f, 0.6f, 0.15f), 0.6f, 0.6f);
        Make.Show("box", _box.transform, new Vector3(0f, 0f, 0.02f), Slab("button slab", 0.15f, 0.2f, 0.04f), grey);
        Make.Show("ring", _box.transform, new Vector3(0f, 0f, 0.041f), Disc("button ring", 0.052f, 0.01f), gold);
        _cap = Make.Show("cap", _box.transform, new Vector3(0f, 0f, 0.044f), Disc("button disc", 0.038f, 0.024f), red).transform;
        var touch = Make.Touch(_box.transform, new Vector3(0f, 0f, 0.05f), new Vector3(0.24f, 0.28f, 0.14f), new Vector3(0f, 0.16f, 0.02f), () => { }, () =>
        {
            _pressed = Time.time;
            Sounds.Play("ding", Button, 0.6f, 0.5f);
            if (Running) return;
            Bus.ToHost(PressRequest, 0);
        });
        touch.SetMessage(L10n.T("Do not press"));
    }

    private static Mesh Slab(string name, float wide, float high, float deep)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        float x = wide / 2f, y = high / 2f, z = deep / 2f;
        Vector3 P(int a, int b, int c) => new(a * x, b * y, c * z);
        Make.Quad(v, t, P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1));
        Make.Quad(v, t, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
        Make.Quad(v, t, P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1));
        Make.Quad(v, t, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));
        Make.Quad(v, t, P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1));
        return Make.Mesh(name, v, t);
    }

    // A round plate that looks towards +z.
    private static Mesh Disc(string name, float radius, float deep)
    {
        const int n = 28;
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n;
            Vector3 A = new(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f), B = new(Mathf.Cos(b) * radius, Mathf.Sin(b) * radius, 0f), up = Vector3.forward * deep;
            Make.Quad(v, t, A, B, B * 0.9f + up, A * 0.9f + up);
            int c = v.Count;
            v.Add(up); v.Add(A * 0.9f + up); v.Add(B * 0.9f + up);
            t.Add(c); t.Add(c + 1); t.Add(c + 2);
        }
        return Make.Mesh(name, v, t);
    }

    internal static void End()
    {
        Bus.PeerJoined -= Greet;
        _now = null;
        Sparks.Clear();
        if (_box != null) Object.Destroy(_box);
        _box = null;
        _cap = null;
        Make.End();
    }

#if DEBUG
    internal static void Commands()
    {
        Debugging.DevConsole.Add("look", "[Peony | Palm | ...] every firework bursts in that shape; without a word any shape", a =>
        {
            Palette.Forced = Enum.TryParse<Look>(Debugging.DevConsole.Arg(a, 0), true, out var look) ? look : null;
            Debugging.DevConsole.Say("shape: " + (Palette.Forced?.ToString() ?? "any"));
        });
        Debugging.DevConsole.Add("outside", "shows or hides the own figure as others see it", a =>
        {
            HandSparkler.Outside = !HandSparkler.Outside;
            Player.Local.SetThirdPersonMeshesVisibility(HandSparkler.Outside);
            Debugging.DevConsole.Say("outside: " + HandSparkler.Outside);
        });
        Debugging.DevConsole.Add("show", "[now | party | press | clock <yyyy-MM-ddTHH:mm:ss> | off] the big fireworks; no word tells the state", a =>
        {
            switch (Debugging.DevConsole.Arg(a, 0))
            {
                case "now": Start(0f); break;
                case "party": Bus.ToEveryone(Begins, new Show { Seed = 7, Year = ComingYear(Now), Party = true, Clock = -4f }); break;
                case "press": Bus.ToHost(PressRequest, 0); break;
                case "clock":
                    _shift = a.Length > 1 ? DateTime.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture) - DateTime.Now : TimeSpan.Zero;
                    WhiteChristmasGiftSave.Data.ShowNight = -1;
                    WhiteChristmasGiftSave.Data.ShowYear = 0;
                    break;
                case "off": _now = null; Sparks.Clear(); break;
            }
            var save = WhiteChristmasGiftSave.Data;
            Debugging.DevConsole.Say(FormattableString.Invariant($"show: clock {Now:yyyy-MM-ddTHH:mm:ss}, party day {PartyDay(Now)}, running {Running}, second {(_now == null ? 0f : Clock):0.0}, burning {Sparks.Count}, moving {Stunts.Count}, planned {Sparks.Waiting}, last night {save.ShowNight}, last year {save.ShowYear}, button {(_box != null ? "there" : "missing")}, wanted {Options.Fireworks}"));
        });
        Debugging.DevConsole.Add("shell", "<look> [radius] [metres ahead] [height] one shell | hold [age] stops every star at that age, without a number they go on", a =>
        {
            if (Debugging.DevConsole.Arg(a, 0) == "hold") { Sparks.Hold = a.Length > 1 ? Debugging.DevConsole.Number(a, 1, 1f) : null; return; }
            if (!Enum.TryParse(Debugging.DevConsole.Arg(a, 0), true, out Look look)) { Debugging.DevConsole.Say("looks: " + string.Join(", ", Enum.GetNames<Look>())); return; }
            var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
            var (one, two) = Palette.Pair(new System.Random());
            Sparks.Shell(look, cam.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * Debugging.DevConsole.Number(a, 2, 70f) + Vector3.up * Debugging.DevConsole.Number(a, 3, 45f),
                Debugging.DevConsole.Number(a, 1, 26f), one, two, ComingYear(Now));
        });
        Debugging.DevConsole.Add("shelf", "[open | buy <item id> <count> | close] [hank | dan] the hardware stores; no word tells what they sell of the fireworks", a => Debugging.DevConsole.Say("shelf: " + Shelf.Try(a)));
        Debugging.DevConsole.Add("blind", "[up | sober | kinds | eyes | pass] who saw the Komodo; looks up, ends the stumbling or lets the two days go by", a => Debugging.DevConsole.Say("blind: " + Shades.Try(Debugging.DevConsole.Arg(a, 0))));
        Debugging.DevConsole.Add("lineup", "stands every firework unlit in front of the player", _ => Lighting.LineUp());
        Debugging.DevConsole.Add("light", "sets the firework in the hand down and lights it", _ => { Debugging.DevConsole.Say("in the hand: " + (Lighting.Held ?? "nothing")); Lighting.Use(); });
    }
#endif
}
