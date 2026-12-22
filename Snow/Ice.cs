using Il2CppScheduleOne.Map;

namespace WhiteChristmas.Snow;

/// <summary>
/// All water is frozen: sea, canals, ponds, pools, fountain and sewer. The ice carries players and cars, so the
/// triggers that warp a swimmer back to land rest meanwhile.
/// </summary>
internal static class Ice
{
    private static readonly List<(MeshRenderer Renderer, Material[] Original)> Frozen = new();
    private static readonly List<Collider> Resting = new();
    private static GameObject? _root;
    private static Material? _ice;

    internal static void Begin()
    {
        _ice = Bundle.Material("WhiteChristmas/Ice");
        _root = new GameObject("WhiteChristmas Ice");
        var surfaces = new List<Bounds>();
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (r == null) continue;
            var materials = r.sharedMaterials;
            if (materials == null || !materials.Any(m => m != null && m.name.StartsWith("StylizedWater", StringComparison.Ordinal))) continue;
            Frozen.Add((r, materials));
            var ice = new Material[materials.Length];
            for (int i = 0; i < ice.Length; i++) ice[i] = _ice;
            r.sharedMaterials = ice;
            surfaces.Add(r.bounds);
        }

        int solid = 0;
        foreach (var water in Object.FindObjectsOfType<WaterCollider>(true))
            foreach (var c in water.GetComponents<Collider>())
            {
                if (c == null || !c.isTrigger) continue;
                if (Carry(c, surfaces)) solid++;
                if (!c.enabled) continue;
                c.enabled = false;
                Resting.Add(c);
            }
        Core.Log.Msg($"ice: {Frozen.Count} waters frozen, {solid} of them carry weight");
    }

    // A solid copy of the trigger, lifted to where the water's surface is drawn.
    private static bool Carry(Collider trigger, List<Bounds> surfaces)
    {
        Bounds b = trigger.bounds;
        float top = b.max.y;
        float lift = 0;
        foreach (var s in surfaces)
        {
            if (s.size.y > 0.3f || s.center.y < b.min.y - 0.5f || s.center.y > top + 2f) continue;
            if (b.center.x < s.min.x - 1 || b.center.x > s.max.x + 1 || b.center.z < s.min.z - 1 || b.center.z > s.max.z + 1) continue;
            lift = s.center.y - top;
            break;
        }
        var go = new GameObject("ice " + trigger.name) { layer = LayerMask.NameToLayer("Default") };
        go.transform.SetParent(_root!.transform, false);
        var from = trigger.transform;
        go.transform.SetPositionAndRotation(from.position + Vector3.up * lift, from.rotation);
        go.transform.localScale = from.lossyScale;
        var box = trigger.TryCast<BoxCollider>();
        if (box != null)
        {
            var copy = go.AddComponent<BoxCollider>();
            copy.center = box.center;
            copy.size = box.size;
            return true;
        }
        var mesh = trigger.TryCast<MeshCollider>();
        if (mesh != null)
        {
            var copy = go.AddComponent<MeshCollider>();
            copy.convex = mesh.convex;
            copy.sharedMesh = mesh.sharedMesh;
            return true;
        }
        Core.Log.Warning($"ice: {trigger.name} has a {trigger.GetIl2CppType().Name}, its ice carries nobody");
        Object.Destroy(go);
        return false;
    }

    internal static void End()
    {
        foreach (var (r, original) in Frozen) if (r != null) r.sharedMaterials = original;
        foreach (var c in Resting) if (c != null) c.enabled = true;
        if (_root != null) Object.Destroy(_root);
        _root = null;
        Frozen.Clear(); Resting.Clear();
    }
}
