using Il2CppScheduleOne.NPCs;
using WhiteChristmas.Net;
using WhiteChristmas.Snow;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// Snowballs in the air. Every machine flies its own copy. The thrower's machine decides whether an NPC was hit, and
/// each player's machine whether that player was, so a hit is what the person involved saw.
/// </summary>
internal static class Balls
{
    internal const float Gravity = 9.2f, Radius = 0.06f;
    private const string Throw = "ball.throw", Fly = "ball.fly", HitNpc = "ball.hit", HitPlayer = "ball.hitplayer", PlayerStruck = "ball.player";

    /// <summary>A throw as it travels between machines; Npc is the thrower's network id, or -1 for a player.</summary>
    internal sealed class Flight
    {
        public int Peer = -1, Npc = -1;
        public float X, Y, Z, Vx, Vy, Vz, Size = 1f;
        public bool Yellow, Coal;
    }

    internal sealed class NpcHit
    {
        public int Npc;
        public int Peer = -1;
        public float Dx, Dy, Dz, Size = 1f;
        public bool Head, Yellow;
    }

    internal sealed class PlayerHit
    {
        public int Victim, Peer = -1, Npc = -1;
        public float Dx, Dy, Dz;
        public bool Head, Coal;
    }

    private sealed class Ball
    {
        internal Transform Body = null!;
        internal Vector3 At, Velocity;
        internal float Size, Age;
        internal int Peer, Npc;
        internal bool Mine, Yellow, Coal;
    }

    private static readonly List<Ball> Flying = new();
    private static int _mask;

    /// <summary>A player was hit, on every machine.</summary>
    internal static event Action<PlayerHit>? Struck;

    internal static void Begin()
    {
        // Everything solid; players are tested apart, so nobody hits the own body.
        _mask = ~LayerMask.GetMask("TransparentFX", "Ignore Raycast", "Water", "UI", "Player", "Viewmodel", "Temporary", "NPCTrigger", "Overlay",
            "Invisible", "PlayerBlocker", "VehicleBlocker", "LightSource", "Task", "Sky", "Grass");
        Bus.HandleOnHost<Flight>(Throw, (peer, f) => { f.Peer = peer; f.Npc = -1; Bus.ToEveryone(Fly, f); });
        Bus.HandleEverywhere<Flight>(Fly, f =>
        {
            // The thrower already sees the own ball.
            if (f.Npc < 0 && f.Peer == Bus.LocalPeer) return;
            Launch(f, false);
        });
        Bus.HandleOnHost<NpcHit>(HitNpc, (peer, h) => { h.Peer = peer; Reactions.OnHit(h); });
        Bus.HandleOnHost<PlayerHit>(HitPlayer, (peer, h) => { h.Victim = peer; Bus.ToEveryone(PlayerStruck, h); });
        Bus.HandleEverywhere<PlayerHit>(PlayerStruck, h => Struck?.Invoke(h));
    }

    /// <summary>The local player throws.</summary>
    internal static void ThrowMine(Vector3 from, Vector3 velocity, float size, bool yellow = false)
    {
        var f = new Flight { Peer = Bus.LocalPeer, X = from.x, Y = from.y, Z = from.z, Vx = velocity.x, Vy = velocity.y, Vz = velocity.z, Size = size, Yellow = yellow };
        Launch(f, true);
        Bus.ToHost(Throw, f);
    }

    /// <summary>Host only: an NPC throws.</summary>
    internal static void ThrowFrom(NPC npc, Vector3 from, Vector3 velocity, float size) => Bus.ToEveryone(Fly, new Flight
    {
        Npc = npc.ObjectId, X = from.x, Y = from.y, Z = from.z, Vx = velocity.x, Vy = velocity.y, Vz = velocity.z, Size = size,
    });

