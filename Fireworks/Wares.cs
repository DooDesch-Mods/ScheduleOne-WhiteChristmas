using DooDesch.Localization;
using Il2CppScheduleOne;
using S1API.Items;
using UnityEngine.Rendering;
using WhiteChristmas.Snowballs;
using ItemCreator = S1API.Items.Storable.ItemCreator;

namespace WhiteChristmas.Fireworks;

/// <summary>The fireworks and Santa's bell as items of the inventory, and their models, which are made in code.</summary>
internal static class Wares
{
    internal const string Rocket = "wc_rocket", Fountain = "wc_fountain", Battery = "wc_battery", Bell = "wc_bell",
        Sparkler = "wc_sparkler", Cracker = "wc_cracker", Spinner = "wc_spinner", Candle = "wc_candle", Crate = "wc_crate",
        Desert = "wc_desert", Thud = "wc_m320", Orb = "wc_orb", Dragon = "wc_dragon", Komodo = "wc_komodo";

    /// <summary>One firework: what it costs in dollars, how long its fuse burns, how high above the ground the fuse
    /// sits, how wide a hole it melts, and how the model lies in the hand.</summary>
    internal sealed record Ware(string Id, string Icon, float Price, int Stack, float Fuse, float Height, float Hole, Vector3 Hand, Vector3 Turn, float Scale = 1f);

    private static readonly Vector3 Upright = new(-8f, 0f, -12f), Facing = new(-8f, 20f, -12f), Boxed = new(-14f, 24f, 0f);

    private static readonly Ware[] Stock =
    {
        new(Sparkler, "sparkler", 10f, 20, 0.4f, 0.3f, 0f, new(0.19f, -0.24f, 0.5f), new(12f, 0f, -14f)),
        new(Cracker, "cracker", 10f, 20, 2.2f, 0.09f, 0.1f, new(0.17f, -0.2f, 0.42f), new(-16f, 24f, -8f)),
        new(Spinner, "spinner", 15f, 20, 2f, 0.03f, 0.1f, new(0.17f, -0.19f, 0.42f), new(-32f, 0f, -12f)),
        new(Rocket, "rocket", 30f, 10, 2.2f, 0.3f, 0.14f, new(0.2f, -0.42f, 0.55f), Facing),
        new(Candle, "candle", 40f, 10, 2.4f, 0.41f, 0.12f, new(0.2f, -0.36f, 0.55f), Upright),
        new(Fountain, "fountain", 50f, 10, 2.6f, 0.27f, 0.14f, new(0.21f, -0.27f, 0.5f), Facing),
        new(Desert, "desert", 60f, 10, 2.6f, 0.16f, 0.16f, new(0.22f, -0.42f, 0.6f), new(-16f, 22f, -14f), 0.75f),
        new(Thud, "m320", 80f, 10, 3.6f, 0.13f, 0.08f, new(0.16f, -0.17f, 0.4f), Upright),
        new(Battery, "battery", 250f, 5, 2.6f, 0.2f, 0.3f, new(0.24f, -0.34f, 0.62f), Boxed),
        new(Orb, "orb", 300f, 5, 1f, 0.2f, 0.12f, new(0.18f, -0.22f, 0.45f), new(-6f, 14f, -8f)),
        new(Dragon, "dragon", 800f, 3, 2.8f, 0.14f, 0.16f, new(0.22f, -0.4f, 0.6f), Upright, 0.8f),
        new(Crate, "crate", 1200f, 2, 3.2f, 0.4f, 0.55f, new(0.27f, -0.4f, 0.75f), Boxed, 0.5f),
        new(Komodo, "komodo", 3000f, 1, 5f, 0.95f, 0.5f, new(0.27f, -0.52f, 0.8f), Upright, 0.45f),
    };

    private static readonly Dictionary<string, Ware> ById = Stock.ToDictionary(w => w.Id);

    /// <summary>What can be lit, cheapest first.</summary>
    internal static readonly string[] All = Stock.Select(w => w.Id).ToArray();

    internal static Ware? Find(string id) => ById.TryGetValue(id, out var w) ? w : null;

