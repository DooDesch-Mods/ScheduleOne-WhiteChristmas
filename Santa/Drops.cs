using DooDesch.Localization;
using Il2CppScheduleOne.Interaction;
using WhiteChristmas.Gifts;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;
using WhiteChristmas.Tree;

namespace WhiteChristmas.Santa;

/// <summary>Presents that Santa drops: on a parachute, or tumbling out of the torn sack. On the ground a beam of light marks them.</summary>
internal static class Drops
{
    internal const float FreeFall = 0.9f;
    private const float ShakeSeconds = 0.5f, RestSeconds = 1.6f, ShrinkSeconds = 0.4f, WordSeconds = 3.5f, ChuteSeconds = 2.4f;
    private const float BeamHigh = 45f, SnowDepth = 0.05f, ArcHigh = 7f;

    /// <summary>One present as the host announces it. What is in it stays with the host.</summary>
    internal sealed class Drop
    {
        public string Id = "";
        public float T0, T1, X0, Y0, Z0, X1, Y1, Z1;
        public bool Chute;
        public int Look;
        internal Vector3 From => new(X0, Y0, Z0);
        internal Vector3 To => new(X1, Y1, Z1);
    }

    private sealed class Present
    {
        internal Drop Drop = null!;
        internal GameObject Root = null!;
        internal Wrapping.Box Box;
        internal Transform? Chute, Beam;
        internal Material? BeamLook;
        internal GameObject? Shimmer;
        internal InteractableObject? Touch;
        internal bool Down, Burst, Coal;
        internal float DownAt, OpenedAt = -1f;
        internal string Contents = "";
        internal Vector3 LidFrom, Spin;
    }

    private static readonly Dictionary<string, Present> All = new();
    private static readonly List<(GameObject Go, float Born)> Words = new();
    private static readonly List<string> Gone = new();
    private static Mesh? _beam;

    internal static int Count => All.Count;
    internal static int Landed => All.Values.Count(p => p.Down && p.OpenedAt < 0f);

    /// <summary>The player wants to open this one.</summary>
    internal static Action<string>? Pressed;

    internal static void Add(Drop drop, float now)
    {
        if (All.ContainsKey(drop.Id)) return;
        uint hash = (uint)drop.Look * 2654435761u;
        var root = new GameObject("WhiteChristmas santa present");
        root.transform.position = drop.From;
        var p = new Present
        {
            Drop = drop, Root = root,
            Box = Wrapping.Wrap(new Gift { Id = drop.Id, Kind = GiftKind.Customer, Value = 20f + hash % 900u }, hash, root.transform),
            Spin = new Vector3(400f + hash % 500u, hash % 360u, hash % 2u == 0u ? 520f : -430f),
        };
        if (drop.Chute)
        {
            p.Chute = Models.Add("parachute", root.transform);
            p.Chute.localPosition = Vector3.up * p.Box.High;
            p.Chute.localScale = Vector3.one * 0.05f;
        }
        All[drop.Id] = p;
        if (now > drop.T1 + 1f) Land(p, now, false);
    }

    internal static void Tick(float now)
    {
        Gone.Clear();
        foreach (var p in All.Values)
        {
            if (!p.Down) Fall(p, now);
            else if (p.OpenedAt >= 0f) { if (Opening(p, Time.time - p.OpenedAt)) Gone.Add(p.Drop.Id); }
            else Wait(p, now);
        }
        foreach (string id in Gone) { Remove(All[id]); All.Remove(id); }
        Float();
    }

    private static void Fall(Present p, float now)
    {
        var d = p.Drop;
        float u = Mathf.Clamp01((now - d.T0) / Mathf.Max(0.1f, d.T1 - d.T0));
        Vector3 at;
        if (d.Chute)
        {
            float since = now - d.T0;
            // It drops like a stone until the chute opens, then it floats.
            float total = d.T1 - d.T0, first = FreeFall / total, share = u < first ? 0.18f * (u / first) * (u / first) : Mathf.Lerp(0.18f, 1f, (u - first) / (1f - first));
            at = Vector3.Lerp(d.From, d.To, 1f - (1f - u) * (1f - u));
            at.y = Mathf.Lerp(d.From.y, d.To.y, share);
            float open = Mathf.Clamp01((since - FreeFall * 0.6f) / 0.5f), wide = open >= 1f ? 1f + 0.03f * Mathf.Sin(now * 3.3f) : open + 0.35f * Mathf.Sin(open * Mathf.PI);
            p.Chute!.localScale = new Vector3(wide, Mathf.Lerp(0.6f, 1f, open), wide) * 1.7f;
            float sway = 11f * (1f - u * 0.5f) * open;
            p.Root.transform.rotation = Quaternion.Euler(sway * Mathf.Sin(now * 1.7f + d.Look), p.Spin.y + now * 14f, sway * Mathf.Cos(now * 1.4f + d.Look));
        }
        else
        {
            at = Vector3.Lerp(d.From, d.To, u);
            at.y += 4f * ArcHigh * u * (1f - u);
            p.Root.transform.rotation = Quaternion.Euler(p.Spin.x * (1f - u), p.Spin.y, p.Spin.z * (1f - u));
        }
        p.Root.transform.position = at;
        if (u >= 1f) Land(p, now, true);
    }

