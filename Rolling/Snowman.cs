using WhiteChristmas.Net;
using WhiteChristmas.Snowballs;
using AvatarObjectLibrary = Il2CppScheduleOne.Avatar.AvatarObjectLibrary;

namespace WhiteChristmas.Rolling;

/// <summary>
/// Balls that stand on each other. The host decides what fits together; every machine lets them jump and, once there are
/// three, puts on the face, the arms, the scarf and a hat of the game.
/// </summary>
internal static class Snowman
{
    /// <summary>The smaller of two neighbours has at least this share of the larger one's radius.</summary>
    private const float Fits = 0.38f;
    private const float Overlap = 0.84f;

    internal sealed class ManState
    {
        public int Id, Seed;
        /// <summary>From the bottom up; none means that it is no more.</summary>
        public List<int> Balls = new();
        public float X, Y, Z, Yaw;
        public bool Done, Quiet;
    }

    private sealed class Hop { internal Vector3 From, To; internal float At, Seconds, Height; internal Roll Ball = null!; internal bool Up; }

    private sealed class Part
    {
        internal Transform Body = null!;
        internal Vector3 Size, Rest, Fall;
        internal float At;
        internal string Sound = "pop";
        internal float Pitch = 1f, Loud = 0.6f;
        internal bool Shown;
    }

    private sealed class Loose { internal Transform Body = null!; internal Vector3 Velocity, Spin, Size; internal float Until, Floor; }

    internal sealed class Man
    {
        internal int Id, Seed;
        internal readonly List<Roll> Balls = new();
        internal Vector3 Foot;
        internal float Yaw, WobbleAt = -10f, Wobbling, FinaleAt;
        internal Vector3 LeanTo;
        internal bool Done;
        internal readonly List<object> Parts = new();
    }

    private const string Notice = "roll.man";

    internal static readonly Dictionary<int, Man> Men = new();
    private static readonly List<Hop> Hops = new();
    private static readonly List<Loose> Falling = new();
    private static readonly string[] Hats = { "cowboyhat", "santahat", "buckethat", "flatcap", "beanie", "saucepan" };
    private static int _next = 1;
    /// <summary>Console: every snowman wears this one.</summary>
    internal static string? ForcedHat;
    private static float _nextMatch;

    internal static void Begin()
    {
        _next = 1;
        Bus.HandleEverywhere<ManState>(Notice, m => { if (Rolls.On) Apply(m); });
    }

    internal static ManState State(Man m) => new()
    {
        Id = m.Id, Seed = m.Seed, Balls = m.Balls.Select(r => r.Id).ToList(), X = m.Foot.x, Y = m.Foot.y, Z = m.Foot.z, Yaw = m.Yaw, Done = m.Done, Quiet = true,
    };

    /// <summary>Host only.</summary>
    internal static void Announce(ManState m)
    {
        _next = Math.Max(_next, m.Id + 1);
        Bus.ToEveryone(Notice, m);
    }

    // ---- the host brings them together

    private static bool Fit(float a, float b) => Mathf.Min(a, b) >= Rolls.Stacks && Mathf.Min(a, b) / Mathf.Max(a, b) >= Fits;

    // How close the snow of two balls has to come before one jumps.
    private static bool Close(Roll a, Vector3 at, float radius)
    {
        Vector3 off = a.At - at;
        off.y = 0f;
        return Mathf.Abs(a.At.y - a.Radius - (at.y - radius)) < 1.2f && off.magnitude < a.Radius + radius + 0.18f + 0.22f * Mathf.Min(a.Radius, radius);
    }

    private static bool Joins(Man m, Roll r)
    {
        if (m.Balls.Count >= 3) return false;
        var sizes = m.Balls.Select(b => b.Radius).Append(r.Radius).OrderByDescending(x => x).ToList();
        for (int i = 1; i < sizes.Count; i++) if (!Fit(sizes[i - 1], sizes[i])) return false;
        return true;
    }

    private static void Match()
    {
        var free = Rolls.Known.Values.Where(r => r.Man == null && r.Grounded | !r.Awake && r.Radius >= Rolls.Stacks).ToList();
        foreach (var r in free)
        {
            if (!r.Handled) continue;
            foreach (var m in Men.Values)
            {
                if (m.Balls.Count == 0 || Hops.Exists(h => h.Ball.Man == m) || !Joins(m, r) || !Close(r, m.Balls[0].At, m.Balls[0].Radius)) continue;
                Together(m.Balls.Append(r), m.Id, m.Seed, r);
                return;
            }
            foreach (var other in free)
            {
                if (other == r || !Fit(r.Radius, other.Radius) || !Close(r, other.At, other.Radius)) continue;
                Together(new[] { r, other }, _next, Random.Range(0, 100000), r);
                return;
            }
        }
    }

