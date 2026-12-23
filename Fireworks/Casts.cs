using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// The modelled fireworks. Every script in Assets/fireworks packs one family into a file of its own, see kit.py there.
/// A firework that no file holds is built in code by <see cref="Wares"/>. Everything is read once and stays.
/// </summary>
internal static class Casts
{
    private sealed record Cast(Mesh Mesh, Il2CppReferenceArray<Material> Looks, Dictionary<string, Vector3> Points);

    private const string Prefix = "WhiteChristmas.fireworks.";
    private static readonly Dictionary<string, Cast> Known = new();
    private static bool _read;

    internal static bool Has(string name)
    {
        Load();
        return Known.ContainsKey(name);
    }

    /// <summary>Adds the model to a parent; its foot sits on the origin.</summary>
    internal static MeshRenderer Show(string name, Transform parent, int layer)
    {
        Load();
        var cast = Known[name];
        var go = new GameObject(name) { layer = layer };
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = cast.Mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = cast.Looks;
        return r;
    }

    /// <summary>A named place on the model, such as "fuse" or "muzzle", or the fallback if there is none.</summary>
    internal static Vector3 Point(string name, string point, Vector3 fallback)
    {
        Load();
        return Known.TryGetValue(name, out var cast) && cast.Points.TryGetValue(point, out var at) ? at : fallback;
    }

    /// <summary>Reads all files; call it while the game loads, so that the first firework does not stutter.</summary>
    internal static void Load()
    {
        if (_read) return;
        _read = true;
        foreach (string file in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)))
        {
            // A broken file costs its family the good looks, not the fireworks.
            try { Read(file); }
            catch (Exception e) { Core.Log.Error($"fireworks: {file} does not load, its fireworks look plain: {e}"); }
        }
        Core.Log.Msg($"fireworks: {Known.Count} models read");
    }

    private static void Read(string file)
    {
        byte[] data = Bundle.Resource(file);
        int at = 4;
        float Float() { at += 4; return BitConverter.ToSingle(data, at - 4); }
        int Int() { at += 4; return BitConverter.ToInt32(data, at - 4); }
        int Short() { at += 2; return BitConverter.ToUInt16(data, at - 2); }
        string Name() { int n = data[at++]; at += n; return Encoding.ASCII.GetString(data, at - n, n); }

        if (Encoding.ASCII.GetString(data, 0, 4) != "WCF1") throw new InvalidDataException("unknown format");
        Texture2D Picture(bool linear)
        {
            int length = Int();
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
            {
                name = file, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
            };
            if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(data.AsSpan(at, length).ToArray()), false)) throw new InvalidDataException("a picture does not load");
            at += length;
            texture.Compress(true);
            texture.Apply(false, true);
            return texture;
        }

        var atlas = Picture(false);
        var relief = Picture(true);
        var looks = new Material[data[at++]];
        for (int i = 0; i < looks.Length; i++)
        {
            var m = looks[i] = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WhiteChristmas firework " + Name(), hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", atlas);
            m.SetFloat("_Metallic", Float());
            m.SetFloat("_Smoothness", Float());
            m.SetTexture("_BumpMap", relief);
            m.EnableKeyword("_NORMALMAP");
            float glow = Float();
            if (glow <= 0f) continue;
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetTexture("_EmissionMap", atlas);
            m.SetColor("_EmissionColor", new Color(glow, glow, glow));
        }

        for (int n = data[at++]; n > 0; n--)
        {
            string name = Name();
            var points = new Dictionary<string, Vector3>();
            for (int k = data[at++]; k > 0; k--)
            {
                string point = Name();
                points[point] = new Vector3(Float(), Float(), Float());
            }
            float step = Float();
            var middle = new Vector3(Float(), Float(), Float());
            int count = Short();
            var places = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++, at += 13)
            {
                places[i] = middle + step * new Vector3(BitConverter.ToInt16(data, at), BitConverter.ToInt16(data, at + 2), BitConverter.ToInt16(data, at + 4));
                normals[i] = new Vector3((sbyte)data[at + 6] / 127f, (sbyte)data[at + 7] / 127f, (sbyte)data[at + 8] / 127f);
                uv[i] = new Vector2(BitConverter.ToUInt16(data, at + 9) / 65535f, BitConverter.ToUInt16(data, at + 11) / 65535f);
            }
            var lists = new List<(Material Look, int[] Corners)>();
            foreach (var look in looks)
            {
                var corners = new int[Int()];
                // The files hold the corners the way Blender turns them; the front faces of the game turn the other way.
                for (int i = 0; i < corners.Length; i++) corners[i % 3 == 0 ? i : i % 3 == 1 ? i + 1 : i - 1] = Short();
                if (corners.Length > 0) lists.Add((look, corners));
            }
            var mesh = new Mesh { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = new Il2CppStructArray<Vector3>(places);
            mesh.normals = new Il2CppStructArray<Vector3>(normals);
            mesh.uv = new Il2CppStructArray<Vector2>(uv);
            mesh.subMeshCount = lists.Count;
            for (int k = 0; k < lists.Count; k++) mesh.SetTriangles(new Il2CppStructArray<int>(lists[k].Corners), k);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            Known[name] = new Cast(mesh, new Il2CppReferenceArray<Material>(lists.Select(l => l.Look).ToArray()), points);
        }
        if (at != data.Length) throw new InvalidDataException($"read {at} of {data.Length} bytes");
    }
}
