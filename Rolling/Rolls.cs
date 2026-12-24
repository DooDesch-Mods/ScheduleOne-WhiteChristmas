using Il2CppScheduleOne.Combat;
using UnityEngine.AI;
using WhiteChristmas.Net;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Rolling;

/// <summary>One ball that lies or rolls in the snow. The body is its middle; the look inside turns and is squeezed.</summary>
internal sealed class Roll
{
    internal int Id, Owner;
    internal Transform Body = null!, Press = null!, Look = null!;
    internal SphereCollider Shape = null!;
    internal MeshFilter Mesh = null!;
    internal NavMeshObstacle? Block;
    internal Vector3 At, Velocity;
    internal float Radius, Hurt, Born;

    /// <summary>It moves; a ball at rest costs nothing.</summary>
    internal bool Awake;
    internal bool Grounded, OnSnow;
    /// <summary>A player rolled it since it was made or fell off a snowman. Only then does it join others.</summary>
    internal bool Handled;
    /// <summary>When its owner last had the hands on it.</summary>
    internal float Held = -10f, Helped = -10f;
    /// <summary>Network object of whoever pushes it on another machine. A client does not know the connections of the others.</summary>
    internal int HeldBy = -1;
    /// <summary>How far the body of whoever pushes it has gone into the pushing pose, 0 to 1.</summary>
    internal float Grip;
    /// <summary>Metres since the last stamp, look at the sky and puff.</summary>
    internal float SinceStamp, SinceSky = 9f, Rested;
    internal Vector3 Stamped, Lay = Vector3.up;

    // Where the owner on another machine has it.
    internal Vector3 Target;
    internal float TargetRadius;

    internal Snowman.Man? Man;
    internal int Level = -1;

    /// <summary>A squeeze that swings out: how strong, and since when.</summary>
    internal float Squash, SquashAt = -10f, Shiver;

    internal bool Mine => Owner == Bus.LocalPeer;
}

/// <summary>
/// All rolled snowballs. Whoever touched a ball last moves it on the own machine and tells the others; the host decides
/// what breaks, melts and becomes a snowman.
/// </summary>
internal static class Rolls
{
    internal const int Most = 40;
    /// <summary>Radius from which the hands take over from the feet, and from which a ball can be part of a snowman.</summary>
    internal const float Hands = 0.26f, Stacks = 0.22f;
    private const float MeltBelow = 0.12f, MeltSeconds = 240f, SendEvery = 0.1f, SavedFrom = 0.25f;

    internal sealed class BallState
    {
        public int Id, Owner;
        public float X, Y, Z, Vx, Vy, Vz, R, Hurt;
        public bool Handled, Rest;
    }

    private sealed class Start { public float X, Y, Z, Vx, Vy, Vz, R; }
    private sealed class Claim { public int Id, Peer; }
    private sealed class Help { public int Id; public float X, Z; }
    internal sealed class Blow { public int Id; public float Damage, X, Y, Z, Dx, Dy, Dz, R; public string By; }
    private sealed class Moves { public int Peer; public List<BallState> Balls = new(); public int Held = -1; public int Who = -1; }
    internal sealed class Everything { public int Peer = -1; public List<BallState> Balls = new(); public List<Snowman.ManState> Men = new(); }

    private const string New = "roll.new", Ball = "roll.ball", Move = "roll.move", Ask = "roll.claim", Given = "roll.owner", Helping = "roll.help",
        Hit = "roll.hit", Chip = "roll.chip", Broken = "roll.break", Gone = "roll.gone", Hello = "roll.hello", All = "roll.all";

    internal static readonly Dictionary<int, Roll> Known = new();
    private static readonly List<Roll> Dropped = new();
    private static bool _on, _told;
    private static int _next = 1, _asked, _loads = -1;
    private static float _nextSend, _nextCare, _nextHello;

    internal static bool On => _on;
    /// <summary>What the save held lies on the map, so it may be written again.</summary>
    internal static bool Restored => _on && _loads == WhiteChristmasSnowSave.Loads;