    private static void Land(Present p, float now, bool loud)
    {
        p.Down = true;
        p.DownAt = loud ? now : -100f;
        var ground = p.Drop.To;
        p.Root.transform.SetPositionAndRotation(ground + Vector3.up * SnowDepth, Quaternion.Euler(0f, p.Spin.y, 0f));
        if (loud)
        {
            float force = p.Drop.Chute ? 2.2f : 4f;
            Effects.Burst("StepPuff", ground + Vector3.up * 0.1f, Vector3.up, force);
            if (!p.Drop.Chute) Effects.Burst("BallBurst", ground + Vector3.up * 0.1f, Vector3.up, 1.6f);
            Crumbs.Scatter(ground + Vector3.up * 0.1f, Vector3.up, 1.5f, false);
            Sounds.PlayAny("splat", 3, ground, 1f, 0.7f, 45f);
            Tracks.Dent(ground, p.Box.Wide * 0.9f, 0.9f, 1f);
        }
        if (!loud && p.Chute != null) { Object.Destroy(p.Chute.gameObject); p.Chute = null; }
        p.Touch = Make.Touch(p.Box.Body, new Vector3(0f, p.Box.High / 2f, 0f), new Vector3(p.Box.Wide + 0.12f, p.Box.High + 0.18f, p.Box.Deep + 0.12f),
            new Vector3(0f, p.Box.High / 2f + 0.2f, 0f), () => p.Touch?.SetMessage(L10n.T("Open Santa's present")), () => Pressed?.Invoke(p.Drop.Id));
        p.Shimmer = Object.Instantiate(Bundle.Prefab("GiftShimmer"), p.Root.transform.position + Vector3.up * (p.Box.High + 0.1f), Quaternion.LookRotation(Vector3.up));
        p.BeamLook = Bundle.Material("WhiteChristmas/Glow");
        p.BeamLook.name = "WhiteChristmas santa beam";
        p.BeamLook.SetFloat("_Billboard", 0f);
        p.BeamLook.SetFloat("_Intensity", 0f);
        p.Beam = Make.Show("beam", p.Root.transform, Vector3.up * p.Box.High * 0.5f, _beam != null ? _beam : _beam = Beam(), p.BeamLook, false).transform;
    }

    private static void Wait(Present p, float now)
    {
        float since = now - p.DownAt;
        // It settles with a small squash.
        float squash = since < 0.5f ? 1f - 0.22f * Mathf.Sin(since * 12.5f) * (1f - since / 0.5f) : 1f;
        p.Root.transform.localScale = new Vector3(2f - squash, squash, 2f - squash);
        if (p.Chute != null)
        {
            // The cloth sinks beside the present and melts into the snow.
            float t = since / ChuteSeconds;
            if (t >= 1f) { Object.Destroy(p.Chute.gameObject); p.Chute = null; }
            else
            {
                p.Chute.localRotation = Quaternion.Euler(0f, 0f, 80f * Mathf.SmoothStep(0f, 1f, t * 1.6f));
                p.Chute.localScale = new Vector3(1f - 0.55f * t, 1f - 0.3f * t, 1f) * (1.7f * (1f - Mathf.Clamp01((t - 0.7f) / 0.3f)) + 0.01f);
            }
        }
        if (p.Beam == null || p.BeamLook == null) return;
        Vector3 to = PlayerSingleton<PlayerCamera>.Instance.transform.position - p.Beam.position;
        to.y = 0f;
        float far = to.magnitude;
        if (far > 0.01f) p.Beam.rotation = Quaternion.LookRotation(-to);
        p.Beam.localScale = new Vector3(Mathf.Max(0.9f, far * 0.018f), BeamHigh, 1f);
        // Up close the present itself is what to look at.
        p.BeamLook.SetFloat("_Intensity", Mathf.Clamp01(since / 0.8f) * Mathf.Lerp(0.12f, 0.75f, Mathf.InverseLerp(3f, 14f, far)) * (0.88f + 0.12f * Mathf.Sin(now * 2.4f + p.Drop.Look)));
    }

