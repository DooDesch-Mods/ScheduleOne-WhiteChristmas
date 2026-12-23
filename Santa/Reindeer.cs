using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace WhiteChristmas.Santa;

/// <summary>
/// One reindeer in its harness: a skinned mesh, its bones and the gallop that Assets/reindeer.py packs into reindeer.bin.
/// The model stands with its hooves on y = 0 and looks along z. The meshes, the texture and the materials are read once and stay.
/// </summary>
internal sealed class Reindeer
{
    /// <summary>One bound of the gallop.</summary>
    internal const float StrideSeconds = 0.55f;
    // Beyond this the mesh with fewer triangles does.
    private const float Far = 45f, FarBack = 41f;

    private sealed record Bone(string Name, int Parent, Vector3 Pivot);

    private static Bone[] _bones = Array.Empty<Bone>(), _points = Array.Empty<Bone>();
    private static Vector2[] _bob = Array.Empty<Vector2>();
    private static float[] _turns = Array.Empty<float>();
    private static Mesh? _near, _far, _ball;
    private static Il2CppReferenceArray<Material>? _coat;
    private static Material? _red;

    private readonly Transform[] _joints;
    private readonly Dictionary<string, Transform> _marks = new();
    private readonly SkinnedMeshRenderer _skin;
    private bool _isFar;

    /// <summary>Put this where the animal is; its hooves are at the origin.</summary>
    internal Transform Root { get; }
    /// <summary>The middle of the nose, for a glow.</summary>
    internal Transform Nose => _marks["nose"];
    internal Transform Head { get; }

    /// <summary>The ring of the bridle that a rein is tied to; -1 is left, 1 is right.</summary>
    internal Transform Bit(int side) => _marks[side < 0 ? "bit-left" : "bit-right"];

    /// <summary>The ring for a trace: in front at the collar, where the animal behind pulls, or at the thigh, where the strap ends.</summary>
    internal Transform Trace(int side, bool front) => _marks[(front ? "front" : "back") + (side < 0 ? "-left" : "-right")];

    /// <summary>Makes a reindeer; <paramref name="rudolf"/> gets the shining nose.</summary>
    internal static Reindeer Add(Transform parent, bool rudolf)
    {
        Load();
        return new Reindeer(parent, rudolf);
    }

    private Reindeer(Transform parent, bool rudolf)
    {
        // The name carries "WhiteChristmas", which keeps the snow's height map from treating it as a roof.
        Root = Tree.Make.Node("WhiteChristmas reindeer", parent, Vector3.zero).transform;
        _joints = new Transform[_bones.Length];
        for (int i = 0; i < _bones.Length; i++)
        {
            int up = _bones[i].Parent;
            _joints[i] = Tree.Make.Node(_bones[i].Name, up < 0 ? Root : _joints[up], _bones[i].Pivot - (up < 0 ? Vector3.zero : _bones[up].Pivot)).transform;
        }
        foreach (var p in _points) _marks[p.Name] = Tree.Make.Node(p.Name, _joints[p.Parent], p.Pivot - _bones[p.Parent].Pivot).transform;
        Head = _joints[Array.FindIndex(_bones, b => b.Name == "head")];

        _skin = Tree.Make.Node("WhiteChristmas reindeer skin", Root, Vector3.zero).AddComponent<SkinnedMeshRenderer>();
        _skin.sharedMesh = _near;
        _skin.bones = new Il2CppReferenceArray<Transform>(_joints);
        _skin.rootBone = _joints[0];
        _skin.sharedMaterials = _coat;
        _skin.quality = SkinQuality.Bone4;
        _skin.updateWhenOffscreen = false;
        // Room for every pose, around the middle of the body.
        _skin.localBounds = new Bounds(new Vector3(0f, 0.25f, 0.1f), new Vector3(1.5f, 3f, 3.4f));
        if (rudolf) Tree.Make.Show("WhiteChristmas red nose", Nose, Vector3.zero, _ball!, _red!, false).transform.localScale = new Vector3(0.116f, 0.1f, 0.1f);
        Pose(0f, 0f);
    }

    /// <summary>The gallop at that second; <paramref name="phase"/> from 0 to 1 keeps a team out of step.</summary>
    internal void Pose(float t, float phase)
    {
        int frames = _bob.Length, count = _bones.Length;
        float at = Mathf.Repeat(t / StrideSeconds + phase, 1f) * frames;
        int a = Math.Min((int)at, frames - 1), b = (a + 1) % frames;
        float k = at - a;
        Vector2 bob = _bob[a] + (_bob[b] - _bob[a]) * k;
        _joints[0].localPosition = _bones[0].Pivot + new Vector3(0f, bob.x, bob.y);
        for (int i = 0; i < count; i++)
        {
            float from = _turns[a * count + i], half = (from + (_turns[b * count + i] - from) * k) * -0.5f * Mathf.Deg2Rad;
            _joints[i].localRotation = new Quaternion(MathF.Sin(half), 0f, 0f, MathF.Cos(half));
        }

        var cam = PlayerSingleton<PlayerCamera>.Instance;
        if (cam == null) return;
        float away = (cam.transform.position - Root.position).magnitude;
        bool far = away > (_isFar ? FarBack : Far);
        if (far == _isFar) return;
        _isFar = far;
        _skin.sharedMesh = far ? _far : _near;
    }

