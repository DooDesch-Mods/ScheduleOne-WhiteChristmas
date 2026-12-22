using System.Collections;
using System.Diagnostics;
using Il2CppScheduleOne.GameTime;
using UnityEngine.Rendering;

namespace WhiteChristmas.Festive;

/// <summary>
/// Fairy lights through the town: sagging strings between street lamps and power poles, along flat eaves, and spirals
/// around the poles by the town square. Built once from the map, a slice per frame. Owns _WC_LightsOn.
/// </summary>
internal static class Lights
{
    private const float Cell = 64f, BudgetMs = 0.25f;
    private const float Shortest = 6f, Longest = 26f, Clearance = 4.5f;
    private const float BulbSpacing = 0.45f, CableRadius = 0.012f;
    private const int MostStrings = 3;
    private const float SquareRadius = 45f;
    private static readonly Vector2 Square = new(44f, 31f);

    // Warm colours; white appears twice so the strings stay mostly warm.
    private static readonly Color[] Colours =
    {
        new(1f, 0.72f, 0.40f), new(1f, 0.14f, 0.07f), new(1f, 0.52f, 0.10f),
        new(1f, 0.72f, 0.40f), new(0.16f, 0.80f, 0.24f), new(0.24f, 0.45f, 1f),
    };

    private sealed class Pole
    {
        internal Vector3 Base, Top;
        internal float Thick, Height;
        internal readonly List<Vector3> Links = new();
    }

    private sealed class Builder
    {
        internal readonly List<Vector3> CableVerts = new(), BulbVerts = new();
        internal readonly List<int> CableTris = new(), BulbTris = new();
        internal readonly List<Vector2> Uv = new(), Uv2 = new();
        internal readonly List<Color> Colours = new();
    }

    private static readonly List<Pole> Poles = new();
    private static readonly Dictionary<(int, int), Builder> Cells = new();
    private static readonly List<GameObject> Made = new();
    private static readonly List<Mesh> Meshes = new();
    private static readonly List<Vector3> Eaves = new();
    private static readonly Stopwatch Watch = new();
    private static Material? _cable, _bulb;
    private static IEnumerator? _job;
    private static float _on, _nextClock;
    private static bool _night, _first;
    private static int _spans, _eaveRuns, _spirals, _bulbs;
    private static int _mask;

    internal static void Begin()
    {
        _mask = LayerMask.GetMask("Default", "Terrain");
        _spans = _eaveRuns = _spirals = _bulbs = 0;
        _first = true;
        _nextClock = 0;
        _bulb = Bundle.Material("WhiteChristmas/Glow");
        _bulb.SetFloat("_Blink", 0.45f);
        _cable = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WC cable", hideFlags = HideFlags.HideAndDontSave };
        _cable.SetColor("_BaseColor", new Color(0.02f, 0.03f, 0.02f));
        _cable.SetFloat("_Smoothness", 0.1f);
        // The clock runs without the strings too, the tree goes by it.
        _job = Options.Lights ? Build() : null;
    }

    internal static void Tick()
    {
        Clock();
        if (_job == null) return;
        Watch.Restart();
        if (!_job.MoveNext()) _job = null;
    }

    private static void Clock()
    {
        if (Time.unscaledTime >= _nextClock && NetworkSingleton<TimeManager>.InstanceExists)
        {
            _nextClock = Time.unscaledTime + 0.5f;
            int time = NetworkSingleton<TimeManager>.Instance.CurrentTime;
            float sky = Snow.WinterDays.Sky(time / 100 + time % 100 / 60f);
            _night = sky >= 17.5f || sky < 6.5f;
            if (_first) { _first = false; _on = _night ? 1f : 0f; }
        }
        _on = Mathf.MoveTowards(_on, _night ? 1f : 0f, Time.deltaTime * 0.25f);
        Shader.SetGlobalFloat("_WC_LightsOn", _on);
    }

    private static bool Spent => Watch.Elapsed.TotalMilliseconds >= BudgetMs;

