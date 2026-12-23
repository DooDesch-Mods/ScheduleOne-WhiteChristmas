using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace WhiteChristmas.Santa;

/// <summary>
/// Santa's sled with its sack and shaft, packed by Assets/sled.py into sled.bin. The runners stand on y = 0 and it looks along z.
/// The meshes, the atlas and the materials are read once and stay.
/// </summary>
internal sealed class Sled
{
    // The order of the index lists in sled.bin.
    private enum Look { Paint, Gold, Cloth, Glow }

    private sealed record Part(Mesh Mesh, Il2CppReferenceArray<Material> Materials);

    private static readonly Dictionary<string, Part> Parts = new();
    private static readonly Dictionary<string, Vector3> Points = new();
    private static Material[]? _looks;

    private readonly Dictionary<string, Transform> _marks = new();
    private readonly GameObject _whole, _torn;

    internal Transform Root { get; }
    /// <summary>The middle of the cushion's top.</summary>
    internal Transform Seat => _marks["seat"];
    /// <summary>The wooden shaft that reaches forward between the first pair of reindeer.</summary>
    internal Transform Shaft { get; }
    internal bool Ripped { get; private set; }

    /// <summary>The ring a trace hangs on; -1 is left, 1 is right.</summary>
    internal Transform Hitch(int side) => Mark("hitch", side);

    /// <summary>The flame of a lantern.</summary>
    internal Transform Lantern(int side) => Mark("lantern", side);

    /// <summary>The rear end of a runner.</summary>
    internal Transform Trail(int side) => Mark("trail", side);

    internal static Sled Add(Transform parent)
    {
        Load();
        return new Sled(parent);
    }

    private Sled(Transform parent)
    {
        // The name carries "WhiteChristmas", which keeps the snow's height map from treating it as a roof.
        Root = Tree.Make.Node("WhiteChristmas sled", parent, Vector3.zero).transform;
        Show("sled", Root);
        Shaft = Show("pole", Root).transform;
        _whole = Show("sack", Root);
        _torn = Show("sack-torn", Root);
        _torn.SetActive(false);
        foreach (var (name, at) in Points)
        {
            if (name == "seat") { _marks[name] = Tree.Make.Node(name, Root, at).transform; continue; }
            _marks[name + "-right"] = Tree.Make.Node(name + "-right", Root, at).transform;
            _marks[name + "-left"] = Tree.Make.Node(name + "-left", Root, new Vector3(-at.x, at.y, at.z)).transform;
        }
    }

    private Transform Mark(string name, int side) => _marks[name + (side < 0 ? "-left" : "-right")];

    /// <summary>Swaps the full sack for the torn one.</summary>
    internal void Rip()
    {
        if (Ripped) return;
        Ripped = true;
        _whole.SetActive(false);
        _torn.SetActive(true);
    }

    private static GameObject Show(string name, Transform parent)
    {
        var part = Parts[name];
        var renderer = Tree.Make.Show("WhiteChristmas " + name, parent, Vector3.zero, part.Mesh, part.Materials[0], name != "strap");
        renderer.sharedMaterials = part.Materials;
        return renderer.gameObject;
    }

    /// <summary>A leather strap for a rein or a trace. Each has a mesh of its own, which goes with it.</summary>
    internal static Band Strap(Transform parent)
    {
        Load();
        return new Band(parent);
    }

    internal sealed class Band
    {
        private readonly Transform _at;
        private readonly Mesh _mesh;
        private readonly Vector3[] _straight;
        private readonly Il2CppStructArray<Vector3> _bent;
        private float _sag;

        internal Band(Transform parent)
        {
            _at = Show("strap", parent).transform;
            var filter = _at.GetComponent<MeshFilter>();
            _mesh = Object.Instantiate(Parts["strap"].Mesh);
            _mesh.name = "WhiteChristmas strap";
            _mesh.hideFlags = HideFlags.HideAndDontSave;
            _mesh.MarkDynamic();
            filter.sharedMesh = _mesh;
            _straight = _mesh.vertices;
            _bent = new Il2CppStructArray<Vector3>(_straight);
        }

