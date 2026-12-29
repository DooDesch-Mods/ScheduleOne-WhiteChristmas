using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>Meshes the snow needs, built once.</summary>
internal static class Shapes
{
    private static Mesh? _full, _tile;
    private static readonly Dictionary<(int, int), Mesh> FlakeMeshes = new();

    internal static Mesh FullScreen => _full != null ? _full : _full = Keep(new Mesh
    {
        vertices = new[] { new Vector3(0, 0), new Vector3(0, 1), new Vector3(1, 1), new Vector3(1, 0) },
        uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) },
        triangles = new[] { 0, 1, 2, 0, 2, 3 },
    }, "full screen");

    internal const int TileCells = 64;

    /// <summary>A flat 1 x 1 grid with a skirt around it that hides cracks towards coarser neighbours.</summary>
    internal static Mesh Tile => _tile != null ? _tile : _tile = BuildTile();

    private static Mesh BuildTile()
    {
        const int n = TileCells + 1;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                verts.Add(new Vector3(x / (float)TileCells, 0, z / (float)TileCells));
        for (int z = 0; z < TileCells; z++)
            for (int x = 0; x < TileCells; x++)
            {
                int i = z * n + x;
                tris.AddRange(new[] { i, i + n, i + n + 1, i, i + n + 1, i + 1 });
            }

        // Rim vertices in clockwise order seen from above, each doubled one level lower.
        var rim = new List<int>();
        for (int x = 0; x < TileCells; x++) rim.Add(x);
        for (int z = 0; z < TileCells; z++) rim.Add(z * n + TileCells);
        for (int x = TileCells; x > 0; x--) rim.Add(TileCells * n + x);
        for (int z = TileCells; z > 0; z--) rim.Add(z * n);
        int first = verts.Count;
        foreach (int i in rim) { var v = verts[i]; verts.Add(new Vector3(v.x, -1, v.z)); }
        for (int k = 0; k < rim.Count; k++)
        {
            int k2 = (k + 1) % rim.Count;
            tris.AddRange(new[] { rim[k], rim[k2], first + k2, rim[k], first + k2, first + k });
        }
        var mesh = new Mesh { vertices = verts.ToArray(), triangles = tris.ToArray() };
        // The shader lifts the grid onto the map; the renderer sits at y 0, so the box spans every height.
        mesh.bounds = new Bounds(new Vector3(0.5f, 30f, 0.5f), new Vector3(1f, 140f, 1f));
        return Keep(mesh, "snow tile");
    }

    /// <summary>One quad per flake: the position is a random seed, the shader places it. Layers with the same
    /// <paramref name="salt"/> would put their flakes behind each other.</summary>
    internal static Mesh Flakes(int count, int salt)
    {
        if (FlakeMeshes.TryGetValue((count, salt), out var made) && made != null) return made;
        var rng = new System.Random(salt);
        var verts = new Vector3[count * 4];
        var uv = new Vector2[count * 4];
        var tris = new int[count * 6];
        for (int i = 0; i < count; i++)
        {
            var seed = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble());
            for (int c = 0; c < 4; c++) verts[i * 4 + c] = seed;
            uv[i * 4] = new Vector2(-1, -1); uv[i * 4 + 1] = new Vector2(-1, 1);
            uv[i * 4 + 2] = new Vector2(1, 1); uv[i * 4 + 3] = new Vector2(1, -1);
            int t = i * 6, v = i * 4;
            tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2; tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
        }
        var mesh = new Mesh { indexFormat = IndexFormat.UInt32, vertices = verts, uv = uv, triangles = tris };
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 5000f);
        return FlakeMeshes[(count, salt)] = Keep(mesh, "flakes");
    }

    internal static Mesh Keep(Mesh mesh, string name)
    {
        mesh.name = "WC " + name;
        mesh.hideFlags = HideFlags.HideAndDontSave;
        return mesh;
    }
}