    private static IEnumerator Build()
    {
        var root = GameObject.Find("Map");
        if (root == null) { Core.Log.Warning("lights: there is no Map object, so there are no fairy lights"); yield break; }

        var open = new Stack<Transform>();
        open.Push(root.transform);
        while (open.Count > 0)
        {
            if (Spent) yield return null;
            var t = open.Pop();
            if (t == null || !t.gameObject.activeSelf) continue;
            string name = t.name;
            if (name.StartsWith("StreetLight", StringComparison.Ordinal) || name.StartsWith("UtilityPole", StringComparison.Ordinal)
                || name.StartsWith("SmallUtilityPole", StringComparison.Ordinal) || name == "lamppost")
            {
                Measure(t);
                continue;
            }
            for (int i = 0; i < t.childCount; i++) open.Push(t.GetChild(i));
        }

        var pairs = new List<(float Length, Pole A, Pole B)>();
        for (int i = 0; i < Poles.Count; i++)
        {
            if (Spent) yield return null;
            for (int j = i + 1; j < Poles.Count; j++)
            {
                Vector3 d = Poles[j].Top - Poles[i].Top;
                float length = new Vector2(d.x, d.z).magnitude;
                if (length >= Shortest && length <= Longest && Mathf.Abs(d.y) <= 4f) pairs.Add((length, Poles[i], Poles[j]));
            }
        }
        // Shortest first, so neighbours along a street win over long diagonals.
        pairs.Sort((x, y) => x.Length.CompareTo(y.Length));
        foreach (var (length, a, b) in pairs)
        {
            if (Spent) yield return null;
            if (!Free(a, b.Top) || !Free(b, a.Top)) continue;
            float sag = Mathf.Clamp(length * 0.045f, 0.2f, 1.1f);
            if (!Clear(a.Top, b.Top, sag) && !Clear(a.Top, b.Top, sag *= 0.4f)) continue;
            a.Links.Add(b.Top - a.Top);
            b.Links.Add(a.Top - b.Top);
            String(a.Top, b.Top, sag);
            _spans++;
        }

        foreach (var pole in Poles)
        {
            if (new Vector2(pole.Base.x - Square.x, pole.Base.z - Square.y).sqrMagnitude <= SquareRadius * SquareRadius) Spiral(pole);
            for (int k = 0; k < 8; k++)
            {
                if (Spent) yield return null;
                Eave(pole, Quaternion.Euler(0, k * 45f, 0) * Vector3.forward);
            }
        }

        foreach (var (key, builder) in Cells)
        {
            Place(key, builder);
            yield return null;
        }
        Cells.Clear();
        Core.Log.Msg("lights: " + Describe());
    }

