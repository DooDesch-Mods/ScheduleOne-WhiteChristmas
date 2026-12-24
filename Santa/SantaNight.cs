using DooDesch.Localization;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Persistence;
using UnityEngine.AI;
using WhiteChristmas.Gifts;
using WhiteChristmas.Net;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Santa;

/// <summary>
/// Santa's round from December 24 to 26: every night of the game at ten he circles over the players for five minutes and
/// drops presents. Snowballs make him swear, swerve and throw coal; enough of them tear his sack. The host plans the way,
/// counts the hits and owns what is in the presents; every machine draws the flight from the same points and clock.
/// </summary>
internal static class SantaNight
{
    internal const int HitsToRip = 8;
    private const string Begins = "santa.begin", Way = "santa.way", HitRequest = "santa.hit", StruckNotice = "santa.struck", ThrowNotice = "santa.throw",
        DropNotice = "santa.drop", OpenRequest = "santa.open", Give = "santa.give", Got = "santa.got", OpenedNotice = "santa.opened", Over = "santa.over";
    private const int StartTime = 2200, MorningFrom = 500;
    private const float RoundSeconds = 285f, FirstDrop = 32f, BetweenDrops = 43f, DropRange = 34f, AnswerSeconds = 20f;
    private const float PassHigh = 7.5f, Clearance = 4.5f, SlowSpeed = 11.5f, PassSpeed = 7.5f, FastSpeed = 21f;
    private const int ChuteDrops = 6, TornDrops = 12;
    private const float MostCash = 3000f;

    private sealed class Snapshot
    {
        public float Clock;
        public List<Route.Stop> Stops = new();
        public List<Route.Dodge> Dodges = new();
        public int Hits;
        public bool Leaving, Flying;
        public List<Drops.Drop> Drops = new();
    }

    private sealed class Leg { public int From; public List<Route.Stop> Stops = new(); public bool Leaving; }
    private sealed class HitRequestBody { public bool Face; }
    private sealed class StruckBody { public int Hits, Peer, Line, Kind; public float T, Side; public bool Face; }
    private sealed class ThrowBody { public float T, X, Y, Z; }
    private sealed class GiveBody { public string Id = ""; public Gift Gift = new(); }
    private sealed class GotBody { public string Id = ""; public bool Took; }

    // What everybody knows about the flight.
    private static readonly Route Path = new();
    private static float _zero;
    private static int _hits;
    private static bool _leaving, _saidBye;

    // Host only.
    private static readonly Dictionary<string, (Drops.Drop Drop, Gift Gift)> Lying = new();
    private static readonly Dictionary<string, (int Peer, float Until)> Waiting = new();
    private static readonly List<(float At, int Peer)> Revenge = new();
    private static readonly List<(float At, int Peer)> Releases = new();
    private static float _nextLook, _nextDrop, _cash, _turn;
    private static int _dropped, _torn, _target, _lastLine, _day, _lastTime;
    private static float _nextTorn;
    private static bool _live;

#if DEBUG
    private static float? _frozen;
    private static float Clock => _frozen ?? Time.time - _zero;
#else
    private static float Clock => Time.time - _zero;
#endif

    private static readonly string[] Angry =
    {
        "Ho ho... HEY!", "Who threw that?!", "Ho ho holy crap!", "That goes on the list!", "Coal! Coal for all of you!", "My beard, you rascals!",
        "Ho ho NO!", "Mind the reindeer!", "Hands off my sack!",
    };

    private static bool Loaded
    {
        get { var load = LoadManager.Instance; return load != null && load.IsGameLoaded && !load.IsLoading; }
    }

    internal static bool HisDays(DateTime day) => day.Month == 12 && day.Day is >= 24 and <= 26;
#if DEBUG
    private static bool _anyDay;
#endif

