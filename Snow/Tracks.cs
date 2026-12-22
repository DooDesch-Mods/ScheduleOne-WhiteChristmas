using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Vehicles;
using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>
/// Everything that presses into the snow: shoes, tyres, bodies, snowballs. Stamps go into a texture that follows the
/// camera; fresh snow fills it up again.
/// </summary>
internal static class Tracks
{
    private const int Resolution = 2048;
    private const float Size = 112f;
    private const float Slack = 10f;
    /// <summary>Minutes until light snowfall has closed a track; a blizzard is about three times as fast.</summary>
    private const float RefillMinutes = 7f;
    private const float WalkerRange = 48f, WheelRange = 52f;

    internal const float Texel = Size / Resolution;

    private enum Kind { Shoe = 0, Tyre = 1, Dent = 2 }

    private static RenderTexture? _front, _back;
    private static Material? _mat;
    private static Mesh? _mesh;
    private static Vector2 _origin;
    private static bool _placed;
    private static float _nextFill, _lastFill, _nextScan;

    private static readonly List<Vector3> Verts = new();
    private static readonly List<Vector2> Uvs = new();
    private static readonly List<Color> Cols = new();
    private static readonly List<int> Tris = new();

    private sealed class Walker
    {
        internal Transform Body = null!;
        internal NPC? Npc;
        internal Player? Player;
        internal Vector3 Last;
        internal float Since;
        internal bool Left;
        internal bool Seen;
    }

    private sealed class Tyre
    {
        internal Transform At = null!;
        internal Vector3 Last;
        internal bool HasLast;
        internal float Along;
    }

    private sealed class Car
    {
        internal LandVehicle Vehicle = null!;
        internal readonly List<Tyre> Tyres = new();
        internal bool Seen;
    }

    private static readonly Dictionary<int, Walker> Walkers = new();
    private static readonly Dictionary<int, Car> Cars = new();

    /// <summary>A foot came down in open snow: position, heading, and whether it is the local player's.</summary>
    internal static event Action<Vector3, bool>? Stepped;
    /// <summary>A tyre rolls through snow: position, direction of travel, speed in m/s.</summary>
    internal static event Action<Vector3, Vector3, float>? Rolled;

    internal static void Begin()
    {
        _mat = Bundle.Material("Hidden/WhiteChristmas/Track");
        _front = Make(); _back = Make();
        _mesh = Shapes.Keep(new Mesh(), "stamps");
        _mesh.MarkDynamic();
        _placed = false;
        _lastFill = Time.time;
        _nextScan = 0;
    }

    private static RenderTexture Make()
    {
        var rt = new RenderTexture(Resolution, Resolution, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
        {
            name = "WC_Track", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
        };
        rt.Create();
        var cmd = new CommandBuffer();
        cmd.SetRenderTarget(new RenderTargetIdentifier(rt));
        cmd.ClearRenderTarget(false, true, Color.clear);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        return rt;
    }

    internal static void LateTick()
    {
        if (!SnowField.Ready) return;
        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        Follow(cam);
        if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 0.5f; Scan(cam); }
        foreach (var w in Walkers.Values) Walk(w);
        foreach (var c in Cars.Values) Drive(c);
        Flush();
        Shader.SetGlobalTexture("_WC_Track", _front!);
        Shader.SetGlobalVector("_WC_TrackRect", new Vector4(_origin.x, _origin.y, Size, 1f / Size));
    }

    /// <summary>A round dent, for snowballs, scoops and bodies. <paramref name="depth"/> is 0..1 of the snow's depth.</summary>
    internal static void Dent(Vector3 at, float radius, float depth, float rim) =>
        Quad(at, Vector3.forward, radius * 1.4f, radius * 1.4f, Kind.Dent, depth, rim, 0, 0);

