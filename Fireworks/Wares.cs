using DooDesch.Localization;
using Il2CppScheduleOne;
using S1API.Items;
using UnityEngine.Rendering;
using WhiteChristmas.Snowballs;
using ItemCreator = S1API.Items.ItemCreator;

namespace WhiteChristmas.Fireworks;

/// <summary>The three fireworks and Santa's bell as items of the inventory, and their models, which are made in code.</summary>
internal static class Wares
{
    internal const string Rocket = "wc_rocket", Fountain = "wc_fountain", Battery = "wc_battery", Bell = "wc_bell";
    /// <summary>What can be lit.</summary>
    internal static readonly string[] All = { Rocket, Fountain, Battery };

    private static readonly Dictionary<string, Mesh> Meshes = new();
    private static readonly Dictionary<string, Material> Paints = new();
    private static Texture2D? _stripes;

    /// <summary>Known before a save loads its inventories, in winter and out of it, so that nothing gets lost.</summary>
    internal static void Register()
    {
        Make(Rocket, L10n.T("Firework Rocket"), L10n.T("Whistles up and bursts over the roofs. Light it outside."), "rocket", 10);
        Make(Fountain, L10n.T("Firework Fountain"), L10n.T("Sprays sparks for 20 seconds. Light it outside."), "fountain", 10);
        Make(Battery, L10n.T("Firework Battery"), L10n.T("25 shots from one box. Light it outside."), "battery", 5);
        Make(Bell, L10n.T("Santa's Bell"), L10n.T("Ring it outside and Santa comes flying."), "bell", 10);
    }

    private static void Make(string id, string name, string description, string icon, int stack)
    {
        if (Registry.Instance._GetItem(id, false) != null) return;
        // Lighting shows the model itself, so the item brings none.
        var inHand = ItemCreator.CreateEquippableBuilder().CreateBasicEquippable("WhiteChristmas " + icon).WithInteraction(true, false).Build();
        ItemCreator.CreateBuilder().WithBasicInfo(id, name, description, ItemCategory.Tools)
            .WithStackLimit(stack).WithPricing(0f, 0f).WithLegalStatus(LegalStatus.Legal)
            .WithIcon(SnowItems.Icon(icon)).WithEquippable(inHand).Build();
        Core.Log.Msg("items: registered " + id);
    }

    /// <summary>Metres from the ground to where the fuse is and where the sparks come out.</summary>
    internal static float FuseHeight(string id) => id switch { Rocket => 0.3f, Fountain => 0.27f, _ => 0.2f };