    internal static void Begin()
    {
        Reset();
        _nextLook = 0f;
        // Unpacked here, the first flight does not stutter.
        if (Options.Santa) { Reindeer.Load(); Sled.Load(); Suit.Load(); }
        Drops.Pressed = id => Bus.ToHost(OpenRequest, id);
        Bus.PeerJoined += Greet;
        Bus.HandleOnHost<HitRequestBody>(HitRequest, HostHit);
        Bus.HandleOnHost<string>(OpenRequest, HostOpen);
        Bus.HandleOnHost<GotBody>(Got, HostGot);
        // The host decides whether he comes. A machine with the switch off only does not show him.
        Everywhere<Snapshot>(Begins, OnBegin);
        Everywhere<Leg>(Way, leg => { Path.Lay(leg.From, leg.Stops); _leaving |= leg.Leaving; });
        Everywhere<StruckBody>(StruckNotice, OnStruck);
        Everywhere<ThrowBody>(ThrowNotice, b => Sleigh.Throw(b.T, new Vector3(b.X, b.Y, b.Z)));
        Everywhere<List<Drops.Drop>>(DropNotice, drops => { foreach (var d in drops) Drops.Add(d, Clock); });
        Everywhere<GiveBody>(Give, Receive);
        Everywhere<GiveBody>(OpenedNotice, b => Drops.Open(b.Id, IsCoal(b.Gift) ? L10n.T("A lump of coal") : GiftItems.Describe(b.Gift), IsCoal(b.Gift)));
        Everywhere<int>(Over, _ => { Sleigh.End(); Drops.End(); });
#if DEBUG
        Commands();
#endif
    }

    private static void Everywhere<T>(string topic, Action<T> handler) => Bus.HandleEverywhere<T>(topic, body => { if (Options.Santa) handler(body); });

    private static bool IsCoal(Gift g) => g.Cash <= 0f && g.ItemId.Length == 0;

    private static void Reset()
    {
        Path.Stops.Clear();
        Path.Dodges.Clear();
        _hits = 0;
        _leaving = _saidBye = _live = false;
        Lying.Clear();
        Waiting.Clear();
        Revenge.Clear();
        Releases.Clear();
        _dropped = _torn = 0;
        _cash = 0f;
        _lastLine = -1;
    }

    internal static void Tick()
    {
        if (Bus.IsHost) Host();
        if (Sleigh.Flying)
        {
#if DEBUG
            if (_parked != null) Sleigh.Tick(_parked, Clock);
            else
#endif
            Sleigh.Tick(Path, Clock);
            if (_leaving && !_saidBye && Clock > Path.End - 14f)
            {
                _saidBye = true;
                if (!Sleigh.Ripped) { Sleigh.Say(L10n.T("Ho ho ho! Merry Christmas!")); Sounds.PlayAny("hoho", 2, Sleigh.Position, 1f, 1f, 220f); }
            }
            if (_leaving && Clock > Path.End) { Core.Log.Msg("santa: he is gone"); Sleigh.End(); }
        }
        if (Drops.Count > 0) Drops.Tick(Clock);
    }

    // ---- what everybody sees ----

    private static void OnBegin(Snapshot s)
    {
        Sleigh.End();
        Drops.End();
        _zero = Time.time - s.Clock;
        Path.Lay(0, s.Stops);
        Path.Dodges.Clear();
        Path.Dodges.AddRange(s.Dodges);
        _hits = s.Hits;
        _leaving = s.Leaving;
        _saidBye = false;
        foreach (var d in s.Drops) Drops.Add(d, Clock);
        if (!s.Flying) return;
        Sleigh.Show();
        Sleigh.Tick(Path, Clock);
        if (_hits >= HitsToRip) Sleigh.Rip(false);
        Feedback.Say(L10n.T("Sleigh bells! Look up!"), new Color(1f, 0.82f, 0.35f));
        Sounds.Play("jingle", null, 0.6f);
        Core.Log.Msg($"santa: on his way, {s.Stops.Count} points, second {s.Clock:0}");
    }

    /// <summary>Every ball of a player is tested on every machine; only the thrower's machine reports the hit.</summary>
    internal static bool Meets(Vector3 from, Vector3 to, float radius, float size, bool mine, out Vector3 where)
    {
        if (!Sleigh.Meets(from, to, radius, out where, out bool face)) return false;
        Sleigh.Stick(where, size);
        if (!mine) return true;
        Feedback.Hit(face);
        Bus.ToHost(HitRequest, new HitRequestBody { Face = face });
        return true;
    }

