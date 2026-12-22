using DooDesch.Localization;
using Il2CppScheduleOne.Interaction;
using WhiteChristmas.Gifts;
using WhiteChristmas.Snow;

namespace WhiteChristmas.Tree;

/// <summary>
/// The big Christmas tree in the basin of the town square fountain, built from the game's own pine. Pure looks, the
/// same on every machine; only what is done with the gifts goes through <see cref="GiftService"/>.
/// </summary>
internal static class BigTree
{
    private const string FountainPath = "Map/Hyland Point/Region_Downtown/TownCenter/Fountain";
    private const float Reach = 5.2f, Height = 16.2f, FootAboveGround = 0.6f, RimRadius = 3.12f;
    private const int Bands = 28, Sectors = 16, Tries = 30;

    // Ground level at the middle of the basin.
    private static readonly Vector3 Centre = new(44f, 0.12f, 31f);

    internal static Vector3 Position => Centre;
    internal static bool Standing => _root != null;

    private static GameObject? _root;
    private static float _next;
    private static int _tries;
    private static string _source = "none";
    private static readonly List<(Renderer Renderer, bool Was)> Hidden = new();
    private static readonly List<(GameObject Go, bool Was)> Switched = new();
    private static LODGroup? _lod;
    private static bool _lodWas;

    // One copy of the pine: how much of the full width and height, its turn and its lift.
    private static readonly (float Wide, float Tall, float Turn, float Lift)[] Copies =
        { (1f, 1f, 0f, 0f), (0.84f, 0.9f, 47f, 0.1f), (0.62f, 0.97f, 133f, 0.3f) };

    internal static void Begin()
    {
        _tries = 0;
        _next = 0f;
        Parcels.Begin();
#if DEBUG
        Debugging.DevConsole.Add("tree", "describes the tree and its parcels", _ => Describe());
#endif
    }

    internal static void Tick()
    {
        if (_root == null)
        {
            if (_tries < Tries && Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + 2f;
                if (!Build() && ++_tries == Tries) Core.Log.Error("tree: giving up, there is no tree until the next load");
            }
            return;
        }
        Ornaments.Tick();
        Parcels.Tick();
        Note.Tick();
    }

    internal static void End()
    {
        Parcels.End();
        Note.End();
        Ornaments.End();
        foreach (var (renderer, was) in Hidden) if (renderer != null) renderer.enabled = was;
        foreach (var (go, was) in Switched) if (go != null) go.SetActive(was);
        if (_lod != null) _lod.enabled = _lodWas;
        Hidden.Clear();
        Switched.Clear();
        _lod = null;
        if (_root != null) Object.Destroy(_root);
        _root = null;
        Make.End();
    }

    private static bool Build()
    {
        var fountain = GameObject.Find(FountainPath);
        if (fountain == null) { Core.Log.Warning("tree: the town square fountain is not there yet"); return false; }
        var pine = FindPine();
        if (pine == null) { Core.Log.Warning("tree: no pine to build from yet"); return false; }
        var source = pine.GetComponent<MeshFilter>().sharedMesh;
        _source = $"{source.name} from {pine.gameObject.name}, readable {source.isReadable}, static batched {pine.isPartOfStaticBatch}";

        var root = new GameObject("WhiteChristmas big tree");
        root.transform.position = Centre + Vector3.up * FootAboveGround;
        _root = root;

        var bounds = source.bounds;
        float wide = Reach / Mathf.Max(bounds.extents.x, bounds.extents.z), tall = Height / bounds.max.y;
        var materials = Materials(pine);
        var places = new List<Matrix4x4>();
        foreach (var copy in Copies)
        {
            var go = Make.Node("pine", root.transform, new Vector3(0f, copy.Lift, 0f));
            var scale = new Vector3(wide * copy.Wide, tall * copy.Tall, wide * copy.Wide);
            var turn = Quaternion.Euler(0f, copy.Turn, 0f);
            go.transform.localRotation = turn;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = source;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            places.Add(Matrix4x4.TRS(new Vector3(0f, copy.Lift, 0f), turn, scale));
        }

        Mound(root.transform);
        Shape(source, places, bounds, wide, tall, materials[^1].GetTexture("_BaseMap"));
        Hide(fountain.transform);
        Rim(root.transform);
        Core.Log.Msg($"tree: stands, built from {_source}; {Ornaments.Bulbs} bulbs, {Ornaments.Hung} baubles, {Hidden.Count} fountain renderers hidden");
        Parcels.Sync(false);
        return true;
    }

