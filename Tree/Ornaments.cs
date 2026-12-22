namespace WhiteChristmas.Tree;

/// <summary>What hangs on the tree: garlands of bulbs, baubles, the star and the warm light it all gives.</summary>
internal static class Ornaments
{
    private const int Baubles = 120, Strands = 2;
    private const float Turns = 4.5f, BulbSpacing = 0.3f, BaubleSpacing = 0.55f;
    // The order of the colour meshes: red, gold, silver, blue.
    private static readonly Color[] BaubleColours =
        { new(0.72f, 0.03f, 0.04f), new(1f, 0.71f, 0.24f), new(0.83f, 0.86f, 0.9f), new(0.06f, 0.2f, 0.72f) };
    private static readonly Color[] Festive =
        { new(1f, 0.12f, 0.08f), new(1f, 0.66f, 0.18f), new(0.16f, 0.95f, 0.28f), new(0.28f, 0.55f, 1f) };
    private static readonly Color Warm = new(1f, 0.72f, 0.4f);

    // Length of the thread a bauble hangs from.
    private const float Thread = 0.07f;
    private static readonly List<(Light Light, float Day, float Night)> Lights = new();
    private static Transform? _star;
    private static float _nextLight;
    internal static int Bulbs { get; private set; }
    internal static int Hung { get; private set; }

    /// <param name="radius">Reach of the branches at a height and angle, in the tree's space.</param>
    /// <param name="tips">Points at the ends of the branches, or null when the mesh cannot be read.</param>
    internal static void Build(Transform tree, Func<float, float, float> radius, List<Vector3>? tips, float bottom, float top)
    {
        var random = new System.Random(1224);
        Garlands(tree, radius, bottom, top, random);
        Hang(tree, radius, tips, bottom, top, random);
        Star(tree, top + 0.55f);
        foreach (var (angle, height) in new[] { (0.6f, 3.4f), (0.6f + Mathf.PI, 3.4f) })
            Lamp(tree, new Vector3(Mathf.Cos(angle) * 5.6f, height, Mathf.Sin(angle) * 5.6f), 15f, 0.4f, 3.2f);
        Lamp(tree, new Vector3(0f, top + 0.6f, 0f), 10f, 0.5f, 5f);
    }