    private static void OnStruck(StruckBody b)
    {
        _hits = b.Hits;
        Path.Dodges.Add(new Route.Dodge { T = b.T, Kind = b.Kind, Side = b.Side });
        bool rip = b.Hits >= HitsToRip;
        Sleigh.Reel(Clock, rip ? L10n.T("MY SACK! You will hear from me!") : L10n.T(Angry[b.Line % Angry.Length]), b.Face);
        if (rip) Sleigh.Rip(true);
        if (rip) Feedback.Say(L10n.T("The sack is torn! Grab the presents!"), new Color(1f, 0.82f, 0.35f));
        else if (b.Peer == Bus.LocalPeer) Feedback.Say(L10n.T("Santa hit! {0} more and the sack tears", HitsToRip - b.Hits), new Color(1f, 0.82f, 0.35f));
    }

    private static void Receive(GiveBody b)
    {
        bool took = IsCoal(b.Gift) || GiftItems.TryReceive(b.Gift);
        Core.Log.Msg($"santa: {(took ? "received" : "no room for")} {(IsCoal(b.Gift) ? "coal" : GiftItems.Describe(b.Gift))}");
        if (!took) Feedback.Say(L10n.T("Your inventory is full."));
        else if (IsCoal(b.Gift)) Feedback.Soot(3, 0.8f);
        Bus.ToHost(Got, new GotBody { Id = b.Id, Took = took });
    }

    // ---- the host ----

    private static void Host()
    {
        float now = Time.realtimeSinceStartup;
        foreach (var (id, wait) in Waiting.ToList())
            if (now > wait.Until) { Waiting.Remove(id); Core.Log.Warning($"santa: player {wait.Peer} did not confirm present {id}"); }
        if (_live && Path.Stops.Count > 0) Fly(Clock);
        if (now < _nextLook) return;
        _nextLook = now + 1f;
        if (!Loaded || !NetworkSingleton<TimeManager>.InstanceExists) return;
        int time = NetworkSingleton<TimeManager>.Instance.CurrentTime;
        // After the night's sleep nothing of him is left. A bell can also call him during the day, so the hour alone says nothing.
        bool light = time is >= MorningFrom and < StartTime, slept = light && (GiftMorning.Today != _day || _lastTime is >= StartTime or < MorningFrom);
        _lastTime = time;
        if (slept && !Forced && (_live || Lying.Count > 0)) { HostEnd("the night is over"); return; }
        if (!Options.Santa || _live || time < StartTime) return;
#if DEBUG
        if (!_anyDay)
#endif
        if (!HisDays(DateTime.Now)) return;
        int day = GiftMorning.Today;
        if (WhiteChristmasGiftSave.Data.SantaDay == day) return;
        WhiteChristmasGiftSave.Data.SantaDay = day;
        Core.Log.Msg($"santa: night of day {day}, {time}");
        Start();
    }

    private static bool Forced;

    /// <summary>Host only: somebody rang the bell.</summary>
    internal static HandBell.Answer Call(int peer)
    {
        if (!Options.Santa || !Loaded || !NetworkSingleton<TimeManager>.InstanceExists) return HandBell.Answer.SwitchedOff;
        if (_live || Sleigh.Flying) return HandBell.Answer.AlreadyHere;
        Start();
        return HandBell.Answer.Comes;
    }

    private static void HostEnd(string why)
    {
        Core.Log.Msg($"santa: {why}, {Lying.Count} present(s) go with it");
        Reset();
        Forced = false;
        Bus.ToEveryone(Over, 0);
    }

    private static void Start()
    {
        // What still lies around from the flight before stays, on the new clock.
        float before = Clock;
        var kept = Lying.ToList();
        Reset();
        foreach (var (id, l) in kept)
        {
            l.Drop.T0 -= before;
            l.Drop.T1 -= before;
            Lying[id] = l;
        }
        _live = true;
        _zero = Time.time;
        _day = GiftMorning.Today;
        _lastTime = NetworkSingleton<TimeManager>.Instance.CurrentTime;
        _nextDrop = FirstDrop;
        var (at, _) = Target();
        Vector3 ahead = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
        _turn = Random.value < 0.5f ? 1f : -1f;
        var stops = new List<Route.Stop> { Stop(0f, at - ahead * 260f + Vector3.up * 75f) };
        Then(stops, at - ahead * 150f + Vector3.up * 45f, FastSpeed);
        Pass(stops, at, ahead);
        Path.Lay(0, stops);
        Bus.ToEveryone(Begins, Everything());
    }

