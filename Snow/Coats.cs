using System.Runtime.InteropServices;
using Il2CppScheduleOne.Vehicles;
using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>
/// Snow on everything that stands on the ground. A second renderer draws the model's own mesh once more, as slabs of
/// snow on all faces that look at the sky; the shader leaves out what is covered. An extra material on the model itself
/// would not do: Unity draws only its last part again, and nothing at all when the model is in a static batch.
/// </summary>
internal static class Coats
{
    private const float SlabDistance = 45f, Slack = 6f, SmallDistance = 60f, MiddleDistance = 130f;
    private const int PerFrame = 500, DressedPerFrame = 25, SkySize = 1024;

    private enum Look : byte { None, Far, Slab }

    private sealed class Coat
    {
        internal MeshRenderer Renderer = null!;
        internal MeshRenderer? Snow;
        internal Transform? Moves;
        internal Vector3 At;
        internal float Reach;
        internal int Kind, Parts = 1;
        internal Look Now;
    }

    private static readonly List<Coat> All = new();
    private static readonly Material[] Slabs = new Material[4];
    private static Material? _far;
    private static int _next, _covered, _failed;
    private static Transform? _world;
    private static System.Reflection.MethodInfo? _setBatch;

    // Thickness for small props, furniture, walls and roofs, and cars.
    private static readonly float[] Depths = { 0.03f, 0.055f, 0.1f, 0.035f };

    internal static void Begin(List<HeightMap.Surface> surfaces, HeightMap map, Material capture)
    {
        _far = Bundle.Material("WhiteChristmas/CoatFar");
        for (int i = 0; i < Slabs.Length; i++)
        {
            Slabs[i] = Bundle.Material("WhiteChristmas/Coat");
            Slabs[i].SetFloat("_Depth", Depths[i]);
            if (i == 3) Slabs[i].SetFloat("_Flat", 0.72f); // the doors of a car stay clean
        }
        float[] sky = ReadSky(map, capture);
        _covered = _failed = 0;
        _world = new GameObject("WhiteChristmas Batch Space").transform;
        _setBatch = HarmonyLib.AccessTools.Method(typeof(Renderer), "SetStaticBatchInfo");
        if (_setBatch == null) Core.Log.Error("snow: Renderer.SetStaticBatchInfo is missing, buildings stay without snow");
        var coarse = Coarse();
        foreach (var s in surfaces)
        {
            if (!s.Coat || s.Renderer == null) continue;
            if (coarse.Contains(s.Renderer.GetInstanceID())) continue;
            if (Covered(s, sky, map.Rect)) { _covered++; continue; }
            float wide = Mathf.Max(s.Max.x - s.Min.x, s.Max.z - s.Min.z), thin = Mathf.Min(s.Max.x - s.Min.x, s.Max.z - s.Min.z);
            Add(s.Renderer, (s.Min + s.Max) * 0.5f, wide * 0.7f, wide < 0.8f || thin < 0.2f ? 0 : wide < 4f ? 1 : 2, null);
        }
        _coarse = coarse;
        Cars.Clear();
        _nextCars = 0;
    }

    private static readonly HashSet<int> Cars = new();
    private static HashSet<int> _coarse = new();
    private static float _nextCars;

    // Cars appear during the game: bought ones, and the traffic.
    private static void FindCars()
    {
        if (Time.unscaledTime < _nextCars) return;
        _nextCars = Time.unscaledTime + 2f;
        // Searching the scene for them takes a tenth of a second.
        if (!NetworkSingleton<VehicleManager>.InstanceExists) return;
        foreach (var car in NetworkSingleton<VehicleManager>.Instance.AllVehicles)
        {
            if (car == null || !Cars.Add(car.GetInstanceID())) continue;
            foreach (var group in car.GetComponentsInChildren<LODGroup>(true)) SplitLevels(group, new HashSet<int>(), _coarse);
            foreach (var wheel in car.GetComponentsInChildren<Wheel>(true))
                foreach (var part in wheel.GetComponentsInChildren<MeshRenderer>(true)) _coarse.Add(part.GetInstanceID());
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>())
            {
                string n = r.gameObject.name.ToLowerInvariant();
                var mat = r.sharedMaterial;
                if (mat == null || !r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || mat.renderQueue > 2600 || _coarse.Contains(r.GetInstanceID())
                    || n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre") || n.Contains("light") || n.Contains("coat")) continue;
                Add(r, r.bounds.center, 3f, 3, r.transform);
            }
        }
    }

