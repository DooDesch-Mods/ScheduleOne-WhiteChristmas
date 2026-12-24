using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace WhiteChristmas.Rolling;

/// <summary>
/// The meshes that Assets/rolling.py packs into shapes.bin, and the materials for rolled snow and what a snowman wears.
/// They are read once and stay, like the bundle.
/// </summary>
internal static class Looks
{
    private static readonly Dictionary<string, Mesh> Shapes = new();
    private static Material? _snow, _coarse, _carrot, _twig, _knit;
    private static float _nextLight;

    internal static Mesh Shape(string name)
    {
        if (Shapes.Count == 0) Load();
        return Shapes.TryGetValue(name, out var mesh) && mesh != null ? mesh : throw new InvalidOperationException("shapes.bin has no part " + name);
    }

    // The names carry "WhiteChristmas", which keeps the snow's height map from treating a ball as a roof.
    internal static Material Snow => _snow != null ? _snow : _snow = Lit("rolled snow", Color.white, 0.12f, "skin1", "bump1");
    /// <summary>For balls larger than a person: more and smaller clods, so the snow keeps its scale.</summary>
    internal static Material Vast => _coarse != null ? _coarse : _coarse = Lit("rolled snow vast", Color.white, 0.12f, "skin2", "bump2");
    internal static Material Carrot => _carrot != null ? _carrot : _carrot = Lit("carrot", new Color(0.93f, 0.36f, 0.05f), 0.3f);
    internal static Material Twig => _twig != null ? _twig : _twig = Lit("twig", new Color(0.17f, 0.105f, 0.065f), 0.1f);
    internal static Material Knit => _knit != null ? _knit : _knit = Lit("scarf", Color.white, 0.05f, "knit", null, new Vector2(7f, 1f));

    internal static Transform Add(string shape, Material material, Transform parent)
    {
        var go = new GameObject("WhiteChristmas " + shape);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = Shape(shape);
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go.transform;
    }

    /// <summary>Follows the light: the snow on the ground gives back less of a strong sun, so the balls do as well.</summary>
    internal static void Tick()
    {
        if (Time.time < _nextLight) return;
        _nextLight = Time.time + 0.5f;
        float keep = 1f - 0.85f * Shader.GetGlobalFloat("_WC_Dim");
        foreach (var m in new[] { _snow, _coarse }) if (m != null) m.SetColor("_BaseColor", new Color(0.97f * keep, 0.98f * keep, keep));
    }

    private static Material Lit(string name, Color colour, float smoothness, string? picture = null, string? bump = null, Vector2? repeat = null)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", colour);
        m.SetFloat("_Smoothness", smoothness);
        if (picture != null) m.SetTexture("_BaseMap", Picture(picture, false));
        if (repeat.HasValue) m.SetTextureScale("_BaseMap", repeat.Value);
        if (bump != null)
        {
            m.SetTexture("_BumpMap", Picture(bump, true));
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
        }
        return m;
    }

    private static Texture2D Picture(string name, bool linear)
    {
        byte[] data = Bundle.Resource("WhiteChristmas.rolling." + name);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
        {
            name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave, anisoLevel = 4,
            wrapMode = name == "knit" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
        };
        if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(data), true)) throw new InvalidDataException("the picture " + name + " does not load");
        return texture;
    }

    private static void Load()
    {
        byte[] data = Bundle.Resource("WhiteChristmas.rolling.shapes");
        if (Encoding.ASCII.GetString(data, 0, 4) != "WCR1") throw new InvalidDataException("shapes.bin has an unknown format");
        int at = 5;
        for (int n = data[4]; n > 0; n--)
        {
            string name = Encoding.ASCII.GetString(data, at + 1, data[at]);
            at += 1 + data[at];
            int count = BitConverter.ToUInt16(data, at), indices = (int)BitConverter.ToUInt32(data, at + 2);
            at += 6;
            var places = new Il2CppStructArray<Vector3>(count);
            var normals = new Il2CppStructArray<Vector3>(count);
            var tangents = new Il2CppStructArray<Vector4>(count);
            var uv = new Il2CppStructArray<Vector2>(count);
            for (int i = 0; i < count; i++, at += 23)
            {
                places[i] = new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
                normals[i] = new Vector3((sbyte)data[at + 12] / 127f, (sbyte)data[at + 13] / 127f, (sbyte)data[at + 14] / 127f);
                tangents[i] = new Vector4((sbyte)data[at + 15] / 127f, (sbyte)data[at + 16] / 127f, (sbyte)data[at + 17] / 127f, (sbyte)data[at + 18] / 127f);
                uv[i] = new Vector2(BitConverter.ToUInt16(data, at + 19) / 65535f, BitConverter.ToUInt16(data, at + 21) / 65535f);
            }
            var triangles = new Il2CppStructArray<int>(indices);
            for (int i = 0; i < indices; i++, at += 2) triangles[i] = BitConverter.ToUInt16(data, at);
            var mesh = new Mesh { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = places;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            Shapes[name] = mesh;
        }
    }
}
