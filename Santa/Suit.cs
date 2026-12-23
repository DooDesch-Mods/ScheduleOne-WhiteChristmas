using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace WhiteChristmas.Santa;

/// <summary>
/// Santa's beard, belt and fur trimmings, packed by Assets/suit.py into suit.bin: one skinned mesh that hangs on the bones of
/// the game's figure. It is read once and stays.
/// </summary>
internal static class Suit
{
    private static string[] _bones = Array.Empty<string>();
    private static Mesh? _mesh;
    private static Material? _paint;

    /// <summary>Puts it on a figure.</summary>
    internal static void Add(Transform figure, IEnumerable<Transform> bones)
    {
        Load();
        var known = new Dictionary<string, Transform>();
        foreach (var b in bones) known[b.name[(b.name.IndexOf(':') + 1)..]] = b;
        var skin = Tree.Make.Node("WhiteChristmas santa suit", figure, Vector3.zero).AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = _mesh;
        skin.bones = new Il2CppReferenceArray<Transform>(_bones.Select(n => known[n]).ToArray());
        skin.rootBone = known["Hips"];
        skin.sharedMaterial = _paint;
        skin.quality = SkinQuality.Bone2;
        skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Room for every pose, in the measure of the bone.
        float metre = figure.parent.lossyScale.x / skin.rootBone.lossyScale.x;
        skin.localBounds = new Bounds(new Vector3(0f, 0.2f, 0.2f) * metre, Vector3.one * (2.4f * metre));
    }

    /// <summary>Reads the file; call it while the game loads, so the first flight does not stutter.</summary>
    internal static void Load()
    {
        if (_mesh != null) return;
        byte[] data = Bundle.Resource("WhiteChristmas.suit.bin");
        const int Colours = 64, Stride = 18;
        if (Encoding.ASCII.GetString(data, 0, 4) != "WCF1") throw new InvalidDataException("suit.bin has an unknown format");
        int at = 4;
        var palette = new Il2CppStructArray<Color32>(Colours);
        for (int i = 0; i < Colours; i++, at += 3) palette[i] = new Color32(data[at], data[at + 1], data[at + 2], 255);
        var texture = Keep(new Texture2D(Colours, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }, "suit colours");
        texture.SetPixels32(palette);
        texture.Apply(false, true);

        _bones = new string[data[at++]];
        var ways = new Il2CppStructArray<Matrix4x4>(_bones.Length);
        for (int i = 0; i < _bones.Length; i++)
        {
            _bones[i] = Encoding.ASCII.GetString(data, at + 1, data[at]);
            at += 1 + data[at];
            Vector4 Row(int r) => new(BitConverter.ToSingle(data, at + r * 16), BitConverter.ToSingle(data, at + r * 16 + 4), BitConverter.ToSingle(data, at + r * 16 + 8), BitConverter.ToSingle(data, at + r * 16 + 12));
            Vector4 x = Row(0), y = Row(1), z = Row(2);
            ways[i] = new Matrix4x4 { m00 = x.x, m01 = x.y, m02 = x.z, m03 = x.w, m10 = y.x, m11 = y.y, m12 = y.z, m13 = y.w, m20 = z.x, m21 = z.y, m22 = z.z, m23 = z.w, m33 = 1f };
            at += 48;
        }

        int count = BitConverter.ToUInt16(data, at), corners = BitConverter.ToInt32(data, at + 2);
        at += 6;
        var places = new Il2CppStructArray<Vector3>(count);
        var normals = new Il2CppStructArray<Vector3>(count);
        var uv = new Il2CppStructArray<Vector2>(count);
        var weights = new Il2CppStructArray<BoneWeight>(count);
        for (int i = 0; i < count; i++, at += Stride)
        {
            places[i] = new Vector3(BitConverter.ToInt16(data, at), BitConverter.ToInt16(data, at + 2), BitConverter.ToInt16(data, at + 4)) * 0.0001f;
            normals[i] = new Vector3((sbyte)data[at + 6], (sbyte)data[at + 7], (sbyte)data[at + 8]).normalized;
            uv[i] = new Vector2((data[at + 9] + 0.5f) / Colours, 0.5f);
            weights[i] = new BoneWeight
            {
                boneIndex0 = data[at + 10], boneIndex1 = data[at + 11], boneIndex2 = data[at + 12], boneIndex3 = data[at + 13],
                weight0 = data[at + 14] / 255f, weight1 = data[at + 15] / 255f, weight2 = data[at + 16] / 255f, weight3 = data[at + 17] / 255f,
            };
        }
        var triangles = new Il2CppStructArray<int>(corners);
        for (int i = 0; i < corners; i++, at += 2) triangles[i] = BitConverter.ToUInt16(data, at);
        _mesh = Keep(new Mesh { vertices = places, normals = normals, uv = uv, boneWeights = weights, triangles = triangles }, "santa suit");
        _mesh.bindposes = ways;
        _mesh.RecalculateBounds();

        _paint = Keep(new Material(Shader.Find("Universal Render Pipeline/Lit")), "santa suit");
        _paint.SetColor("_BaseColor", Color.white);
        _paint.SetTexture("_BaseMap", texture);
        _paint.SetFloat("_Metallic", 0f);
        _paint.SetFloat("_Smoothness", 0.12f);
        Core.Log.Msg($"suit: {count} vertices on {_bones.Length} bones");
    }

    private static T Keep<T>(T thing, string name) where T : Object
    {
        thing.name = "WhiteChristmas " + name;
        thing.hideFlags = HideFlags.HideAndDontSave;
        return thing;
    }
}
