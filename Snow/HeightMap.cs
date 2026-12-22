using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>
/// The map seen from above. Every static mesh and the terrain are drawn into a height texture, so the snow lies on
/// streets, roofs and lawns alike and never inside a building, without anything being placed by hand.
/// Far covers the whole map once, Near a finer square around the camera that moves along.
/// </summary>
internal sealed class HeightMap
{
    private const float LowestY = -30f, HighestY = 120f;
    /// <summary>Anything narrower than twice this is a lamp, a wire or a rail and carries no snow sheet.</summary>
    private const float ThinRadius = 0.35f;

    internal RenderTexture Texture { get; private set; } = null!;
    internal Vector4 Rect { get; private set; }
    internal float Texel { get; private set; }

    private readonly string _name;
    private readonly int _resolution;
    private readonly float _size;
    private readonly RenderTextureFormat _format;

    internal HeightMap(string name, int resolution, float size, RenderTextureFormat format)
    {
        _name = name; _resolution = resolution; _size = size; _format = format;
        Texel = size / resolution;
        Texture = Make(0, FilterMode.Bilinear);
        Texture.hideFlags = HideFlags.HideAndDontSave;
    }

    private RenderTexture Make(int depth, FilterMode filter)
    {
        var rt = new RenderTexture(_resolution, _resolution, depth, _format, RenderTextureReadWrite.Linear)
        {
            name = "WC_" + _name, filterMode = filter, wrapMode = TextureWrapMode.Clamp, useMipMap = false,
        };
        rt.Create();
        return rt;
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

        var raw = Make(32, FilterMode.Point);
        var a = Make(0, FilterMode.Point);
        var b = Make(0, FilterMode.Point);
        var cmd = new CommandBuffer { name = "WC height " + _name };
        int draws = 0;
        try
        {
            cmd.SetRenderTarget(new RenderTargetIdentifier(raw));
            cmd.ClearRenderTarget(true, true, new Color(LowestY, 0, 0, 0));
            cmd.SetGlobalVector("_WC_CapRect", rect);
            cmd.SetGlobalVector("_WC_CapY", new Vector4(LowestY, HighestY, 0, 0));
            cmd.SetGlobalVector("_WC_CapTexel", new Vector4(1f / _resolution, 0, 0, 0));

            foreach (var terrain in Terrain.activeTerrains)
            {
                if (terrain == null || terrain.terrainData == null) continue;
                var data = terrain.terrainData;
                var size = data.size;
                cmd.SetGlobalTexture("_WC_TerrainHeight", new RenderTargetIdentifier(data.heightmapTexture));
                cmd.SetGlobalVector("_WC_TerrainPos", terrain.transform.position);
                cmd.SetGlobalVector("_WC_TerrainSize", new Vector4(size.x, size.y, size.z, data.heightmapResolution));
                cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, mat, 0, 1);
                draws++;
            }

            bool? road = null;
            foreach (var s in surfaces)
            {
                if (s.Max.x < ox || s.Min.x > ox + _size || s.Max.z < oz || s.Min.z > oz + _size) continue;
                if (s.Renderer == null) continue;
                if (road != s.Road)
                {
                    road = s.Road;
                    cmd.SetGlobalFloat("_WC_CapRoad", s.Road ? 1f : 0f);
                }
                for (int i = 0; i < s.SubMeshes; i++) { cmd.DrawRenderer(s.Renderer, mat, i, 0); draws++; }
            }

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
            foreach (var rt in new[] { raw, a, b }) { rt.Release(); Object.Destroy(rt); }
        }
        return draws;
    }

    private static void Filter(CommandBuffer cmd, Material mat, RenderTexture from, RenderTexture to, int pass, Vector4 kernel)
    {
        cmd.SetRenderTarget(new RenderTargetIdentifier(to));
        cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(from));
        cmd.SetGlobalVector("_WC_CapKernel", kernel);
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, mat, 0, pass);
    }

    internal void Dispose()
    {
        if (Texture == null) return;
        Texture.Release();
        Object.Destroy(Texture);
        Texture = null!;
    }

    /// <summary>A mesh of the map that can carry snow.</summary>
    internal sealed class Surface
    {
        internal MeshRenderer Renderer = null!;
        internal Vector3 Min, Max;
        internal int SubMeshes;
        internal bool Road;
    }

    // Layers whose meshes move, are invisible, or stand on the ground as clutter.
    private static readonly HashSet<string> SkippedLayers = new()
    {
        "TransparentFX", "Water", "UI", "Player", "Viewmodel", "Temporary", "Trash", "NPC", "NPCTrigger", "Overlay",
        "Vehicle", "Pallet", "StoredItem", "Door", "Invisible", "RuntimePreviewGeneration", "Grass", "VehicleBlocker",
        "LightSource", "Task", "Skateboard", "PlayerBlocker", "Sky",
    };

    /// <summary>Lists the map's surfaces over several frames, so the game does not stall.</summary>
    internal static System.Collections.IEnumerator Collect(List<Surface> into, Action<string> done)
    {
        var skip = new bool[32];
        for (int i = 0; i < 32; i++) skip[i] = SkippedLayers.Contains(LayerMask.LayerToName(i));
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
            // Too small to hold a visible patch, or outside anything a player sees.
            if (max.x - min.x < 0.5f || max.z - min.z < 0.5f || max.y < LowestY || min.y > HighestY) continue;
            if (max.x - min.x > 1500f) continue;
            var mat = r.sharedMaterial;
            if (mat == null || mat.renderQueue > 2600) continue;
            int id = mat.GetInstanceID();
            if (!roads.TryGetValue(id, out bool road))
            {
                string n = mat.name.ToLowerInvariant();
                road = (n.Contains("road") || n.Contains("intersection") || n.Contains("asphalt") || n.Contains("parking"))
                    && !n.Contains("sidewalk");
                roads[id] = road;
            }
            into.Add(new Surface { Renderer = r, Min = min, Max = max, SubMeshes = Mathf.Max(1, r.sharedMaterials.Length), Road = road });
        }
        done($"{into.Count} of {total} meshes can carry snow, {into.Count(s => s.Road)} are road");
    }
}