    private static void Together(IEnumerable<Roll> balls, int id, int seed, Roll came)
    {
        var order = balls.OrderByDescending(r => r.Radius).ToList();
        var bottom = order[0];
        // It looks at whoever brought the last ball.
        var by = Balls.PlayerOf(came.Owner);
        Vector3 to = (by != null ? by.PlayerBasePosition : bottom.At + Vector3.forward) - bottom.At;
        Announce(new ManState
        {
            Id = id, Seed = seed, Balls = order.Select(r => r.Id).ToList(), X = bottom.At.x, Y = bottom.At.y - bottom.Radius, Z = bottom.At.z, Yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg,
        });
        Core.Log.Msg($"rolling: {order.Count} balls stand on each other in snowman {id}");
    }

    /// <summary>Host only: a ball is about to break. What was on top of it falls down and rolls away.</summary>
    internal static void BeforeBreak(Roll r, Vector3 way)
    {
        var m = r.Man;
        if (m == null) return;
        int place = m.Balls.IndexOf(r);
        var below = m.Balls.Take(place).ToList();
        var above = m.Balls.Skip(place + 1).ToList();
        way.y = 0f;
        way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.forward;
        var state = State(m);
        state.Quiet = state.Done = false;
        state.Balls = below.Count >= 2 ? below.Select(b => b.Id).ToList() : new List<int>();
        Announce(state);
        if (below.Count == 1) Rolls.Set(below[0].Id, below[0].At, Vector3.zero, below[0].Radius, false, false, below[0].Hurt);
        foreach (var b in above)
            Rolls.Set(b.Id, b.At, way * Random.Range(0.8f, 1.8f) + Vector3.up * 1.4f + new Vector3(way.z, 0f, -way.x) * Random.Range(-1.2f, 1.2f), b.Radius, false, false, b.Hurt);
    }

    // ---- on every machine

    internal static void Apply(ManState s)
    {
        if (!Men.TryGetValue(s.Id, out var m)) Men[s.Id] = m = new Man { Id = s.Id };
        if (m.Parts.Count > 0) Strip(m);
        foreach (var r in m.Balls) if (r.Man == m) r.Man = null;
        Hops.RemoveAll(h => h.Ball.Man == null && m.Balls.Contains(h.Ball));
        m.Balls.Clear();
        m.Seed = s.Seed;
        m.Yaw = s.Yaw;
        m.Foot = new Vector3(s.X, s.Y, s.Z);
        m.Done = false;
        if (s.Balls.Count == 0) { Men.Remove(s.Id); return; }

        float last = 0f;
        for (int i = 0; i < s.Balls.Count; i++)
        {
            if (!Rolls.Known.TryGetValue(s.Balls[i], out var r)) { Core.Log.Warning($"rolling: snowman {s.Id} misses ball {s.Balls[i]}"); continue; }
            m.Balls.Add(r);
            r.Man = m;
            r.Awake = false;
            r.Velocity = Vector3.zero;
            r.TargetRadius = r.Radius;
        }
        if (m.Balls.Count == 0) { Men.Remove(s.Id); return; }
        for (int i = 0; i < m.Balls.Count; i++)
        {
            var r = m.Balls[i];
            Vector3 to = Place(m, i);
            if (s.Quiet || (r.At - to).sqrMagnitude < 0.0025f) { r.At = to; r.Body.position = to; continue; }
            float far = (r.At - to).magnitude, seconds = Mathf.Clamp(0.42f + far * 0.1f, 0.45f, 1.1f);
            Hops.Add(new Hop { Ball = r, From = r.At, To = to, At = Time.time + 0.12f + i * 0.09f, Seconds = seconds, Height = Mathf.Max(0f, r.At.y - to.y) + r.Radius * 0.8f + 0.25f });
            last = Mathf.Max(last, 0.12f + i * 0.09f + seconds);
        }
        if (m.Balls.Count == 3) Dress(m, s.Quiet ? -100f : Time.time + last + 0.35f);
        m.Done = m.Balls.Count == 3;
    }