    private static readonly Dictionary<string, Mesh> Meshes = new();
    private static readonly Dictionary<string, Material> Paints = new();
    private static readonly Dictionary<string, Texture2D> Papers = new();

    /// <summary>Known before a save loads its inventories, in winter and out of it, so that nothing gets lost.</summary>
    internal static void Register()
    {
        Make(Sparkler, L10n.T("Sparkler"), L10n.T("Burns in your hand for 25 seconds. Wave it around."));
        Make(Cracker, L10n.T("Jumping Cracker"), L10n.T("Hops around and bangs. Nobody knows where to."));
        Make(Spinner, L10n.T("Ground Spinner"), L10n.T("Spins over the ground and whirrs."));
        Make(Rocket, L10n.T("Firework Rocket"), L10n.T("Whistles up and bursts over the roofs. Light it outside."));
        Make(Candle, L10n.T("Roman Candle"), L10n.T("Ten coloured balls, one after the other."));
        Make(Fountain, L10n.T("Firework Fountain"), L10n.T("Sprays sparks for 20 seconds. Light it outside."));
        Make(Desert, L10n.T("Desert Rocket"), L10n.T("By mail order. Always finds its target."));
        Make(Thud, L10n.T("M-320"), L10n.T("Small, red and surely not legal."));
        Make(Battery, L10n.T("Firework Battery"), L10n.T("25 shots from one box. Light it outside."));
        Make(Orb, L10n.T("Hallowed Orb"), L10n.T("Light it and count to three. Not to five."));
        Make(Dragon, L10n.T("Wizard's Dragon"), L10n.T("An old man with a pointed hat left it here. Keep your head down."));
        Make(Crate, L10n.T("Block Party"), L10n.T("100 shots from one crate. Tell the neighbours."));
        Make(Komodo, L10n.T("Komodo 3000"), L10n.T("One shot. Do not look at it."));
        Make(Bell, L10n.T("Santa's Bell"), L10n.T("Ring it outside and Santa comes flying."));
    }

    private static void Make(string id, string name, string description)
    {
        if (Registry.Instance._GetItem(id, false) != null) return;
        SnowItems.Forget(id);
        var ware = Find(id);
        string icon = ware?.Icon ?? "bell";
        // Lighting shows the model itself, so the item brings none.
        var inHand = ItemCreator.CreateEquippableBuilder().CreateBasicEquippable("WhiteChristmas " + icon).WithInteraction(true, false).Build();
        ItemCreator.CreateBuilder().WithBasicInfo(id, name, description, ItemCategory.Tools)
            .WithStackLimit(ware?.Stack ?? 10).WithPricing(ware?.Price ?? 0f, 0f).WithLegalStatus(LegalStatus.Legal)
            .WithIcon(SnowItems.Icon(icon)).WithEquippable(inHand).Build();
        SnowItems.KeepOutOfFilters(id);
        Core.Log.Msg("items: registered " + id);
    }

