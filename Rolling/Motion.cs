using DooDesch.Compat;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Vehicles;
using WhiteChristmas.Festive;
using WhiteChristmas.Net;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Rolling;

/// <summary>
/// How balls roll: they are moved here and not by the physics engine, which would shove them through walls once they
/// weigh tons. A ball grows on snow that nobody rolled up lately.
/// </summary>
internal static class Motion
{
    private const float Cell = 0.5f, GrowsBack = 540f, Gravity = 9.81f, HearRange = 45f, SprayRange = 45f;

    private sealed class Bowled { public int Npc; public float X, Y, Z, Dx, Dz, Force; }
    private const string Bowl = "roll.bowl";

    private sealed class Voice
    {
        internal AudioSource Small = null!, Large = null!;
        internal Roll? Ball;
    }

    // When a cell of the ground was last rolled bare, and by which ball.
    private static readonly Dictionary<long, (float Since, int By)> Bare = new();
    private static readonly Dictionary<int, float> Met = new();
    private static readonly List<Voice> Voices = new();
    private static readonly PuffPool Puffs = new("StepPuff", 14, 1.5f);
    private static readonly List<(LandVehicle Car, Vector3 At)> Cars = new();

    private static Il2CppReferenceArray<Collider>? _near;
    private static SphereCollider? _probe;
    private static GameObject? _spray;
    private static ParticleSystem[] _sprays = Array.Empty<ParticleSystem>();
    private static int _walls, _ground, _people, _terrain;
    private static float _nextSpray, _nextCars, _nextPeople, _nextVoices, _nextForget;

    internal static void Begin()
    {
        string[] never = { "TransparentFX", "Ignore Raycast", "Water", "UI", "Player", "Viewmodel", "Temporary", "NPCTrigger", "Overlay", "Invisible", "PlayerBlocker",
            "VehicleBlocker", "LightSource", "Task", "Sky", "Grass", "NPC", "Trash" };
        _walls = ~LayerMask.GetMask(never);
        _ground = _walls & ~LayerMask.GetMask("Vehicle");
        _people = LayerMask.GetMask("NPC");
        _terrain = LayerMask.NameToLayer("Terrain");
        _near = new Il2CppReferenceArray<Collider>(48);
        // Measures how deep a ball stands in something, far away from everything itself.
        var go = new GameObject("WhiteChristmas probe") { layer = LayerMask.NameToLayer("Ignore Raycast") };
        go.transform.position = new Vector3(0f, -900f, 0f);
        _probe = go.AddComponent<SphereCollider>();
        _probe.isTrigger = true;
        Bus.HandleOnHost<Bowled>(Bowl, (_, b) =>
        {
            var npc = Balls.Find(b.Npc);
            if (npc == null || npc.Movement == null || npc.Avatar == null || npc.Avatar.Ragdolled || npc.IsInVehicle) return;
            npc.Movement.ActivateRagdoll_Server(new Vector3(b.X, b.Y, b.Z), new Vector3(b.Dx, 0.35f, b.Dz).normalized, b.Force);
            Core.Log.Msg("rolling: ball bowls " + GameCompat.NpcFullName(npc) + " over");
        });
    }

