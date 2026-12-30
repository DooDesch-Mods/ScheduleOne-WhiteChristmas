using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>
/// The map seen from above, drawn into two height textures: the ground (terrain, roads, pavements), where the sheet of
/// snow lies, and the sky side of everything, which tells what is covered. Nothing is placed by hand.
/// Far covers the whole map once for each world, Near a finer square around the camera that moves along.
/// </summary>
internal sealed class HeightMap
{
    internal const float LowestY = -30f, HighestY = 120f;
    /// <summary>R = height of the topmost ground, G = 1 on roads.</summary>
    internal RenderTexture Texture { get; }
    /// <summary>Height of whatever is highest.</summary>
    internal RenderTexture Sky { get; }
    internal Vector4 Rect { get; private set; }
    internal float Texel { get; }

    private readonly string _name;
    private readonly int _resolution;
    private readonly float _size;

    internal HeightMap(string name, int resolution, float size, RenderTextureFormat format, RenderTextureFormat skyFormat)
    {
        _name = name; _resolution = resolution; _size = size;
        Texel = size / resolution;
        Texture = Make(name, resolution, 32, FilterMode.Bilinear, format);
        Sky = Make(name + " sky", resolution, 32, FilterMode.Bilinear, skyFormat);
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

    /// <summary>Draws the map around <paramref name="centre"/> at once. Returns the number of draw calls.</summary>
    internal int Capture(Vector3 centre, List<Surface> surfaces, Material mat)
    {
        int before = Draws;
        var all = Paint(centre, surfaces, mat);
        while (all.MoveNext()) { }
        return Draws - before;
    }

    /// <summary>Draws the map piece by piece; every step is a small one. The map is usable after the last.</summary>
    internal System.Collections.IEnumerator Paint(Vector3 centre, List<Surface> surfaces, Material mat)
    {
        float snap = Texel * 16f;
        float ox = Mathf.Round((centre.x - _size * 0.5f) / snap) * snap;
        float oz = Mathf.Round((centre.z - _size * 0.5f) / snap) * snap;
        var rect = new Vector4(ox, oz, _size, 1f / _size);
        Rect = rect;
        Inside.Clear();
        bool apart = Worlds.Apart, near = Texel < 0.1f;
        foreach (var s in surfaces)
            if (s.Max.x >= rect.x && s.Min.x <= rect.x + rect.z && s.Max.z >= rect.y && s.Min.z <= rect.y + rect.z && !(apart && s.Hidden)
                // What was switched off since would still be drawn into the map.
                && !(near && !s.Shown)) Inside.Add(s);
        yield return null;

        foreach (bool ground in new[] { true, false })
        {
            var into = ground ? Texture : Sky;
            Run("height " + _name, cmd =>
            {
                SetArea(cmd, rect, _resolution);
                cmd.SetRenderTarget(new RenderTargetIdentifier(into));
                cmd.ClearRenderTarget(true, true, new Color(LowestY, 0, 0, 0));
                DrawTerrain(cmd, mat, 1);
            });
            var pieces = DrawSurfaces(Inside, mat, 0, ground ? s => s.Ground : _ => true, cmd =>
            {
                SetArea(cmd, rect, _resolution);
                cmd.SetRenderTarget(new RenderTargetIdentifier(into));
            }, ground ? null : s => s.Road || s.Bridge);
            while (pieces.MoveNext()) yield return null;
        }
        // On the coarse map a kerb is less than a texel wide.
        if (Texel >= 0.1f) yield break;
        var bank = Make("bank", _resolution, 0, FilterMode.Point, Texture.format);
        Run("bank", cmd =>
        {
            SetArea(cmd, rect, _resolution);
            Filter(cmd, mat, Texture, bank, 4, Vector4.zero);
            Filter(cmd, mat, bank, Texture, 2, Vector4.zero);
        });
        Drop(bank);
    }

    /// <summary>The surfaces that touch the square of the last map.</summary>
    internal readonly List<Surface> Inside = new();
    internal static int Draws { get; private set; }
    private const int Piece = 40;

    internal static void Run(string name, Action<CommandBuffer> fill)
    {
        var cmd = new CommandBuffer { name = "WC " + name };
#if DEBUG
        SnowField.Clock("between");
#endif
        try { fill(cmd); Graphics.ExecuteCommandBuffer(cmd); }
        finally { cmd.Release(); }
#if DEBUG
        SnowField.Clock(name);
#endif
    }

    internal static void SetArea(CommandBuffer cmd, Vector4 rect, int resolution)
    {
        cmd.SetGlobalVector("_WC_CapRect", rect);
        cmd.SetGlobalVector("_WC_CapY", new Vector4(LowestY, HighestY, 0, 0));
        cmd.SetGlobalVector("_WC_CapTexel", new Vector4(1f / resolution, 0, 0, 0));
    }

    internal static void DrawTerrain(CommandBuffer cmd, Material mat, int pass)
    {
        foreach (var terrain in Terrain.activeTerrains)
        {
            if (terrain == null || !terrain.drawHeightmap || terrain.terrainData == null) continue;
            var data = terrain.terrainData;
            var size = data.size;
            cmd.SetGlobalTexture("_WC_TerrainHeight", new RenderTargetIdentifier(data.heightmapTexture));
            // Whole where the terrain keeps no holes.
            Texture holes = data.holesTexture;
            cmd.SetGlobalTexture("_WC_TerrainHoles", new RenderTargetIdentifier(holes != null ? holes : Texture2D.whiteTexture));
            cmd.SetGlobalVector("_WC_TerrainPos", terrain.transform.position);
            cmd.SetGlobalVector("_WC_TerrainSize", new Vector4(size.x, size.y, size.z, data.heightmapResolution));
            cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, mat, 0, pass);
            Draws++;
        }
    }