    /// <summary>Host only: Santa throws coal.</summary>
    internal static void Coal(Vector3 from, Vector3 velocity) => Bus.ToEveryone(Fly, new Flight
    {
        X = from.x, Y = from.y, Z = from.z, Vx = velocity.x, Vy = velocity.y, Vz = velocity.z, Size = 1.6f, Coal = true,
    });

    private static void Launch(Flight f, bool mine)
    {
        var body = Effects.Lump("snowball", 0).transform;
        var at = new Vector3(f.X, f.Y, f.Z);
        body.position = at;
        body.localScale = Vector3.one * Radius * f.Size;
        if (f.Yellow) body.GetComponent<MeshRenderer>().sharedMaterial = YellowSnow.Material;
        if (f.Coal) body.GetComponent<MeshRenderer>().sharedMaterial = Effects.Coal;
        var trail = Object.Instantiate(Bundle.Prefab(f.Coal ? "CoalTrail" : "BallTrail"), body);
        trail.transform.localPosition = Vector3.zero;
        trail.transform.localScale = Vector3.one / (Radius * f.Size);
        Flying.Add(new Ball { Body = body, At = at, Velocity = new Vector3(f.Vx, f.Vy, f.Vz), Size = f.Size, Peer = f.Peer, Npc = f.Npc, Mine = mine, Yellow = f.Yellow, Coal = f.Coal });
        Sounds.PlayAny("whoosh", 2, mine ? null : at, 0.55f, Mathf.Lerp(1.15f, 0.8f, (f.Size - 1f) / 0.8f));
    }

    internal static void Tick()
    {
        for (int i = Flying.Count - 1; i >= 0; i--)
        {
            var b = Flying[i];
            b.Age += Time.deltaTime;
            if (b.Body != null && b.Age < 8f && !Step(b)) continue;
            Flying.RemoveAt(i);
            if (b.Body == null) continue;
            // The trail outlives the ball for a moment.
            foreach (var ps in b.Body.GetComponentsInChildren<ParticleSystem>())
            {
                ps.transform.SetParent(null, true);
                ps.Stop();
                Object.Destroy(ps.gameObject, 1f);
            }
            Object.Destroy(b.Body.gameObject);
        }
    }

    // Moves a ball by one frame. True when it is gone.
    private static bool Step(Ball b)
    {
        Vector3 from = b.At;
        b.Velocity += Vector3.down * Gravity * Time.deltaTime;
        Vector3 way = b.Velocity * Time.deltaTime;
        float length = way.magnitude;
        if (length < 0.0001f) return false;
        Vector3 dir = way / length;
        float r = Radius * b.Size;

        bool solid = Physics.SphereCast(from, r * 0.8f, dir, out RaycastHit hit, length, _mask, QueryTriggerInteraction.Ignore);
        NPC? npc = solid ? hit.collider.GetComponentInParent<NPC>() : null;
        // The thrower stands in the way of the own arm.
        if (npc != null && npc.ObjectId == b.Npc && b.Age < 0.5f) { solid = false; npc = null; }

        var player = PlayerOnTheWay(b, from, from + way, r, out Vector3 where, out bool head);
        if (player != null && (!solid || (where - from).magnitude <= hit.distance))
        {
            if (b.Coal) Dust(where, -dir); else Burst(where, -dir, b.Size, null, b.Yellow);
            if (player == Player.Local)
                Bus.ToHost(HitPlayer, new PlayerHit { Peer = b.Peer, Npc = b.Npc, Dx = dir.x, Dy = dir.y, Dz = dir.z, Head = head, Coal = b.Coal });
            return true;
        }
        // Santa and his team are no colliders, so nothing else in the game runs into them.
        if (b.Npc < 0 && !b.Coal && Santa.SantaNight.Meets(from, from + way, r, b.Size, b.Mine, out Vector3 up))
        {
            Burst(up, -dir, b.Size, null, b.Yellow);
            return true;
        }
        if (solid)
        {
            Vector3 point = hit.distance > 0 ? hit.point : from;
            Vector3 normal = hit.distance > 0 ? hit.normal : -dir;
            if (b.Coal) { Dust(point, normal); return true; }
            if (npc != null)
            {
                bool face = IsHead(npc, point);
                Burst(point, normal, b.Size, null, b.Yellow);
                Splats.OnNpc(npc, point, dir, face, b.Size, b.Yellow);
                if (b.Mine)
                {
                    Feedback.Hit(face);
                    Bus.ToHost(HitNpc, new NpcHit { Npc = npc.ObjectId, Dx = dir.x, Dy = dir.y, Dz = dir.z, Head = face, Size = b.Size, Yellow = b.Yellow });
                }
                return true;
            }
            var rolled = Rolling.Rolls.On ? Rolling.Rolls.Of(hit.collider) : null;
            if (rolled != null)
            {
                // Snow on snow: it sticks for a moment and gives the ball a push.
                Burst(point, normal, b.Size, null, b.Yellow);
                Rolling.Motion.Squeeze(rolled, 0.06f);
                if (b.Mine) Rolling.Rolls.Nudge(rolled, new Vector3(dir.x, 0f, dir.z) * Mathf.Clamp(0.05f * b.Size / (rolled.Radius * rolled.Radius), 0f, 3f));
                return true;
            }
            if (Stays(b, point, normal))
            {
                Lands(b, point, dir);
                return true;
            }
            Burst(point, normal, b.Size, hit.collider, b.Yellow);
            return true;
        }
        b.At = from + way;
        b.Body.position = b.At;
        b.Body.Rotate(new Vector3(620f, 210f, 90f) * Time.deltaTime, Space.Self);
        return false;
    }