    internal static void Tick()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        foreach (var r in Rolls.Known.Values)
        {
            Swing(r);
            if (r.Man != null || !r.Awake) continue;
            Vector3 before = r.At;
            if (r.Mine) Step(r, dt); else Chase(r, dt);
            Show(r, r.At - before, dt);
        }
        Sound();
        if (Bus.IsHost) MeetCars(dt);
        if (Time.time < _nextForget) return;
        _nextForget = Time.time + 30f;
        foreach (long k in Bare.Where(p => Time.time - p.Value.Since > GrowsBack).Select(p => p.Key).ToList()) Bare.Remove(k);
    }

    // ---- moving

    private static void Step(Roll r, float dt)
    {
        float path = (r.Velocity * dt).magnitude, most = Mathf.Max(0.03f, r.Radius * 0.45f);
        int steps = Mathf.Clamp(Mathf.CeilToInt(path / most), 1, 10);
        for (int i = 0; i < steps; i++) Substep(r, dt / steps);

        bool held = Push.Ball == r;
        float speed = new Vector2(r.Velocity.x, r.Velocity.z).magnitude;
        if (speed > 0.7f && r.Radius > 0.18f) MeetPeople(r, speed);
        if (r.Grounded && !held && speed < 0.06f)
        {
            r.Rested += dt;
            if (r.Rested > 0.4f) Rolls.Rest(r);
        }
        else r.Rested = 0f;
    }

    private static void Substep(Roll r, float dt)
    {
        float radius = r.Radius;
        r.Velocity += Vector3.down * Gravity * dt;
        Vector3 from = r.At;
        r.At += r.Velocity * dt;
        Walls(r);

        // The ground is felt with a smaller ball that starts inside of this one, so it never meets the own collider.
        float feel = radius * 0.5f, up = radius * 0.45f;
        r.Grounded = false;
        if (Physics.SphereCast(r.At + Vector3.up * up, feel, Vector3.down, out var hit, up + radius * 1.6f + 0.1f, _ground, QueryTriggerInteraction.Ignore))
        {
            float rest = r.At.y + up - hit.distance + radius - feel + Lift(r);
            if (r.At.y <= rest + 0.015f + (r.Velocity.y > 0.6f ? -1f : 0.03f))
            {
                r.Grounded = true;
                r.Lay = hit.normal;
                if (r.Velocity.y < -2.2f) Bump(r, -r.Velocity.y);
                // A kerb lifts a ball over a moment, not in one frame.
                r.At.y = rest - r.At.y > 0.02f ? Mathf.MoveTowards(r.At.y, rest, (1.5f + radius * 3f) * dt) : rest;
                r.Velocity.y = r.Velocity.y < -3.5f && radius < 0.5f ? -r.Velocity.y * 0.22f : 0f;
            }
        }
        if (!r.Grounded) return;

        var flat = new Vector3(r.Velocity.x, 0f, r.Velocity.z);
        float speed = flat.magnitude;
        if (Push.Ball != r)
        {
            // Snow brakes a small ball soon; a large one keeps going, and downhill it gets faster.
            var slope = new Vector3(r.Lay.x, 0f, r.Lay.z) * Gravity * 0.62f;
            float brake = Mathf.Lerp(4.4f, 0.75f, Mathf.InverseLerp(0.06f, 0.6f, radius));
            if (speed > 0.05f || slope.magnitude > brake) flat += slope * dt;
            flat = Vector3.MoveTowards(flat, Vector3.zero, brake * dt);
            flat = Vector3.ClampMagnitude(flat, 13f);
            r.Velocity = new Vector3(flat.x, r.Velocity.y, flat.z);
        }
        Grow(r, new Vector2(r.At.x - from.x, r.At.z - from.z).magnitude);
    }

    // A small ball rides on the snow, a large one presses through to the ground and a little into it.
    private static float Lift(Roll r) => (r.OnSnow ? 0.055f * Mathf.Clamp01(1f - r.Radius / 0.45f) : 0f) - Mathf.Min(0.1f, r.Radius * 0.05f);

    private static void Grow(Roll r, float metres)
    {
        if (metres < 0.0005f) return;
        r.SinceSky += metres;
        if (r.SinceSky > 0.35f)
        {
            r.SinceSky = 0f;
            r.OnSnow = SnowField.Amount >= 0.3f && Open(r);
        }
        if (!r.OnSnow) return;
        float fresh = Scrape(r);
        if (fresh <= 0f) return;
        float was = r.Radius;
        Rolls.Resize(r, was + metres * fresh * GrowthPerMetre(was));
        r.At.y += r.Radius - was;
        if (Push.Ball == r) Push.Grew(was, r.Radius);
    }

    internal static float GrowthPerMetre(float radius) => 0.035f * Mathf.Lerp(0.5f, 1f, radius / 0.3f) / (1f + 1.2f * radius);

    // From the top of the ball, as it would find itself above its middle.
    private static bool Open(Roll r) => !Physics.Raycast(r.At + Vector3.up * (r.Radius + 0.1f), Vector3.up, 60f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore);

    /// <summary>Half of the width in which a ball presses the snow down.</summary>
    internal static float Width(float radius)
    {
        float deep = Mathf.Min(0.13f, radius);
        return Mathf.Sqrt(radius * radius - (radius - deep) * (radius - deep)) * 1.12f;
    }

    // Takes the snow under the ball: the share of it that nobody had rolled up yet.
    private static float Scrape(Roll r)
    {
        var way = new Vector3(r.Velocity.x, 0f, r.Velocity.z);
        if (way.sqrMagnitude < 0.0001f) return 0f;
        way.Normalize();
        float half = Width(r.Radius), now = Time.time;
        int across = Mathf.Max(1, Mathf.CeilToInt(half * 2f / Cell)), fresh = 0;
        for (int i = 0; i < across; i++)
        {
            float side = across == 1 ? 0f : Mathf.Lerp(-half, half, i / (across - 1f));
            long key = ((long)Mathf.FloorToInt((r.At.x + way.z * side) / Cell) << 32) ^ (uint)Mathf.FloorToInt((r.At.z - way.x * side) / Cell);
            if (Bare.TryGetValue(key, out var was) && now - was.Since < GrowsBack)
            {
                // The ball is still on its way over this cell.
                if (was.By == r.Id && now - was.Since < 1.6f) fresh++;
                continue;
            }
            Bare[key] = (now, r.Id);
            fresh++;
        }
        return fresh / (float)across;
    }

    // Houses, fences and parked cars. What is lower than half of the ball it rolls over, and a large one runs down poles.
    private static void Walls(Roll r)
    {
        float radius = r.Radius, body = radius * 0.9f;
        Vector3 middle = r.At + Vector3.up * radius * 0.5f;
        int count = Physics.OverlapSphereNonAlloc(middle, body, _near!, _walls, QueryTriggerInteraction.Ignore);
        if (count <= 1) return;
        _probe!.radius = body;
        for (int i = 0; i < count; i++)
        {
            var c = _near![i];
            if (c == null || c == r.Shape || c.gameObject.layer == _terrain) continue;
            var t = c.transform;
            if (!Physics.ComputePenetration(_probe, middle, Quaternion.identity, c, t.position, t.rotation, out Vector3 out3, out float deep)) continue;
            // A floor under it is no wall.
            if (out3.y > 0.75f) continue;
            if (radius > 0.9f)
            {
                var size = c.bounds.size;
                if (Mathf.Max(size.x, size.z) < radius * 0.5f) continue;
            }
            var way = new Vector3(out3.x, 0f, out3.z);
            float flat = way.magnitude;
            if (flat < 0.05f) continue;
            way /= flat;
            var other = Rolls.Of(c);
            float into = -Vector3.Dot(r.Velocity, way);
            if (other != null && into > 0.4f)
            {
                float share = Mathf.Clamp(radius * radius * radius / Mathf.Max(0.0001f, other.Radius * other.Radius * other.Radius), 0f, 1.2f);
                if (share > 0.05f && Time.time > other.SquashAt + 0.25f) { Squeeze(other, 0.12f); Rolls.Nudge(other, -way * into * Mathf.Min(1f, share)); }
            }
            r.At += way * Mathf.Min(deep * flat, radius * 0.5f);
            middle = r.At + Vector3.up * radius * 0.5f;
            if (into <= 0f) continue;
            r.Velocity += way * into * (Push.Ball == r ? 1f : 1.3f);
            if (into > 1.6f) Bump(r, into);
        }
    }

    // On other machines a ball runs after what its owner tells.
    private static void Chase(Roll r, float dt)
    {
        r.Target += r.Velocity * dt;
        Vector3 off = r.Target - r.At;
        r.At = off.sqrMagnitude > 16f ? r.Target : r.At + off * (1f - Mathf.Exp(-10f * dt));
        if (Mathf.Abs(r.TargetRadius - r.Radius) > 0.0005f) Rolls.Resize(r, Mathf.Lerp(r.Radius, r.TargetRadius, 6f * dt));
        r.Grounded = Mathf.Abs(r.Velocity.y) < 1f;
        r.SinceSky += off.magnitude;
        if (r.SinceSky > 0.35f) { r.SinceSky = 0f; r.OnSnow = SnowField.Amount >= 0.3f && Open(r); }
        if (r.OnSnow && r.Grounded) Scrape(r);
        if (r.Rested <= 0f || off.sqrMagnitude > 0.0004f) return;
        if (r.TargetRadius != r.Radius) Rolls.Resize(r, r.TargetRadius);
        r.At = r.Target;
        r.Awake = false;
        r.Body.position = r.At;
    }

    // ---- what is seen and heard

    private static void Show(Roll r, Vector3 moved, float dt)
    {
        r.Body.position = r.At;
        var flat = new Vector3(moved.x, 0f, moved.z);
        float metres = flat.magnitude;
        if (metres < 0.0004f) return;
        Vector3 way = flat / metres;
        r.Look.Rotate(Vector3.Cross(Vector3.up, way), metres / r.Radius * Mathf.Rad2Deg, Space.World);
        if (!r.Grounded || !r.OnSnow) { r.Stamped = r.At; return; }

        r.SinceStamp += metres;
        float half = Width(r.Radius);
        if (r.SinceStamp >= Mathf.Max(0.09f, half * 0.22f))
        {
            Vector3 step = r.At - r.Stamped;
            step.y = 0f;
            float length = step.magnitude;
            if (length < 4f && length > 0.01f)
                Tracks.Path((r.At + r.Stamped) * 0.5f, step / length, half, length * 0.5f + half * 0.35f, Mathf.Clamp01(0.45f + r.Radius * 1.6f));
            r.Stamped = r.At;
            r.SinceStamp = 0f;
        }
        float speed = metres / Mathf.Max(dt, 0.001f);
        if (speed < 1f || Time.time < _nextSpray) return;
        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        if ((r.At - cam).sqrMagnitude > SprayRange * SprayRange) return;
        _nextSpray = Time.time + 0.05f;
        if (_spray == null)
        {
            _spray = Object.Instantiate(Bundle.Prefab("WheelSpray"));
            _sprays = _spray.GetComponentsInChildren<ParticleSystem>();
        }
        // Snow bursts out at both edges where the ball meets the ground.
        Vector3 side = new Vector3(way.z, 0f, -way.x) * (Random.value < 0.5f ? 1f : -1f);
        _spray.transform.SetPositionAndRotation(r.At + Vector3.down * r.Radius * 0.9f + way * half * 0.4f + side * half * 0.9f, Quaternion.LookRotation(Vector3.up * 0.7f + side + way * 0.4f));
        int count = Mathf.Clamp(Mathf.RoundToInt(speed * (0.4f + r.Radius)), 1, 6);
        foreach (var system in _sprays) if (system != null) system.Emit(count);
    }

    internal static void Squeeze(Roll r, float strength) { r.Squash = strength; r.SquashAt = Time.time; }

    // A ball that was bumped is pressed flat and swings back; one that found a partner shivers.
    private static void Swing(Roll r)
    {
        float t = Time.time - r.SquashAt;
        bool still = t > 0.9f && r.Shiver <= 0f;
        if (still && r.Squash == 0f) return;
        float flat = still ? 0f : r.Squash * Mathf.Exp(-t * 5.5f) * Mathf.Cos(t * 21f);
        if (still) r.Squash = 0f;
        r.Press.localScale = new Vector3(1f + flat * 0.6f, 1f - flat, 1f + flat * 0.6f);
        r.Press.localPosition = Vector3.down * flat * r.Radius;
        r.Shiver = Mathf.Max(0f, r.Shiver - Time.deltaTime * 2.5f);
        r.Press.localRotation = r.Shiver > 0f ? Quaternion.Euler(Mathf.Sin(Time.time * 31f) * 5f * r.Shiver, 0f, Mathf.Cos(Time.time * 27f) * 5f * r.Shiver) : Quaternion.identity;
        if (r.Squash == 0f && r.Shiver <= 0f) r.Shiver = 0f;
    }

    /// <summary>It came down or ran against something with that many metres per second.</summary>
    private static void Bump(Roll r, float speed)
    {
        if (Time.time < r.SquashAt + 0.18f) return;
        Squeeze(r, Mathf.Clamp(speed * 0.035f, 0.05f, 0.24f));
        Thud(r.At + Vector3.down * r.Radius * 0.8f, r.Radius, Mathf.Clamp01(speed / 6f));
    }

    /// <summary>Snow falls on snow: a puff, a press and, close by, a shake.</summary>
    internal static void Thud(Vector3 at, float radius, float strength)
    {
        Puffs.Play(at, Vector3.up, 1.2f + radius * 4.5f);
        Sounds.PlayAny("press", 2, at, Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(radius * 1.2f)) * Mathf.Lerp(0.5f, 1f, strength), Mathf.Lerp(1.5f, 0.6f, Mathf.Clamp01(radius / 1.6f)), 20f + radius * 20f);
        Shake(at, radius * strength * 0.7f, 0.25f);
    }

    /// <summary>Shakes the view by how heavy and how close it was.</summary>
    internal static void Shake(Vector3 at, float strength, float seconds)
    {
        var cam = PlayerSingleton<PlayerCamera>.Instance;
        float close = Mathf.Clamp01(1f - (cam.transform.position - at).magnitude / 18f), s = Mathf.Min(1.1f, strength) * close * close;
        if (s > 0.03f) cam.StartCameraShake(s, seconds);
    }

    // The three closest balls that roll are heard: small ones crunch, large ones grind.
    private static void Sound()
    {
        if (Time.time >= _nextVoices)
        {
            _nextVoices = Time.time + 0.2f;
            Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
            var loud = Rolls.Known.Values.Where(r => r.Awake && r.Man == null && (r.At - cam).sqrMagnitude < HearRange * HearRange).OrderBy(r => (r.At - cam).sqrMagnitude).Take(3).ToList();
            foreach (var v in Voices) if (v.Ball != null && !loud.Remove(v.Ball)) v.Ball = null;
            foreach (var r in loud)
            {
                var v = Voices.Find(x => x.Ball == null && x.Small.volume < 0.01f && x.Large.volume < 0.01f);
                if (v == null && Voices.Count < 4) Voices.Add(v = new Voice { Small = Loop("roll1"), Large = Loop("roll2") });
                if (v != null) v.Ball = r;
            }
        }
        float game = Voices.Count > 0 ? Sounds.GameVolume() : 0f;
        foreach (var v in Voices)
        {
            float speed = v.Ball is { Grounded: true, OnSnow: true } b ? new Vector2(b.Velocity.x, b.Velocity.z).magnitude : 0f, radius = v.Ball?.Radius ?? 0.2f;
            float loud = Mathf.Clamp01(speed / 2.6f), heavy = Mathf.InverseLerp(0.2f, 0.9f, radius);
            Set(v.Small, loud * Mathf.Lerp(0.55f, 0.3f, heavy) * game, Mathf.Lerp(0.85f, 1.25f, loud) * Mathf.Lerp(1.15f, 0.8f, heavy), v.Ball);
            Set(v.Large, loud * heavy * 0.95f * game, Mathf.Lerp(0.75f, 1.1f, loud) * Mathf.Lerp(1.15f, 0.65f, Mathf.InverseLerp(0.4f, 3f, radius)), v.Ball);
        }
    }

    private static void Set(AudioSource s, float volume, float pitch, Roll? ball)
    {
        if (s == null) return;
        s.volume = Mathf.MoveTowards(s.volume, volume, Time.deltaTime * 3.5f);
        if (s.volume < 0.005f) { if (s.isPlaying) s.Pause(); return; }
        s.pitch = Mathf.Lerp(s.pitch, pitch, 8f * Time.deltaTime);
        if (ball != null) s.transform.position = ball.At;
        if (!s.isPlaying) s.Play();
    }

    private static AudioSource Loop(string clip)
    {
        var s = Sounds.Source("WhiteChristmas " + clip);
        s.clip = Sounds.Clip(clip);
        s.loop = true;
        s.volume = 0f;
        s.spatialBlend = 1f;
        Sounds.Reach(s, HearRange, 2.5f);
        return s;
    }

    // ---- people and cars

    // It counts as a hit with a snowball; from a large ball one falls over, too.
    private static void MeetPeople(Roll r, float speed)
    {
        if (Time.time < _nextPeople) return;
        _nextPeople = Time.time + 0.08f;
        int count = Physics.OverlapSphereNonAlloc(r.At, r.Radius + 0.12f, _near!, _people, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var npc = _near![i]?.GetComponentInParent<NPC>();
            if (npc == null || (Met.TryGetValue(npc.ObjectId, out float last) && Time.time - last < 3f)) continue;
            Vector3 way = npc.transform.position - r.At;
            way.y = 0f;
            way.Normalize();
            // Whoever runs into the back of a ball was not hit by it.
            if (Vector3.Dot(way, r.Velocity) < 0.3f) continue;
            Met[npc.ObjectId] = Time.time;
            Bus.ToHost("ball.hit", new Balls.NpcHit { Npc = npc.ObjectId, Dx = way.x, Dz = way.z, Size = r.Radius > 0.5f ? 1.6f : 1f });
            Feedback.Hit(false);
            Vector3 at = npc.transform.position + Vector3.up * Mathf.Min(1f, r.Radius);
            Effects.Burst("BallBurst", at, Vector3.up - way, 1.2f);
            Sounds.PlayAny("splat", 3, at, 0.9f, 0.85f, 35f);
            if (r.Radius < 0.45f || speed < 1.1f) continue;
            Bus.ToHost(Bowl, new Bowled { Npc = npc.ObjectId, X = at.x, Y = at.y, Z = at.z, Dx = way.x, Dz = way.z, Force = Mathf.Clamp(speed * r.Radius * 28f, 30f, 220f) });
        }
    }

    // Host only. A car breaks what stands on the road, so nobody can close it for good.
    private static void MeetCars(float dt)
    {
        if (Rolls.Known.Count == 0) return;
        if (Time.time >= _nextCars)
        {
            _nextCars = Time.time + 0.25f;
            Cars.Clear();
            if (NetworkSingleton<VehicleManager>.InstanceExists)
            {
                var all = NetworkSingleton<VehicleManager>.Instance.AllVehicles;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] == null) continue;
                    Vector3 at = all[i].transform.position;
                    foreach (var r in Rolls.Known.Values)
                        if ((r.At - at).sqrMagnitude < (14f + r.Radius) * (14f + r.Radius)) { Cars.Add((all[i], at)); break; }
                }
            }
        }
        foreach (var (car, _) in Cars)
        {
            if (car == null) continue;
            Vector3 speed = car.VelocityCalculator.Velocity;
            float fast = speed.magnitude;
            if (fast < 2.2f) continue;
            foreach (var r in Rolls.Known.Values)
            {
                if ((r.At - car.transform.position).sqrMagnitude > (7f + r.Radius) * (7f + r.Radius)) continue;
                Vector3 seen = car.transform.InverseTransformPoint(r.At);
                float reach = r.Radius + 0.15f + fast * Mathf.Max(dt, 0.03f) * 2f;
                var off = new Vector2(Mathf.Max(0f, Mathf.Abs(seen.x) - 1f), Mathf.Max(0f, Mathf.Abs(seen.z) - 2.5f));
                if (off.magnitude > reach || Vector3.Dot(speed, r.At - car.transform.position) < 0f || Time.time < r.SquashAt + 0.5f) continue;
                r.SquashAt = Time.time;
                Vector3 at = r.At - speed / fast * r.Radius;
                Rolls.Damage(r, r.Radius < 1.5f ? 99999f : Rolls.Strength(r.Radius) * Mathf.Clamp(fast * 0.05f, 0.2f, 0.6f), at, speed / fast, "car " + car.name);
                return;
            }
        }
    }

    internal static void End()
    {
        foreach (var v in Voices) { if (v.Small != null) Object.Destroy(v.Small.gameObject); if (v.Large != null) Object.Destroy(v.Large.gameObject); }
        Voices.Clear();
        Bare.Clear();
        Met.Clear();
        Cars.Clear();
        Puffs.Clear();
        if (_spray != null) Object.Destroy(_spray);
        if (_probe != null) Object.Destroy(_probe.gameObject);
        _spray = null;
        _probe = null;
        _sprays = Array.Empty<ParticleSystem>();
    }
}