    internal static void Begin()
    {
        _on = true;
        _told = false;
        _asked = 0;
        _nextHello = Time.time + 1.5f;
        _loads = -1;
        Bus.HandleOnHost<Start>(New, (peer, s) => { if (_on) Create(peer, s); });
        Bus.HandleOnHost<Moves>(Move, (peer, m) => { if (!_on) return; m.Peer = peer; Bus.ToEveryone(Move, m); });
        Bus.HandleOnHost<Claim>(Ask, (peer, c) => { if (_on) OnAsk(peer, c.Id); });
        Bus.HandleOnHost<Help>(Helping, (_, h) => { if (_on) Bus.ToEveryone(Helping, h); });
        Bus.HandleOnHost<Blow>(Hit, (_, b) => { if (_on) OnBlow(b); });
        Bus.HandleOnHost<int>(Hello, (peer, _) => { if (_on) { var all = Collect(); all.Peer = peer; Bus.ToPeer(peer, All, all); } });
        Bus.HandleEverywhere<BallState>(Ball, s => { if (_on) Apply(s); });
        Bus.HandleEverywhere<Moves>(Move, m => { if (_on) OnMoves(m); });
        Bus.HandleEverywhere<Claim>(Given, c => { if (_on && Known.TryGetValue(c.Id, out var r)) { r.Owner = c.Peer; r.Awake = true; } });
        Bus.HandleEverywhere<Help>(Helping, h => { if (_on) OnHelp(h); });
        Bus.HandleEverywhere<Blow>(Chip, b => { if (_on && Known.TryGetValue(b.Id, out var r)) Breaking.Chip(r, b); });
        Bus.HandleEverywhere<Blow>(Broken, b => { if (_on && Known.TryGetValue(b.Id, out var r)) { Breaking.Burst(r, new Vector3(b.Dx, b.Dy, b.Dz)); Remove(r); } });
        Bus.HandleEverywhere<int>(Gone, id => { if (_on && Known.TryGetValue(id, out var r)) { r.Id = -1; Known.Remove(id); Dropped.Add(r); r.Born = Time.time; } });
        Bus.HandleEverywhere<Everything>(All, a =>
        {
            if (!_on || _told) return;
            _told = true;
            if (Bus.IsHost) return;
            Clear();
            foreach (var s in a.Balls) Apply(s);
            foreach (var m in a.Men) { m.Quiet = true; Snowman.Apply(m); }
            Core.Log.Msg($"rolling: the host has {a.Balls.Count} balls and {a.Men.Count} snowmen");
        });
        Snowman.Begin();
        Motion.Begin();
    }

    // ---- making balls

    /// <summary>A thrown ball of the local player came down in the snow and rolls on.</summary>
    internal static void Land(Vector3 at, Vector3 velocity, float radius) => Bus.ToHost(New, new Start
    {
        X = at.x, Y = at.y, Z = at.z, Vx = velocity.x, Vy = velocity.y, Vz = velocity.z, R = radius,
    });

    private static void Create(int peer, Start s)
    {
        while (Known.Count >= Most)
        {
            var least = Known.Values.Where(r => r.Man == null && Time.time - r.Held > 1f).OrderBy(r => r.Radius).FirstOrDefault();
            if (least == null || least.Radius > s.R * 4f) { Core.Log.Msg("rolling: there are enough balls, a new one falls apart"); return; }
            Bus.ToEveryone(Gone, least.Id);
        }
        Bus.ToEveryone(Ball, new BallState { Id = _next++, Owner = peer, X = s.X, Y = s.Y, Z = s.Z, Vx = s.Vx, Vy = s.Vy, Vz = s.Vz, R = s.R });
    }

    /// <summary>Host only: lets a ball lie or fly somewhere, new or known.</summary>
    internal static int Set(int id, Vector3 at, Vector3 velocity, float radius, bool handled = false, bool rest = false, float hurt = 0f)
    {
        if (id <= 0) id = _next++;
        Bus.ToEveryone(Ball, new BallState
        {
            Id = id, Owner = Bus.LocalPeer, X = at.x, Y = at.y, Z = at.z, Vx = velocity.x, Vy = velocity.y, Vz = velocity.z, R = radius, Handled = handled, Rest = rest, Hurt = hurt,
        });
        return id;
    }

    private static void Apply(BallState s)
    {
        if (!Known.TryGetValue(s.Id, out var r)) Known[s.Id] = r = Make(s.Id);
        r.Owner = s.Owner;
        r.At = r.Target = r.Stamped = new Vector3(s.X, s.Y, s.Z);
        r.Velocity = new Vector3(s.Vx, s.Vy, s.Vz);
        r.Hurt = s.Hurt;
        r.Handled = s.Handled;
        r.Man = null;
        r.TargetRadius = s.R;
        Resize(r, s.R);
        r.Awake = !s.Rest;
        r.Rested = 0f;
        r.Born = Time.time;
        r.Body.position = r.At;
    }