    /// <summary>Draws surfaces a few at a time. <paramref name="aim"/> sets target and area again for every piece, since others draw in between.</summary>
    internal static System.Collections.IEnumerator DrawSurfaces(List<Surface> surfaces, Material mat, int pass, Func<Surface, bool> which, Action<CommandBuffer> aim, Func<Surface, bool>? marked = null)
    {
        int next = 0;
        while (next < surfaces.Count)
        {
            Run("surfaces", cmd =>
            {
                aim(cmd);
                bool? road = null;
                int drawn = 0;
                for (; next < surfaces.Count && drawn < Piece; next++)
                {
                    var s = surfaces[next];
                    if (!which(s) || s.Renderer == null) continue;
                    bool mark = marked?.Invoke(s) ?? s.Road;
                    if (road != mark)
                    {
                        road = mark;
                        cmd.SetGlobalFloat("_WC_CapRoad", mark ? 1f : 0f);
                    }
                    for (int i = 0; i < s.SubMeshes; i++) { cmd.DrawRenderer(s.Renderer, mat, i, pass); drawn++; }
                }
                Draws += drawn;
            });
            yield return null;
        }
    }

    internal static void Filter(CommandBuffer cmd, Material mat, RenderTexture from, RenderTexture to, int pass, Vector4 kernel)
    {
        cmd.SetRenderTarget(new RenderTargetIdentifier(to));
        cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(from));
        cmd.SetGlobalVector("_WC_CapKernel", kernel);
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, mat, 0, pass);
    }

    /// <summary>The numbers of a texture with one float per texel, the row with the lowest z first.</summary>
    internal static float[] Read(RenderTexture from)
    {
        int n = from.width;
        var before = RenderTexture.active;
        var tex = new Texture2D(n, n, TextureFormat.RFloat, false, true);
        try
        {
            RenderTexture.active = from;
            tex.ReadPixels(new Rect(0, 0, n, n), 0, 0, false);
            tex.Apply(false, false);
            var raw = tex.GetRawTextureData();
            var values = new float[n * n];
            // The bytes of an IL2CPP array follow its header of four pointers.
            System.Runtime.InteropServices.Marshal.Copy(raw.Pointer + 4 * IntPtr.Size, values, 0, values.Length);
            return values;
        }
        finally
        {
            RenderTexture.active = before;
            Object.Destroy(tex);
        }
    }

    internal void Dispose() => Drop(Texture, Sky);

    /// <summary>A mesh of the map that can carry snow or stop it.</summary>
    internal sealed class Surface
    {
        internal MeshRenderer Renderer = null!;
        internal Vector3 Min, Max;
        internal int SubMeshes;
        internal bool Road, Ground, Stops, Coat;
        /// <summary>Part of a bridge: the driven snow gets in below it.</summary>
        internal bool Bridge;
        /// <summary>The plain shape that a house or a prop is drawn with from far away.</summary>
        internal bool StandIn;
        /// <summary>It belongs to the world the camera is not in, see <see cref="Worlds"/>.</summary>
        internal bool Shown => Renderer != null && Renderer.enabled && Renderer.gameObject.activeInHierarchy;
        internal bool Hidden => Renderer != null && Renderer.forceRenderingOff;
    }

    // Layers whose meshes move, are invisible, or stand on the ground as clutter.
    private static readonly HashSet<string> SkippedLayers = new()
    {
        "TransparentFX", "Water", "UI", "Player", "Viewmodel", "Temporary", "Trash", "NPC", "NPCTrigger", "Overlay",
        "Vehicle", "Pallet", "StoredItem", "Invisible", "RuntimePreviewGeneration", "Grass", "VehicleBlocker",
        "LightSource", "Task", "Skateboard", "PlayerBlocker", "Sky",
    };

    // Shaders and names that are no solid thing: plants, light effects, lettering, wires.
    private static readonly string[] Airy =
    {
        "grass", "leaves", "leaf", "foliage", "bush", "hedge", "tree", "water", "fog", "cloud", "sky", "flame", "impost", "billboard", "textmeshpro", "hidden/", "beam", "heatmap",
        "decal", "particle", "glass", "wire", "cable", "whitechristmas",
    };

    private static readonly string[] GroundWords =
        { "road", "intersection", "asphalt", "parking", "sidewalk", "pavement", "footpath", "curb", "kerb", "driveway", "plaza", "ground", "crossing", "gravel", "dirt" };

    /// <summary>Lists the map's surfaces over several frames, so the game does not stall.</summary>
    internal static System.Collections.IEnumerator Collect(List<Surface> into, List<MeshRenderer> waitingMotel, Action<string> done, int perFrame = 1500)
    {
        waitingMotel.Clear();
        var judge = new Judge();
        // Cars drive away, Coats looks after them.
        var cars = new HashSet<int>();
        foreach (var car in Object.FindObjectsOfType<Il2CppScheduleOne.Vehicles.LandVehicle>(true))
            foreach (var part in car.GetComponentsInChildren<MeshRenderer>(true)) cars.Add(part.GetInstanceID());
        var all = Object.FindObjectsOfType<MeshRenderer>(true);
        int total = all.Length, seen = 0, copies = 0;
        for (int i = 0; i < total; i++)
        {
            if (++seen % perFrame == 0) yield return null;
            var r = all[i];
            if (r == null || cars.Contains(r.GetInstanceID())) continue;
            // Motel units can be switched off when a save loads. Their models join the map when shown.
            if (!r.gameObject.activeInHierarchy)
            {
                if (IsMotelUnit(r)) waitingMotel.Add(r);
                continue;
            }
            if (!r.enabled && IsMotelUnit(r)) { waitingMotel.Add(r); continue; }
            if (Coats.IsCopy(r)) { r.gameObject.SetActive(false); copies++; continue; }
            if (judge.Look(r) is { } surface) into.Add(surface);
        }
        if (copies > 0) Core.Log.Msg($"snow: {copies} copies of snow on copied buildings are hidden");
        done($"{into.Count(s => s.Ground)} of {total} meshes are ground, {into.Count(s => s.Road)} of them road, {into.Count(s => s.Coat)} can carry snow, {into.Count(s => s.Stops)} stop it");
    }

    private static bool IsMotelUnit(MeshRenderer r) =>
        r.name.StartsWith("Motel_Unit", StringComparison.Ordinal) &&
        r.transform.parent != null && r.transform.parent.name.StartsWith("Motel unit", StringComparison.OrdinalIgnoreCase);

    /// <summary>Decides what a mesh of the map means for the snow.</summary>
    internal sealed class Judge
    {
        private readonly bool[] _skip = Enumerable.Range(0, 32).Select(i => SkippedLayers.Contains(LayerMask.LayerToName(i))).ToArray();
        private readonly int _door = LayerMask.NameToLayer("Door");
        private readonly Dictionary<int, (bool Road, bool Airy, bool Ground, bool Glass)> _kinds = new();
        private readonly List<(Terrain Terrain, Vector3 At, Vector3 Size)> _terrains = Worlds.Terrains();

        private (bool Road, bool Airy, bool Ground, bool Glass) Kind(Material mat)
        {
            int id = mat.GetInstanceID();
            if (_kinds.TryGetValue(id, out var kind)) return kind;
            string n = mat.name.ToLowerInvariant(), s = mat.shader.name.ToLowerInvariant();
            bool road = (n.Contains("road") || n.Contains("intersection") || n.Contains("asphalt") || n.Contains("parking")) && !n.Contains("sidewalk");
            return _kinds[id] = (road, Airy.Any(w => n.Contains(w) || s.Contains(w)), GroundWords.Any(n.Contains), n.Contains("glass") || s.Contains("glass"));
        }

        /// <summary>Null when the mesh neither carries snow nor stops it.</summary>
        internal Surface? Look(MeshRenderer r)
        {
            if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) return null;
            var go = r.gameObject;
            if (_skip[go.layer]) return null;
            var bounds = r.bounds;
            Vector3 min = bounds.min, max = bounds.max;
            float x = max.x - min.x, y = max.y - min.y, z = max.z - min.z;
            // Outside anything a player sees, a sky dome, or too small to notice.
            if (max.y < LowestY || min.y > HighestY || x > 1500f || Mathf.Max(x, z) < 0.18f) return null;
            var mat = r.sharedMaterial;
            if (mat == null) return null;
            var kind = Kind(mat);
            // A concrete deck can carry its road as a second material; the road is what the snow lies on.
            var all = r.sharedMaterials;
            if (!kind.Road && all.Length == 2 && all[1] != null && Kind(all[1]).Road) kind.Road = true;
            bool see = mat.renderQueue > 2600, isDoor = go.layer == _door;
            // Doors and glass carry no snow of their own but keep it out.
            bool stops = y >= 1f && Mathf.Max(x, z) >= 0.6f && !(kind.Airy && !see);
            bool solid = !see && !kind.Airy && Mathf.Min(x, z) >= 0.06f;
            // A glass roof can lie too flat to stop snow from the side, but what is below it is still under a roof.
            bool pane = see && kind.Glass && Mathf.Min(x, z) >= 0.6f;
            if (!solid && !stops && !pane) return null;
            bool ground = solid && !isDoor && Mathf.Min(x, z) >= 1.2f && IsGround(go.name, kind.Ground, kind.Road, min, max, _terrains);
            // A bridge deck is one mesh of kerbs, trim and asphalt in any order, far above the terrain below it.
            bool road = kind.Road;
            if (!ground && !road && all.Length > 2 && solid && !isDoor && Mathf.Min(x, z) >= 1.2f
                && all.Any(m => m != null && Kind(m).Road) && IsGround(go.name, kind.Ground, true, min, max, _terrains))
                ground = road = true;
            var holder = r.transform.parent;
            // The railway over the street is built of overpass segments, its divider along the middle included.
            bool bridge = Spans(go.name) || holder != null && Spans(holder.name);
            return new Surface
            {
                Bridge = bridge,
                Renderer = r, Min = min, Max = max, SubMeshes = Mathf.Max(1, all.Length), Road = road && ground,
                Ground = ground, Stops = stops, Coat = solid && !ground && !isDoor,
            };
        }
    }

    private static bool Spans(string name)
    {
        string n = name.ToLowerInvariant();
        return n.Contains("bridge") || n.Contains("overpass");
    }

    // Roads anywhere, bridge decks included; other flat meshes when they lie on the terrain.
    private static bool IsGround(string name, bool byMaterial, bool road, Vector3 min, Vector3 max, List<(Terrain Terrain, Vector3 At, Vector3 Size)> terrains)
    {
        float y = max.y - min.y, wide = Mathf.Max(max.x - min.x, max.z - min.z);
        // Steeper than any ramp is a house whose walls are painted like its parking deck.
        if (road && y < Mathf.Max(1f, wide * 0.3f)) return true;
        string n = name.ToLowerInvariant();
        bool named = byMaterial || GroundWords.Any(n.Contains);
        // Pavements and yards also lie on quays and decks, where the terrain is far below.
        if (named && y < 0.5f && wide > 2f) return true;
        if (y > (named ? Mathf.Max(0.7f, wide * 0.2f) : 0.45f)) return false;
        var middle = new Vector3((min.x + max.x) * 0.5f, 0, (min.z + max.z) * 0.5f);
        foreach (var (terrain, at, size) in terrains)
        {
            if (middle.x < at.x || middle.z < at.z || middle.x > at.x + size.x || middle.z > at.z + size.z) continue;
            float under = terrain.SampleHeight(middle) + at.y;
            if (under > min.y - 0.9f && under < max.y + 0.4f) return true;
        }
        return false;
    }
}