    private static Snapshot Everything() => new()
    {
        Clock = Clock, Stops = Path.Stops.ToList(), Dodges = Path.Dodges.ToList(), Hits = _hits, Leaving = _leaving, Flying = _live, Drops = Lying.Values.Select(l => l.Drop).ToList(),
    };

    private static void Greet(int peer)
    {
        if (peer != Bus.LocalPeer && (_live || Lying.Count > 0)) Bus.ToPeer(peer, Begins, Everything());
    }

    private static Route.Stop Stop(float t, Vector3 at) => new() { T = t, X = at.x, Y = at.y, Z = at.z };

    // Adds a point, high enough above everything between it and the point before.
    private static void Then(List<Route.Stop> stops, Vector3 at, float speed)
    {
        var last = stops[^1];
        float top = float.MinValue;
        int steps = Mathf.CeilToInt(Vector3.Distance(last.At, at) / 5f);
        for (int i = 0; i <= steps; i++) top = Mathf.Max(top, Top(Vector3.Lerp(last.At, at, i / (float)Mathf.Max(1, steps))));
        at.y = Mathf.Max(at.y, top + Clearance);
        stops.Add(Stop(last.T + Mathf.Max(0.5f, Vector3.Distance(last.At, at) / speed), at));
    }

    private static float Top(Vector3 at) =>
        Physics.SphereCast(new Vector3(at.x, 190f, at.z), 2.5f, Vector3.down, out RaycastHit hit, 260f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore) ? hit.point.y : float.MinValue;

    // Past the player, not over the head: that is the angle at which he can be hit. Roofs on the way lift him out of reach,
    // so of several directions he takes the one that brings him lowest and into sight.
    private static void Pass(List<Route.Stop> stops, Vector3 at, Vector3 ahead)
    {
        float beside = Random.Range(8f, 11f), best = float.MaxValue;
        List<Route.Stop> way = new();
        int walls = LayerMask.GetMask("Default", "Terrain");
        for (int k = 0; k < 14; k++)
        {
            float side = k % 2 == 0 ? _turn : -_turn, off = (k / 2 + 1) / 2 * 25f * (k / 2 % 2 == 0 ? 1f : -1f);
            Vector3 along = Quaternion.Euler(0f, off, 0f) * ahead, aside = Vector3.Cross(Vector3.up, along) * (beside * side);
            var trial = new List<Route.Stop> { stops[^1] };
            Then(trial, at - along * 48f + aside * 1.3f + Vector3.up * (PassHigh + 9f), FastSpeed);
            float cost = Mathf.Abs(off) * 0.03f;
            foreach (float along1 in new[] { -17f, 0f, 17f })
            {
                Then(trial, at + along * along1 + aside + Vector3.up * PassHigh, along1 < 0f ? SlowSpeed * 1.3f : PassSpeed);
                cost += trial[^1].Y - at.y - PassHigh;
                if (Physics.Linecast(at + Vector3.up * 1.6f, trial[^1].At, walls, QueryTriggerInteraction.Ignore)) cost += 8f;
            }
            Then(trial, at + along * 48f + aside * 1.2f + Vector3.up * (PassHigh + 6f), SlowSpeed);
            if (cost >= best) continue;
            best = cost;
            way = trial;
        }
        stops.AddRange(way.Skip(1));
        Core.Log.Msg(FormattableString.Invariant($"santa: passes {way[3].Y - at.y:0.0} m up and {Vector3.ProjectOnPlane(way[3].At - at, Vector3.up).magnitude:0.0} m to the side"));
    }

    private static (Vector3 At, int Peer) Target()
    {
        var all = new List<Player>();
        for (int i = 0; i < Player.PlayerList.Count; i++) if (Player.PlayerList[i] != null && Player.PlayerList[i].Avatar != null) all.Add(Player.PlayerList[i]);
        if (all.Count == 0) return (Player.Local.PlayerBasePosition, Bus.LocalPeer);
        var p = all[_target++ % all.Count];
        // He meets the player where he or she will be.
        return (Feet(p) + Vector3.ClampMagnitude(Vector3.ProjectOnPlane(Moving(p), Vector3.up) * 6f, 45f), p.Connection?.ClientId ?? Bus.LocalPeer);
    }

