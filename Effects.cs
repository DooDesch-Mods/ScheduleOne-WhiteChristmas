using UnityEngine.Rendering;

namespace WhiteChristmas;

/// <summary>Particle bursts from the bundle, and lumps of snow made in code.</summary>
internal static class Effects
{
    private static readonly List<(GameObject Go, float Until)> Live = new();
    private static readonly Mesh?[] Lumps = new Mesh?[4];
    private static Material? _snow, _coal;

    /// <summary>Starts a burst; its cone opens along <paramref name="direction"/>.</summary>
    internal static GameObject Burst(string prefab, Vector3 at, Vector3 direction, float scale = 1f, float seconds = 3f)
    {
        var turn = direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : Quaternion.LookRotation(Vector3.up);
        var go = Object.Instantiate(Bundle.Prefab(prefab), at, turn);
        go.transform.localScale = Vector3.one * scale;
        Live.Add((go, Time.time + seconds));
        return go;
    }

    internal static Material Snow
    {
        get
        {
            if (_snow != null) return _snow;
            _snow = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WC snowball", hideFlags = HideFlags.HideAndDontSave };
            _snow.SetColor("_BaseColor", new Color(0.88f, 0.92f, 0.98f));
            _snow.SetFloat("_Smoothness", 0.18f);
            return _snow;
        }
    }

    internal static Material Coal
    {
        get
        {
            if (_coal != null) return _coal;
            _coal = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WC coal", hideFlags = HideFlags.HideAndDontSave };
            _coal.SetColor("_BaseColor", new Color(0.025f, 0.024f, 0.028f));
            _coal.SetFloat("_Smoothness", 0.55f);
            return _coal;
        }
    }

    /// <summary>A lump of snow with a radius of 1, one of a few shapes.</summary>
    internal static GameObject Lump(string name, int layer)
    {
        int i = Random.Range(0, Lumps.Length);
        var go = new GameObject(name) { layer = layer };
        go.AddComponent<MeshFilter>().sharedMesh = Lumps[i] != null ? Lumps[i] : Lumps[i] = MakeLump(i);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Snow;
        r.shadowCastingMode = ShadowCastingMode.On;
        return go;
    }

    private static Mesh MakeLump(int seed)
    {
        const int rings = 12, around = 16;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        float o = seed * 17.3f;
        for (int y = 0; y <= rings; y++)
            for (int x = 0; x <= around; x++)
            {
                float a = Mathf.PI * y / rings, b = Mathf.PI * 2f * (x % around) / around;
                var d = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
                float bump = Mathf.PerlinNoise(d.x * 1.7f + o + 5f, d.y * 1.7f + d.z * 1.3f + 9f) - 0.5f;
                float grain = Mathf.PerlinNoise(d.x * 6f + d.z * 4f + o + 40f, d.y * 6f - d.z * 3f + 70f) - 0.5f;
                verts.Add(d * (1f + bump * 0.32f + grain * 0.12f));
            }
        for (int y = 0; y < rings; y++)
            for (int x = 0; x < around; x++)
            {
                int i = y * (around + 1) + x, j = i + around + 1;
                tris.AddRange(new[] { i, i + 1, j + 1, i, j + 1, j });
            }
        var mesh = new Mesh { vertices = verts.ToArray(), triangles = tris.ToArray() };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return WhiteChristmas.Snow.Shapes.Keep(mesh, "lump " + seed);
    }

    internal static void Tick()
    {
        for (int i = Live.Count - 1; i >= 0; i--)
        {
            if (Live[i].Go != null && Time.time < Live[i].Until) continue;
            if (Live[i].Go != null) Object.Destroy(Live[i].Go);
            Live.RemoveAt(i);
        }
    }

    internal static void End()
    {
        foreach (var (go, _) in Live) if (go != null) Object.Destroy(go);
        Live.Clear();
    }
}
