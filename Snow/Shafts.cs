using Il2CppScheduleOne.Doors;

namespace WhiteChristmas.Snow;

/// <summary>
/// The shafts below the manholes. Their lids move and are not part of the map, which has every shaft open: while a lid is
/// shut, no flake falls down its shaft.
/// </summary>
internal static class Shafts
{
    private const int Most = 8;
    /// <summary>How far in m the lid sits from its frame before the shaft counts as open.</summary>
    private const float Aside = 0.5f;
    private static readonly int AtId = Shader.PropertyToID("_WC_Shut");
    private static readonly Vector4[] Shut = new Vector4[Most];
    private static readonly List<(Transform Frame, MeshRenderer Lid)> Found = new();
    private static float _nextLook, _nextCheck;
    // Where each lid was when last looked.
    private static readonly Dictionary<int, Vector3> Lay = new();

    internal static void Begin()
    {
        Found.Clear();
        _nextLook = _nextCheck = 0f;
        Lay.Clear();
        Array.Clear(Shut, 0, Most);
        Shader.SetGlobalVectorArray(AtId, Shut);
    }

    internal static void Tick()
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 0.2f;
        if (Found.Count == 0)
        {
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 10f;
            Look();
        }
        int n = 0;
        foreach (var (frame, lid) in Found)
        {
            if (frame == null || lid == null) continue;
            Vector3 at = frame.position, on = lid.bounds.center;
            // A lid that is pushed aside takes the snow with it; the trail stays until it is snowed over.
            int id = lid.GetInstanceID();
            if (Lay.TryGetValue(id, out var was) && (on - was).sqrMagnitude > 0.0004f) Tracks.Dent(on, lid.bounds.extents.x, 1f, 0.6f);
            Lay[id] = on;
            float x = on.x - at.x, z = on.z - at.z;
            // xz of the shaft, the height of the lid, 1 while it is shut.
            if (n < Most && x * x + z * z < Aside * Aside) Shut[n++] = new Vector4(at.x, at.z, on.y + 0.15f, 1f);
        }
        for (; n < Most; n++) Shut[n] = Vector4.zero;
        Shader.SetGlobalVectorArray(AtId, Shut);
    }

#if DEBUG
    /// <summary>Moves the lid of the manhole next to a spot, to look down the same shaft open and shut.</summary>
    internal static string Move(Vector3 spot, bool open)
    {
        var nearest = Object.FindObjectsOfType<ManholeCoverMovement>().OrderBy(m => (m.transform.position - spot).sqrMagnitude).FirstOrDefault();
        if (nearest == null) return "no manhole";
        if (open) nearest.Open();
        else nearest.Close();
        return $"lid at {nearest.transform.position} {(open ? "opens" : "shuts")}";
    }

#endif
    private static void Look()
    {
        try
        {
            foreach (var manhole in Object.FindObjectsOfType<ManholeCoverMovement>())
            {
                var part = manhole.transform.Find("Cover");
                var lid = part != null ? part.GetComponentInChildren<MeshRenderer>() : null;
                if (lid != null) Found.Add((manhole.transform, lid));
                else Core.Log.Warning($"snow: the lid of a manhole at {manhole.transform.position} was not found, flakes fall down its shaft");
            }
            if (Found.Count > 0) Core.Log.Msg($"snow: {Found.Count} manhole lids are watched");
        }
        catch (Exception e) { Core.Log.Warning($"snow: the manholes could not be read, flakes fall down their shafts: {e.Message}"); }
    }
}