    private static Vector3 Feet(Player p) => p == Player.Local ? p.PlayerBasePosition : p.Avatar.transform.position;
    private static Vector3 Moving(Player p) => p.VelocityCalculator != null ? p.VelocityCalculator.Velocity : Vector3.zero;

    private static void Fly(float t)
    {
        // A curve only depends on the two points around it on both sides, so three ahead can no longer change.
        if (!_leaving && Path.Passed(t) + 3 >= Path.Stops.Count) Go(t);
        Drop(t);
        for (int i = Revenge.Count - 1; i >= 0; i--)
        {
            if (t < Revenge[i].At || !Sleigh.Flying) continue;
            var (_, peer) = Revenge[i];
            Revenge.RemoveAt(i);
            var p = Balls.PlayerOf(peer);
            if (p == null) continue;
            var at = Feet(p) + Vector3.up;
            Bus.ToEveryone(ThrowNotice, new ThrowBody { T = t + Sleigh.ThrowLead, X = at.x, Y = at.y, Z = at.z });
            Releases.Add((t + Sleigh.ThrowLead, peer));
        }
        for (int i = Releases.Count - 1; i >= 0; i--)
        {
            if (t < Releases[i].At) continue;
            Coal(Releases[i].Peer);
            Releases.RemoveAt(i);
        }
        if (_leaving && t > Path.End) _live = false;
    }

    // The next turn: out, around, and back over a player from another side.
    private static void Go(float t)
    {
        var stops = new List<Route.Stop> { Path.Stops[^1] };
        Vector3 last = Path.Stops[^1].At, ahead = Vector3.ProjectOnPlane(last - Path.Stops[^2].At, Vector3.up).normalized;
        if (t > RoundSeconds) Leave(stops, ahead);
        else
        {
            var (at, _) = Target();
            if (Random.value < 0.3f) _turn = -_turn;
            float side = _turn;
            Then(stops, at + Quaternion.Euler(0f, side * 18f, 0f) * ahead * 82f + Vector3.up * 24f, FastSpeed);
            Then(stops, at + Quaternion.Euler(0f, side * 55f, 0f) * ahead * 88f + Vector3.up * 28f, FastSpeed);
            Pass(stops, at, -(Quaternion.Euler(0f, side * Random.Range(70f, 100f), 0f) * ahead));
        }
        Send(Path.Stops.Count, stops);
    }

    private static void Leave(List<Route.Stop> stops, Vector3 ahead)
    {
        Vector3 last = stops[^1].At;
        Then(stops, last + ahead * 90f + Vector3.up * 22f, FastSpeed);
        Then(stops, last + ahead * 220f + Vector3.up * 70f, FastSpeed * 1.2f);
        Then(stops, last + ahead * 420f + Vector3.up * 150f, FastSpeed * 1.6f);
        _leaving = true;
    }

    // The first of the stops is the one they follow on.
    private static void Send(int from, List<Route.Stop> stops) =>
        Bus.ToEveryone(Way, new Leg { From = from, Stops = stops.Skip(1).ToList(), Leaving = _leaving });