    // Keeps the texture under the camera, and lets the snow that fell meanwhile close the tracks.
    private static void Follow(Vector3 cam)
    {
        var want = new Vector2(Snap(cam.x - Size * 0.5f), Snap(cam.z - Size * 0.5f));
        bool move = !_placed || Mathf.Abs(want.x - _origin.x) > Slack || Mathf.Abs(want.y - _origin.y) > Slack;
        if (!move && Time.time < _nextFill) return;
        _nextFill = Time.time + 1f;
        float fill = (Time.time - _lastFill) / (RefillMinutes * 60f) * Mathf.Lerp(0.6f, 2f, Snowfall.Strength);
        _lastFill = Time.time;
        if (!_placed) { _origin = want; _placed = true; }
        Vector2 shift = move ? (want - _origin) / Size : Vector2.zero;
        if (move) _origin = want;

        var cmd = new CommandBuffer { name = "WC track scroll" };
        cmd.SetRenderTarget(new RenderTargetIdentifier(_back!));
        cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(_front!));
        cmd.SetGlobalVector("_WC_Scroll", new Vector4(shift.x, shift.y, fill, 0));
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, _mat!, 0, 0);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        (_front, _back) = (_back, _front);
    }

    private static float Snap(float v) => Mathf.Round(v / Texel) * Texel;

    private static void Scan(Vector3 cam)
    {
        foreach (var w in Walkers.Values) w.Seen = false;
        var players = Player.PlayerList;
        for (int i = 0; players != null && i < players.Count; i++)
        {
            var p = players[i];
            if (p != null) Keep(p.transform, cam, null, p);
        }
        var npcs = NPCManager.NPCRegistry;
        for (int i = 0; npcs != null && i < npcs.Count; i++)
        {
            var n = npcs[i];
            if (n != null && n.gameObject.activeInHierarchy) Keep(n.transform, cam, n, null);
        }
        foreach (int id in Walkers.Where(p => !p.Value.Seen).Select(p => p.Key).ToList()) Walkers.Remove(id);

        foreach (var c in Cars.Values) c.Seen = false;
        if (NetworkSingleton<VehicleManager>.InstanceExists)
        {
            var all = NetworkSingleton<VehicleManager>.Instance.AllVehicles;
            for (int i = 0; i < all.Count; i++)
            {
                var v = all[i];
                if (v == null || (v.transform.position - cam).sqrMagnitude > WheelRange * WheelRange) continue;
                int id = v.GetInstanceID();
                if (!Cars.TryGetValue(id, out var car))
                {
                    car = new Car { Vehicle = v };
                    for (int k = 0; k < v.wheels.Count; k++)
                    {
                        var wheel = v.wheels[k];
                        if (wheel == null) continue;
                        car.Tyres.Add(new Tyre { At = wheel.wheelModel != null ? wheel.wheelModel : wheel.transform });
                    }
                    Cars[id] = car;
                }
                car.Seen = true;
            }
        }
        foreach (int id in Cars.Where(p => !p.Value.Seen).Select(p => p.Key).ToList()) Cars.Remove(id);
    }

    private static void Keep(Transform body, Vector3 cam, NPC? npc, Player? player)
    {
        if ((body.position - cam).sqrMagnitude > WalkerRange * WalkerRange) return;
        int id = body.GetInstanceID();
        if (!Walkers.TryGetValue(id, out var w))
            Walkers[id] = w = new Walker { Body = body, Npc = npc, Player = player, Last = body.position };
        w.Seen = true;
    }

    private static void Walk(Walker w)
    {
        if (w.Body == null) return;
        Vector3 at = w.Body.position;
        Vector3 step = at - w.Last;
        w.Last = at;
        float flat = new Vector2(step.x, step.z).magnitude;
        if (flat > 3f) return; // teleported
        if (w.Npc != null && (w.Npc.IsInVehicle || w.Npc.isInBuilding)) return;
        if (w.Player != null && w.Player.CurrentVehicle != null) return;

        if (w.Npc != null && w.Npc.Avatar != null && w.Npc.Avatar.Ragdolled)
        {
            // A fallen body lies in its own hollow.
            var hip = w.Npc.Avatar.MiddleSpine;
            if (hip != null) Dent(hip.position, 0.38f, 0.8f, 0.5f);
            return;
        }
        w.Since += flat;
        float speed = flat / Mathf.Max(Time.deltaTime, 0.001f);
        float stride = Mathf.Lerp(0.55f, 1.15f, speed / 6f);
        if (w.Since < stride || flat < 0.0005f) return;
        w.Since = 0;
        w.Left = !w.Left;
        Vector3 dir = new Vector3(step.x, 0, step.z).normalized;
        Vector3 side = new Vector3(dir.z, 0, -dir.x) * (w.Left ? -0.11f : 0.11f);
        Vector3 foot = FeetOf(w, at) + side;
        Quad(foot, dir, 0.085f, 0.165f, Kind.Shoe, 0.92f, 0.55f, 0, 0);
        Stepped?.Invoke(foot, w.Player != null && w.Player == Player.Local);
    }

    // Player transforms sit at the middle of the capsule, NPC transforms at the feet.
    private static Vector3 FeetOf(Walker w, Vector3 at) => w.Player != null ? at + Vector3.down * 0.97f : at;

    private static void Drive(Car car)
    {
        if (car.Vehicle == null) return;
        foreach (var t in car.Tyres)
        {
            if (t.At == null) continue;
            Vector3 at = t.At.position;
            if (!t.HasLast) { t.Last = at; t.HasLast = true; continue; }
            Vector3 d = at - t.Last;
            d.y = 0;
            float len = d.magnitude;
            if (len > 6f) { t.Last = at; continue; }
            if (len < 0.12f) continue;
            Vector3 dir = d / len, mid = (at + t.Last) * 0.5f;
            Quad(mid, dir, 0.2f, len * 0.5f + 0.01f, Kind.Tyre, 1f, 0.75f, t.Along, t.Along + len);
            t.Along = (t.Along + len) % 32f;
            Rolled?.Invoke(at, dir, len / Mathf.Max(Time.deltaTime, 0.001f));
            t.Last = at;
        }
    }

    private static void Quad(Vector3 at, Vector3 dir, float halfWidth, float halfLength, Kind kind, float depth, float rim, float from, float to)
    {
        Vector3 f = dir * halfLength, r = new Vector3(dir.z, 0, -dir.x) * halfWidth;
        int i = Verts.Count;
        Verts.Add(at - f - r); Verts.Add(at + f - r); Verts.Add(at + f + r); Verts.Add(at - f + r);
        Uvs.Add(new Vector2(-1, -1)); Uvs.Add(new Vector2(-1, 1)); Uvs.Add(new Vector2(1, 1)); Uvs.Add(new Vector2(1, -1));
        float k = (int)kind / 8f;
        Color a = new(k, depth, rim, from / 64f), b = new(k, depth, rim, to / 64f);
        Cols.Add(a); Cols.Add(b); Cols.Add(b); Cols.Add(a);
        Tris.Add(i); Tris.Add(i + 1); Tris.Add(i + 2); Tris.Add(i); Tris.Add(i + 2); Tris.Add(i + 3);
    }

    private static void Flush()
    {
        if (Verts.Count == 0) return;
        _mesh!.Clear();
        _mesh.vertices = Verts.ToArray();
        _mesh.uv = Uvs.ToArray();
        _mesh.colors = Cols.ToArray();
        _mesh.triangles = Tris.ToArray();
        var cmd = new CommandBuffer { name = "WC track stamps" };
        cmd.SetRenderTarget(new RenderTargetIdentifier(_front!));
        cmd.SetGlobalVector("_WC_StampRect", new Vector4(_origin.x, _origin.y, Size, 1f / Size));
        cmd.DrawMesh(_mesh, Matrix4x4.identity, _mat!, 0, 1);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        Verts.Clear(); Uvs.Clear(); Cols.Clear(); Tris.Clear();
    }

    internal static string Describe() => $"{Walkers.Count} walkers, {Cars.Count} cars, origin {_origin}";

    internal static void End()
    {
        Walkers.Clear(); Cars.Clear();
        Verts.Clear(); Uvs.Clear(); Cols.Clear(); Tris.Clear();
        foreach (var rt in new[] { _front, _back }) if (rt != null) { rt.Release(); Object.Destroy(rt); }
        _front = _back = null;
        if (_mesh != null) Object.Destroy(_mesh);
        _mesh = null;
    }
}