    private static Roll Make(int id)
    {
        var go = new GameObject("WhiteChristmas rolled ball") { layer = LayerMask.NameToLayer("Default") };
        // Things that hit it look for its Rigidbody when they wake up, so that comes first.
        var solid = go.AddComponent<Rigidbody>();
        solid.isKinematic = true;
        solid.useGravity = false;
        var r = new Roll { Id = id, Body = go.transform, Shape = go.AddComponent<SphereCollider>() };
        r.Press = new GameObject("WhiteChristmas press").transform;
        r.Press.SetParent(r.Body, false);
        r.Look = Looks.Add("ball", Looks.Snow, r.Press);
        r.Look.rotation = Random.rotation;
        r.Mesh = r.Look.GetComponent<MeshFilter>();
        // The game's own component for things that can be hit: fists, blades, bullets and explosions all find it.
        go.AddComponent<PhysicsDamageable>().add_OnImpacted(new Action<Impact>(impact => OnImpact(r, impact)));
        return r;
    }

    internal static void Resize(Roll r, float radius)
    {
        r.Radius = radius;
        r.Shape.radius = radius * 0.97f;
        r.Look.localScale = Vector3.one * radius;
    }

    /// <summary>The ball that a collider belongs to.</summary>
    internal static Roll? Of(Collider c)
    {
        int id = c.GetInstanceID();
        foreach (var r in Known.Values) if (r.Shape != null && r.Shape.GetInstanceID() == id) return r;
        return null;
    }

    // ---- who moves it

    /// <summary>The local player touches a ball. True when this machine may move it.</summary>
    internal static bool Take(Roll r, Vector3 push)
    {
        if (r.Mine) return true;
        if (Time.time < r.Helped + 0.2f) return false;
        r.Helped = Time.time;
        if (Time.time - r.Held < 0.8f) Bus.ToHost(Helping, new Help { Id = r.Id, X = push.x, Z = push.z });
        else Bus.ToHost(Ask, new Claim { Id = r.Id });
        return r.Mine;
    }

    /// <summary>Snow or another ball bumps into it.</summary>
    internal static void Nudge(Roll r, Vector3 push)
    {
        if (r.Man != null) { Snowman.Wobble(r.Man, 0.5f); return; }
        if (!r.Mine) { Bus.ToHost(Helping, new Help { Id = r.Id, X = push.x, Z = push.z }); return; }
        r.Velocity += push;
        r.Awake = true;
        r.Rested = 0f;
    }

    private static void OnAsk(int peer, int id)
    {
        if (!Known.TryGetValue(id, out var r) || r.Man != null || (r.Owner != peer && Time.time - r.Held < 0.8f)) return;
        Bus.ToEveryone(Given, new Claim { Id = id, Peer = peer });
    }

    private static void OnHelp(Help h)
    {
        if (!Known.TryGetValue(h.Id, out var r) || r.Man != null || !r.Mine) return;
        r.Helped = Time.time;
        r.Velocity += new Vector3(h.X, 0f, h.Z);
        r.Awake = true;
        r.Rested = 0f;
    }

    private static void OnMoves(Moves m)
    {
        if (m.Peer == Bus.LocalPeer) return;
        foreach (var s in m.Balls)
        {
            if (!Known.TryGetValue(s.Id, out var r) || r.Owner != m.Peer || r.Man != null) continue;
            r.Target = new Vector3(s.X, s.Y, s.Z);
            r.Velocity = new Vector3(s.Vx, s.Vy, s.Vz);
            r.TargetRadius = s.R;
            r.Handled |= s.Handled;
            r.Awake = true;
            r.Rested = s.Rest ? 1f : 0f;
            if (s.Id == m.Held) { r.Held = Time.time; r.HeldBy = m.Who; }
        }
    }

    private static void Send()
    {
        if (Time.time < _nextSend) return;
        _nextSend = Time.time + SendEvery;
        Moves? m = null;
        foreach (var r in Known.Values)
        {
            if (!r.Mine || !r.Awake || r.Man != null) continue;
            m ??= new Moves { Held = Push.Ball?.Id ?? -1, Who = Player.Local.ObjectId };
            m.Balls.Add(State(r));
        }
        // Alone there is nobody to tell.
        if (m != null && (Player.PlayerList.Count > 1 || !Bus.IsHost)) Bus.ToHost(Move, m);
    }

