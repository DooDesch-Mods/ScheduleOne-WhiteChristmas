using System.Reflection;

namespace WhiteChristmas;

/// <summary>The embedded shaders, materials and particle prefabs. Only the native bundle loader works in this game.</summary>
internal static class Bundle
{
    // Kept, as a bundle that is collected takes its assets with it.
    private static readonly List<Il2CppAssetBundle> Loaded = new();
    private static bool _tried;
    private static readonly Dictionary<string, Shader> Shaders = new();
    private static readonly Dictionary<string, GameObject> Prefabs = new();

    internal static Shader Shader(string name)
    {
        Load();
        return Shaders.TryGetValue(name, out var s) && s != null ? s
            : throw new InvalidOperationException("shader " + name + " is not in the bundle");
    }

    internal static Material Material(string shader)
    {
        var m = new Material(Shader(shader)) { hideFlags = HideFlags.HideAndDontSave };
        return m;
    }

    internal static GameObject Prefab(string name)
    {
        Load();
        return Prefabs.TryGetValue(name, out var p) && p != null ? p
            : throw new InvalidOperationException("prefab " + name + " is not in the bundle");
    }

    internal static byte[] Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("resource " + name + " is not in this build");
        var bytes = new byte[stream.Length];
        int off = 0;
        while (off < bytes.Length)
        {
            int read = stream.Read(bytes, off, bytes.Length - off);
            if (read <= 0) throw new EndOfStreamException("resource " + name + " is cut off");
            off += read;
        }
        return bytes;
    }

    private static void Load()
    {
        if (_tried) return;
        _tried = true;
        Load("WhiteChristmas.bundle");
        Load("WhiteChristmas.santafx");
        Core.Log.Msg($"bundle: {Shaders.Count} shaders ({string.Join(", ", Shaders.Keys)}), {Prefabs.Count} effects ({string.Join(", ", Prefabs.Keys)})");
    }

    private static void Load(string resource)
    {
        var bundle = Il2CppAssetBundleManager.LoadFromMemory(Resource(resource))
            ?? throw new InvalidOperationException("the asset bundle " + resource + " did not load");
        Loaded.Add(bundle);
        foreach (var s in bundle.LoadAllAssets<Shader>())
        {
            if (s == null) continue;
            // UnloadUnusedAssets would otherwise take a shader no material uses at that moment.
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            Shaders[s.name] = s;
            if (!s.isSupported) Core.Log.Warning("shader " + s.name + " is not supported here and will draw magenta");
        }
        foreach (var p in bundle.LoadAllAssets<GameObject>())
        {
            if (p == null) continue;
            p.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            Prefabs[p.name] = p;
        }
    }
}
