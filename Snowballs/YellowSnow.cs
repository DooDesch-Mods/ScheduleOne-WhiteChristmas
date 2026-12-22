using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Map.Infrastructure;
using WhiteChristmas.Snow;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// Yellow patches on the snow beside hydrants, dumpsters, bins, benches and lamp posts. Every machine lays them itself:
/// the spots come from the scene and the elapsed day, so all machines of a session agree.
/// </summary>
internal static class YellowSnow
{
    private const int Count = 40, RenderersPerFrame = 1500;
    private const float ScoopRange = 0.8f, SeenRange = 60f;
    private const int MostSeen = 16;

    private sealed class Patch
    {
        internal Vector3 Ground;
        internal float Radius, Heading;
    }

    private static readonly List<Patch> Patches = new();
    private static readonly List<Vector3> Spots = new();
    private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<MeshRenderer>? _renderers;
    private static Material? _yellow;
    private static int _at, _day;
    private static bool _collected;
    private static float _since, _next;

    /// <summary>The local player took snow out of a patch.</summary>
    internal static event Action? Scooped;

    internal static Material Material
    {
        get
        {
            if (_yellow != null) return _yellow;
            _yellow = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WC yellow snow", hideFlags = HideFlags.HideAndDontSave };
            _yellow.SetColor("_BaseColor", new Color(0.93f, 0.78f, 0.16f));
            _yellow.SetFloat("_Smoothness", 0.3f);
            return _yellow;
        }
    }

    internal static void Begin()
    {
        _collected = false;
        _renderers = null;
        _at = 0;
        _day = int.MinValue;
        _since = Time.time;
        _next = 0;
        Spots.Clear();
    }

    internal static void Tick()
    {
        // The map's objects need a moment after the load.
        if (Time.time - _since < 3f || !NetworkSingleton<TimeManager>.InstanceExists) return;
        if (!_collected) { Collect(); return; }
        if (Time.time < _next) return;
        _next = Time.time + 1f;
        int day = NetworkSingleton<TimeManager>.Instance.ElapsedDays;
        if (day != _day) Lay(day);
        Publish(PlayerSingleton<PlayerCamera>.Instance.transform.position);
    }

    // The snow's own shader draws the patches, so they follow its shape, its tracks and its light.
    private static void Publish(Vector3 cam)
    {
        var near = Patches.Where(p => (p.Ground - cam).sqrMagnitude < SeenRange * SeenRange).OrderBy(p => (p.Ground - cam).sqrMagnitude).Take(MostSeen).ToList();
        var at = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector4>(MostSeen);
        for (int i = 0; i < near.Count; i++) at[i] = new Vector4(near[i].Ground.x, near[i].Ground.z, near[i].Radius, near[i].Heading);
        var cmd = new UnityEngine.Rendering.CommandBuffer { name = "WC yellow" };
        cmd.SetGlobalVectorArray("_WC_Yellow", at);
        cmd.SetGlobalFloat("_WC_YellowCount", near.Count);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
    }

    // Looks through the scene's renderers a slice per frame.
    private static void Collect()
    {
        if (_renderers == null)
        {
            _renderers = Object.FindObjectsOfType<MeshRenderer>();
            var lamps = Object.FindObjectsOfType<StreetLight>();
            foreach (var lamp in lamps) AddSpot(lamp.transform.position);
            return;
        }
        int end = Mathf.Min(_renderers.Length, _at + RenderersPerFrame);
        for (; _at < end; _at++)
        {
            var r = _renderers[_at];
            if (r == null) continue;
            string name = r.name.ToLowerInvariant();
            if (name.Contains("hydrant") || name.Contains("dumpster") || name.Contains("trashcan") || name.Contains("trash can")
                || name.Contains("trash bin") || name.Contains("bench"))
                AddSpot(r.bounds.center);
        }
        if (_at < _renderers.Length) return;
        _renderers = null;
        _collected = true;
        // The order of the scene search differs between machines, the order by position does not.
        Spots.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
        if (Spots.Count == 0) Core.Log.Warning("yellow snow: no hydrant, bin, bench or lamp post was found, there are no patches");
        else Core.Log.Msg($"yellow snow: {Spots.Count} spots on the map");
    }

    // Parts and detail levels of one object count once.
    private static void AddSpot(Vector3 at)
    {
        foreach (var s in Spots)
            if ((s.x - at.x) * (s.x - at.x) + (s.z - at.z) * (s.z - at.z) < 4f) return;
        Spots.Add(at);
    }

    private static void Lay(int day)
    {
        _day = day;
        Clear();
        var order = Enumerable.Range(0, Spots.Count).ToArray();
        var pick = new System.Random(unchecked(day * 7919 + 17));
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = pick.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        int ground = LayerMask.GetMask("Default", "Terrain");
        foreach (int index in order)
        {
            if (Patches.Count >= Count) break;
            // A generator per spot, so one spot that fails does not move the others.
            var random = new System.Random(unchecked(day * 7919 + index * 31));
            float angle = (float)random.NextDouble() * Mathf.PI * 2f, away = 0.55f + (float)random.NextDouble() * 0.55f;
            Vector3 from = Spots[index] + new Vector3(Mathf.Cos(angle) * away, 0.6f, Mathf.Sin(angle) * away);
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 12f, ground, QueryTriggerInteraction.Ignore)) continue;
            if (hit.normal.y < 0.85f || !Tracks.UnderOpenSky(hit.point)) continue;
            Patches.Add(new Patch { Ground = hit.point, Radius = 0.26f + (float)random.NextDouble() * 0.16f, Heading = (float)random.NextDouble() * 6.28f });
        }
        Core.Log.Msg($"yellow snow: {Patches.Count} patches for day {day}");
    }

    /// <summary>Whether snow scooped at this point is yellow.</summary>
    internal static bool Near(Vector3 at)
    {
        foreach (var p in Patches)
        {
            float x = p.Ground.x - at.x, z = p.Ground.z - at.z;
            if (x * x + z * z <= ScoopRange * ScoopRange && Mathf.Abs(p.Ground.y - at.y) < 1.2f) return true;
        }
        return false;
    }

    internal static void TellScooped() => Scooped?.Invoke();

    internal static bool Nearest(Vector3 from, out Vector3 at)
    {
        at = default;
        float best = float.MaxValue;
        foreach (var p in Patches)
        {
            float d = (p.Ground - from).sqrMagnitude;
            if (d >= best) continue;
            best = d;
            at = p.Ground;
        }
        return best < float.MaxValue;
    }

    internal static string Describe() => Nearest(Player.Local.PlayerBasePosition, out var at)
        ? $"{Patches.Count} patches, the nearest is at {at}, {Vector3.Distance(at, Player.Local.PlayerBasePosition):0.0} m away"
        : $"no patches ({Spots.Count} spots)";

    private static void Clear()
    {
        Patches.Clear();
        Shader.SetGlobalFloat("_WC_YellowCount", 0f);
    }

    internal static void End()
    {
        Clear();
        Spots.Clear();
        _renderers = null;
        _collected = false;
    }
}