    private static void HostHit(int peer, HitRequestBody h)
    {
        if (!_live || _hits >= HitsToRip) { Core.Log.Msg($"santa: a hit of player {peer} does not count any more"); return; }
        float t = Clock;
        int line = Random.Range(0, Angry.Length);
        if (line == _lastLine) line = (line + 1) % Angry.Length;
        _lastLine = line;
        int hits = _hits + 1;
        Core.Log.Msg($"santa: hit {hits} of {HitsToRip} by player {peer}");
        // The way right after a hit is known everywhere before the swerve starts.
        Bus.ToEveryone(StruckNotice, new StruckBody
            { Hits = hits, Peer = peer, Line = line, Face = h.Face, T = t + 0.15f, Kind = hits >= HitsToRip ? 2 : Random.Range(0, Route.DodgeKinds), Side = Random.value < 0.5f ? 1f : -1f });
        if (!Options.Santa) _hits = hits;
        if (hits < HitsToRip)
        {
            Revenge.Add((t + Random.Range(0.6f, 1.1f), peer));
            if (hits > 3) Revenge.Add((t + Random.Range(1.7f, 2.1f), peer));
            return;
        }
        Revenge.Clear();
        _torn = TornDrops;
        _nextTorn = t + 0.1f;
        if (_leaving) return;
        int from = Mathf.Min(Path.Stops.Count, Path.Passed(t) + 3);
        var stops = new List<Route.Stop> { Path.Stops[from - 1] };
        Leave(stops, Vector3.ProjectOnPlane(Path.Velocity(Path.Stops[from - 1].T), Vector3.up).normalized);
        Send(from, stops);
    }

    // A piece of coal at a player, well aimed but not perfectly.
    private static void Coal(int peer)
    {
        var p = Balls.PlayerOf(peer);
        if (p == null || !Sleigh.Flying) return;
        Vector3 from = Sleigh.Hand, to = Feet(p) + Vector3.up * 1.35f - from;
        if (to.magnitude > 75f) { Core.Log.Msg("santa: too far away to throw coal"); return; }
        float flight = Mathf.Clamp(to.magnitude / 21f, 0.6f, 2.5f);
        to += Moving(p) * flight * 0.9f + Random.insideUnitSphere * 0.45f;
        Core.Log.Msg($"santa: throws coal at player {peer} over {to.magnitude:0} m");
        Balls.Coal(from, to / flight + Vector3.up * (0.5f * Balls.Gravity * flight));
    }

    private static void Drop(float t)
    {
        if (_torn > 0 && t >= _nextTorn)
        {
            _nextTorn = t + 0.16f;
            _torn--;
            Release(t, false);
        }
        if (_dropped >= ChuteDrops || _hits >= HitsToRip || _leaving || t < _nextDrop) return;
        // Over a player if one comes along soon enough.
        if (t < _nextDrop + 22f && !Near(DropRange)) return;
        _dropped++;
        _nextDrop = Mathf.Max(_nextDrop + BetweenDrops, t + 12f);
        Release(t, true);
    }

    private static bool Near(float metres)
    {
        for (int i = 0; i < Player.PlayerList.Count; i++)
        {
            var p = Player.PlayerList[i];
            if (p != null && p.Avatar != null && Vector3.ProjectOnPlane(Feet(p) - Path.At(Clock), Vector3.up).magnitude < metres) return true;
        }
        return false;
    }

    private static void Release(float t, bool chute)
    {
        Vector3 from = Path.At(t) + Vector3.up * (1.8f * Sleigh.Size);
        if (!Spot(Path.At(t + (chute ? 1f : 0.5f)), chute ? 4f : 3f, chute ? 26f : 24f, out Vector3 to)) { Core.Log.Warning("santa: no open ground below for a present"); return; }
        float seconds = chute ? Drops.FreeFall + Mathf.Clamp((from.y - to.y) / 2.1f, 6f, 16f) : Random.Range(2f, 3.2f);
        var drop = new Drops.Drop { Id = Guid.NewGuid().ToString("N"), T0 = t, T1 = t + seconds, Chute = chute, Look = Random.Range(1, 100000), X0 = from.x, Y0 = from.y, Z0 = from.z, X1 = to.x, Y1 = to.y, Z1 = to.z };
        var gift = Contents();
        Lying[drop.Id] = (drop, gift);
        Core.Log.Msg($"santa: dropped {(IsCoal(gift) ? "coal" : GiftItems.Describe(gift))} at {to}");
        Bus.ToEveryone(DropNotice, new List<Drops.Drop> { drop });
    }