    private static void Measure(Transform t)
    {
        var at = t.position;
        float bottom = at.y, top = at.y + 6f, thick = 0.12f;
        var centre = at;
        var renderers = t.GetComponentsInChildren<MeshRenderer>(true);
        bool found = false;
        for (int i = 0; i < renderers.Length && !found; i++)
        {
            var r = renderers[i];
            if (r == null || !r.name.StartsWith("Pole", StringComparison.Ordinal)) continue;
            var b = r.bounds;
            if (b.size.y < 1f) continue;
            found = true;
            bottom = b.min.y;
            top = b.max.y;
            centre = b.center;
            thick = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) * 0.5f, 0.06f, 0.25f);
        }
        float hang = Mathf.Min(top - 0.2f, bottom + 7f);
        Poles.Add(new Pole { Base = new Vector3(centre.x, bottom, centre.z), Top = new Vector3(centre.x, hang, centre.z), Thick = thick, Height = top - bottom });
    }

    // A pole takes a few strings, and no two that leave in nearly the same direction.
    private static bool Free(Pole pole, Vector3 to)
    {
        if (pole.Links.Count >= MostStrings) return false;
        Vector3 dir = to - pole.Top;
        dir.y = 0;
        foreach (var link in pole.Links)
            if (Vector3.Angle(dir, new Vector3(link.x, 0, link.z)) < 40f) return false;
        return true;
    }

    // A parabola stands in for the catenary; at this little sag they look the same.
    private static Vector3 Hang(Vector3 a, Vector3 b, float sag, float t) => Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));

    private static bool Clear(Vector3 a, Vector3 b, float sag)
    {
        // The ends are trimmed, since they sit inside the poles' own colliders.
        float trim = Mathf.Min(0.2f, 0.7f / Vector3.Distance(a, b));
        const int steps = 6;
        Vector3 last = Hang(a, b, sag, trim);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 next = Hang(a, b, sag, Mathf.Lerp(trim, 1f - trim, i / (float)steps));
            if (Physics.Linecast(last, next, _mask, QueryTriggerInteraction.Ignore)) return false;
            last = next;
        }
        for (int i = 1; i <= 3; i++)
            if (Physics.Raycast(Hang(a, b, sag, i * 0.25f), Vector3.down, Clearance, _mask, QueryTriggerInteraction.Ignore)) return false;
        return true;
    }

    // Looks for a flat wall next to a pole and hangs a string under its roof edge, where that edge is level.
    private static void Eave(Pole pole, Vector3 dir)
    {
        var from = new Vector3(pole.Base.x, pole.Base.y + 4.8f, pole.Base.z) + dir * 0.6f;
        if (!Physics.Raycast(from, dir, out var wall, 14f, _mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(wall.normal.y) > 0.1f) return;
        Vector3 normal = new Vector3(wall.normal.x, 0, wall.normal.z).normalized, along = Vector3.Cross(Vector3.up, normal);
        foreach (var done in Eaves)
            if ((done - wall.point).sqrMagnitude < 64f) return;
        if (!Roof(wall.point, normal, pole.Base.y, out float roof)) return;

        float left = Reach(wall.point, normal, -along, pole.Base.y, roof), right = Reach(wall.point, normal, along, pole.Base.y, roof);
        if (left + right < 4f) return;
        Vector3 start = wall.point - along * left + normal * 0.08f, end = wall.point + along * right + normal * 0.08f;
        start.y = end.y = roof - 0.12f;
        int pieces = Mathf.Max(1, Mathf.RoundToInt((left + right) / 1.6f));
        for (int i = 0; i < pieces; i++) String(Vector3.Lerp(start, end, i / (float)pieces), Vector3.Lerp(start, end, (i + 1f) / pieces), 0.12f);
        Eaves.Add(wall.point);
        _eaveRuns++;
    }

    private static bool Roof(Vector3 onWall, Vector3 normal, float ground, out float height)
    {
        var above = onWall - normal * 0.15f;
        above.y = ground + 16f;
        height = 0;
        if (!Physics.Raycast(above, Vector3.down, out var hit, 12f, _mask, QueryTriggerInteraction.Ignore)) return false;
        height = hit.point.y;
        return height >= ground + Clearance + 0.3f;
    }

    // How far the wall goes on from a point with the same face and the same roof height.
    private static float Reach(Vector3 from, Vector3 normal, Vector3 along, float ground, float roof)
    {
        float reach = 0;
        for (float s = 0.5f; s <= 6f; s += 0.5f)
        {
            Vector3 p = from + along * s;
            if (!Physics.Raycast(p + normal * 0.5f, -normal, out var hit, 0.8f, _mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.distance - 0.5f) > 0.12f) break;
            if (!Roof(p, normal, ground, out float height) || Mathf.Abs(height - roof) > 0.2f) break;
            reach = s;
        }
        return reach;
    }

    private static Builder At(Vector3 p)
    {
        var key = (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));
        if (!Cells.TryGetValue(key, out var builder)) Cells[key] = builder = new Builder();
        return builder;
    }

    private static void String(Vector3 a, Vector3 b, float sag)
    {
        var builder = At((a + b) * 0.5f);
        float length = Vector3.Distance(a, b);
        int segments = Mathf.Clamp(Mathf.CeilToInt(length), 2, 26);
        Vector3 last = a;
        for (int i = 1; i <= segments; i++)
        {
            Vector3 next = Hang(a, b, sag, i / (float)segments);
            Tube(builder, last, next);
            last = next;
        }
        int bulbs = Mathf.Max(1, Mathf.RoundToInt(length / BulbSpacing));
        for (int i = 0; i < bulbs; i++) Bulb(builder, Hang(a, b, sag, (i + 0.5f) / bulbs) + Vector3.down * 0.04f, 0.04f, i);
    }

    private static void Spiral(Pole pole)
    {
        var builder = At(pole.Base);
        float r = pole.Thick + 0.02f, high = Mathf.Min(pole.Height - 0.4f, 4.2f);
        const float pitch = 0.32f;
        float turns = (high - 0.4f) / pitch;
        if (turns < 2f) return;
        int count = Mathf.RoundToInt(turns * Mathf.Max(5f, 2f * Mathf.PI * r / 0.14f));
        Vector3 last = default;
        for (int i = 0; i <= count; i++)
        {
            float t = i / (float)count, angle = t * turns * 2f * Mathf.PI;
            Vector3 p = pole.Base + new Vector3(Mathf.Cos(angle) * r, Mathf.Lerp(0.4f, high, t), Mathf.Sin(angle) * r);
            if (i > 0) Tube(builder, last, p);
            Bulb(builder, p, 0.022f, i);
            last = p;
        }
        _spirals++;
    }

    // Three sides are enough for a cable a centimetre thick.
    private static void Tube(Builder to, Vector3 a, Vector3 b)
    {
        Vector3 dir = (b - a).normalized;
        Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.95f ? Vector3.up : Vector3.right).normalized, up = Vector3.Cross(side, dir);
        int first = to.CableVerts.Count;
        for (int k = 0; k < 3; k++)
        {
            float angle = k * 2f * Mathf.PI / 3f;
            Vector3 off = (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * CableRadius;
            to.CableVerts.Add(a + off);
            to.CableVerts.Add(b + off);
        }
        for (int k = 0; k < 3; k++)
        {
            int i = first + k * 2, j = first + (k + 1) % 3 * 2;
            to.CableTris.Add(i); to.CableTris.Add(j); to.CableTris.Add(i + 1);
            to.CableTris.Add(i + 1); to.CableTris.Add(j); to.CableTris.Add(j + 1);
        }
    }

    private static void Bulb(Builder to, Vector3 at, float radius, int index)
    {
        int first = to.BulbVerts.Count;
        float phase = Random.value;
        Color colour = Colours[index % Colours.Length];
        for (int k = 0; k < 4; k++)
        {
            to.BulbVerts.Add(at);
            to.Uv.Add(new Vector2(k == 0 || k == 3 ? -1 : 1, k < 2 ? -1 : 1));
            to.Uv2.Add(new Vector2(radius, phase));
            to.Colours.Add(colour);
        }
        to.BulbTris.Add(first); to.BulbTris.Add(first + 1); to.BulbTris.Add(first + 2);
        to.BulbTris.Add(first); to.BulbTris.Add(first + 2); to.BulbTris.Add(first + 3);
        _bulbs++;
    }

    private static void Place((int X, int Z) key, Builder from)
    {
        var cable = new Mesh { name = "WC cables", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        cable.vertices = from.CableVerts.ToArray();
        cable.triangles = from.CableTris.ToArray();
        cable.RecalculateNormals();
        cable.RecalculateBounds();
        Show($"WhiteChristmas cables {key.X} {key.Z}", cable, _cable!);

        var bulbs = new Mesh { name = "WC bulbs", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
        bulbs.vertices = from.BulbVerts.ToArray();
        bulbs.uv = from.Uv.ToArray();
        bulbs.uv2 = from.Uv2.ToArray();
        bulbs.colors = from.Colours.ToArray();
        bulbs.triangles = from.BulbTris.ToArray();
        bulbs.RecalculateBounds();
        // The quads are spread out in the shader, so the bounds of the centres are too tight.
        var bounds = bulbs.bounds;
        bounds.Expand(2f);
        bulbs.bounds = bounds;
        Show($"WhiteChristmas bulbs {key.X} {key.Z}", bulbs, _bulb!);
    }

    private static void Show(string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        Made.Add(go);
        Meshes.Add(mesh);
    }

    internal static string Describe() =>
        $"{Poles.Count} poles, {_spans} strings, {_eaveRuns} eaves, {_spirals} spirals, {_bulbs} bulbs, {Made.Count} meshes, on {_on:0.00}" + (_job != null ? ", still building" : "");

    internal static void End()
    {
        _job = null;
        foreach (var go in Made) if (go != null) Object.Destroy(go);
        foreach (var m in Meshes) if (m != null) Object.Destroy(m);
        Made.Clear(); Meshes.Clear(); Poles.Clear(); Cells.Clear(); Eaves.Clear();
        if (_cable != null) Object.Destroy(_cable);
        if (_bulb != null) Object.Destroy(_bulb);
        _cable = _bulb = null;
        _on = 0;
        Shader.SetGlobalFloat("_WC_LightsOn", 0f);
    }
}