        /// <summary>Spans it between two points of the world; its middle hangs <paramref name="sag"/> metres lower.</summary>
        internal void Span(Vector3 from, Vector3 to, float sag)
        {
            var way = to - from;
            float length = way.magnitude;
            if (length < 0.01f) return;
            float size = Sleigh.Size;
            _at.SetPositionAndRotation(from, Quaternion.LookRotation(way));
            var parent = _at.parent;
            float outer = parent == null ? 1f : parent.lossyScale.x;
            _at.localScale = new Vector3(size, size, length) / outer;
            // The mesh only changes when the sag does, so a strap that keeps it costs nothing.
            if (Mathf.Abs(sag - _sag) < 0.004f) return;
            _sag = sag;
            for (int i = 0; i < _straight.Length; i++)
            {
                var p = _straight[i];
                p.y -= 4f * p.z * (1f - p.z) * sag / size;
                _bent[i] = p;
            }
            _mesh.vertices = _bent;
            _mesh.RecalculateBounds();
        }

        internal void Destroy()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_at != null) Object.Destroy(_at.gameObject);
        }
    }

    /// <summary>Reads the file; call it while the game loads, so the first flight does not stutter.</summary>
    internal static void Load()
    {
        if (_looks != null) return;
        byte[] data = Bundle.Resource("WhiteChristmas.sled.bin");
        int at = 4;
        float Float() { at += 4; return BitConverter.ToSingle(data, at - 4); }
        int Int() { at += 4; return BitConverter.ToInt32(data, at - 4); }
        int Short() { at += 2; return BitConverter.ToUInt16(data, at - 2); }
        string Name() { int n = data[at++]; at += n; return Encoding.ASCII.GetString(data, at - n, n); }

        if (Encoding.ASCII.GetString(data, 0, 4) != "WCD1") throw new InvalidDataException("sled.bin has an unknown format");
        Texture2D Picture(string name, bool linear)
        {
            int length = Int();
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
            {
                name = "WhiteChristmas sled " + name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
            };
            if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(data.AsSpan(at, length).ToArray()), false)) throw new InvalidDataException("the " + name + " in sled.bin does not load");
            at += length;
            texture.Compress(true);
            texture.Apply(false, true);
            return texture;
        }

        var atlas = Picture("atlas", false);
        var relief = Picture("relief", true);
        for (int n = data[at++]; n > 0; n--)
        {
            string name = Name();
            Points[name] = new Vector3(Float(), Float(), Float());
        }

        Material Paint(string name, float metallic, float smoothness)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WhiteChristmas sled " + name, hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", atlas);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.SetTexture("_BumpMap", relief);
            m.EnableKeyword("_NORMALMAP");
            return m;
        }

        var looks = new[] { Paint("paint", 0f, 0.72f), Paint("gold", 0.35f, 0.68f), Paint("cloth", 0f, 0.1f), Paint("glow", 0f, 0.4f) };
        var glow = looks[(int)Look.Glow];
        glow.EnableKeyword("_EMISSION");
        glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        glow.SetTexture("_EmissionMap", atlas);
        glow.SetColor("_EmissionColor", new Color(2.2f, 2.2f, 2.2f));

        for (int n = data[at++]; n > 0; n--)
        {
            string name = Name();
            float step = Float();
            var middle = new Vector3(Float(), Float(), Float());
            int count = Short();
            var places = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++, at += 13)
            {
                places[i] = new Vector3(middle.x + step * BitConverter.ToInt16(data, at), middle.y + step * BitConverter.ToInt16(data, at + 2), middle.z + step * BitConverter.ToInt16(data, at + 4));
                normals[i] = new Vector3((sbyte)data[at + 6] / 127f, (sbyte)data[at + 7] / 127f, (sbyte)data[at + 8] / 127f);
                uv[i] = new Vector2(BitConverter.ToUInt16(data, at + 9) / 65535f, BitConverter.ToUInt16(data, at + 11) / 65535f);
            }
            var lists = new List<(Material Look, int[] Corners)>();
            for (int k = 0; k < looks.Length; k++)
            {
                var corners = new int[Int()];
                for (int i = 0; i < corners.Length; i++) corners[i] = Short();
                if (corners.Length > 0) lists.Add((looks[k], corners));
            }
            var mesh = new Mesh { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = new Il2CppStructArray<Vector3>(places);
            mesh.normals = new Il2CppStructArray<Vector3>(normals);
            mesh.uv = new Il2CppStructArray<Vector2>(uv);
            mesh.subMeshCount = lists.Count;
            for (int k = 0; k < lists.Count; k++) mesh.SetTriangles(new Il2CppStructArray<int>(lists[k].Corners), k);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            Parts[name] = new Part(mesh, new Il2CppReferenceArray<Material>(lists.Select(l => l.Look).ToArray()));
        }
        _looks = looks;
        Core.Log.Msg($"sled: {Parts.Count} parts, {Points.Count} points");
    }
}
