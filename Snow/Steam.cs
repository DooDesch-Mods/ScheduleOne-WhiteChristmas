using Il2CppScheduleOne.Doors;

namespace WhiteChristmas.Snow;

/// <summary>Light steam over every manhole: the air down there is warmer than the winter above it.</summary>
internal static class Steam
{
    /// <summary>How near in m a manhole has to be for its steam to run.</summary>
    private const float Range = 45f;

    private sealed class Vent
    {
        internal Vector3 At;
        internal GameObject? Cloud;
    }

    private static readonly List<Vent> Vents = new();
    private static float _nextLook, _nextCheck;

    internal static void Begin()
    {
        End();
        _nextLook = _nextCheck = 0f;
    }

    internal static void Tick()
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 0.5f;
        if (Vents.Count == 0)
        {
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 10f;
            Look();
        }
        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        foreach (var vent in Vents)
        {
            bool near = (vent.At - cam).sqrMagnitude < Range * Range;
            if (vent.Cloud == null)
            {
                if (near) vent.Cloud = Object.Instantiate(Bundle.Prefab("Steam"), vent.At, Quaternion.LookRotation(Vector3.up));
            }
            else if (vent.Cloud.activeSelf != near) vent.Cloud.SetActive(near);
        }
    }

    private static void Look()
    {
        try
        {
            foreach (var manhole in Object.FindObjectsOfType<ManholeCoverMovement>())
            {
                var lid = manhole.transform.Find("Cover")?.GetComponentInChildren<MeshRenderer>();
                Vector3 at = manhole.transform.position;
                if (lid != null) at.y = lid.bounds.max.y;
                Vents.Add(new Vent { At = at });
            }
            if (Vents.Count > 0) Core.Log.Msg($"steam: {Vents.Count} manholes steam");
        }
        catch (Exception e) { Core.Log.Warning($"steam: the manholes could not be read, they stay without steam: {e.Message}"); }
    }

    internal static void End()
    {
        foreach (var vent in Vents) if (vent.Cloud != null) Object.Destroy(vent.Cloud);
        Vents.Clear();
    }
}