    /// <summary>The model, standing on its origin. A rocket on the ground stands in a bottle.</summary>
    internal static GameObject Model(string id, bool standing, int layer)
    {
        var root = new GameObject("WhiteChristmas " + id);
        void Part(string mesh, string paint, Vector3 at, float turn = 0f)
        {
            var go = new GameObject(mesh) { layer = layer };
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = Shape(mesh);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Paint(paint);
            r.shadowCastingMode = standing ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
        switch (id)
        {
            case Rocket:
                if (standing) { Part("bottle", "glass", Vector3.zero); Part("neck", "glass", new Vector3(0f, 0.15f, 0f)); }
                Part("stick", "wood", new Vector3(0f, 0.03f, 0f));
                Part("charge", "stripes", new Vector3(0.026f, 0.33f, 0f));
                Part("band", "gold", new Vector3(0.026f, 0.325f, 0f));
                Part("band", "gold", new Vector3(0.026f, 0.5f, 0f));
                Part("tip", "red", new Vector3(0.026f, 0.52f, 0f));
                break;
            case Bell:
                Part("bell", "gold", Vector3.zero);
                Part("clapper", "dark", new Vector3(0f, -0.012f, 0f));
                Part("grip", "wood", new Vector3(0f, 0.088f, 0f));
                Part("collar", "red", new Vector3(0f, 0.084f, 0f));
                break;
            case Fountain:
                Part("foot", "green", Vector3.zero);
                Part("cone", "stripes", new Vector3(0f, 0.02f, 0f));
                Part("mouth", "gold", new Vector3(0f, 0.235f, 0f));
                break;
            default:
                Part("box", "red", Vector3.zero);
                Part("rim", "gold", new Vector3(0f, 0.012f, 0f));
                Part("rim", "gold", new Vector3(0f, 0.158f, 0f));
                Part("rim2", "stripes", new Vector3(0f, 0.062f, 0f));
                for (int i = 0; i < 25; i++) Part("tube", "dark", new Vector3((i % 5 - 2) * 0.062f, 0.186f, (i / 5 - 2) * 0.062f));
                break;
        }
        return root;
    }

    private static Mesh Shape(string name)
    {
        if (Meshes.TryGetValue(name, out var known) && known != null) return known;
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var t = new List<int>();
        switch (name)
        {
            case "bottle": Turned(v, uv, t, 20, (0.001f, 0f), (0.042f, 0f), (0.044f, 0.02f), (0.044f, 0.11f), (0.03f, 0.145f), (0.018f, 0.155f)); break;
            case "neck": Turned(v, uv, t, 20, (0.017f, 0f), (0.015f, 0.07f), (0.019f, 0.072f), (0.019f, 0.085f), (0.012f, 0.085f)); break;
            case "stick": Turned(v, uv, t, 6, (0.001f, 0f), (0.005f, 0f), (0.005f, 0.4f), (0.001f, 0.4f)); break;
            case "charge": Turned(v, uv, t, 20, (0.001f, 0f), (0.032f, 0f), (0.032f, 0.19f), (0.001f, 0.19f)); break;
            case "band": Turned(v, uv, t, 20, (0.001f, 0f), (0.0335f, 0f), (0.0335f, 0.02f), (0.001f, 0.02f)); break;
            case "tip": Turned(v, uv, t, 20, (0.001f, 0f), (0.042f, 0f), (0.001f, 0.1f)); break;
            case "foot": Turned(v, uv, t, 24, (0.001f, 0f), (0.1f, 0f), (0.1f, 0.02f), (0.001f, 0.02f)); break;
            case "cone": Turned(v, uv, t, 24, (0.078f, 0f), (0.024f, 0.22f), (0.001f, 0.22f)); break;
            case "mouth": Turned(v, uv, t, 24, (0.03f, 0f), (0.026f, 0.016f), (0.012f, 0.016f), (0.01f, 0.004f), (0.001f, 0.004f)); break;
            case "bell": Turned(v, uv, t, 32, (0.001f, 0.078f), (0.026f, 0.072f), (0.034f, 0.04f), (0.05f, 0.004f), (0.054f, 0f), (0.056f, 0.004f), (0.047f, 0.02f), (0.039f, 0.045f), (0.034f, 0.07f), (0.022f, 0.084f), (0.001f, 0.088f)); break;
            case "clapper": Turned(v, uv, t, 14, (0.001f, 0f), (0.011f, 0.005f), (0.011f, 0.015f), (0.003f, 0.022f), (0.003f, 0.08f)); break;
            case "grip": Turned(v, uv, t, 16, (0.009f, 0f), (0.013f, 0.03f), (0.011f, 0.07f), (0.015f, 0.09f), (0.011f, 0.102f), (0.001f, 0.106f)); break;
            case "collar": Turned(v, uv, t, 20, (0.001f, 0f), (0.019f, 0f), (0.021f, 0.006f), (0.019f, 0.012f), (0.001f, 0.012f)); break;
            case "tube": Turned(v, uv, t, 12, (0.026f, 0f), (0.026f, 0.012f), (0.021f, 0.012f), (0.02f, 0.002f), (0.001f, 0.002f)); break;
            case "box": Box(v, uv, t, 0.33f, 0.186f); break;
            case "rim": Box(v, uv, t, 0.334f, 0.016f); break;
            default: Box(v, uv, t, 0.333f, 0.062f); break;
        }
        var mesh = new Mesh { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = v.ToArray();
        mesh.uv = uv.ToArray();
        mesh.triangles = t.ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return Meshes[name] = mesh;
    }

    // A profile of (radius, height) turned around the upright axis. Every ring has points of its own, so edges stay sharp.
    private static void Turned(List<Vector3> v, List<Vector2> uv, List<int> t, int around, params (float R, float Y)[] profile)
    {
        for (int p = 0; p + 1 < profile.Length; p++)
        {
            int start = v.Count;
            for (int i = 0; i <= around; i++)
            {
                float a = i * Mathf.PI * 2f / around;
                foreach (var (r, y) in new[] { profile[p], profile[p + 1] })
                {
                    v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                    uv.Add(new Vector2(i / (float)around * 2f, y * 8f));
                }
            }
            for (int i = 0; i < around; i++)
            {
                int k = start + i * 2;
                t.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 });
            }
        }
    }

    private static void Box(List<Vector3> v, List<Vector2> uv, List<int> t, float wide, float high)
    {
        float h = wide / 2f;
        void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u, float w)
        {
            int i = v.Count;
            v.AddRange(new[] { a, b, c, d });
            uv.AddRange(new[] { new Vector2(0f, 0f), new Vector2(0f, w), new Vector2(u, w), new Vector2(u, 0f) });
            t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        for (int k = 0; k < 4; k++)
        {
            var q = Quaternion.Euler(0f, k * 90f, 0f);
            Side(q * new Vector3(-h, 0f, -h), q * new Vector3(-h, high, -h), q * new Vector3(h, high, -h), q * new Vector3(h, 0f, -h), wide * 12f, high * 12f);
        }
        Side(new Vector3(-h, high, -h), new Vector3(-h, high, h), new Vector3(h, high, h), new Vector3(h, high, -h), 1f, 1f);
    }

    private static Material Paint(string name)
    {
        if (Paints.TryGetValue(name, out var known) && known != null) return known;
        var (colour, metal, smooth) = name switch
        {
            "red" => (new Color(0.62f, 0.03f, 0.04f), 0f, 0.45f),
            "green" => (new Color(0.03f, 0.24f, 0.09f), 0f, 0.45f),
            "gold" => (new Color(0.85f, 0.58f, 0.18f), 0.75f, 0.7f),
            "wood" => (new Color(0.5f, 0.34f, 0.19f), 0f, 0.2f),
            "glass" => (new Color(0.03f, 0.13f, 0.05f), 0.1f, 0.92f),
            "dark" => (new Color(0.05f, 0.045f, 0.045f), 0f, 0.25f),
            _ => (Color.white, 0f, 0.4f),
        };
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WhiteChristmas ware " + name, hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", colour);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        if (name == "stripes") m.SetTexture("_BaseMap", Stripes());
        return Paints[name] = m;
    }

    private static Texture2D Stripes()
    {
        if (_stripes != null) return _stripes;
        const int n = 64;
        _stripes = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "WhiteChristmas stripes", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat };
        var pixels = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(n * n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                pixels[y * n + x] = (x + y) % 32 < 16 ? new Color32(196, 18, 24, 255) : new Color32(244, 238, 226, 255);
        _stripes.SetPixels32(pixels);
        _stripes.Apply(true, false);
        return _stripes;
    }
}