    private static Vector3 Place(Man m, int level)
    {
        Vector3 at = m.Foot + Vector3.up * m.Balls[0].Radius;
        for (int i = 1; i <= level; i++) at += Vector3.up * (m.Balls[i - 1].Radius + m.Balls[i].Radius) * Overlap;
        return at;
    }

    internal static void Tick()
    {
        if (Bus.IsHost && Time.time >= _nextMatch) { _nextMatch = Time.time + 0.15f; Match(); }
        for (int i = Hops.Count - 1; i >= 0; i--) if (Jump(Hops[i])) Hops.RemoveAt(i);
        foreach (var m in Men.Values) Move(m);
        Fall();
    }

    // Crouches, flies in an arc and sits down with a thud. True when it has arrived.
    private static bool Jump(Hop h)
    {
        var r = h.Ball;
        if (r.Man == null || r.Id < 0) return true;
        float t = (Time.time - h.At) / h.Seconds;
        if (t < 0f) return false;
        if (!h.Up)
        {
            h.Up = true;
            Motion.Squeeze(r, -0.16f);
            Sounds.PlayAny("whoosh", 2, r.At, 0.7f, Mathf.Lerp(1.1f, 0.6f, Mathf.Clamp01(r.Radius)));
            Motion.Thud(h.From + Vector3.down * r.Radius * 0.9f, r.Radius * 0.6f, 0.4f);
        }
        t = Mathf.Min(1f, t);
        // Across at an even pace; up quickly, a moment of standing still, then down.
        Vector3 at = Vector3.Lerp(h.From, h.To, Mathf.SmoothStep(0f, 1f, t));
        at.y = Mathf.Lerp(h.From.y, h.To.y, t) + 4f * h.Height * t * (1f - t);
        r.At = at;
        r.Body.position = at;
        Vector3 way = h.To - h.From;
        way.y = 0f;
        if (way.sqrMagnitude > 0.01f) r.Look.Rotate(Vector3.Cross(Vector3.up, way.normalized), 360f * Time.deltaTime / h.Seconds, Space.World);
        if (t < 1f) return false;
        Motion.Squeeze(r, 0.24f);
        int place = r.Man.Balls.IndexOf(r);
        if (place > 0) Motion.Squeeze(r.Man.Balls[place - 1], 0.14f);
        Motion.Thud(at + Vector3.down * r.Radius * 0.8f, r.Radius, 1f);
        Crumbs.Pieces(at + Vector3.down * r.Radius * 0.8f, Vector3.up, 0.03f + r.Radius * 0.06f, 12, 0.7f, r.Radius * 0.7f);
        return true;
    }

    internal static void Wobble(Man m, float strength)
    {
        if (Time.time < m.WobbleAt + 0.15f) return;
        m.WobbleAt = Time.time;
        m.Wobbling = strength;
    }

    /// <summary>Somebody leans against it.</summary>
    internal static void Lean(Man m, Vector3 way)
    {
        m.LeanTo = way;
        if (Time.time > m.WobbleAt + 1.1f) Wobble(m, 0.35f);
    }

    // The whole figure sways around its foot, the head most of all.
    private static void Move(Man m)
    {
        foreach (var part in m.Parts) Show(m, (Part)part);
        if (m.FinaleAt > 0f && Time.time >= m.FinaleAt) Finale(m);
        float t = Time.time - m.WobbleAt;
        if (t > 1.6f || m.Balls.Count == 0) return;
        float swing = t > 1.5f ? 0f : m.Wobbling * 0.05f * Mathf.Exp(-t * 2.6f) * Mathf.Sin(t * 15f);
        Vector3 way = m.LeanTo == Vector3.zero ? Quaternion.Euler(0f, m.Yaw, 0f) * Vector3.right : m.LeanTo;
        for (int i = 1; i < m.Balls.Count; i++)
        {
            var r = m.Balls[i];
            if (Hops.Exists(h => h.Ball == r)) continue;
            r.Body.position = r.At + way * swing * (r.At.y - m.Foot.y) * i * 0.5f;
        }
    }

    // ---- what it wears

