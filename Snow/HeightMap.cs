using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>
/// The map seen from above. Every static mesh and the terrain are drawn into a height texture, so the snow lies on
/// streets, roofs and lawns alike and never inside a building, without anything being placed by hand.
/// Far covers the whole map once, Near a finer square around the camera that moves along.
/// </summary>
internal sealed class HeightMap
{
    internal const float LowestY = -30f, HighestY = 120f;
    /// <summary>Anything narrower than twice this is a lamp, a wire or a rail and carries no snow sheet.</summary>
    private const float ThinRadius = 0.35f;

    internal RenderTexture Texture { get; private set; }
    internal Vector4 Rect { get; private set; }
    internal float Texel { get; }

    private readonly string _name;
    private readonly int _resolution;
    private readonly float _size;
    private readonly RenderTextureFormat _format;

    internal HeightMap(string name, int resolution, float size, RenderTextureFormat format)
    {
        _name = name; _resolution = resolution; _size = size; _format = format;
        Texel = size / resolution;
        Texture = Make(name, resolution, 0, FilterMode.Bilinear, format);
    }

    internal static RenderTexture Make(string name, int resolution, int depth, FilterMode filter, RenderTextureFormat format)
    {
        var rt = new RenderTexture(resolution, resolution, depth, format, RenderTextureReadWrite.Linear)
        {
            name = "WC_" + name, filterMode = filter, wrapMode = TextureWrapMode.Clamp, useMipMap = false, hideFlags = HideFlags.HideAndDontSave,
        };
        rt.Create();
        return rt;
    }

    internal static void Drop(params RenderTexture?[] all)
    {
        foreach (var rt in all) if (rt != null) { rt.Release(); Object.Destroy(rt); }
    }

    internal bool NeedsMove(Vector3 at, float slack)
    {
        float cx = Rect.x + _size * 0.5f, cz = Rect.y + _size * 0.5f;
        return Rect.z == 0 || Mathf.Abs(at.x - cx) > slack || Mathf.Abs(at.z - cz) > slack;
    }

    /// <summary>Draws the map around <paramref name="centre"/>. Returns the number of draw calls.</summary>
    internal int Capture(Vector3 centre, List<Surface> surfaces, Material mat)
    {
        float snap = Texel * 16f;
        float ox = Mathf.Round((centre.x - _size * 0.5f) / snap) * snap;
        float oz = Mathf.Round((centre.z - _size * 0.5f) / snap) * snap;
        var rect = new Vector4(ox, oz, _size, 1f / _size);

        var raw = Make("raw", _resolution, 32, FilterMode.Point, _format);
        var a = Make("a", _resolution, 0, FilterMode.Point, _format);
        var b = Make("b", _resolution, 0, FilterMode.Point, _format);
        var cmd = new CommandBuffer { name = "WC height " + _name };
        int draws = 0;
        try
        {
            cmd.SetRenderTarget(new RenderTargetIdentifier(raw));
            cmd.ClearRenderTarget(true, true, new Color(LowestY, 0, 0, 0));
            SetArea(cmd, rect, _resolution);
            draws += DrawTerrain(cmd, mat, 1);
            draws += DrawSurfaces(cmd, surfaces, rect, mat, 0, s => s.Carries);

            int r = Mathf.Max(1, Mathf.RoundToInt(ThinRadius / Texel));
            Filter(cmd, mat, raw, a, 2, new Vector4(r, 1, 0, 0));
            Filter(cmd, mat, a, b, 2, new Vector4(r, 0, 1, 0));
            Filter(cmd, mat, b, a, 3, new Vector4(r, 1, 0, 0));
            cmd.SetGlobalTexture("_WC_CapRaw", new RenderTargetIdentifier(raw));
            Filter(cmd, mat, a, Texture, 3, new Vector4(r, 0, 1, 1));
            Graphics.ExecuteCommandBuffer(cmd);
            Rect = rect;
        }
        finally
        {
            cmd.Release();
            Drop(raw, a, b);
        }
        return draws;
    }

    internal static void SetArea(CommandBuffer cmd, Vector4 rect, int resolution)
    {
        cmd.SetGlobalVector("_WC_CapRect", rect);
        cmd.SetGlobalVector("_WC_CapY", new Vector4(LowestY, HighestY, 0, 0));
        cmd.SetGlobalVector("_WC_CapTexel", new Vector4(1f / resolution, 0, 0, 0));
    }

