namespace WhiteChristmas.Snow;

/// <summary>
/// The worlds of the scene. MapExpansions lays further maps next to Hyland Point and draws only the one the camera is
/// in; the others keep their objects, with rendering forced off. Each world has its own far height map.
/// </summary>
internal static class Worlds
{
    private static int _frame = -1;
    private static bool _apart;

    /// <summary>
    /// True while a terrain is loaded but not drawn. Only then does a renderer that is forced off belong to another
    /// world; without that it may only be hidden for its distance.
    /// </summary>
    internal static bool Apart
    {
        get
        {
            if (_frame == Time.frameCount) return _apart;
            _frame = Time.frameCount;
            _apart = false;
            foreach (var terrain in Terrain.activeTerrains)
                if (terrain != null && !terrain.drawHeightmap) { _apart = true; break; }
            return _apart;
        }
    }

    /// <summary>All loaded terrains with their place and size, those of the other worlds as well.</summary>
    internal static List<(Terrain Terrain, Vector3 At, Vector3 Size)> Terrains()
    {
        var all = new List<(Terrain, Vector3, Vector3)>();
        foreach (var terrain in Terrain.activeTerrains)
            if (terrain != null && terrain.terrainData != null) all.Add((terrain, terrain.transform.position, terrain.terrainData.size));
        return all;
    }

    /// <summary>The middle of the far map for a camera: Hyland Point, or the drawn terrain closest to a camera outside of it.</summary>
    internal static Vector2Int Middle(Vector3 cam)
    {
        const float half = SnowField.MapSize * 0.5f;
        bool home = false;
        float closest = float.MaxValue;
        var middle = Vector2Int.zero;
        foreach (var (terrain, at, size) in Terrains())
        {
            if (!terrain.drawHeightmap) continue;
            if (at.x < 0 && at.z < 0 && at.x + size.x > 0 && at.z + size.z > 0) home = true;
            float dx = Mathf.Max(Mathf.Max(at.x - cam.x, cam.x - at.x - size.x), 0), dz = Mathf.Max(Mathf.Max(at.z - cam.z, cam.z - at.z - size.z), 0);
            if (dx * dx + dz * dz >= closest) continue;
            closest = dx * dx + dz * dz;
            middle = new Vector2Int(Snap(at.x + size.x * 0.5f), Snap(at.z + size.z * 0.5f));
        }
        return home && Mathf.Abs(cam.x) < half && Mathf.Abs(cam.z) < half ? Vector2Int.zero : middle;

        static int Snap(float v) => Mathf.RoundToInt(v / SnowField.RootTile) * (int)SnowField.RootTile;
    }
}
