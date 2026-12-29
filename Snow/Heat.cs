using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>Things warm enough to melt the snow around them: fires, lamps, manholes and chimneys.</summary>
internal static class Heat
{
    private const int Most = 64;
    /// <summary>Radius in m of the thawed patch at a manhole, wide enough to leave its lid bare.</summary>
    private const float Melt = 1.2f;

    private sealed class Source
    {
        internal Component At = null!;
        internal Vector3 Spot;
        internal float Radius, Below, Above, Strength;
    }

    private static readonly List<Source> Sources = new();
    private static readonly Dictionary<string, int> Kinds = new();

    // Names of flame objects and warm fittings on the map, with the reach of their warmth in metres.
    private static readonly (string Part, float Radius, float Strength)[] Known =
    {
        ("firepit", 2.6f, 1f), ("fire_pit", 2.6f, 1f), ("fire pit", 2.6f, 1f), ("campfire", 2.6f, 1f), ("bonfire", 3.2f, 1f), ("flames big", 3.4f, 1f), ("flames", 1.6f, 1f),
        ("fire barrel", 1.8f, 1f), ("vfx_fire", 3f, 1f), ("chimney", 1f, 0.9f), ("steam", 1.1f, 0.9f),
    };

    internal static void Collect()
    {
        Sources.Clear();
        Kinds.Clear();
        foreach (var fire in Object.FindObjectsOfType<Il2Cpp.VolumetricFire>(true)) Add(fire, "fire", 2.6f, 2.5f, 0.6f, 1f);
        foreach (var r in Object.FindObjectsOfType<Renderer>(true))
        {
            if (r == null) continue;
            string name = r.gameObject.name.ToLowerInvariant();
            if (name.Contains("extinguisher") || name.Contains("hydrant") || name.Contains("escape")) continue;
            // The road piece around a manhole carries its name too, with its middle well beside the lid.
            foreach (var (part, radius, strength) in Known)
            {
                if (!name.Contains(part)) continue;
                Add(r, part, radius, 2.5f, part == "chimney" ? 0.3f : 0.6f, strength);
                break;
            }
        }
        foreach (var manhole in Object.FindObjectsOfType<Il2CppScheduleOne.Doors.ManholeCoverMovement>(true))
        {
            // Warm air around the shaft, and around the lid wherever it lies.
            Add(manhole, "manhole", Melt, 2.5f, 0.6f, 1f);
            var part = manhole.transform.Find("Cover");
            var lid = part != null ? part.GetComponentInChildren<MeshRenderer>() : null;
            if (lid != null) Add(lid, "manhole lid", Melt, 2.5f, 0.6f, 1f);
        }
        foreach (var light in Object.FindObjectsOfType<Light>(true))
        {
            if (light == null || light.type == LightType.Directional || light.range < 1.5f) continue;
            if (light.GetComponentInParent<Il2CppScheduleOne.Vehicles.LandVehicle>() != null) continue;
            // A lamp only warms what is close; high street lamps leave a thinner patch below.
            Add(light, "lamp", 0.55f + 0.05f * Mathf.Min(light.range, 12f), 6.5f, 0.2f, 0.5f);
        }
    }

    private static void Add(Component at, string kind, float radius, float below, float above, float strength)
    {
        var renderer = at.TryCast<Renderer>();
        Vector3 spot = renderer != null ? renderer.bounds.center : at.transform.position;
        Sources.Add(new Source { At = at, Spot = spot, Radius = radius, Below = below, Above = above, Strength = strength });
        Kinds[kind] = Kinds.TryGetValue(kind, out int n) ? n + 1 : 1;
    }

    /// <summary>Hands the sources inside <paramref name="rect"/> to the shader, the strongest first.</summary>
    internal static void Publish(CommandBuffer cmd, Vector4 rect)
    {
        var spots = new List<(Vector4 At, Vector4 Reach)>();
        foreach (var s in Sources)
        {
            // Read each time: a lid moves.
            var moving = s.At != null ? s.At.TryCast<Renderer>() : null;
            Vector3 p = moving != null ? moving.bounds.center : s.Spot;
            if (p.x < rect.x - s.Radius || p.x > rect.x + rect.z + s.Radius || p.z < rect.y - s.Radius || p.z > rect.y + rect.z + s.Radius) continue;
            if (s.At == null || !s.At.gameObject.activeInHierarchy) continue;
            // Flames are made of several objects in one spot.
            if (spots.Any(o => new Vector2(o.At.x - p.x, o.At.z - p.z).sqrMagnitude < 0.3f && o.At.w >= s.Radius && o.Reach.z >= s.Strength)) continue;
            spots.Add((new Vector4(p.x, p.y, p.z, s.Radius), new Vector4(p.y - s.Below, p.y + s.Above, s.Strength, 0)));
        }
        spots.Sort((a, b) => (b.Reach.z * b.At.w).CompareTo(a.Reach.z * a.At.w));
        var at = new Il2CppStructArray<Vector4>(Most);
        var reach = new Il2CppStructArray<Vector4>(Most);
        int count = Mathf.Min(spots.Count, Most);
        for (int i = 0; i < count; i++) { at[i] = spots[i].At; reach[i] = spots[i].Reach; }
        cmd.SetGlobalVectorArray("_WC_Heat", at);
        cmd.SetGlobalVectorArray("_WC_HeatY", reach);
        cmd.SetGlobalFloat("_WC_HeatCount", count);
        Here = spots.Count;
    }

    /// <summary>Sources around the camera at the last capture.</summary>
    internal static int Here { get; private set; }

    internal static string Describe() => $"{Sources.Count} warm things ({string.Join(", ", Kinds.Select(k => k.Value + " " + k.Key))}), {Here} here";

    internal static void Clear() { Sources.Clear(); Kinds.Clear(); }
}