    /// <summary>The model, standing on its origin. A rocket on the ground stands in a bottle.</summary>
    internal static GameObject Model(string id, bool standing, int layer)
    {
        var root = new GameObject("WhiteChristmas " + id);
        GameObject Part(string mesh, string paint, Vector3 at, float turn = 0f, Vector3? scale = null)
        {
            var go = new GameObject(mesh) { layer = layer };
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, turn, 0f);
            go.transform.localScale = scale ?? Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = Shape(mesh);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Paint(paint);
            r.shadowCastingMode = standing ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }
        if (Casts.Has(id))
        {
            // The part that stays on the ground when the rest flies off, such as the bottle or the barrel.
            string ground = id + "-ground";
            var shadow = standing ? ShadowCastingMode.On : ShadowCastingMode.Off;
            Casts.Show(id, root.transform, layer).shadowCastingMode = shadow;
            if (Casts.Has(ground) && (standing || id != Rocket)) Casts.Show(ground, root.transform, layer).shadowCastingMode = shadow;
            return root;
        }
        var wide = new Vector3(1.6f, 1.6f, 1.6f);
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
            case Sparkler:
                Part("wire", "dark", Vector3.zero);
                Part("coat", "ash", new Vector3(0f, 0.12f, 0f));
                break;
            case Cracker:
                for (int i = 0; i < 6; i++) Part("squib", i % 2 == 0 ? "red" : "green", new Vector3((i % 3 - 1) * 0.021f, 0f, (i / 3 - 0.5f) * 0.021f));
                Part("cube", "gold", new Vector3(0f, 0.035f, 0f), 0f, new Vector3(0.068f, 0.012f, 0.047f));
                Part("wick", "wood", new Vector3(0f, 0.065f, 0f));
                break;
            case Spinner:
                Part("puck", "stripes", Vector3.zero);
                Part("hub", "gold", new Vector3(0f, 0.018f, 0f));
                for (int i = 0; i < 3; i++) Part("cube", "dark", Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0.01f, 0.05f), i * 120f + 60f, new Vector3(0.016f, 0.014f, 0.03f));
                break;
            case Candle:
                if (standing) Part("foot", "green", Vector3.zero, 0f, new Vector3(0.8f, 1f, 0.8f));
                Part("candle", "stars", Vector3.zero);
                foreach (float y in new[] { 0.05f, 0.21f, 0.37f }) Part("ringlet", "gold", new Vector3(0f, y, 0f));
                break;
            case Desert:
                Part("charge", "red", new Vector3(0f, 0.12f, 0f), 0f, wide);
                Part("band", "gold", new Vector3(0f, 0.12f, 0f), 0f, wide);
                Part("band", "gold", new Vector3(0f, 0.4f, 0f), 0f, wide);
                Part("tip", "gold", new Vector3(0f, 0.42f, 0f), 0f, new Vector3(1.25f, 1.6f, 1.25f));
                Part("jet", "dark", new Vector3(0f, 0.07f, 0f));
                for (int i = 0; i < 4; i++) Part("fin", "sand", new Vector3(0f, 0f, 0f), i * 90f);
                break;
            case Thud:
                Part("squib", "red", Vector3.zero, 0f, new Vector3(2.4f, 1.3f, 2.4f));
                Part("wick", "green", new Vector3(0f, 0.09f, 0f));
                break;
            case Orb:
                Part("ball", "gold", Vector3.zero);
                Part("belt", "red", new Vector3(0f, 0.052f, 0f));
                Part("hub", "gold", new Vector3(0f, 0.11f, 0f), 0f, new Vector3(0.7f, 1f, 0.7f));
                Part("cube", "gold", new Vector3(0f, 0.155f, 0f), 0f, new Vector3(0.012f, 0.07f, 0.012f));
                Part("cube", "gold", new Vector3(0f, 0.165f, 0f), 0f, new Vector3(0.044f, 0.012f, 0.012f));
                break;
            case Dragon:
                Part("stick", "wood", new Vector3(0.045f, 0f, 0f), 0f, new Vector3(1.4f, 0.9f, 1.4f));
                Part("charge", "scales", new Vector3(0f, 0.13f, 0f), 0f, new Vector3(1.4f, 1.5f, 1.4f));
                Part("band", "gold", new Vector3(0f, 0.13f, 0f), 0f, new Vector3(1.4f, 1f, 1.4f));
                Part("band", "gold", new Vector3(0f, 0.4f, 0f), 0f, new Vector3(1.4f, 1f, 1.4f));
                Part("tip", "red", new Vector3(0f, 0.42f, 0f), 0f, new Vector3(1.15f, 1.5f, 1.15f));
                for (int i = 0; i < 2; i++) Part("wing", "red", new Vector3(0f, 0.2f, 0f), i * 180f);
                break;
            case Crate:
                Part("box", "red", Vector3.zero, 0f, new Vector3(2.1f, 2f, 2.1f));
                foreach (float y in new[] { 0.01f, 0.33f }) Part("rim", "gold", new Vector3(0f, y, 0f), 0f, new Vector3(2.1f, 1.8f, 2.1f));
                Part("rim2", "stars", new Vector3(0f, 0.1f, 0f), 0f, new Vector3(2.1f, 2.8f, 2.1f));
                Part("tubes", "dark", new Vector3(0f, 0.372f, 0f));
                break;
            case Komodo:
                Part("box", "wood", Vector3.zero, 0f, new Vector3(1.9f, 0.75f, 1.9f));
                Part("barrel", "dark", new Vector3(0f, 0.12f, 0f));
                foreach (float y in new[] { 0.18f, 0.84f }) Part("hoop", "gold", new Vector3(0f, y, 0f));
                Part("sash", "hazard", new Vector3(0f, 0.4f, 0f));
                Part("shell", "red", new Vector3(0f, 0.74f, 0f));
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
            case "wire": Turned(v, uv, t, 6, (0.001f, 0f), (0.0022f, 0f), (0.0022f, 0.3f), (0.0005f, 0.3f)); break;
            case "coat": Turned(v, uv, t, 8, (0.001f, 0f), (0.0042f, 0.004f), (0.0046f, 0.17f), (0.001f, 0.178f)); break;
            case "squib": Turned(v, uv, t, 14, (0.001f, 0f), (0.01f, 0f), (0.01f, 0.07f), (0.007f, 0.07f), (0.006f, 0.066f), (0.001f, 0.066f)); break;
            case "wick": Turned(v, uv, t, 6, (0.0018f, 0f), (0.0018f, 0.04f), (0.0005f, 0.04f)); break;
            case "puck": Turned(v, uv, t, 28, (0.001f, 0f), (0.046f, 0f), (0.05f, 0.004f), (0.05f, 0.016f), (0.046f, 0.02f), (0.001f, 0.02f)); break;
            case "hub": Turned(v, uv, t, 18, (0.018f, 0f), (0.016f, 0.009f), (0.001f, 0.012f)); break;
            case "candle": Turned(v, uv, t, 20, (0.001f, 0f), (0.023f, 0f), (0.023f, 0.4f), (0.018f, 0.4f), (0.017f, 0.38f), (0.001f, 0.38f)); break;
            case "ringlet": Turned(v, uv, t, 20, (0.001f, 0f), (0.0245f, 0f), (0.0245f, 0.014f), (0.001f, 0.014f)); break;
            case "jet": Turned(v, uv, t, 18, (0.001f, 0.01f), (0.03f, 0f), (0.036f, 0f), (0.024f, 0.05f), (0.001f, 0.05f)); break;
            case "ball": Turned(v, uv, t, 28, Enumerable.Range(0, 13).Select(i => (Mathf.Max(0.0005f, 0.06f * Mathf.Sin(i * Mathf.PI / 12f)), 0.06f - 0.06f * Mathf.Cos(i * Mathf.PI / 12f))).ToArray()); break;
            case "belt": Turned(v, uv, t, 28, (0.058f, 0f), (0.062f, 0.002f), (0.062f, 0.014f), (0.058f, 0.016f)); break;
            case "barrel": Turned(v, uv, t, 32, (0.15f, 0f), (0.15f, 0.76f), (0.158f, 0.77f), (0.158f, 0.8f), (0.132f, 0.8f), (0.13f, 0.6f), (0.001f, 0.6f)); break;
            case "hoop": Turned(v, uv, t, 32, (0.15f, 0f), (0.158f, 0.003f), (0.158f, 0.035f), (0.15f, 0.038f)); break;
            case "sash": Turned(v, uv, t, 32, (0.1515f, 0f), (0.1515f, 0.16f)); break;
            case "shell": Turned(v, uv, t, 28, Enumerable.Range(0, 11).Select(i => (Mathf.Max(0.0005f, 0.125f * Mathf.Sin(i * Mathf.PI / 10f)), 0.125f - 0.125f * Mathf.Cos(i * Mathf.PI / 10f))).ToArray()); break;
            case "tubes":
                for (int i = 0; i < 100; i++)
                {
                    int from = v.Count;
                    Turned(v, uv, t, 10, (0.026f, 0f), (0.026f, 0.016f), (0.021f, 0.016f), (0.02f, 0.003f), (0.001f, 0.003f));
                    for (int k = from; k < v.Count; k++) v[k] += new Vector3((i % 10 - 4.5f) * 0.064f, 0f, (i / 10 - 4.5f) * 0.064f);
                }
                break;
            case "cube": Box(v, uv, t, 1f, 1f); for (int k = 0; k < v.Count; k++) v[k] += Vector3.down * 0.5f; Underside(v, uv, t); break;
            case "fin": Plate(v, uv, t, new(0.045f, 0.2f, 0f), new(0.11f, 0.08f, 0f), new(0.11f, 0f, 0f), new(0.045f, 0.1f, 0f)); break;
            case "wing": Plate(v, uv, t, new(0.04f, 0.05f, 0f), new(0.05f, 0.16f, 0f), new(0.15f, 0.2f, 0f), new(0.11f, 0.06f, 0f)); break;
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

    private static void Underside(List<Vector3> v, List<Vector2> uv, List<int> t)
    {
        int i = v.Count;
        v.AddRange(new Vector3[] { new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, 0.5f), new(-0.5f, -0.5f, 0.5f) });
        uv.AddRange(new Vector2[4]);
        t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
    }

    // A thin plate, seen from both sides.
    private static void Plate(List<Vector3> v, List<Vector2> uv, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        foreach (float z in new[] { 0.002f, -0.002f })
        {
            int i = v.Count;
            foreach (var p in new[] { a, b, c, d }) { v.Add(p + Vector3.forward * z); uv.Add(new Vector2(p.x * 8f, p.y * 8f)); }
            t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i + 2, i + 1, i, i + 3, i + 2, i });
        }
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
            "ash" => (new Color(0.33f, 0.33f, 0.35f), 0.1f, 0.15f),
            "sand" => (new Color(0.78f, 0.52f, 0.2f), 0f, 0.35f),
            "dark" => (new Color(0.05f, 0.045f, 0.045f), 0f, 0.25f),
            _ => (Color.white, 0f, 0.4f),
        };
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "WhiteChristmas ware " + name, hideFlags = HideFlags.HideAndDontSave };
        m.SetColor("_BaseColor", colour);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        if (name is "stripes" or "stars" or "scales" or "hazard") m.SetTexture("_BaseMap", Paper(name));
        return Paints[name] = m;
    }

    // Printed paper that repeats: candy stripes, stars on blue, dragon scales, warning stripes.
    private static Texture2D Paper(string name)
    {
        if (Papers.TryGetValue(name, out var known) && known != null) return known;
        const int n = 64;
        var paper = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat };
        var pixels = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(n * n);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                bool slant = (x + y) % 32 < 16;
                pixels[y * n + x] = name switch
                {
                    "stripes" => slant ? new Color32(196, 18, 24, 255) : new Color32(244, 238, 226, 255),
                    "hazard" => slant ? new Color32(240, 186, 20, 255) : new Color32(18, 17, 18, 255),
                    "stars" => Star(x % 32 - 16, y % 32 - 16) ? new Color32(250, 214, 92, 255) : new Color32(20, 34, 104, 255),
                    _ => Scale(x, y),
                };
            }
        paper.SetPixels32(pixels);
        paper.Apply(true, false);
        return Papers[name] = paper;
    }

    private static bool Star(float x, float y)
    {
        float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Repeat(Mathf.Atan2(x, y) * 5f / (2f * Mathf.PI), 1f);
        return r < Mathf.Lerp(11f, 4.5f, 1f - Mathf.Abs(a * 2f - 1f));
    }

    // Rows of round scales, each row half a scale further.
    private static Color32 Scale(int x, int y)
    {
        int row = y / 16;
        float u = (x + row * 8) % 16 - 7.5f, w = y % 16, d = Mathf.Clamp01(Mathf.Sqrt(u * u + w * w) / 15f);
        return Color32.Lerp(new Color32(46, 150, 62, 255), new Color32(8, 44, 22, 255), d * d);
    }
}