    private static void Add(MeshRenderer r, Vector3 at, float reach, int kind, Transform? moves) =>
        All.Add(new Coat { Renderer = r, At = at, Reach = reach, Kind = kind, Moves = moves });

    // The simpler stand-ins of models with levels of detail; snow lies on the finest one only.
    private static HashSet<int> Coarse()
    {
        HashSet<int> fine = new(), coarse = new();
        foreach (var group in Object.FindObjectsOfType<LODGroup>()) SplitLevels(group, fine, coarse);
        coarse.ExceptWith(fine);
        return coarse;
    }

    private static void SplitLevels(LODGroup group, HashSet<int> fine, HashSet<int> coarse)
    {
        var levels = group.GetLODs();
        for (int i = 0; i < levels.Length; i++)
        {
            var renderers = levels[i].renderers;
            for (int j = 0; renderers != null && j < renderers.Length; j++)
                if (renderers[j] != null) (i == 0 ? fine : coarse).Add(renderers[j].GetInstanceID());
        }
    }

    // The lowest sky height around each of 1024 x 1024 spots, so that a model counts as covered only when all of it is.
    private static float[] ReadSky(HeightMap map, Material capture)
    {
        var a = HeightMap.Make("sky a", SkySize, 0, FilterMode.Point, RenderTextureFormat.RFloat);
        var b = HeightMap.Make("sky b", SkySize, 0, FilterMode.Point, RenderTextureFormat.RFloat);
        var cmd = new CommandBuffer { name = "WC sky" };
        try
        {
            HeightMap.SetArea(cmd, map.Rect, SkySize * 2);
            HeightMap.Filter(cmd, capture, map.Sky, a, 2, new Vector4(2, 1, 0, 0));
            HeightMap.Filter(cmd, capture, a, b, 2, new Vector4(2, 0, 1, 0));
            Graphics.ExecuteCommandBuffer(cmd);
            return HeightMap.Read(b);
        }
        finally
        {
            cmd.Release();
            HeightMap.Drop(a, b);
        }
    }

    private static bool Covered(HeightMap.Surface s, float[] sky, Vector4 rect)
    {
        int x0 = Spot(s.Min.x - rect.x), x1 = Spot(s.Max.x - rect.x), z0 = Spot(s.Min.z - rect.y), z1 = Spot(s.Max.z - rect.y);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                if (sky[z * SkySize + x] < s.Max.y + 0.3f) return false;
        return true;

        int Spot(float m) => Mathf.Clamp((int)(m * rect.w * SkySize), 0, SkySize - 1);
    }

    /// <summary>Goes through the models in turns and gives each the look for its distance.</summary>
    internal static void Tick(Vector3 cam)
    {
        FindCars();
        if (All.Count == 0) return;
        int dressed = 0;
        for (int i = 0; i < PerFrame && i < All.Count; i++)
        {
            _next = (_next + 1) % All.Count;
            var c = All[_next];
            if (c.Renderer == null) { All[_next] = All[^1]; All.RemoveAt(All.Count - 1); if (All.Count == 0) return; continue; }
            Vector3 at = c.Moves != null ? c.Moves.position : c.At;
            float d = Mathf.Max(0, (at - cam).magnitude - c.Reach);
            var want = d > (c.Reach < 1.1f ? SmallDistance : c.Reach < 3.1f ? MiddleDistance : 9999f) ? Look.None : d < SlabDistance + (c.Now == Look.Slab ? Slack : 0) ? Look.Slab : Look.Far;
            if (want == c.Now) continue;
            Dress(c, want);
            if (++dressed == DressedPerFrame) return;
        }
    }