    /// <summary>The owner tells once more where a ball came to rest.</summary>
    internal static void Rest(Roll r)
    {
        r.Awake = false;
        r.Velocity = Vector3.zero;
        if (Player.PlayerList.Count > 1 || !Bus.IsHost) Bus.ToHost(Move, new Moves { Balls = { State(r) } });
    }

    private static BallState State(Roll r) => new()
    {
        Id = r.Id, Owner = r.Owner, X = r.At.x, Y = r.At.y, Z = r.At.z, Vx = r.Velocity.x, Vy = r.Velocity.y, Vz = r.Velocity.z, R = r.Radius, Hurt = r.Hurt, Handled = r.Handled, Rest = !r.Awake,
    };

    // ---- breaking

    private static void OnImpact(Roll r, Impact impact)
    {
        if (r.Id < 0) return;
        try
        {
            float damage = impact.ImpactDamage * (impact.ImpactType == EImpactType.Explosion ? 6f : impact.ImpactType == EImpactType.Bullet ? 1.2f : 1f);
            Damage(r, damage, impact.HitPoint, impact.ImpactForceDirection, impact.ImpactType.ToString());
        }
        catch (Exception e) { Core.Log.Error("rolling: a hit on a ball failed: " + e); }
    }

    internal static void Damage(Roll r, float damage, Vector3 at, Vector3 way, string by) => Bus.ToHost(Hit, new Blow
    {
        Id = r.Id, By = by, Damage = damage, X = at.x, Y = at.y, Z = at.z, Dx = way.x, Dy = way.y, Dz = way.z,
    });

    /// <summary>What a ball takes before it breaks; a punch does 20 to 60.</summary>
    internal static float Strength(float radius) => radius < Hands ? 1f : 150f * Mathf.Pow(radius, 1.4f);

    private static void OnBlow(Blow b)
    {
        if (!Known.TryGetValue(b.Id, out var r)) return;
        r.Hurt += b.Damage;
        float share = b.Damage / Strength(r.Radius);
        if (r.Hurt < Strength(r.Radius))
        {
            b.R = r.Man != null ? r.Radius : r.Radius * (1f - 0.05f * Mathf.Min(1f, share * 2f));
            Bus.ToEveryone(Chip, b);
            return;
        }
        Core.Log.Msg($"rolling: ball {r.Id} of radius {r.Radius:0.00} at {r.At} breaks, last blow: {b.By} with {b.Damage:0}");
        Snowman.BeforeBreak(r, new Vector3(b.Dx, b.Dy, b.Dz));
        Bus.ToEveryone(Broken, b);
    }

    internal static void Remove(Roll r)
    {
        Known.Remove(r.Id);
        r.Id = -1;
        Push.Forget(r);
        if (r.Body != null) Object.Destroy(r.Body.gameObject);
    }

    // ---- every frame

    internal static void Tick()
    {
        if (Bus.IsHost) Restore();
        else if (!_told && _asked < 6 && Time.time >= _nextHello) { _nextHello = Time.time + 3f; _asked++; Bus.ToHost(Hello, 1); }
        Looks.Tick();
        Push.Tick();
        Motion.Tick();
        Snowman.Tick();
        Send();
        Melt();
        if (Time.time < _nextCare) return;
        _nextCare = Time.time + 0.5f;
        foreach (var r in Known.Values) Detail(r);
        if (Bus.IsHost) Care();
    }

    internal static void LateTick() => Push.LateTick();

    // The finest mesh is for balls that fill a good part of the view.
    private static void Detail(Roll r)
    {
        float far = (r.At - PlayerSingleton<PlayerCamera>.Instance.transform.position).magnitude / Mathf.Max(0.05f, r.Radius);
        int level = far < 14f ? 2 : far < 55f ? 1 : 0;
        if (r.Radius >= 1f) level += 3;
        if (level != r.Level)
        {
            r.Level = level;
            r.Look.GetComponent<MeshRenderer>().sharedMaterial = level > 2 ? Looks.Vast : Looks.Snow;
            level %= 3;
            r.Mesh.sharedMesh = Looks.Shape(level == 2 ? "ball near" : level == 1 ? "ball" : "ball far");
        }
        // People walk around a ball that lies in their way.
        bool block = !r.Awake && r.Radius >= 0.35f;
        if (block && r.Block == null)
        {
            r.Block = r.Body.gameObject.AddComponent<NavMeshObstacle>();
            r.Block.shape = NavMeshObstacleShape.Capsule;
            r.Block.carving = false;
        }
        if (r.Block == null) return;
        if (r.Block.enabled != block) r.Block.enabled = block;
        if (block) { r.Block.radius = r.Radius; r.Block.height = r.Radius * 2f; }
    }

