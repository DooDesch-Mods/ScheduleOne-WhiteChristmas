namespace WhiteChristmas.Snow;

/// <summary>Snow on the grass tufts and shrubs that are placed on the map. Their materials are exchanged and put back.</summary>
internal static class Plants
{
    private static readonly List<(MeshRenderer Renderer, Material[] Original)> Dressed = new();
    private static readonly Dictionary<int, Material> Snowy = new();
    private static int _meadow;

    internal static void Begin()
    {
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
        {
            if (r == null) continue;
            string name = r.gameObject.name;
            bool grass = name.StartsWith("GrassSingle", StringComparison.Ordinal);
            if (!grass && !name.StartsWith("SGS_Shrub", StringComparison.Ordinal)) continue;
            var original = r.sharedMaterials;
            var with = new Material[original.Length];
            for (int i = 0; i < with.Length; i++) with[i] = Make(original[i], grass);
            Dressed.Add((r, original));
            r.sharedMaterials = with;
        }
        Meadow();
        if (Dressed.Count == 0) Core.Log.Warning("plants: no grass and no shrubs found, they stay green");
        else Core.Log.Msg($"plants: snow on {Dressed.Count} grass tufts and shrubs, {_meadow} of them models of the meadows");
    }

    // The terrain draws the grass of the meadows from a prefab, which no scene holds. The list of its grasses cannot be
    // read here (the interop type of its entries is no object), so the prefab is found by its name.
    private static readonly string[] Meadows = { "GrassSingle", "Wheat_LOD0" };

    private static void Meadow()
    {
        foreach (var r in Resources.FindObjectsOfTypeAll<MeshRenderer>())
        {
            if (r == null || r.gameObject.scene.IsValid() || !Meadows.Any(n => r.gameObject.name.StartsWith(n, StringComparison.Ordinal))) continue;
            Material[] original = r.sharedMaterials;
            Dressed.Add((r, original));
            _meadow++;
            bool grass = r.gameObject.name.StartsWith(Meadows[0], StringComparison.Ordinal);
            r.sharedMaterials = original.Select(m => Make(m, grass)).ToArray();
        }
        if (_meadow == 0) Core.Log.Warning("plants: the grass of the meadows was not found, it stays green");
        else Refresh();
    }

    private static void Refresh()
    {
        foreach (var terrain in Object.FindObjectsOfType<Terrain>())
            if (terrain != null && terrain.terrainData != null) terrain.terrainData.RefreshPrototypes();
    }

    private static Material Make(Material from, bool grass)
    {
        int id = from != null ? from.GetInstanceID() : 0;
        if (Snowy.TryGetValue(id, out var known)) return known;
        var m = Bundle.Material("WhiteChristmas/Plant");
        if (from != null)
        {
            if (from.HasProperty("_BaseMap") && from.GetTexture("_BaseMap") is { } leaves) m.SetTexture("_BaseMap", leaves);
            if (from.HasProperty("_BaseColor")) m.SetColor("_BaseColor", from.GetColor("_BaseColor"));
            if (from.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", from.GetFloat("_Cutoff"));
        }
        m.enableInstancing = true;
        m.SetFloat("_Blades", grass ? 1f : 0f);
        return Snowy[id] = m;
    }

    internal static void End()
    {
        foreach (var (renderer, original) in Dressed) if (renderer != null) renderer.sharedMaterials = original;
        Dressed.Clear();
        if (_meadow > 0) Refresh();
        _meadow = 0;
        foreach (var m in Snowy.Values) if (m != null) Object.Destroy(m);
        Snowy.Clear();
    }
}