    private static void Dress(Coat c, Look look)
    {
        c.Now = look;
        if (look == Look.None) { if (c.Snow != null) c.Snow.gameObject.SetActive(false); return; }
        if (c.Snow == null)
        {
            try { c.Snow = Double(c); }
            catch (Exception e)
            {
                if (_failed++ == 0) Core.Log.Warning($"snow: {c.Renderer.name} gets no snow: {e.Message}");
            }
            if (c.Snow == null) { All.Remove(c); return; }
        }
        else c.Snow.gameObject.SetActive(true);
        var material = look == Look.Slab ? Slabs[c.Kind] : _far!;
        var all = new Material[c.Parts];
        for (int i = 0; i < all.Length; i++) all[i] = material;
        c.Snow.sharedMaterials = all;
    }

    // A renderer below the model, so that it disappears and moves with it.
    private static MeshRenderer? Double(Coat c)
    {
        var from = c.Renderer;
        var mesh = from.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null) return null;
        bool batched = from.isPartOfStaticBatch;
        if (batched && _setBatch == null) return null;
        var go = new GameObject("WhiteChristmas coat") { layer = from.gameObject.layer };
        go.transform.SetParent(from.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.lightProbeUsage = LightProbeUsage.Off;
        int parts = Mathf.Max(1, from.sharedMaterials.Length);
        c.Parts = batched ? parts : Mathf.Min(parts, mesh.subMeshCount);
        if (!batched) return r;
        // A batched model is a range of parts in one large mesh, whose corners are in the space of the batch root.
        _setBatch!.Invoke(r, new object[] { from.subMeshStartIndex, c.Parts });
        var root = from.staticBatchRootTransform;
        r.staticBatchRootTransform = root != null ? root : _world;
        r.bounds = from.bounds;
        return r;
    }

    internal static string Describe() =>
        $"{All.Count} models carry snow ({All.Count(c => c.Now == Look.Slab)} thick, {All.Count(c => c.Now == Look.Far)} thin), {_covered} are covered, {_failed} failed";

    /// <summary>The largest flat models that count as things and not as ground.</summary>
    internal static string Flats(Vector3 near) => string.Join("\n", All.Where(c => c.Renderer != null && c.Moves == null && c.Renderer.bounds.size.y < 1.5f && (c.At - near).magnitude < 90f + c.Reach)
        .OrderByDescending(c => c.Renderer.bounds.size.x * c.Renderer.bounds.size.z).Take(40)
        .Select(c => $"{c.Renderer.name} | {c.Renderer.sharedMaterial.name} | {c.Renderer.bounds.size} at {c.At}"));

    /// <summary>Everything drawn around a spot, with what the snow makes of it.</summary>
    internal static string Around(Vector3 spot, float range, List<HeightMap.Surface> surfaces)
    {
        var known = new Dictionary<int, string>();
        foreach (var s in surfaces) if (s.Renderer != null) known[s.Renderer.GetInstanceID()] = (s.Ground ? "ground " : "") + (s.Coat ? "coat " : "") + (s.Stops ? "stops" : "");
        return string.Join("\n", Object.FindObjectsOfType<MeshRenderer>().Where(r => r.enabled && r.bounds.SqrDistance(spot) < range * range && r.bounds.size.magnitude < 60f)
            .Select(r => $"{r.name} < {r.transform.parent?.name} | {r.sharedMaterial?.name} | {r.bounds.center} {r.bounds.size} | {(known.TryGetValue(r.GetInstanceID(), out var k) ? k : "-")}"));
    }

    internal static void End()
    {
        foreach (var c in All) if (c.Snow != null) Object.Destroy(c.Snow.gameObject);
        All.Clear();
        if (_world != null) Object.Destroy(_world.gameObject);
        _world = null;
    }
}