    /// <summary>Open ground that can be walked to, around a point in the air.</summary>
    private static bool Spot(Vector3 below, float least, float most, out Vector3 spot)
    {
        int mask = LayerMask.GetMask("Default", "Terrain");
        for (int i = 0; i < 60; i++)
        {
            // Widens the search when nothing is found close by.
            float far = Random.Range(least, most * (1f + i / 30f));
            Vector3 at = below + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * far;
            if (!Physics.Raycast(new Vector3(at.x, 190f, at.z), Vector3.down, out RaycastHit hit, 260f, mask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.9f) continue;
            if (!NavMesh.SamplePosition(hit.point, out NavMeshHit walk, 0.6f, NavMesh.AllAreas)) continue;
            // Not into a wall or onto another present.
            if (Physics.CheckSphere(hit.point + Vector3.up * 0.75f, 0.55f, mask, QueryTriggerInteraction.Ignore)) continue;
            if (Lying.Values.Any(l => (l.Drop.To - hit.point).sqrMagnitude < 2.5f)) continue;
            spot = hit.point;
            return true;
        }
        spot = default;
        return false;
    }

    // Item id and the most of it in one present.
    private static readonly (string Id, int Most)[] Things =
    {
        ("cuke", 4), ("energydrink", 4), ("donut", 4), ("banana", 4), ("paracetamol", 4), ("mouthwash", 4), ("viagra", 3), ("flumedicine", 3),
        ("chili", 3), ("battery", 3), ("iodine", 3), ("megabean", 3), ("speedgrow", 2), ("pgr", 2), ("fertilizer", 2), ("jar", 10), ("baggie", 20),
    };

    private static readonly (string Id, int Most)[] Fire = { (Fireworks.Wares.Rocket, 5), (Fireworks.Wares.Rocket, 5), (Fireworks.Wares.Fountain, 3), (Fireworks.Wares.Battery, 2) };

    private static Gift Contents()
    {
        float roll = Random.value;
        var gift = new Gift { Id = Guid.NewGuid().ToString("N"), Kind = GiftKind.Customer, From = "Santa" };
        float cash = 10f * Mathf.Round(Mathf.Lerp(5f, 50f, Mathf.Pow(Random.value, 1.7f)));
        if (roll < 0.4f && _cash + cash <= MostCash)
        {
            _cash += cash;
            gift.Cash = gift.Value = cash;
            return gift;
        }
        if (roll > 0.87f) return gift;
        bool burns = roll > 0.62f && Options.Fireworks;
        var known = (burns ? Fire : Things).Where(x => GiftItems.Definition(x.Id) != null).ToList();
        if (known.Count == 0) { Core.Log.Warning("santa: this game knows none of the items, he brings coal"); return gift; }
        var (id, most) = known[Random.Range(0, known.Count)];
        gift.ItemId = id;
        gift.Quantity = Random.Range(1, most + 1);
        return gift;
    }

    private static void HostOpen(int peer, string id)
    {
        if (!Lying.TryGetValue(id, out var lying) || Waiting.ContainsKey(id)) { Core.Log.Msg($"santa: player {peer} was too late for present {id}"); return; }
        Waiting[id] = (peer, Time.realtimeSinceStartup + AnswerSeconds);
        Bus.ToPeer(peer, Give, new GiveBody { Id = id, Gift = lying.Gift });
    }

    private static void HostGot(int peer, GotBody b)
    {
        if (!Waiting.TryGetValue(b.Id, out var wait) || wait.Peer != peer) { Core.Log.Warning($"santa: player {peer} answered for present {b.Id}, which was not handed out"); return; }
        Waiting.Remove(b.Id);
        if (!b.Took || !Lying.Remove(b.Id, out var lying)) return;
        Core.Log.Msg($"santa: player {peer} opened a present, {Lying.Count} left");
        Bus.ToEveryone(OpenedNotice, new GiveBody { Id = b.Id, Gift = lying.Gift });
    }

    internal static void End()
    {
        Bus.PeerJoined -= Greet;
        Sleigh.End();
        Drops.End();
        Drops.Pressed = null;
        Reset();
        Forced = false;
#if DEBUG
        _parked = null;
        _frozen = null;
#endif
        // Without the tree nobody else puts the paper of the presents away.
        Tree.Wrapping.End();
        Tree.Make.End();
    }

#if DEBUG
    private static Route? _parked;

    private static void Commands() => Debugging.DevConsole.Add("santa", "[now | anyday | hit n | throw | coal | drop | open | goto | freeze | park [m] [up] | unpark | wear id [rrggbb] | dump file | lamps x | fat x | list | time | off] his flight; no word tells the state", a =>
    {
        int n = (int)Debugging.DevConsole.Number(a, 1, 1f);
        switch (Debugging.DevConsole.Arg(a, 0))
        {
            case "now": Forced = true; Start(); break;
            case "anyday": _anyDay = true; WhiteChristmasGiftSave.Data.SantaDay = -1; break;
            case "hit": for (int i = 0; i < n; i++) Bus.ToHost(HitRequest, new HitRequestBody()); break;
            case "throw": ThrowAtHim(); break;
            case "ring": Debugging.DevConsole.Say("in the hand: " + (Fireworks.Lighting.Held ?? "nothing")); if (Fireworks.Lighting.Held == Fireworks.Wares.Bell) HandBell.Use(); break;
            case "coal": Coal(Bus.LocalPeer); break;
            case "drop": Release(Clock, true); break;
            case "open": { var d = Drops.Nearest(Player.Local.PlayerBasePosition); if (d == null) Debugging.DevConsole.Say("nothing lies there"); else Drops.Pressed?.Invoke(d.Id); break; }
            case "goto":
            {
                var d = Drops.Nearest(Player.Local.PlayerBasePosition);
                if (d == null) { Debugging.DevConsole.Say("nothing lies there"); break; }
                PlayerSingleton<PlayerMovement>.Instance.Teleport(d.To + new Vector3(1.6f, 1f, 0f));
                break;
            }
            case "park": Park(Debugging.DevConsole.Number(a, 1, 9f), Debugging.DevConsole.Number(a, 2, 0f)); break;
            case "freeze": if (_frozen is float held) { _zero = Time.time - held; _frozen = null; } else _frozen = Clock; Sleigh.Hold(_frozen != null); break;
            case "unpark": _parked = null; break;
            case "wear": Figure.Try(Debugging.DevConsole.Arg(a, 1) is var id && id == "leatherjacket" ? "leatherJacket" : id, Debugging.DevConsole.Arg(a, 2)); break;
            case "lamps": Sleigh.Dim(Debugging.DevConsole.Number(a, 1, 1f)); break;
            case "fat": Figure.Fat(Debugging.DevConsole.Number(a, 1, 1f)); break;
            case "list": Debugging.DevConsole.Say(Figure.List()); break;
            case "dump": Debugging.DevConsole.Say(Figure.Dump(string.Join(" ", a.Skip(1)))); break;
            case "off": HostEnd("switched off by the console"); break;
        }
        Debugging.DevConsole.Say(FormattableString.Invariant($"santa: his days now: {HisDays(DateTime.Now)}, wanted: {Options.Santa}, live: {_live}, second {Clock:0.0} of {Path.End:0.0}, {Path.Stops.Count} points, hits {_hits}, leaving {_leaving}, dropped {_dropped}, cash {_cash:0}, last night {WhiteChristmasGiftSave.Data.SantaDay}\n{Sleigh.Describe()}\n{Drops.Describe()}"));
    });

    // Stands in the air in front of the eyes, seen from the side, to look at the models.
    private static void Park(float metres, float up)
    {
        if (!Sleigh.Flying) { Forced = true; Start(); }
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
        Vector3 ahead = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead), at = cam.position + ahead * metres + Vector3.up * up;
        _parked = new Route();
        // So slow that it does not leave the picture.
        _parked.Lay(0, new[] { Stop(Clock - 1000f, at - right * 25f), Stop(Clock, at - right * 5f), Stop(Clock + 1000f, at + right * 15f) });
    }

    private static void ThrowAtHim()
    {
        if (!Sleigh.Flying) { Debugging.DevConsole.Say("he is not there"); return; }
        Vector3 from = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        float flight = 0.5f;
        Vector3 way = default;
        for (int i = 0; i < 6; i++)
        {
            way = Path.At(Clock + flight) + Vector3.up * 1.8f - from;
            flight = Mathf.Max(0.15f, way.magnitude / 24f);
        }
        Balls.ThrowMine(from, way / flight + Vector3.up * (0.5f * Balls.Gravity * flight), 1.4f);
        Debugging.DevConsole.Say($"threw at him over {way.magnitude:0} m");
    }
#endif
}