    // A white ball that a player threw stays whole where it lands in open snow.
    private static bool Stays(Ball b, Vector3 at, Vector3 normal) =>
        Rolling.Rolls.On && b.Npc < 0 && !b.Yellow && !b.Coal && normal.y > 0.6f && SnowField.Amount >= 0.3f && Tracks.UnderOpenSky(at);

    private static void Lands(Ball b, Vector3 at, Vector3 dir)
    {
        float r = Radius * b.Size;
        Tracks.Dent(at, 0.12f * b.Size, 0.6f, 0.9f);
        Effects.Burst("Scoop", at + Vector3.up * 0.05f, Vector3.up + dir * 0.5f, 0.6f);
        Crumbs.Scatter(at, Vector3.up, 0.5f, false, 0.6f);
        Sounds.PlayAny("splat", 3, at, 0.5f, 1.3f, 30f);
        if (!b.Mine) return;
        var roll = Vector3.ClampMagnitude(new Vector3(b.Velocity.x, 0f, b.Velocity.z) * 0.35f, 5.5f);
        Rolling.Rolls.Land(at + Vector3.up * r * 1.2f, roll + Vector3.up * Mathf.Clamp(-b.Velocity.y * 0.16f, 0.4f, 1.6f), r);
    }

    internal static bool IsHead(NPC npc, Vector3 point)
    {
        var bone = npc.Avatar?.Effects?.HeadBone;
        return bone != null && point.y > bone.position.y - 0.06f;
    }