    // Bright at the foot, gone at the top.
    private static Mesh Beam()
    {
        Color foot = new(1f, 0.72f, 0.3f, 1f), top = new(1f, 0.72f, 0.3f, 0f);
        return new Mesh
        {
            name = "WhiteChristmas santa beam", hideFlags = HideFlags.HideAndDontSave,
            vertices = new[] { new Vector3(-0.5f, 0f, 0f), new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f), new Vector3(0.5f, 0f, 0f) },
            uv = new[] { new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f) },
            colors = new[] { foot, top, top, foot },
            triangles = new[] { 0, 1, 2, 0, 2, 3 },
        };
    }

    internal static void Open(string id, string contents, bool coal)
    {
        if (!All.TryGetValue(id, out var p) || p.OpenedAt >= 0f) return;
        p.OpenedAt = Time.time;
        p.Contents = contents;
        p.Coal = coal;
        p.LidFrom = p.Box.Lid.localPosition;
        Quiet(p);
        p.Root.transform.localScale = Vector3.one;
        Sounds.Play("rustle", p.Root.transform.position, 0.9f);
    }

    // Shake, the lid flies off, the contents rise, the box sinks away. True when it is over.
    private static bool Opening(Present p, float since)
    {
        if (since < ShakeSeconds)
        {
            float strength = 3f + 9f * since / ShakeSeconds;
            p.Box.Body.localRotation = Quaternion.Euler(Mathf.Sin(since * 47f) * strength * 0.5f, 0f, Mathf.Sin(since * 61f) * strength);
            return false;
        }
        if (!p.Burst)
        {
            p.Burst = true;
            p.Box.Body.localRotation = Quaternion.identity;
            var top = p.Root.transform.position + Vector3.up * p.Box.High;
            Effects.Burst(p.Coal ? "CoalBurst" : "GiftBurst", top, Vector3.up, p.Coal ? 1.8f : 1.2f);
            Sounds.Play(p.Coal ? "splat1" : "gift", top, 1f, p.Coal ? 0.6f : 1f);
            var word = new GameObject("WhiteChristmas gift contents");
            word.transform.position = top + Vector3.up * 0.35f;
            Parcels.Text(word.transform, Vector3.zero, p.Contents, p.Coal ? new Color(0.75f, 0.75f, 0.78f) : new Color(1f, 0.86f, 0.45f), 1.6f, new Vector2(3f, 0.5f));
            Words.Add((word, Time.time));
        }
        float t = since - ShakeSeconds;
        if (p.Box.Lid.gameObject.activeSelf)
        {
            p.Box.Lid.localPosition = p.LidFrom + new Vector3(0.4f, 1.6f, -0.7f) * t + Vector3.down * (2.4f * t * t);
            p.Box.Lid.localRotation = Quaternion.Euler(-290f * t, 80f * t, 140f * t);
            if (t > 0.9f) p.Box.Lid.gameObject.SetActive(false);
        }
        float shrink = (t - RestSeconds) / ShrinkSeconds;
        if (shrink > 0f) p.Root.transform.localScale = Vector3.one * Mathf.Max(0.01f, 1f - shrink);
        return shrink >= 1f;
    }

    private static void Float()
    {
        for (int i = Words.Count - 1; i >= 0; i--)
        {
            var (go, born) = Words[i];
            if (go == null || Time.time - born > WordSeconds)
            {
                if (go != null) Object.Destroy(go);
                Words.RemoveAt(i);
                continue;
            }
            go.transform.position += Vector3.up * (0.22f * Time.deltaTime);
            go.transform.rotation = Quaternion.LookRotation(go.transform.position - PlayerSingleton<PlayerCamera>.Instance.transform.position);
        }
    }

    private static void Quiet(Present p)
    {
        if (p.Touch != null) Object.Destroy(p.Touch.gameObject);
        if (p.Shimmer != null) Object.Destroy(p.Shimmer);
        if (p.Beam != null) Object.Destroy(p.Beam.gameObject);
        if (p.BeamLook != null) Object.Destroy(p.BeamLook);
        if (p.Chute != null) Object.Destroy(p.Chute.gameObject);
        p.Touch = null;
        p.Shimmer = null;
        p.Beam = p.Chute = null;
        p.BeamLook = null;
    }

    private static void Remove(Present p)
    {
        Quiet(p);
        if (p.Root != null) Object.Destroy(p.Root);
    }

    internal static void End()
    {
        foreach (var p in All.Values) Remove(p);
        foreach (var (go, _) in Words) if (go != null) Object.Destroy(go);
        All.Clear();
        Words.Clear();
    }

#if DEBUG
    /// <summary>The closest present that lies on the ground.</summary>
    internal static Drop? Nearest(Vector3 to) => All.Values.Where(p => p.Down && p.OpenedAt < 0f).OrderBy(p => (p.Drop.To - to).sqrMagnitude).FirstOrDefault()?.Drop;

    internal static string Describe() => $"{All.Count} present(s), {Landed} on the ground" + string.Concat(All.Values.Select(p =>
        FormattableString.Invariant($"\n  {(p.Drop.Chute ? "parachute" : "thrown")} {(p.OpenedAt >= 0f ? "opening" : p.Down ? "down" : "falling")} at {p.Root.transform.position.x:0.0} {p.Root.transform.position.y:0.0} {p.Root.transform.position.z:0.0}, prompt {(p.Touch != null && p.Touch.enabled ? "on" : "off")}")));
#endif
}