    private static void Dress(Man m, float from)
    {
        Roll body = m.Balls[1], head = m.Balls[2];
        float h = head.Radius, b = body.Radius;
        var face = Quaternion.Euler(0f, m.Yaw, 0f);
        var rng = new System.Random(m.Seed);
        float Off(float by) => (float)(rng.NextDouble() * 2 - 1) * by;

        Transform Lay(string shape, Material material, Roll on, Vector3 way, float depth, Vector3 size, Quaternion turn, float at, string sound, float pitch)
        {
            var t = Looks.Add(shape, material, on.Press);
            t.localPosition = face * (way.normalized * on.Radius * depth);
            t.localRotation = face * turn;
            m.Parts.Add(new Part { Body = t, Size = size, Rest = t.localPosition, At = from + at, Sound = sound, Pitch = pitch, Fall = face * way.normalized * on.Radius * 0.7f });
            return t;
        }
        Quaternion Round() => Quaternion.Euler(Off(180f), Off(180f), Off(180f));

        for (int side = -1; side <= 1; side += 2)
            Lay("coal", Effects.Coal, head, new Vector3(side * 0.34f, 0.3f + Off(0.02f), 0.9f), 0.99f, Vector3.one * h * (0.115f + Off(0.012f)), Round(), side < 0 ? 0f : 0.14f, "pop", side < 0 ? 0.9f : 1f);
        Lay("carrot", Looks.Carrot, head, new Vector3(0f, 0.03f, 1f), 0.9f, new Vector3(1.15f, 1.15f, 1f) * h * 0.95f, Quaternion.Euler(-4f + Off(5f), Off(6f), 0f), 0.38f, "pop", 0.7f);
        for (int i = 0; i < 5; i++)
        {
            float a = (i - 2) * 0.24f;
            Lay("coal", Effects.Coal, head, new Vector3(Mathf.Sin(a) * 0.95f, -0.42f + Mathf.Abs(i - 2) * Mathf.Abs(i - 2) * 0.052f, 0.88f), 0.99f, Vector3.one * h * (0.07f + Off(0.008f)), Round(), 0.62f + i * 0.07f, "pop", 1.1f + i * 0.09f);
        }
        // The scarf lies where head and body meet.
        float joint = (Place(m, 2) - Place(m, 1)).magnitude, toHead = Mathf.Clamp((joint * joint + b * b - h * h) / (2f * joint), 0f, b);
        float neck = Mathf.Sqrt(Mathf.Max(0.02f, b * b - toHead * toHead));
        var scarf = Lay("scarf", Looks.Knit, body, Vector3.up, 1f, Vector3.one * neck * 0.98f, Quaternion.Euler(0f, 18f + Off(8f), 0f), 1.1f, "rustle", 1.1f);
        scarf.localPosition = Vector3.up * (toHead + neck * 0.03f);
        ((Part)m.Parts[^1]).Rest = scarf.localPosition;
        for (int i = 0; i < 3; i++)
        {
            float a = Mathf.Lerp(14f, -42f, i / 2f) * Mathf.Deg2Rad;
            Lay("coal", Effects.Coal, body, new Vector3(Off(0.03f), Mathf.Sin(a), Mathf.Cos(a)), 0.99f, Vector3.one * b * (0.085f + Off(0.006f)), Round(), 1.36f + i * 0.09f, "pop", 1.3f - i * 0.12f);
        }
        for (int side = -1; side <= 1; side += 2)
            Lay(side < 0 ? "twig 1" : "twig 2", Looks.Twig, body, new Vector3(side * 0.93f, 0.32f, 0.12f), 0.88f, Vector3.one * b * 1.55f,
                Quaternion.Euler(0f, side < 0 ? 180f : 0f, 0f) * Quaternion.Euler(Off(20f), Off(12f), 22f + Off(10f)), side < 0 ? 1.72f : 1.86f, "pack", side < 0 ? 1.2f : 1.35f);
        Hat(m, head, face * Quaternion.Euler(-6f + Off(4f), Off(12f), Off(9f)), ForcedHat ?? Hats[rng.Next(Hats.Length)], from + 2.15f);
        if (from > 0f) m.FinaleAt = from + 2.5f;
    }

    // Cloth of the game is white until somebody wears it in a colour.
    private static readonly Dictionary<string, Color> Dyes = new()
    {
        ["cowboyhat"] = new Color(0.36f, 0.2f, 0.1f), ["buckethat"] = new Color(0.16f, 0.27f, 0.36f), ["beanie"] = new Color(0.13f, 0.36f, 0.24f),
    };
    private static readonly Dictionary<string, Material[]> Cloth = new();

    private static Material[] Dyed(string id, Material[] plain)
    {
        if (!Dyes.TryGetValue(id, out var dye)) return plain;
        if (Cloth.TryGetValue(id, out var known) && known.Length == plain.Length && known.All(m => m != null)) return known;
        return Cloth[id] = plain.Select(m => { var c = new Material(m) { name = "WhiteChristmas " + id }; c.SetColor("_BaseColor", dye); return c; }).ToArray();
    }