    private static void Care()
    {
        foreach (var r in Known.Values.ToList())
        {
            if (r.Man != null) continue;
            if (r.Owner != Bus.LocalPeer && Balls.PlayerOf(r.Owner) == null) Bus.ToEveryone(Given, new Claim { Id = r.Id, Peer = Bus.LocalPeer });
            if (r.At.y < -60f || (r.Radius < MeltBelow && !r.Awake && Time.time - r.Born > MeltSeconds)) Bus.ToEveryone(Gone, r.Id);
        }
    }

    // Balls that melt sink into the snow.
    private static void Melt()
    {
        for (int i = Dropped.Count - 1; i >= 0; i--)
        {
            var r = Dropped[i];
            float t = (Time.time - r.Born) / 2.5f;
            if (r.Body != null && t < 1f) { r.Look.localScale = Vector3.one * r.Radius * (1f - t); r.Body.position = r.At + Vector3.down * r.Radius * t; continue; }
            if (r.Body != null) Object.Destroy(r.Body.gameObject);
            Dropped.RemoveAt(i);
        }
    }

    // ---- saving

    private static Everything Collect()
    {
        var all = new Everything();
        foreach (var r in Known.Values) all.Balls.Add(State(r));
        foreach (var m in Snowman.Men.Values) all.Men.Add(Snowman.State(m));
        return all;
    }

    /// <summary>What belongs into the save: snowmen, and balls that somebody took some trouble with.</summary>
    internal static Everything ForSave()
    {
        var all = Collect();
        var stacked = all.Men.SelectMany(m => m.Balls).ToHashSet();
        all.Balls.RemoveAll(b => b.R < SavedFrom && !stacked.Contains(b.Id));
        return all;
    }

    // The save may be read before or after the parts of the mod start.
    private static void Restore()
    {
        if (_loads == WhiteChristmasSnowSave.Loads) return;
        _loads = WhiteChristmasSnowSave.Loads;
        var saved = WhiteChristmasSnowSave.Data;
        Clear();
        _next = 1;
        foreach (var b in saved.Balls)
        {
            _next = Math.Max(_next, b.Id + 1);
            Set(b.Id, new Vector3(b.X, b.Y, b.Z), Vector3.zero, b.R, b.Handled, true, b.Hurt);
        }
        foreach (var m in saved.Men) { m.Quiet = true; Snowman.Announce(m); }
        if (saved.Balls.Count > 0) Core.Log.Msg($"rolling: {saved.Balls.Count} balls and {saved.Men.Count} snowmen from the save");
    }

    private static void Clear()
    {
        Snowman.Clear();
        foreach (var r in Known.Values.Concat(Dropped)) if (r.Body != null) Object.Destroy(r.Body.gameObject);
        Known.Clear();
        Dropped.Clear();
    }

    internal static string Describe() => $"{Known.Count} balls ({Known.Values.Count(r => r.Awake)} moving), {Snowman.Men.Count} snowmen ({Snowman.Men.Values.Count(m => m.Done)} done)"
        + string.Concat(Known.Values.OrderByDescending(r => r.Radius).Take(8).Select(r => FormattableString.Invariant(
            $"\n#{r.Id} r {r.Radius:0.000} at {r.At.x:0.00} {r.At.y:0.00} {r.At.z:0.00} v {r.Velocity.magnitude:0.00} owner {r.Owner}{(r.Awake ? " moving" : "")}{(r.OnSnow ? " snow" : "")}{(r.Man != null ? " in snowman " + r.Man.Id : "")}{Push.HandsOn(r)} hurt {r.Hurt:0}/{Strength(r.Radius):0}")));

    internal static void End()
    {
        if (_on && Bus.IsHost && _loads >= 0) WhiteChristmasSnowSave.Take();
        _on = false;
        Push.End();
        Motion.End();
        Clear();
    }
}
