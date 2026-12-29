using DooDesch.Compat;
using Il2CppScheduleOne.Cutscenes;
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
    private const float Slack = 6f;
    /// <summary>Minutes until light snowfall has closed a track; a blizzard is about three times as fast.</summary>
    private const float RefillMinutes = 9f;
    private const float WalkerRange = 60f, WheelRange = 72f;
    /// <summary>Metres a wheel carries snow along after it has left it.</summary>
    private const float CarryMetres = 22f;

    internal const float Texel = 40f / 2048f;

    private enum Kind { Shoe = 0, Tyre = 1, Dent = 2, Carried = 3 }

    /// <summary>One texture of tracks that follows the camera. Near is fine enough for a boot, far remembers whole streets.</summary>
    private sealed class Sheet
    {
        internal readonly string Name;
        internal readonly int Resolution;
        internal readonly float Size;
        internal RenderTexture? Front, Back;
        internal Vector2 Origin;
        internal bool Placed;
        internal Vector4 Rect => new(Origin.x, Origin.y, Size, 1f / Size);
        internal Sheet(string name, int resolution, float size) { Name = name; Resolution = resolution; Size = size; }
    }

    private static readonly Sheet Near = new("Near", 2048, 40f), Far = new("Far", 1536, 150f);
    private static Material? _mat;
    private static Mesh? _mesh;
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
        internal bool Lies;
        internal float NextLook;
        internal float Snow;
        internal Il2CppScheduleOne.Skating.Skateboard? Board;
        internal readonly List<Tyre> Wheels = new();
    }

    private sealed class Tyre
    {
        internal Transform At = null!;
        /// <summary>Half of the width of its track, and how far it runs beside its axle's middle.</summary>
        internal float Half = 0.2f, Beside;

        internal Vector3 Last;
        internal bool HasLast;
        internal float Along;
        internal float Snow, NextLook;
        internal bool Open;
    }

    private sealed class Car
    {
        internal LandVehicle Vehicle = null!;
        internal Transform Body = null!;
        /// <summary>Where the wheels were last looked at; infinitely far until they have been.</summary>
        internal Vector3 At = new(float.PositiveInfinity, 0f, 0f);
        internal Quaternion Turned;
        internal readonly List<Tyre> Tyres = new();
        internal bool Seen;
    }

    private static readonly Dictionary<int, Walker> Walkers = new();
    private static readonly Dictionary<int, Car> Cars = new();
    /// <summary>The camper of the intro is an animated prop, not a vehicle of the game.</summary>
    private static readonly List<Tyre> IntroTyres = new();
    private static bool _introMissing;

    /// <summary>A foot came down in open snow: position, heading, and whether it is the local player's.</summary>
    internal static event Action<Vector3, bool>? Stepped;
    /// <summary>A tyre rolls through snow: position, direction of travel, speed in m/s.</summary>
    internal static event Action<Vector3, Vector3, float>? Rolled;

    internal static void Begin()
    {
        _mat = Bundle.Material("Hidden/WhiteChristmas/Track");
        foreach (var sheet in new[] { Near, Far })
        {
            sheet.Front = Make(sheet); sheet.Back = Make(sheet);
            sheet.Placed = false;
        }
        _mesh = Shapes.Keep(new Mesh(), "stamps");
        _mesh.MarkDynamic();
        _lastFill = Time.time;
        _nextScan = 0;
    }

    private static RenderTexture Make(Sheet sheet)
    {
        var rt = HeightMap.Make("track " + sheet.Name, sheet.Resolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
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
        float fill = 0;
        if (Time.time >= _nextFill)
        {
            _nextFill = Time.time + 1f;
            fill = (Time.time - _lastFill) / (RefillMinutes * 60f) * Mathf.Lerp(0.6f, 2f, Snowfall.Strength);
            _lastFill = Time.time;
        }
        // Near first: what comes into its square is read from the far sheet.
        Follow(Near, cam, fill, Far);
        Follow(Far, cam, fill, null);
        if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 0.5f; Scan(cam); }
        float now = Time.time, frame = Time.deltaTime;
        foreach (var w in Walkers.Values) Walk(w, now, frame);
        foreach (var c in Cars.Values) Drive(c);
        foreach (var t in IntroTyres) if (t.At != null) Roll(t, t.At.position, 0.12f);
        Flush();
        Shader.SetGlobalTexture("_WC_TrackNear", Near.Front!);
        Shader.SetGlobalTexture("_WC_TrackFar", Far.Front!);
        Shader.SetGlobalVector("_WC_TrackNearRect", Near.Rect);
        Shader.SetGlobalVector("_WC_TrackFarRect", Far.Rect);
    }

    /// <summary>A round dent, for snowballs, scoops and bodies. <paramref name="depth"/> is 0..1 of the snow's depth.</summary>
    internal static void Dent(Vector3 at, float radius, float depth, float rim)
    {
        // Fireworks burn without snow, too.
        if (SnowField.Ready) Quad(at, Vector3.forward, radius * 1.4f, radius * 1.4f, Kind.Dent, depth, rim, 0, 0);
    }

    /// <summary>A bare strip, for something wide that rolls; the ends of two strips may overlap.</summary>
    internal static void Path(Vector3 at, Vector3 dir, float halfWidth, float halfLength, float depth)
    {
        if (SnowField.Ready) Quad(at, dir, halfWidth, halfLength, Kind.Tyre, depth, 0.8f, 0f, 0f);
    }

    /// <summary>What the tracks say about a spot: red is pressed down, green the rim around it, both 0..1.</summary>
    internal static Color Pressed(Vector3 at)
    {
        foreach (var sheet in new[] { Near, Far })
            if (sheet.Placed && sheet.Front != null && SnowField.Inside(sheet.Rect, at)) return SnowField.Texel(sheet.Front, sheet.Rect, at);
        return Color.clear;
    }

    // Keeps a sheet under the camera, and lets the snow that fell meanwhile close the tracks.
    private static void Follow(Sheet sheet, Vector3 cam, float fill, Sheet? wider)
    {
        float texel = sheet.Size / sheet.Resolution;
        var want = new Vector2(Snap(cam.x - sheet.Size * 0.5f, texel), Snap(cam.z - sheet.Size * 0.5f, texel));
        bool move = !sheet.Placed || Mathf.Abs(want.x - sheet.Origin.x) > Slack || Mathf.Abs(want.y - sheet.Origin.y) > Slack;
        if (!move && fill <= 0) return;
        if (!sheet.Placed) { sheet.Origin = want; sheet.Placed = true; }
        Vector2 shift = move ? (want - sheet.Origin) / sheet.Size : Vector2.zero;
        if (move) sheet.Origin = want;

        var cmd = new CommandBuffer { name = "WC track scroll" };
        cmd.SetRenderTarget(new RenderTargetIdentifier(sheet.Back!));
        cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(sheet.Front!));
        bool widerReady = wider != null && wider.Placed;
        cmd.SetGlobalVector("_WC_Scroll", new Vector4(shift.x, shift.y, fill, widerReady ? 1 : 0));
        cmd.SetGlobalVector("_WC_NewRect", sheet.Rect);
        cmd.SetGlobalTexture("_WC_Wider", new RenderTargetIdentifier(widerReady ? wider!.Front! : sheet.Front!));
        cmd.SetGlobalVector("_WC_WiderRect", widerReady ? wider!.Rect : sheet.Rect);
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, _mat!, 0, 0);
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        (sheet.Front, sheet.Back) = (sheet.Back, sheet.Front);
    }

    private static float Snap(float v, float texel) => Mathf.Round(v / texel) * texel;

    /// <summary>Whether the sky is open above a point, so snow lies there.</summary>
    internal static bool UnderOpenSky(Vector3 at) =>
        !Physics.Raycast(at + Vector3.up * 1.2f, Vector3.up, 60f, SkyMask, QueryTriggerInteraction.Ignore);

    private static int _skyMask;
    private static int SkyMask => _skyMask != 0 ? _skyMask : _skyMask = LayerMask.GetMask("Default", "Terrain");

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

        ScanIntro();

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
                    car = new Car { Vehicle = v, Body = v.transform };
                    // The list is wheels on 0.4.7 and Wheels on 0.4.8.
                    var wheels = GameCompat.Get<Il2CppSystem.Collections.Generic.List<Wheel>>(v, "Wheels", "wheels");
                    if (wheels == null) Core.Log.Warning($"tracks: {v.name} has no wheel list and leaves no tyre tracks");
                    for (int k = 0; wheels != null && k < wheels.Count; k++)
                    {
                        var wheel = wheels[k];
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

    private static void ScanIntro()
    {
        var intro = Singleton<IntroManager>.InstanceExists ? Singleton<IntroManager>.Instance : null;
        if (intro == null || intro.Container == null || !intro.Container.activeInHierarchy) { IntroTyres.Clear(); return; }
        if (IntroTyres.Count > 0) return;
        var model = intro.Container.transform.Find("RV/rv");
        for (int i = 0; model != null && i < model.childCount; i++)
        {
            var part = model.GetChild(i);
            if (part.name.StartsWith("Wheel", StringComparison.Ordinal)) IntroTyres.Add(new Tyre { At = part });
        }
        if (IntroTyres.Count > 0) Core.Log.Msg($"tracks: the intro camper leaves tracks with {IntroTyres.Count} wheels");
        else if (!_introMissing)
        {
            _introMissing = true;
            Core.Log.Warning("tracks: no wheels found on the intro camper, it leaves no tyre tracks");
        }
    }

    private static void Keep(Transform body, Vector3 cam, NPC? npc, Player? player)
    {
        if ((body.position - cam).sqrMagnitude > WalkerRange * WalkerRange) return;
        int id = body.GetInstanceID();
        if (!Walkers.TryGetValue(id, out var w))
            Walkers[id] = w = new Walker { Body = body, Npc = npc, Player = player, Last = body.position };
        w.Seen = true;
    }

    // Runs every frame for every body around. Each look into the game costs, so most are made only when a step is due,
    // and the numbers are worked out here: Vector3 and Mathf are calls into the game under IL2CPP.
    private static void Walk(Walker w, float now, float frame)
    {
        if (w.Body == null) return;
        Vector3 at = w.Body.position;
        float x = at.x - w.Last.x, y = at.y - w.Last.y, z = at.z - w.Last.z;
        w.Last = at;
        float flat = MathF.Sqrt(x * x + z * z);
        if (flat > 3f) return; // teleported
        if (w.Player is not null && w.Player.CurrentVehicle != null) return;
        if (w.Player is not null && w.Player.ActiveSkateboard is { } board && board != null) { Ride(w, board); return; }

        if (w.Npc is not null)
        {
            if (now >= w.NextLook)
            {
                w.NextLook = now + 0.25f;
                w.Lies = w.Npc.Avatar != null && w.Npc.Avatar.Ragdolled;
            }
            if (w.Lies)
            {
                // A fallen body lies in its own hollow.
                if (w.Npc.IsInVehicle || w.Npc.isInBuilding || w.Npc.Avatar == null) return;
                var hip = w.Npc.Avatar.MiddleSpine;
                if (hip != null) Dent(hip.position, 0.38f, 0.8f, 0.5f);
                return;
            }
        }
        w.Since += flat;
        float speed = flat / MathF.Max(frame, 0.001f);
        float stride = 0.55f + 0.6f * Math.Clamp(speed / 6f, 0f, 1f);
        if (w.Since < stride || flat < 0.0005f) return;
        w.Since = 0;
        if (w.Npc is not null && (w.Npc.IsInVehicle || w.Npc.isInBuilding)) return;
        Vector3 step = new(x, y, z);
        w.Left = !w.Left;
        Vector3 dir = new Vector3(step.x, 0, step.z).normalized;
        Vector3 side = new Vector3(dir.z, 0, -dir.x) * (w.Left ? -0.11f : 0.11f);
        Vector3 foot = FeetOf(w, at) + side;
        Boot(foot, dir, Mathf.Clamp01((speed - 1.2f) / 5f));
        if (UnderOpenSky(foot)) w.Snow = 1f;
        else if (w.Snow > 0.05f)
        {
            // The sole leaves a slab of packed snow, and lumps fall off beside it.
            Quad(foot, dir, 0.17f, 0.27f, Kind.Carried, w.Snow, 0, 0, 0);
            for (int i = 0; i < 3; i++)
            {
                Vector2 off = Random.insideUnitCircle * 0.34f;
                float wide = Random.Range(0.05f, 0.12f);
                Quad(foot + dir * 0.12f + new Vector3(off.x, 0, off.y), dir, wide, wide, Kind.Carried, w.Snow * Random.Range(0.5f, 0.95f), 0, 0, 0);
            }
            w.Snow *= 0.88f;
        }
        Stepped?.Invoke(foot, w.Player != null && w.Player == Player.Local);
    }

    // Player transforms sit at the middle of the capsule, NPC transforms at the feet.
    private static Vector3 FeetOf(Walker w, Vector3 at) => w.Player != null ? at + Vector3.down * 0.97f : at;

    private static void Drive(Car car)
    {
        if (car.Vehicle == null) return;
        // The wheels of a car that neither moved nor turned draw nothing; two looks instead of eight.
        Vector3 at = car.Body.position;
        Quaternion turned = car.Body.rotation;
        float x = at.x - car.At.x, z = at.z - car.At.z;
        float dot = MathF.Abs(turned.x * car.Turned.x + turned.y * car.Turned.y + turned.z * car.Turned.z + turned.w * car.Turned.w);
        if (x * x + z * z < 0.02f * 0.02f && dot > 0.99999f) return;
        car.At = at;
        car.Turned = turned;
        foreach (var t in car.Tyres) if (t.At != null) Roll(t, t.At.position, 0.12f);
    }

    // The wheels of a skateboard run side by side, those of a scooter behind each other. The rider's feet touch nothing.
    private static void Ride(Walker w, Il2CppScheduleOne.Skating.Skateboard board)
    {
        if (w.Board != board)
        {
            w.Board = board;
            w.Wheels.Clear();
            bool scooter = board.gameObject.name.Contains("scooter", StringComparison.OrdinalIgnoreCase);
            foreach (var axle in new[] { board.FrontAxlePosition, board.RearAxlePosition })
            {
                if (axle == null) { Core.Log.Warning($"tracks: {board.gameObject.name} has an axle without a position, it leaves no track"); continue; }
                foreach (float beside in scooter ? new[] { 0f } : new[] { -0.09f, 0.09f })
                    w.Wheels.Add(new Tyre { At = axle, Half = scooter ? 0.075f : 0.06f, Beside = beside });
            }
        }
        foreach (var t in w.Wheels)
        {
            if (t.At == null) continue;
            Vector3 at = t.At.position + board.transform.right * t.Beside;
            if (!Physics.Raycast(at + Vector3.up * 0.15f, Vector3.down, 0.45f, SkyMask, QueryTriggerInteraction.Ignore)) { t.HasLast = false; continue; }
            Roll(t, at, 0.06f);
        }
    }

    private static void Roll(Tyre t, Vector3 at, float every)
    {
        if (!t.HasLast) { t.Last = at; t.HasLast = true; return; }
        Vector3 d = at - t.Last;
        d.y = 0;
        float len = d.magnitude;
        if (len > 6f) { t.Last = at; return; }
        if (len < every) return;
        Vector3 dir = d / len, mid = (at + t.Last) * 0.5f;
        Quad(mid, dir, t.Half, len * 0.5f + 0.01f, Kind.Tyre, 1f, 0.75f, t.Along, t.Along + len);
        t.Along = (t.Along + len) % 32f;
        if (Time.time >= t.NextLook) { t.NextLook = Time.time + 0.15f; t.Open = UnderOpenSky(at); }
        if (t.Open) t.Snow = 1f;
        else if (t.Snow > 0.02f)
        {
            Vector3 jitter = new Vector3(dir.z, 0, -dir.x) * Random.Range(-0.4f, 0.4f) * t.Half;
            Quad(mid + jitter, dir, t.Half * 1.2f, len * 0.5f + 0.12f, Kind.Carried, t.Snow, 0, 0, 0);
            t.Snow = Mathf.Max(0, t.Snow - len / CarryMetres);
        }
        Rolled?.Invoke(at, dir, len / Mathf.Max(Time.deltaTime, 0.001f));
        t.Last = at;
    }

    /// <summary>A boot print with the trough the foot drags; <paramref name="run"/> is 0 walking to 1 sprinting.</summary>
    private static void Boot(Vector3 at, Vector3 dir, float run)
    {
        const float halfWidth = 0.3f, halfLength = 0.62f, back = -0.12f;
        int i = Verts.Count;
        Quad(at + dir * back, dir, halfWidth, halfLength, Kind.Shoe, 0.96f, 1f, run * 64f, run * 64f);
        // The shader draws a boot in metres.
        for (int k = 0; k < 4; k++) Uvs[i + k] = new Vector2(Uvs[i + k].x * halfWidth, Uvs[i + k].y * halfLength + back);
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
        foreach (var sheet in new[] { Near, Far })
        {
            cmd.SetRenderTarget(new RenderTargetIdentifier(sheet.Front!));
            cmd.SetGlobalVector("_WC_StampRect", sheet.Rect);
            cmd.DrawMesh(_mesh, Matrix4x4.identity, _mat!, 0, 1);
        }
        Graphics.ExecuteCommandBuffer(cmd);
        cmd.Release();
        Verts.Clear(); Uvs.Clear(); Cols.Clear(); Tris.Clear();
    }

    internal static string Describe() => $"{Walkers.Count} walkers, {Cars.Count} cars, origin {Near.Origin}";

    internal static void End()
    {
        Walkers.Clear(); Cars.Clear(); IntroTyres.Clear();
        Verts.Clear(); Uvs.Clear(); Cols.Clear(); Tris.Clear();
        foreach (var sheet in new[] { Near, Far })
        {
            HeightMap.Drop(sheet.Front, sheet.Back);
            sheet.Front = sheet.Back = null;
            sheet.Placed = false;
        }
        if (_mesh != null) Object.Destroy(_mesh);
        _mesh = null;
    }
}