    private static Player? PlayerOnTheWay(Ball b, Vector3 from, Vector3 to, float r, out Vector3 where, out bool head)
    {
        where = default; head = false;
        var players = Player.PlayerList;
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || p.CurrentVehicle != null || p.Avatar == null) continue;
            if (b.Npc < 0 && p.Connection != null && p.Connection.ClientId == b.Peer) continue;
            Vector3 feet = p == Player.Local ? p.PlayerBasePosition : p.Avatar.transform.position;
            float height = p.Crouched ? 1.2f : 1.85f;
            // Sample the short way of one frame against an upright capsule.
            for (int k = 0; k <= 4; k++)
            {
                Vector3 q = Vector3.Lerp(from, to, k / 4f);
                float up = Mathf.Clamp(q.y, feet.y + 0.3f, feet.y + height - 0.25f);
                if ((q - new Vector3(feet.x, up, feet.z)).sqrMagnitude > (0.3f + r) * (0.3f + r)) continue;
                where = q;
                head = q.y > feet.y + height - 0.4f;
                return p;
            }
        }
        return null;
    }

    private static void Dust(Vector3 at, Vector3 normal)
    {
        Effects.Burst("CoalBurst", at, normal, 1.2f);
        Sounds.PlayAny("splat", 3, at, 0.9f, 0.7f, 35f);
    }

    // Snow flies off, the sound, a dent on the ground or a splat on a wall.
    private static void Burst(Vector3 at, Vector3 normal, float size, Collider? on, bool yellow = false)
    {
        Effects.Burst(yellow ? "BallBurstYellow" : "BallBurst", at, normal, Mathf.Lerp(0.85f, 1.5f, (size - 1f) / 0.8f));
        Crumbs.Scatter(at, normal, size, yellow);
        Sounds.PlayAny("splat", 3, at, 0.95f, Mathf.Lerp(1.08f, 0.8f, (size - 1f) / 0.8f), 35f);
        if (on == null) return;
        bool ground = normal.y > 0.6f && Tracks.UnderOpenSky(at);
        if (ground) Tracks.Dent(at, 0.16f * size, 0.75f, 0.9f);
        // A yellow ball leaves its colour on the ground too, where a white one only leaves a dent.
        if (!ground || yellow) Splats.OnSurface(on.transform, at, normal, size, yellow);
    }

#if DEBUG
    /// <summary>Console: a ball bursts on the closest wall around the player, one in the sun if there is any.</summary>
    internal static string BurstOnWall(bool yellow)
    {
        Vector3 eye = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        RaycastHit best = default;
        bool any = false;
        float nearest = float.MaxValue;
        var sun = RenderSettings.sun;
        for (int i = 0; i < 36; i++)
        {
            Vector3 way = Quaternion.Euler(0, i * 10f, 0) * Vector3.forward;
            if (!Physics.Raycast(eye, way, out RaycastHit hit, 25f, _mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > 0.3f || hit.collider.bounds.size.y < 2f) continue;
            float far = hit.distance + (sun != null && Vector3.Dot(hit.normal, -sun.transform.forward) < 0.25f ? 100f : 0f);
            if (far >= nearest) continue;
            nearest = far;
            best = hit;
            any = true;
        }
        if (!any) return "no wall within 25 m";
        Burst(best.point, best.normal, 1f, best.collider, yellow);
        return FormattableString.Invariant($"burst on {best.collider.name} at {best.point.x:0.00} {best.point.y:0.00} {best.point.z:0.00} facing {best.normal.x:0.00} {best.normal.y:0.00} {best.normal.z:0.00}");
    }

    /// <summary>Console: a ball bursts in the air, as if against a wall that faces the player.</summary>
    internal static void BurstAhead(float metres, bool yellow)
    {
        var view = PlayerSingleton<PlayerCamera>.Instance.transform;
        Burst(view.position + view.forward * metres, -view.forward, 1f, null, yellow);
    }
#endif

    internal static NPC? Find(int objectId)
    {
        var all = NPCManager.NPCRegistry;
        for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].ObjectId == objectId) return all[i];
        return null;
    }

    internal static Player? PlayerOf(int peer)
    {
        var all = Player.PlayerList;
        for (int i = 0; i < all.Count; i++) if (all[i] != null && all[i].Connection != null && all[i].Connection.ClientId == peer) return all[i];
        return peer == Bus.LocalPeer ? Player.Local : null;
    }

    internal static void End()
    {
        foreach (var b in Flying) if (b.Body != null) Object.Destroy(b.Body.gameObject);
        Flying.Clear();
    }
}
