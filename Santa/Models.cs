using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace WhiteChristmas.Santa;

/// <summary>
/// The models that Assets/santa.py packs into santa.bin, all drawn with one material and a palette of colours, so a part
/// is one draw call. They are read once and stay, like the bundle.
/// </summary>
internal static class Models
{
    private static readonly Dictionary<string, (Mesh Mesh, Vector3 Pivot)> Parts = new();
    private static Material? _paint;
    private static Mesh? _bar;

    /// <summary>Adds a part to a parent whose origin is <paramref name="from"/> in the model.</summary>
    internal static Transform Add(string part, Transform parent, Vector3 from = default, bool shadow = true)
    {
        Load();
        if (!Parts.TryGetValue(part, out var p)) throw new InvalidOperationException("santa.bin has no part " + part);
        return Tree.Make.Show("WhiteChristmas " + part, parent, p.Pivot - from, p.Mesh, _paint!, shadow).transform;
    }

    internal static Vector3 Pivot(string part)
    {
        Load();
        return Parts[part].Pivot;
    }

    /// <summary>A leather strap, one metre long along z; the caller stretches it between two points.</summary>
    internal static Transform Strap(Transform parent)
    {
        Load();
        return Tree.Make.Show("WhiteChristmas strap", parent, Vector3.zero, _bar!, _paint!, false).transform;
    }

    private static void Load()
    {
        if (_paint != null) return;
        byte[] data = Bundle.Resource("WhiteChristmas.santa.bin");
        int at = 0;
        if (Encoding.ASCII.GetString(data, 0, 4) != "WCS2") throw new InvalidDataException("santa.bin has an unknown format");
        at += 4;
        int colours = data[at++];
        var palette = new Il2CppStructArray<Color32>(colours);
        for (int i = 0; i < colours; i++, at += 3) palette[i] = new Color32(data[at], data[at + 1], data[at + 2], 255);
        var texture = new Texture2D(colours, 1, TextureFormat.RGBA32, false)
        {
            name = "WhiteChristmas santa palette", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
        };
        texture.SetPixels32(palette);
        texture.Apply(false, false);

        int parts = BitConverter.ToUInt16(data, at);
        at += 2;
        int leather = 0;
        for (int n = 0; n < parts; n++)
        {
            string name = Encoding.ASCII.GetString(data, at + 1, data[at]);
            at += 1 + data[at];
            float F(int i) => BitConverter.ToSingle(data, at + i * 4);
            var pivot = new Vector3(F(0), F(1), F(2));
            float step = F(3);
            var middle = new Vector3(F(4), F(5), F(6));
            int count = BitConverter.ToUInt16(data, at + 28), indices = (int)BitConverter.ToUInt32(data, at + 30);
            at += 34;
            var places = new Il2CppStructArray<Vector3>(count);
            var normals = new Il2CppStructArray<Vector3>(count);
            var uv = new Il2CppStructArray<Vector2>(count);
            for (int i = 0; i < count; i++, at += 10)
            {
                places[i] = middle + step * new Vector3(BitConverter.ToInt16(data, at), BitConverter.ToInt16(data, at + 2), BitConverter.ToInt16(data, at + 4));
                normals[i] = new Vector3((sbyte)data[at + 6], (sbyte)data[at + 7], (sbyte)data[at + 8]) / 127f;
                uv[i] = new Vector2((data[at + 9] + 0.5f) / colours, 0.5f);
            }
            var triangles = new Il2CppStructArray<int>(indices);
            for (int i = 0; i < indices; i++, at += 2) triangles[i] = BitConverter.ToUInt16(data, at);
            var mesh = new Mesh { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = places;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            Parts[name] = (mesh, pivot);
            if (name == "deer-nose") leather = Mathf.FloorToInt(uv[0].x * colours);
        }
        _bar = Bar((leather + 0.5f) / colours);
        _paint = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WhiteChristmas santa", hideFlags = HideFlags.HideAndDontSave };
        _paint.SetColor("_BaseColor", Color.white);
        _paint.SetTexture("_BaseMap", texture);
        _paint.SetFloat("_Smoothness", 0.35f);
    }

    private static Mesh Bar(float u)
    {
        const float half = 0.014f;
        var v = new List<Vector3>();
        var t = new List<int>();
        Vector3 a = new(-half, -half, 0f), b = new(half, -half, 0f), c = new(half, half, 0f), d = new(-half, half, 0f), z = Vector3.forward;
        Tree.Make.Quad(v, t, d, d + z, c + z, c);
        Tree.Make.Quad(v, t, a + z, a, b, b + z);
        Tree.Make.Quad(v, t, a, a + z, d + z, d);
        Tree.Make.Quad(v, t, b + z, b, c, c + z);
        var mesh = new Mesh { name = "WhiteChristmas strap", hideFlags = HideFlags.HideAndDontSave, vertices = v.ToArray(), triangles = t.ToArray(), uv = v.Select(_ => new Vector2(u, 0.5f)).ToArray() };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