    // A hat of the game without somebody in it: its meshes are fitted to the head by their size.
    private static void Hat(Man m, Roll head, Quaternion turn, string id, float at)
    {
        var source = AvatarObjectLibrary.GetAvatarObjectById(id);
        if (source == null) { Core.Log.Warning($"rolling: the game has no {id}, the snowman stays without a hat"); return; }
        var holder = new GameObject("WhiteChristmas snowman hat").transform;
        holder.SetParent(head.Press, false);
        Bounds? box = null;
        var pieces = source._attachments;
        for (int i = 0; pieces != null && i < pieces.Length; i++)
        {
            var from = pieces[i];
            if (from == null) continue;
            // The point that the game lays onto the head bone shows which way is up.
            var point = from._alignmentPoint != null ? from._alignmentPoint : from.transform;
            // Of the detail levels only the finest: all of them at once would lie in each other.
            var levels = from.GetComponentInChildren<LODGroup>(true)?.GetLODs();
            var finest = levels != null && levels.Length > 0 ? levels[0].renderers : null;
            foreach (var r in from.GetComponentsInChildren<Renderer>(true))
            {
                bool wanted = finest == null || finest.Length == 0;
                for (int k = 0; !wanted && k < finest!.Length; k++) wanted = finest[k] != null && finest[k].Pointer == r.Pointer;
                if (!wanted) continue;
                var skin = r.TryCast<SkinnedMeshRenderer>();
                var mesh = skin != null ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                var go = new GameObject("WhiteChristmas " + id);
                go.transform.SetParent(holder, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = Dyed(id, r.sharedMaterials);
                Vector3 size = r.transform.lossyScale;
                // The head bone of the game has its top along z and its face along y.
                var way = Quaternion.LookRotation(Vector3.up, Vector3.forward) * Quaternion.Inverse(point.rotation);
                go.transform.localRotation = way * r.transform.rotation;
                go.transform.localPosition = way * (r.transform.position - point.position);
                go.transform.localScale = size;
                var b = mesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1));
                    corner = go.transform.localPosition + go.transform.localRotation * Vector3.Scale(corner, size);
                    if (box == null) box = new Bounds(corner, Vector3.zero);
                    else { var g = box.Value; g.Encapsulate(corner); box = g; }
                }
            }
        }
#if DEBUG
        Core.Log.Msg($"rolling: hat {id}, size {box?.size.ToString("0.00000")}, middle {box?.center.ToString("0.00000")}, " + string.Join(", ", Enumerable.Range(0, holder.childCount).Select(i => holder.GetChild(i).GetComponent<MeshFilter>().sharedMesh.name)));