    // The widest pine that has a mesh of its own, not one melted into a static batch.
    private static MeshRenderer? FindPine()
    {
        MeshRenderer? best = null;
        float score = float.MinValue;
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (r == null || r.isPartOfStaticBatch) continue;
            string name = r.gameObject.name;
            if (!name.StartsWith("tree_Pine_L", StringComparison.OrdinalIgnoreCase) || !name.Contains("LOD0")) continue;
            var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) continue;
            float s = mesh.bounds.extents.x + (mesh.isReadable ? 100f : 0f);
            if (s > score) { score = s; best = r; }
        }
        return best;
    }

    private static Material[] Materials(MeshRenderer pine)
    {
        var originals = pine.sharedMaterials;
        var result = new Material[originals.Length];
        for (int i = 0; i < result.Length; i++)
        {
            Texture? texture = null;
            foreach (string name in new[] { "_Albedo", "_BaseMap", "_MainTex" })
                if (originals[i] != null && originals[i].HasProperty(name) && (texture = originals[i].GetTexture(name)) != null) break;
            if (texture == null) Core.Log.Warning("tree: the pine has a material without a texture, slot " + i);
            var m = Make.Own(Firs.Fir(texture, false), "tree needles " + i);
            // Less snow than the forest, so the tree stays green under its lights.
            m.SetFloat("_Load", 0.35f);
            // Little wind, or the branches swing away from the baubles.
            m.SetFloat("_Sway", 0.2f);
            result[i] = m;
        }
        return result;
    }

    // Measures how far the branches reach per height and direction, so the decoration follows them.
    private static void Shape(Mesh source, List<Matrix4x4> places, Bounds bounds, float wide, float tall, Texture? needles)
    {
        float bottom = 2.55f * tall, top = bounds.max.y * tall;
        var points = new List<Vector3>();
        if (source.isReadable)
        {
            var vertices = source.vertices;
            // The last part of the pine mesh is its branches, the one before is the trunk.
            var indices = source.GetTriangles(source.subMeshCount - 1);
            var used = new HashSet<int>();
            for (int i = 0; i < indices.Length; i++) used.Add(indices[i]);
            float low = float.MaxValue;
            foreach (int i in used) low = Mathf.Min(low, vertices[i].y);
            bottom = low * tall;
            foreach (var p in OnNeedles(vertices, source.uv, indices, needles))
                foreach (var place in places) points.Add(place.MultiplyPoint3x4(p));
            if (points.Count == 0)
            {
                Core.Log.Warning("tree: the needles of the pine cannot be found in its picture, the baubles hang at the corners of the branches");
                foreach (var place in places)
                    foreach (int i in used) points.Add(place.MultiplyPoint3x4(vertices[i]));
            }
        }
        else Core.Log.Warning("tree: the pine mesh cannot be read, decorating a cone around it");

        float Cone(float y) => 0.25f + Reach * 0.9f * Mathf.Clamp01(1f - (y - bottom) / (top - bottom));
        var reach = new float[Bands, Sectors];
        int Band(float y) => Mathf.Clamp((int)((y - bottom) / (top - bottom) * Bands), 0, Bands - 1);
        int Sector(float x, float z) => (int)(Mathf.Repeat(Mathf.Atan2(z, x), Mathf.PI * 2f) / (Mathf.PI * 2f) * Sectors) % Sectors;
        foreach (var p in points)
        {
            int b = Band(p.y), s = Sector(p.x, p.z);
            reach[b, s] = Mathf.Max(reach[b, s], new Vector2(p.x, p.z).magnitude);
        }
        for (int b = 0; b < Bands; b++)
            for (int s = 0; s < Sectors; s++)
                if (reach[b, s] <= 0f) reach[b, s] = Cone(bottom + (b + 0.5f) / Bands * (top - bottom));

        float Radius(float y, float angle)
        {
            float h = Mathf.Clamp((y - bottom) / (top - bottom) * Bands - 0.5f, 0f, Bands - 1.001f);
            float a = Mathf.Repeat(angle / (Mathf.PI * 2f) * Sectors - 0.5f, Sectors);
            int b = (int)h, s = (int)a % Sectors, t = (s + 1) % Sectors;
            float along = a - Mathf.Floor(a);
            return Mathf.Lerp(Mathf.Lerp(reach[b, s], reach[b, t], along), Mathf.Lerp(reach[b + 1, s], reach[b + 1, t], along), h - b);
        }

        List<Vector3>? tips = null;
        if (points.Count > 0)
        {
            tips = points.Where(p => new Vector2(p.x, p.z).magnitude > 0.8f * reach[Band(p.y), Sector(p.x, p.z)]).ToList();
            if (tips.Count == 0) tips = null;
        }
        Ornaments.Build(_root!.transform, Radius, tips, bottom, top);
    }

    // The branches are large cards with mostly empty corners: these are points where the picture shows needles.
    private static List<Vector3> OnNeedles(Vector3[] vertices, Vector2[] uv, int[] indices, Texture? picture)
    {
        const int size = 256;
        var found = new List<Vector3>();
        if (picture == null || uv.Length != vertices.Length) return found;
        var rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32);
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var before = RenderTexture.active;
        try
        {
            Graphics.Blit(picture, rt);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
            tex.Apply(false, false);
            Color32[] pixels = tex.GetPixels32();
            var random = new System.Random(2412);
            for (int i = 0; i + 2 < indices.Length; i += 3)
                for (int k = 0; k < 8; k++)
                {
                    float a = (float)random.NextDouble(), b = (float)random.NextDouble();
                    if (a + b > 1f) { a = 1f - a; b = 1f - b; }
                    int p = indices[i], q = indices[i + 1], r = indices[i + 2];
                    var at = uv[p] + (uv[q] - uv[p]) * a + (uv[r] - uv[p]) * b;
                    if (Mathf.Repeat(at.x, 1f) <= 0.667f) continue;
                    int x = (int)(Mathf.Repeat(at.x, 1f) * size) % size, y = (int)(Mathf.Repeat(at.y, 1f) * size) % size;
                    if (pixels[y * size + x].a < 150) continue;
                    found.Add(vertices[p] + (vertices[q] - vertices[p]) * a + (vertices[r] - vertices[p]) * b);
                }
        }
        finally
        {
            RenderTexture.active = before;
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
        return found;
    }

    // Snow fills the basin around the trunk, where the water was.
    private static void Mound(Transform tree)
    {
        const int rings = 8, around = 40;
        const float radius = 2.85f;
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int r = 0; r <= rings; r++)
            for (int a = 0; a <= around; a++)
            {
                float s = (float)r / rings, angle = Mathf.PI * 2f * (a % around) / around;
                float x = Mathf.Cos(angle) * s * radius, z = Mathf.Sin(angle) * s * radius;
                float bump = (Mathf.PerlinNoise(x * 1.3f + 11f, z * 1.3f + 4f) - 0.5f) * 0.14f * (1f - s * s);
                // Heights relative to the tree's foot: above the pedestal in the middle, below the rim outside.
                v.Add(new Vector3(x, Mathf.Lerp(0.4f, 0.04f, s * s) + bump, z));
            }
        for (int r = 0; r < rings; r++)
            for (int a = 0; a < around; a++)
            {
                int i = r * (around + 1) + a, j = i + around + 1;
                t.Add(i); t.Add(j + 1); t.Add(j); t.Add(i); t.Add(i + 1); t.Add(j + 1);
            }
        Make.Show("snow in the basin", tree, Vector3.zero, Make.Mesh("basin snow", v, t), Make.Lit("basin snow", new Color(0.88f, 0.92f, 0.98f), 0f, 0.18f));
    }

    // Takes away the upper bowl, the water and its sound; the ring of the basin stays as the tree's stand.
    private static void Hide(Transform fountain)
    {
        var parts = fountain.Find("fountain");
        if (parts == null) { Core.Log.Warning("tree: the fountain has no parts to hide"); return; }
        // Without its levels of detail the far models, which still have the bowl, can stay off.
        _lod = parts.GetComponent<LODGroup>();
        if (_lod != null) { _lodWas = _lod.enabled; _lod.enabled = false; }
        foreach (string name in new[] { "Cup", "Mount", "LOD1", "LOD2", "Circular Water", "Circular Water (1)" })
        {
            var renderer = parts.Find(name)?.GetComponent<MeshRenderer>();
            if (renderer == null) { Core.Log.Warning("tree: the fountain has no " + name); continue; }
            Hidden.Add((renderer, renderer.enabled));
            renderer.enabled = false;
        }
        for (int i = 0; i < parts.childCount; i++)
        {
            var child = parts.GetChild(i).gameObject;
            if (child.name != "OverflowParticles" && !child.name.StartsWith("Audio Source", StringComparison.Ordinal)) continue;
            Switched.Add((child, child.activeSelf));
            child.SetActive(false);
        }
    }

    // Eight places around the basin, so the rim can be used from every side.
    private static void Rim(Transform tree)
    {
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI / 4f;
            var side = Make.Node("rim", tree, new Vector3(Mathf.Cos(angle) * RimRadius, 0f, Mathf.Sin(angle) * RimRadius)).transform;
            side.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
            InteractableObject? io = null;
            io = Make.Touch(side, new Vector3(0f, 0.45f, 0f), new Vector3(2.4f, 0.55f, 0.42f), new Vector3(0f, 0.35f, 0.2f),
                () =>
                {
                    bool can = GiftService.CanPut(out string reason);
                    io!.SetMessage(can ? L10n.T("Put gift under the tree") : reason);
                    io.SetInteractableState(can ? InteractableObject.EInteractableState.Default : InteractableObject.EInteractableState.Invalid);
                },
                () => GiftService.PutHeld(false));
            io.Priority = 0;
        }
    }

#if DEBUG
    private static void Describe()
    {
        Debugging.DevConsole.Say(Standing ? $"tree at {Position}, built from {_source}" : $"no tree, {_tries} of {Tries} tries");
        if (_root != null)
            foreach (var r in _root.GetComponentsInChildren<MeshRenderer>())
                if (r.transform.parent == _root.transform || r.gameObject.name is "gold" or "shine" or "halo")
                    Debugging.DevConsole.Say($"  {r.gameObject.name}: {r.GetComponent<MeshFilter>()?.sharedMesh?.vertexCount} vertices, {r.sharedMaterial?.shader.name}, size {r.bounds.size}");
        Debugging.DevConsole.Say($"{Ornaments.Bulbs} bulbs, {Ornaments.Hung} baubles, {Hidden.Count} fountain renderers hidden, lights on {Shader.GetGlobalFloat("_WC_LightsOn"):0.00}");
        Parcels.Describe();
    }
#endif
}