    /// <summary>Reads the file; call it while the game loads, so the first flight does not stutter.</summary>
    internal static void Load()
    {
        if (_coat != null) return;
        byte[] data = Bundle.Resource("WhiteChristmas.reindeer.bin");
        int at = 0;
        int Byte() => data[at++];
        int Int() { at += 4; return BitConverter.ToInt32(data, at - 4); }
        float Float() { at += 4; return BitConverter.ToSingle(data, at - 4); }
        Vector3 Place() => new(Float(), Float(), Float());
        string Name() { int n = Byte(); at += n; return Encoding.ASCII.GetString(data, at - n, n); }
        Bone[] Bones()
        {
            var all = new Bone[Byte()];
            for (int i = 0; i < all.Length; i++) all[i] = new Bone(Name(), (sbyte)Byte(), Place());
            return all;
        }

        if (Encoding.ASCII.GetString(data, 0, 4) != "WCR1") throw new InvalidDataException("reindeer.bin has an unknown format");
        at = 4;
        int length = Int();
        var picture = new Il2CppStructArray<byte>(data.AsSpan(at, length).ToArray());
        at += length;
        var texture = Keep(new Texture2D(2, 2, TextureFormat.RGBA32, true), "reindeer");
        if (!ImageConversion.LoadImage(texture, picture, true)) throw new InvalidDataException("the picture in reindeer.bin does not load");
        texture.filterMode = FilterMode.Trilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.anisoLevel = 4;

        _bones = Bones();
        _points = Bones();
        _bob = new Vector2[Byte()];
        for (int i = 0; i < _bob.Length; i++) _bob[i] = new Vector2(Float(), Float());
        _turns = new float[_bob.Length * _bones.Length];
        for (int i = 0; i < _turns.Length; i++) _turns[i] = Float();
        for (int n = Byte(); n > 0; n--)
        {
            string name = Name();
            var mesh = Read(data, ref at, name);
            if (name == "far") _far = mesh;
            else _near = mesh;
        }
        if (_near == null || _far == null) throw new InvalidDataException("reindeer.bin lacks a mesh");

        var v = new List<Vector3>();
        var t = new List<int>();
        Tree.Make.Sphere(v, t, Vector3.zero, 0.5f, 14, 20);
        _ball = Keep(new Mesh { vertices = v.ToArray(), normals = v.Select(p => p.normalized).ToArray(), triangles = t.ToArray() }, "red nose");
        _ball.RecalculateBounds();
        _red = Paint("red nose", null, new Color(1f, 0.05f, 0.03f), 0.85f);
        _red.EnableKeyword("_EMISSION");
        _red.SetColor("_EmissionColor", new Color(2.2f, 0.06f, 0.03f));
        _coat = new Il2CppReferenceArray<Material>(new[] { Paint("reindeer coat", texture, Color.white, 0.1f), Paint("reindeer eyes and bells", texture, Color.white, 0.75f) });
        Core.Log.Msg($"reindeer: {_near.vertexCount} and {_far.vertexCount} vertices, {_bones.Length} bones, texture {texture.width} px");
    }

    private static Mesh Read(byte[] data, ref int at, string name)
    {
        const int Stride = 21;
        float step = BitConverter.ToSingle(data, at);
        var middle = new Vector3(BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8), BitConverter.ToSingle(data, at + 12));
        int count = BitConverter.ToUInt16(data, at + 16), parts = data[at + 18];
        at += 19;
        var lengths = new int[parts];
        for (int i = 0; i < parts; i++, at += 4) lengths[i] = BitConverter.ToInt32(data, at);
        var places = new Il2CppStructArray<Vector3>(count);
        var normals = new Il2CppStructArray<Vector3>(count);
        var uv = new Il2CppStructArray<Vector2>(count);
        var weights = new Il2CppStructArray<BoneWeight>(count);
        for (int i = 0; i < count; i++, at += Stride)
        {
            places[i] = middle + step * new Vector3(BitConverter.ToInt16(data, at), BitConverter.ToInt16(data, at + 2), BitConverter.ToInt16(data, at + 4));
            normals[i] = new Vector3((sbyte)data[at + 6], (sbyte)data[at + 7], (sbyte)data[at + 8]).normalized;
            uv[i] = new Vector2(BitConverter.ToUInt16(data, at + 9), BitConverter.ToUInt16(data, at + 11)) / 65535f;
            weights[i] = new BoneWeight
            {
                boneIndex0 = data[at + 13], boneIndex1 = data[at + 14], boneIndex2 = data[at + 15], boneIndex3 = data[at + 16],
                weight0 = data[at + 17] / 255f, weight1 = data[at + 18] / 255f, weight2 = data[at + 19] / 255f, weight3 = data[at + 20] / 255f,
            };
        }
        var mesh = Keep(new Mesh { vertices = places, normals = normals, uv = uv, boneWeights = weights }, "reindeer " + name);
        mesh.bindposes = new Il2CppStructArray<Matrix4x4>(_bones.Select(b => Matrix4x4.Translate(-b.Pivot)).ToArray());
        mesh.subMeshCount = parts;
        for (int p = 0; p < parts; p++)
        {
            var triangles = new Il2CppStructArray<int>(lengths[p]);
            for (int i = 0; i < lengths[p]; i++, at += 2) triangles[i] = BitConverter.ToUInt16(data, at);
            mesh.SetTriangles(triangles, p);
        }
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Material Paint(string name, Texture? texture, Color colour, float smoothness)
    {
        var m = Keep(new Material(Shader.Find("Universal Render Pipeline/Lit")), name);
        m.SetColor("_BaseColor", colour);
        if (texture != null) m.SetTexture("_BaseMap", texture);
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Smoothness", smoothness);
        return m;
    }

    private static T Keep<T>(T thing, string name) where T : Object
    {
        thing.name = "WhiteChristmas " + name;
        thing.hideFlags = HideFlags.HideAndDontSave;
        return thing;
    }
}