#endif
        if (box == null) { Core.Log.Warning($"rolling: {id} has nothing to show, the snowman stays without a hat"); Object.Destroy(holder.gameObject); return; }
        var all = box.Value;
        float fit = head.Radius * (id is "cowboyhat" ? 2.5f : id is "saucepan" ? 3.5f : id is "buckethat" ? 2f : 1.75f) / Mathf.Max(1e-5f, all.size.x);
        for (int i = 0; i < holder.childCount; i++) holder.GetChild(i).localPosition -= new Vector3(id == "saucepan" ? 0f : all.center.x, all.min.y, all.center.z);
        holder.localRotation = turn;
        holder.localPosition = turn * Vector3.up * head.Radius * 0.62f;
        m.Parts.Add(new Part { Body = holder, Size = Vector3.one * fit, Rest = holder.localPosition, At = at, Sound = "pack", Pitch = 0.75f, Loud = 0.9f, Fall = Vector3.up * head.Radius * 1.3f });
    }

    // Every part shoots out a little too large and comes to rest; the hat drops from above.
    private static void Show(Man m, Part p)
    {
        if (p.Shown && Time.time > p.At + 0.6f || p.Body == null) return;
        float t = (Time.time - p.At) / 0.24f;
        if (t < 0f) { p.Body.localScale = Vector3.zero; return; }
        if (!p.Shown)
        {
            p.Shown = true;
            if (t < 5f)
            {
                Sounds.Play(p.Sound, p.Body.position, p.Loud, p.Pitch, 30f);
                Effects.Burst("StepPuff", p.Body.position, Vector3.up, 0.6f + m.Balls[^1].Radius * 1.5f, 1.5f);
            }
        }
        float grown = t >= 1f ? 1f : 1f + 1.9f * Mathf.Pow(t - 1f, 3f) + 0.9f * (t - 1f) * (t - 1f) + 0.45f * Mathf.Sin(t * Mathf.PI) * t;
        p.Body.localScale = p.Size * Mathf.Max(0.01f, grown);
        p.Body.localPosition = p.Rest + p.Fall * (1f - Mathf.SmoothStep(0f, 1f, t)) * 0.6f;
    }

    private static void Finale(Man m)
    {
        m.FinaleAt = 0f;
        var head = m.Balls[^1];
        for (int i = 0; i < m.Balls.Count; i++) Motion.Squeeze(m.Balls[i], 0.16f);
        Vector3 top = head.At + Vector3.up * head.Radius;
        Effects.Burst("GiftBurst", top, Vector3.up, 0.9f + head.Radius * 2f, 4f);
        Effects.Burst("GiftShimmer", m.Balls[1].At, Vector3.up, 1f + m.Balls[1].Radius * 2f, 4f);
        Crumbs.Pieces(top, Vector3.up, 0.04f, 20, 1.1f, head.Radius);
        Sounds.Play("done", head.At, 0.9f, Mathf.Lerp(1.15f, 0.75f, Mathf.Clamp01(m.Balls[0].Radius / 2f)), 55f);
        Motion.Shake(head.At, 0.4f, 0.25f);
        Core.Log.Msg(FormattableString.Invariant($"rolling: snowman {m.Id} is done, {top.y - m.Foot.y:0.0} m tall"));
    }

    // Everything it wore flies off.
    private static void Strip(Man m)
    {
        m.FinaleAt = 0f;
        foreach (var o in m.Parts)
        {
            var p = (Part)o;
            if (p.Body == null) continue;
            if (!p.Shown) { Object.Destroy(p.Body.gameObject); continue; }
            p.Body.SetParent(null, true);
            Vector3 way = (p.Body.position - m.Balls[0].At).normalized + Random.insideUnitSphere * 0.5f;
            Falling.Add(new Loose
            {
                Body = p.Body, Size = p.Body.localScale, Velocity = way * Random.Range(1.2f, 2.6f) + Vector3.up * Random.Range(1.5f, 3.2f), Spin = Random.onUnitSphere * Random.Range(120f, 500f),
                Until = Time.time + Random.Range(5f, 8f), Floor = m.Foot.y + 0.06f,
            });
        }
        m.Parts.Clear();
    }

    private static void Fall()
    {
        for (int i = Falling.Count - 1; i >= 0; i--)
        {
            var f = Falling[i];
            float left = f.Until - Time.time;
            if (f.Body == null || left <= 0f) { if (f.Body != null) Object.Destroy(f.Body.gameObject); Falling.RemoveAt(i); continue; }
            if (f.Velocity != Vector3.zero)
            {
                f.Velocity += Vector3.down * 9.8f * Time.deltaTime;
                Vector3 at = f.Body.position + f.Velocity * Time.deltaTime;
                if (at.y < f.Floor && f.Velocity.y < 0f)
                {
                    at.y = f.Floor;
                    f.Velocity = f.Velocity.y < -1.6f ? new Vector3(f.Velocity.x * 0.5f, -f.Velocity.y * 0.3f, f.Velocity.z * 0.5f) : Vector3.zero;
                    f.Spin *= 0.4f;
                }
                f.Body.position = at;
                f.Body.Rotate(f.Spin * Time.deltaTime, Space.World);
            }
            if (left < 0.6f) f.Body.localScale = f.Size * (left / 0.6f);
        }
    }

    // ---- a hint without words

    /// <summary>What would fit the ball in the hands and lies close shivers.</summary>
    internal static void Hint(Roll r)
    {
        if (r.Radius < Rolls.Stacks) return;
        foreach (var other in Rolls.Known.Values)
        {
            if (other == r || other.Shiver > 0.3f || (other.At - r.At).sqrMagnitude > (r.Radius + other.Radius + 2.6f) * (r.Radius + other.Radius + 2.6f)) continue;
            if (other.Man != null ? !Joins(other.Man, r) : !Fit(r.Radius, other.Radius)) continue;
            other.Shiver = r.Shiver = 1f;
            Sounds.Play("pop", other.At, 0.18f, 0.6f, 12f);
        }
    }

    internal static void Clear()
    {
        foreach (var f in Falling) if (f.Body != null) Object.Destroy(f.Body.gameObject);
        Falling.Clear();
        Hops.Clear();
        Men.Clear();
    }
}
