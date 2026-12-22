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
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (r == null) continue;
            var materials = r.sharedMaterials;
            if (materials == null || !materials.Any(m => m != null && m.name.StartsWith("StylizedWater", StringComparison.Ordinal) && !m.name.Contains("Gasoline"))) continue;
            Frozen.Add((r, materials));
            var ice = new Material[materials.Length];
            for (int i = 0; i < ice.Length; i++) ice[i] = _ice;
            r.sharedMaterials = ice;
        }

        foreach (var water in Object.FindObjectsOfType<WaterCollider>(true))
            foreach (var c in water.GetComponents<Collider>())
            {
                if (c == null || !c.isTrigger || !c.enabled) continue;
                c.enabled = false;
                Resting.Add(c);
            }
        int solid = Frozen.Count(f => Carry(f.Renderer));
        Sea();
        Core.Log.Msg($"ice: {Frozen.Count} waters frozen, {solid} of them carry weight, {Resting.Count} water triggers rest");
    }

    // A solid sheet where a pond, canal or sewer draws its surface.
    private static bool Carry(MeshRenderer water)
    {
        var from = water.transform;
        if (from.name.Contains("Ocean")) return true; // see Sea
        var go = new GameObject("ice " + from.name) { layer = LayerMask.NameToLayer("Default") };
        go.transform.SetParent(_root!.transform, false);
        go.transform.SetPositionAndRotation(from.position, from.rotation);
        go.transform.localScale = from.lossyScale;
        var shape = water.GetComponent<MeshCollider>();
        if (shape != null && shape.sharedMesh != null && water.bounds.size.y > 0.3f && water.bounds.size.y < 3.5f)
        {
            // Water that runs down a ramp.
            go.AddComponent<MeshCollider>().sharedMesh = shape.sharedMesh;
            return true;
        }
        var filter = water.GetComponent<MeshFilter>();
        if (filter == null || filter.sharedMesh == null || water.isPartOfStaticBatch)
        {
            var b = water.bounds;
            go.transform.SetPositionAndRotation(new Vector3(b.center.x, b.center.y - 0.1f, b.center.z), Quaternion.identity);
            go.transform.localScale = Vector3.one;
            go.AddComponent<BoxCollider>().size = new Vector3(b.size.x, 0.2f, b.size.z);
            return true;
        }
        // The bounds are padded upwards for waves; the surface lies in their middle.
        var local = filter.sharedMesh.bounds;
        Vector3 centre = local.center, size = local.size, scale = from.lossyScale;
        int up = 0;
        float best = 0;
        for (int k = 0; k < 3; k++)
        {
            Vector3 axis = Vector3.zero;
            axis[k] = 1;
            float d = from.TransformDirection(axis).y;
            if (Mathf.Abs(d) > Mathf.Abs(best)) { best = d; up = k; }
        }
        float thick = 0.2f / Mathf.Max(0.0001f, Mathf.Abs(scale[up]));
        size[up] = thick;
        centre[up] -= Mathf.Sign(best) * thick * 0.5f;
        var box = go.AddComponent<BoxCollider>();
        box.center = centre;
        box.size = size;
        return true;
    }

    // The sea lies at one height below the whole map, also below the sewers, so its ice follows the game's own
    // triggers along the coast and goes on as four large sheets outside of them.
    private static void Sea()
    {
        var ocean = Frozen.FirstOrDefault(f => f.Renderer.name.Contains("Ocean")).Renderer;
        if (ocean == null) { Core.Log.Warning("ice: no sea found, it carries nobody"); return; }
        float y = ocean.bounds.center.y;
        bool any = false;
        Vector2 min = Vector2.zero, max = Vector2.zero;
        foreach (var c in Resting)
        {
            if (!c.name.Contains("Ocean") && c.GetComponentInParent<MeshRenderer>() != ocean) continue;
            c.enabled = true; // a disabled collider has no bounds
            var b = c.bounds;
            c.enabled = false;
            Sheet(b.min.x, b.min.z, b.max.x, b.max.z, y);
            min = any ? Vector2.Min(min, new Vector2(b.min.x, b.min.z)) : new Vector2(b.min.x, b.min.z);
            max = any ? Vector2.Max(max, new Vector2(b.max.x, b.max.z)) : new Vector2(b.max.x, b.max.z);
            any = true;
        }
        if (!any) { Core.Log.Warning("ice: the sea has no water triggers, it carries nobody"); return; }
        const float far = 1500f;
        Sheet(-far, -far, min.x, far, y);
        Sheet(max.x, -far, far, far, y);
        Sheet(min.x, -far, max.x, min.y, y);
        Sheet(min.x, max.y, max.x, far, y);
    }

    private static void Sheet(float x0, float z0, float x1, float z1, float y)
    {
        var go = new GameObject("sea ice") { layer = LayerMask.NameToLayer("Default") };
        go.transform.SetParent(_root!.transform, false);
        go.transform.position = new Vector3((x0 + x1) * 0.5f, y - 0.25f, (z0 + z1) * 0.5f);
        go.AddComponent<BoxCollider>().size = new Vector3(x1 - x0, 0.5f, z1 - z0);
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