    internal static int DrawTerrain(CommandBuffer cmd, Material mat, int pass)
    {
        int draws = 0;
        foreach (var terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null) continue;
            var data = terrain.terrainData;
            var size = data.size;
            cmd.SetGlobalTexture("_WC_TerrainHeight", new RenderTargetIdentifier(data.heightmapTexture));
            cmd.SetGlobalVector("_WC_TerrainPos", terrain.transform.position);
            cmd.SetGlobalVector("_WC_TerrainSize", new Vector4(size.x, size.y, size.z, data.heightmapResolution));
            cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, mat, 0, pass);
            draws++;
        }
        return draws;
    }

    internal static int DrawSurfaces(CommandBuffer cmd, List<Surface> surfaces, Vector4 rect, Material mat, int pass, Func<Surface, bool> which)
    {
        int draws = 0;
        bool? road = null;
        foreach (var s in surfaces)
        {
            if (s.Max.x < rect.x || s.Min.x > rect.x + rect.z || s.Max.z < rect.y || s.Min.z > rect.y + rect.z) continue;
            if (!which(s) || s.Renderer == null) continue;
            if (road != s.Road)
            {
                road = s.Road;
                cmd.SetGlobalFloat("_WC_CapRoad", s.Road ? 1f : 0f);
            }
            for (int i = 0; i < s.SubMeshes; i++) { cmd.DrawRenderer(s.Renderer, mat, i, pass); draws++; }
        }
        return draws;
    }

    internal static void Filter(CommandBuffer cmd, Material mat, RenderTexture from, RenderTexture to, int pass, Vector4 kernel)
    {
        cmd.SetRenderTarget(new RenderTargetIdentifier(to));
        cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(from));
        cmd.SetGlobalVector("_WC_CapKernel", kernel);
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, mat, 0, pass);
    }

    internal void Dispose() => Drop(Texture);

    /// <summary>A mesh of the map that can carry snow or stop it.</summary>
    internal sealed class Surface
    {
        internal MeshRenderer Renderer = null!;
        internal Vector3 Min, Max;
        internal int SubMeshes;
        internal bool Road, Carries, Stops;
    }

    // Layers whose meshes move, are invisible, or stand on the ground as clutter.
    private static readonly HashSet<string> SkippedLayers = new()
    {
        "TransparentFX", "Water", "UI", "Player", "Viewmodel", "Temporary", "Trash", "NPC", "NPCTrigger", "Overlay",
        "Vehicle", "Pallet", "StoredItem", "Invisible", "RuntimePreviewGeneration", "Grass", "VehicleBlocker",
        "LightSource", "Task", "Skateboard", "PlayerBlocker", "Sky",
    };

    /// <summary>Lists the map's surfaces over several frames, so the game does not stall.</summary>
    internal static System.Collections.IEnumerator Collect(List<Surface> into, Action<string> done)
    {
        var skip = new bool[32];
        for (int i = 0; i < 32; i++) skip[i] = SkippedLayers.Contains(LayerMask.LayerToName(i));
        int door = LayerMask.NameToLayer("Door");
        var roads = new Dictionary<int, bool>();
        var all = Object.FindObjectsOfType<MeshRenderer>();
        int total = all.Length, seen = 0;
        for (int i = 0; i < total; i++)
        {
            if (++seen % 1500 == 0) yield return null;
            var r = all[i];
            if (r == null || !r.enabled) continue;
            var go = r.gameObject;
            if (skip[go.layer]) continue;
            var bounds = r.bounds;
            Vector3 min = bounds.min, max = bounds.max;
            float x = max.x - min.x, y = max.y - min.y, z = max.z - min.z;
            // Outside anything a player sees, or a sky dome.
            if (max.y < LowestY || min.y > HighestY || x > 1500f) continue;
            var mat = r.sharedMaterial;
            if (mat == null) continue;
            // Doors and glass carry no snow of their own but keep it out.
            bool carries = x >= 0.5f && z >= 0.5f && mat.renderQueue <= 2600 && go.layer != door;
            bool stops = y >= 1f && Mathf.Max(x, z) >= 0.6f;
            if (!carries && !stops) continue;
            int id = mat.GetInstanceID();
            if (!roads.TryGetValue(id, out bool road))
            {
                string n = mat.name.ToLowerInvariant();
                road = (n.Contains("road") || n.Contains("intersection") || n.Contains("asphalt") || n.Contains("parking"))
                    && !n.Contains("sidewalk");
                roads[id] = road;
            }
            into.Add(new Surface
            {
                Renderer = r, Min = min, Max = max, SubMeshes = Mathf.Max(1, r.sharedMaterials.Length), Road = road, Carries = carries, Stops = stops,
            });
        }
        done($"{into.Count(s => s.Carries)} of {total} meshes can carry snow, {into.Count(s => s.Road)} are road, {into.Count(s => s.Stops)} stop it");
    }
}