    private static void Garlands(Transform tree, Func<float, float, float> radius, float bottom, float top, System.Random random)
    {
        var centres = new List<Vector3>();
        var colours = new List<Color>();
        var sizes = new List<float>();
        float from = bottom + 0.35f, to = top - 0.6f;
        for (int strand = 0; strand < Strands; strand++)
        {
            float y = from;
            while (y < to)
            {
                float s = (y - from) / (to - from);
                float angle = s * Turns * Mathf.PI * 2f + strand * Mathf.PI * 2f / Strands;
                float r = radius(y, angle) * 0.96f + 0.08f;
                // The string hangs through between the places where it rests on a branch.
                float sag = Mathf.Abs(Mathf.Sin(angle * 4f)) * 0.14f;
                centres.Add(new Vector3(Mathf.Cos(angle) * r, y - sag - Bend(r), Mathf.Sin(angle) * r));
                colours.Add(strand == 0 ? Warm : Festive[centres.Count % Festive.Length]);
                sizes.Add(0.085f);
                float perMetre = (to - from) / (Turns * Mathf.PI * 2f * Mathf.Max(0.4f, r));
                y += BulbSpacing * perMetre / Mathf.Sqrt(1f + perMetre * perMetre);
            }
        }
        Bulbs = centres.Count;
        // The cable the bulbs sit on.
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i + 1 < centres.Count; i++)
            if ((centres[i + 1] - centres[i]).sqrMagnitude < 1.5f) Wire(v, t, centres[i], centres[i + 1], 0.009f);
        Make.Show("cable", tree, Vector3.zero, Make.Mesh("cable", v, t), Make.Lit("cable", new Color(0.03f, 0.09f, 0.05f), 0f, 0.3f), false);
        var glow = Glow("fairy lights", 3.2f, 0.35f, 0.45f, true);
        Show(tree, "garlands", Vector3.zero, Billboards("garlands", centres, colours, sizes, random), glow);
    }

    // Two crossed strips, each seen from both sides.
    private static void Wire(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, float half)
    {
        var along = (b - a).normalized;
        var side = Vector3.Cross(along, Mathf.Abs(along.y) > 0.9f ? Vector3.right : Vector3.up).normalized * half;
        for (int k = 0; k < 2; k++)
        {
            Make.Quad(v, t, a - side, a + side, b + side, b - side);
            Make.Quad(v, t, a + side, a - side, b - side, b + side);
            side = Vector3.Cross(along, side);
        }
    }

    // The fir shader bends the loaded branches down by this much; the decoration goes with them.
    private static float Bend(float r) => r * r * 0.012f * 0.35f;

    private static void Hang(Transform tree, Func<float, float, float> radius, List<Vector3>? tips, float bottom, float top, System.Random random)
    {
        var places = new List<(Vector3 At, Vector3 Tip, float Size)>();
        int candidates = tips?.Count ?? 4000;
        var order = new List<Vector3>(candidates);
        for (int i = 0; i < candidates; i++)
        {
            if (tips != null) { order.Add(tips[i]); continue; }
            // Without vertices: points on the cone, more of them low down where the tree is wide.
            float s = 1f - Mathf.Sqrt((float)random.NextDouble());
            float y = Mathf.Lerp(bottom, top - 0.8f, s), angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float r = radius(y, angle) * 0.93f;
            order.Add(new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r));
        }
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        foreach (var tip in order)
        {
            if (places.Count >= Baubles) break;
            if (tip.y > top - 0.7f) continue;
            float size = 0.15f + (float)random.NextDouble() * 0.09f;
            var twig = tip + Vector3.down * Bend(new Vector2(tip.x, tip.z).magnitude);
            var at = twig + Vector3.down * (Thread + size * 1.2f);
            if (places.Any(p => (p.At - at).sqrMagnitude < BaubleSpacing * BaubleSpacing)) continue;
            places.Add((at, twig, size));
        }
        Hung = places.Count;
        if (Hung < Baubles) Core.Log.Warning($"tree: room for only {Hung} of {Baubles} baubles");

        var verts = new List<Vector3>[BaubleColours.Length];
        var tris = new List<int>[BaubleColours.Length];
        for (int c = 0; c < verts.Length; c++) { verts[c] = new(); tris[c] = new(); }
        for (int i = 0; i < places.Count; i++)
        {
            int c = i % BaubleColours.Length;
            var (at, twig, size) = places[i];
            Make.Sphere(verts[c], tris[c], at, size, 9, 14);
            // The little gold cap and the thread from it up into the needles.
            Make.Sphere(verts[1], tris[1], at + Vector3.up * size, size * 0.28f, 4, 8);
            Wire(verts[1], tris[1], at + Vector3.up * size, twig + Vector3.up * 0.04f, 0.006f);
        }
        for (int c = 0; c < verts.Length; c++)
            Make.Show($"baubles {c}", tree, Vector3.zero, Make.Mesh($"baubles {c}", verts[c], tris[c]),
                Make.Lit($"bauble paint {c}", BaubleColours[c], 0.75f, 0.84f));
    }

    private static void Star(Transform tree, float height)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        const float outer = 0.9f, inner = 0.38f, depth = 0.19f;
        for (int i = 0; i < 10; i++)
        {
            Vector3 a = Point(i), b = Point(i + 1);
            Face(Vector3.forward * depth, a, b);
            Face(Vector3.back * depth, b, a);
        }
        var mesh = Make.Mesh("star", v, t);
        var uv = new Vector2[v.Count];
        var colours = new Color[v.Count];
        // For the glow shader without billboards: the middle of its spot, in a dim gold.
        for (int i = 0; i < v.Count; i++) { uv[i] = new Vector2(0.5f, 0.5f); colours[i] = new Color(0.5f, 0.36f, 0.1f, 1f); }
        mesh.uv = uv;
        mesh.colors = colours;

        var star = Make.Node("star", tree, new Vector3(0f, height, 0f)).transform;
        _star = star;
        Make.Show("gold", star, Vector3.zero, mesh, Make.Lit("star gold", new Color(1f, 0.74f, 0.22f), 0.7f, 0.8f));
        Show(star, "shine", Vector3.zero, mesh, Glow("star shine", 1f, 0f, 0f, false)).transform.localScale = Vector3.one * 1.015f;

        var halo = Billboards("star halo", new List<Vector3> { Vector3.zero }, new List<Color> { new(0.5f, 0.36f, 0.14f) },
            new List<float> { 1.9f }, new System.Random(1));
        Show(star, "halo", Vector3.zero, halo, Glow("star halo", 1.2f, 0.15f, 0.3f, true));

        Vector3 Point(int i)
        {
            float angle = Mathf.PI / 2f + i * Mathf.PI / 5f, r = i % 2 == 0 ? outer : inner;
            return new Vector3(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r, 0f);
        }

        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            int n = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(n); t.Add(n + 1); t.Add(n + 2);
        }
    }

    private static Material Glow(string name, float intensity, float blink, float speed, bool billboard)
    {
        var m = Make.Own(Bundle.Material("WhiteChristmas/Glow"), name);
        m.SetFloat("_Intensity", intensity);
        m.SetFloat("_Blink", blink);
        m.SetFloat("_Speed", speed);
        m.SetFloat("_Billboard", billboard ? 1f : 0f);
        return m;
    }

    // Additive glow is no solid thing: its layer keeps it out of the snow's height map.
    private static MeshRenderer Show(Transform parent, string name, Vector3 at, Mesh mesh, Material material)
    {
        var r = Make.Show(name, parent, at, mesh, material, false);
        r.gameObject.layer = LayerMask.NameToLayer("TransparentFX");
        return r;
    }

    // The vertex layout of Glow.shader: centre, corner in uv, radius and blink phase in uv2.
    private static Mesh Billboards(string name, List<Vector3> centres, List<Color> colours, List<float> sizes, System.Random random)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        var uv = new List<Vector2>();
        var extra = new List<Vector2>();
        var colour = new List<Color>();
        var corners = new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };
        for (int i = 0; i < centres.Count; i++)
        {
            Make.Quad(v, t, centres[i], centres[i], centres[i], centres[i]);
            float phase = (float)random.NextDouble();
            foreach (var corner in corners)
            {
                uv.Add(corner);
                extra.Add(new Vector2(sizes[i], phase));
                colour.Add(colours[i]);
            }
        }
        var mesh = Make.Own(new Mesh(), name);
        mesh.vertices = v.ToArray();
        mesh.uv = uv.ToArray();
        mesh.uv2 = extra.ToArray();
        mesh.colors = colour.ToArray();
        mesh.triangles = t.ToArray();
        // The shader moves the corners out, which the bounds of the centres do not cover.
        mesh.RecalculateBounds();
        var bounds = mesh.bounds;
        mesh.bounds = new Bounds(bounds.center, bounds.size + Vector3.one * 4f);
        return mesh;
    }

    private static void Lamp(Transform tree, Vector3 at, float range, float day, float night)
    {
        var light = Make.Node("lamp", tree, at).AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.7f, 0.4f);
        light.range = range;
        light.shadows = LightShadows.None;
        light.intensity = day;
        Lights.Add((light, day, night));
    }

    internal static void Tick()
    {
        if (_star == null) return;
        _star.localRotation = Quaternion.Euler(0f, Time.time * 14f % 360f, 0f);
        if (Time.unscaledTime < _nextLight) return;
        _nextLight = Time.unscaledTime + 0.25f;
        // Owned by the festive lights: 0 by day, 1 at night.
        float dark = Mathf.Clamp01(Shader.GetGlobalFloat("_WC_LightsOn"));
        foreach (var (light, day, night) in Lights) if (light != null) light.intensity = Mathf.Lerp(day, night, dark);
    }

    // The objects themselves go with the tree.
    internal static void End()
    {
        Lights.Clear();
        _star = null;
        _nextLight = 0f;
        Bulbs = Hung = 0;
    }
}
