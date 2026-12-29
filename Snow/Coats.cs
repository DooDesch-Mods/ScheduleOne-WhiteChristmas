using System.Runtime.InteropServices;
using Il2CppScheduleOne.Vehicles;
using UnityEngine.Rendering;

#if SNITCH
using Snitch.Api;
#endif

namespace WhiteChristmas.Snow;

/// <summary>
/// Snow on everything that stands on the ground. A second renderer draws the model's own mesh once more, as slabs of
/// snow on all faces that look at the sky; the shader leaves out what is covered. An extra material on the model itself
/// would not do: Unity draws only its last part again, and nothing at all when the model is in a static batch.
/// </summary>
internal static class Coats
{
    private const float SlabDistance = 45f, Slack = 6f, SmallDistance = 60f, MiddleDistance = 130f;
    private const int PerFrame = 500, PerStillFrame = 100, DressedPerFrame = 25, SkySize = 1024;

    private enum Look : byte { None, Far, Slab }

    private sealed class Coat
    {
        internal MeshRenderer Renderer = null!;
        internal MeshRenderer? Snow;
        internal MeshFilter? Filter;
        internal IntPtr Mesh;
        internal Transform? Moves;
        internal Vector3 At;
        internal float Reach;
        internal int Kind, Parts = 1;
        internal Look Now;
        internal CarSnow? Car;
        internal Level? Level;
        internal float NextShape;
    }

    // A stand-in is drawn while its group is smaller on the screen than Below and at least AtLeast.
    private sealed class Level
    {
        internal Vector3 At;
        internal float Size, Below, AtLeast;
    }

    private static readonly Dictionary<int, Level> Levels = new();
    private static readonly List<Coat> All = new();
    private static readonly Material[] Slabs = new Material[4];
    private static Material? _far;
    private static int _next, _covered, _failed;
    // The last round that was started because the view changed: where from, and how many models it still has to see.
    private static Vector3 _seenFrom;
    private static float _seenZoom;
    private static int _seenCount, _due;
    private static Transform? _world;
    private static System.Reflection.MethodInfo? _setBatch;

    // Thickness for small props, furniture, walls and roofs, and cars.
    private static readonly float[] Depths = { 0.03f, 0.055f, 0.1f, 0.035f };

    internal static void Begin(List<HeightMap.Surface> surfaces, List<HeightMap.Surface> standIns, HeightMap map, Material capture)
    {
        _far = Bundle.Material("WhiteChristmas/CoatFar");
        Later.Clear();
        for (int i = 0; i < Slabs.Length; i++)
        {
            Slabs[i] = Bundle.Material("WhiteChristmas/Coat");
            Slabs[i].SetFloat("_Depth", Depths[i]);
            if (i == 3) Slabs[i].SetFloat("_Flat", 0.72f); // the doors of a car stay clean
        }
        OwnMaterials.Clear();
        foreach (var mine in Slabs) OwnMaterials.Add(mine.GetInstanceID());
        OwnMaterials.Add(_far.GetInstanceID());
        _covered = _failed = 0;
        _world = new GameObject("WhiteChristmas Batch Space").transform;
        _setBatch = HarmonyLib.AccessTools.Method(typeof(Renderer), "SetStaticBatchInfo");
        if (_setBatch == null) Core.Log.Error("snow: Renderer.SetStaticBatchInfo is missing, buildings stay without snow");
        foreach (var s in surfaces)
        {
            if (!s.Coat || s.Renderer == null) continue;
            Later.Add(s);
        }
        // Seen from afar a sunken roof is the flat top of the stand-in, which lies above the snow of the real one.
        Later.AddRange(standIns.Where(s => s.Coat && Mathf.Min(s.Max.x - s.Min.x, s.Max.z - s.Min.z) >= 4f && Levels.ContainsKey(s.Renderer.GetInstanceID())));
        Cars.Clear();
        Moving.Clear();
        FindLoose();
        Judge(map, capture);
        Levels.Clear();
        _nextCars = 0;
    }

    // Models of a world whose map is not drawn yet.
    private static readonly List<HeightMap.Surface> Later = new();

    /// <summary>Sorts out what is covered in the world of a new map; the models of other worlds wait for theirs.</summary>
    internal static void Judge(HeightMap map, Material capture)
    {
        if (Later.Count == 0) return;
        float[] sky = ReadSky(map, capture);
        bool apart = Worlds.Apart;
        var rect = map.Rect;
        Later.RemoveAll(s =>
        {
            if (s.Renderer == null) return true;
            if (apart && s.Hidden) return false;
            // Beyond the edge of the map nothing is known, so nothing there counts as covered.
            bool known = s.Max.x >= rect.x && s.Min.x <= rect.x + rect.z && s.Max.z >= rect.y && s.Min.z <= rect.y + rect.z;
            if (known && Covered(s, sky, rect)) _covered++;
            else Add(s);
            return true;
        });
    }

    private static void Add(HeightMap.Surface s)
    {
        float wide = Mathf.Max(s.Max.x - s.Min.x, s.Max.z - s.Min.z), thin = Mathf.Min(s.Max.x - s.Min.x, s.Max.z - s.Min.z);
        Add(s.Renderer, (s.Min + s.Max) * 0.5f, wide * 0.7f, wide < 0.8f || thin < 0.2f ? 0 : wide < 4f ? 1 : 2, null);
        if (s.StandIn) All[^1].Level = Levels.GetValueOrDefault(s.Renderer.GetInstanceID());
        if (!Bodies.TryGetValue(s.Renderer.GetInstanceID(), out var loose)) return;
        All[^1].Car = loose;
        All[^1].Moves = s.Renderer.transform;
        if (loose.Parts.Count == 0) Loose.Add(loose);
        loose.Parts.Add(All[^1]);
    }

    private const string CoatName = "WhiteChristmas coat";

    // The snow renderers this class made itself, and the materials it draws them with.
    private static readonly HashSet<int> Own = new(), OwnMaterials = new();

    /// <summary>
    /// Mods that copy a building copy the snow below it as well. That copy hangs in the air, because the corners of a
    /// batched model stay where the first one stands, and nobody looks after it.
    /// </summary>
    internal static bool IsCopy(MeshRenderer r)
    {
        var mat = r.sharedMaterial;
        return mat != null && OwnMaterials.Contains(mat.GetInstanceID()) && !Own.Contains(r.GetInstanceID());
    }

#if DEBUG
    /// <summary>The search over the whole scene that 1.1.0 ran on every change.</summary>
    internal static void DropCopies()
    {
        var own = new HashSet<int>(All.Where(c => c.Snow != null).Select(c => c.Snow!.GetInstanceID()));
        int dropped = 0;
        foreach (var r in Object.FindObjectsOfType<MeshRenderer>())
        {
            if (r.name != CoatName || own.Contains(r.GetInstanceID())) continue;
            r.gameObject.SetActive(false);
            dropped++;
        }
        if (dropped > 0) Core.Log.Msg($"snow: {dropped} copies of snow on copied buildings are hidden");
    }
#endif

    // Reach of a model that is a part of a building and no prop.
    private const float Building = 2.8f;

    /// <summary>After a change to the map: every model without snow is judged again with the next far map.</summary>
    internal static void Renew(List<HeightMap.Surface> surfaces)
    {
        var known = new HashSet<int>(All.Where(c => c.Renderer != null).Select(c => c.Renderer.GetInstanceID()));
        All.RemoveAll(c => c.Renderer == null);
        Later.RemoveAll(s => !s.StandIn);
        Later.AddRange(surfaces.Where(s => s.Coat && !known.Contains(s.Renderer.GetInstanceID())));
        _covered = 0;
    }

    /// <summary>Snow for models that the game switched on after the start, all of them below <paramref name="root"/>.</summary>
    internal static int AddLate(Transform root, List<HeightMap.Surface> surfaces)
    {
        HashSet<int> fine = new(), coarse = new();
        foreach (var group in root.GetComponentsInChildren<LODGroup>()) SplitLevels(group, fine, coarse);
        coarse.ExceptWith(fine);
        var known = new HashSet<int>(All.Where(c => c.Renderer != null).Select(c => c.Renderer.GetInstanceID()));
        int added = 0;
        foreach (var s in surfaces)
        {
            int id = s.Renderer.GetInstanceID();
            if (!s.Coat || coarse.Contains(id) || known.Contains(id)) continue;
            Add(s);
            added++;
        }
        return added;
    }

    private static readonly HashSet<int> Cars = new();
    private static HashSet<int> _coarse = new();
    private static float _nextCars;

    // Cars appear during the game: bought ones, and the traffic.
    private static void FindCars()
    {
        if (Time.unscaledTime < _nextCars) return;
        _nextCars = Time.unscaledTime + 2f;
        // Searching the scene for them takes a tenth of a second.
        if (!NetworkSingleton<VehicleManager>.InstanceExists) return;
        foreach (var car in NetworkSingleton<VehicleManager>.Instance.AllVehicles)
        {
            if (car == null || !Cars.Add(car.GetInstanceID())) continue;
            foreach (var group in car.GetComponentsInChildren<LODGroup>(true)) SplitLevels(group, new HashSet<int>(), _coarse);
            foreach (var wheel in car.GetComponentsInChildren<Wheel>(true))
                foreach (var part in wheel.GetComponentsInChildren<MeshRenderer>(true)) _coarse.Add(part.GetInstanceID());
            var snow = new CarSnow { Body = car.transform, Was = car.transform.position };
            var rooms = SnowField.RvRooms(car.transform);
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>())
            {
                string n = r.gameObject.name.ToLowerInvariant();
                var mat = r.sharedMaterial;
                if (mat == null || !r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly || mat.renderQueue > 2600 || _coarse.Contains(r.GetInstanceID())
                    || n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre") || n.Contains("light") || n.Contains("coat")) continue;
                if (rooms.Any(room => r.transform.IsChildOf(room))) continue;
                Add(r, r.bounds.center, 3f, 3, r.transform);
                All[^1].Car = snow;
                snow.Parts.Add(All[^1]);
            }
            if (snow.Parts.Count > 0) Moving.Add(snow);
        }
    }

    private static readonly Dictionary<int, CarSnow> Bodies = new();
    private static readonly List<CarSnow> Loose = new();
    private static int _nextLoose;

    // Things that can be pushed around: cones, bins, balls.
    private static void FindLoose()
    {
        Bodies.Clear();
        Loose.Clear();
        foreach (var body in Object.FindObjectsOfType<Rigidbody>())
        {
            if (body.GetComponent<LandVehicle>() != null) continue;
            var at = body.transform;
            var snow = new CarSnow { Body = at, Was = at.position, Turned = at.rotation };
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>(true))
                if (!r.isPartOfStaticBatch) Bodies[r.GetInstanceID()] = snow;
        }
    }

    // Metres a thing has to move, and degrees it has to turn, until all of its snow is off.
    private const float ShakenMetres = 0.6f, ShakenDegrees = 50f;
    private const int LoosePerFrame = 60;

    // The snow always lies on top, so on a thing that rolls it would seem to hang in the air. It falls off instead.
    private static void Shake(Vector3 cam)
    {
#if DEBUG
        if (!Shakes) return;
#endif
        float now = Time.time;
        for (int i = 0; i < LoosePerFrame && i < Loose.Count; i++)
        {
            _nextLoose = (_nextLoose + 1) % Loose.Count;
            var c = Loose[_nextLoose];
            if (c.Body == null) { Loose.RemoveAt(_nextLoose); continue; }
            float dt = now - c.Seen;
            c.Seen = now;
            Vector3 at = c.Body.position;
            var turned = c.Body.rotation;
            var was = c.Turned;
            float far = Distance(at, c.Was);
            float dot = MathF.Min(1f, MathF.Abs(turned.x * was.x + turned.y * was.y + turned.z * was.z + turned.w * was.w));
            float angle = dot > 0.99999f ? 0f : 2f * MathF.Acos(dot) * (180f / MathF.PI);
            if (far < 0.01f && angle < 1f)
            {
                if (c.Shed > 0f) c.Shed = MathF.Max(0f, c.Shed - dt / SnowedIn);
            }
            else
            {
                Vector3 way = new(at.x - c.Was.x, at.y - c.Was.y, at.z - c.Was.z);
                c.Was = at;
                c.Turned = turned;
                if (far > 5f) continue; // the game put it somewhere else
                if (c.Shed < 1f)
                {
                    c.Shed = MathF.Min(1f, c.Shed + far / ShakenMetres + angle / ShakenDegrees);
                    Powder(c, far > 0.001f ? new Vector3(way.x / far, way.y / far, way.z / far) : Vector3.down, cam);
                }
            }
            Draw(c);
        }
    }

    /// <summary>The snow on one car or loose thing: a drive or a push takes it off, at rest it snows in again.</summary>
    private sealed class CarSnow
    {
        internal Transform Body = null!;
        internal Vector3 Was;
        internal Quaternion Turned;
        internal float Shed, Drawn, Speed, NextPuff, Seen;
        internal readonly List<Coat> Parts = new();
    }

    // km/h at which snow starts to fly, the share it loses per second and km/h above that, seconds until it is snowed in again.
    private const float WindSpeed = 8f, WindForce = 0.007f, SnowedIn = 240f;
    private static readonly List<CarSnow> Moving = new();
    private static MaterialPropertyBlock? _block;
    private static GameObject? _powder;
    private static ParticleSystem[] _powders = Array.Empty<ParticleSystem>();

#if DEBUG
    private static Rigidbody? _pushed;
    private static float _push, _pushUntil;

    /// <summary>Drives the closest car straight ahead, or back with a negative speed.</summary>
    internal static string Push(Vector3 near, float kmh, float seconds)
    {
        var c = Moving.Where(c => c.Body != null).OrderBy(c => (c.Body.position - near).sqrMagnitude).FirstOrDefault();
        _pushed = c?.Body.GetComponent<Rigidbody>();
        if (_pushed == null) return "there is no car with a rigidbody";
        (_push, _pushUntil) = (kmh / 3.6f, Time.time + seconds);
        return $"{c!.Body.name} drives {kmh} km/h for {seconds} s";
    }

    /// <summary>Off leaves the snow on loose things as it was before they shook it off.</summary>
    internal static bool Shakes = true;

    /// <summary>The loose things with snow, the closest first.</summary>
    internal static string DescribeLoose(Vector3 near) => $"{Loose.Count} loose things\n" + string.Join("\n", Loose.Where(c => c.Body != null).OrderBy(c => (c.Body.position - near).sqrMagnitude).Take(40)
        .Select(c => $"{c.Body.name} < {c.Body.parent?.name} at {c.Body.position}: {c.Shed * 100:0} % off, {c.Parts.Count} parts, {(c.Body.GetComponent<Rigidbody>() is { } b && b.isKinematic ? "fixed" : "free")}"));

    /// <summary>Knocks the closest thing that can move and whose name contains <paramref name="name"/>.</summary>
    internal static string Knock(Vector3 near, string name, float speed)
    {
        var body = Loose.Where(c => c.Body != null && c.Body.name.Replace(" ", "_").Contains(name, StringComparison.OrdinalIgnoreCase)).OrderBy(c => (c.Body.position - near).sqrMagnitude)
            .Select(c => c.Body.GetComponent<Rigidbody>()).FirstOrDefault(b => b != null && !b.isKinematic);
        if (body == null) return "nothing loose with that name";
        body.velocity = new Vector3(speed, speed * 0.3f, 0f);
        body.angularVelocity = new Vector3(0f, 0f, -speed * 2f);
        return $"{body.name} at {body.position} is knocked with {speed} m/s";
    }
#endif

    private static void Blow(Vector3 cam)
    {
#if DEBUG
        if (_pushed != null && Time.time < _pushUntil)
        {
            // Along the ground only: a nose that points up would add to the climb with every frame.
            var ahead = _pushed.transform.forward;
            ahead.y = 0f;
            _pushed.velocity = ahead.normalized * _push + Vector3.up * Mathf.Min(_pushed.velocity.y, 2f);
        }
#endif
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        for (int i = Moving.Count - 1; i >= 0; i--)
        {
            var c = Moving[i];
            if (c.Body == null) { Moving.RemoveAt(i); continue; }
            // Worked out here: Vector3 and Mathf are calls into the game under IL2CPP, and this runs for every car.
            Vector3 at = c.Body.position;
            float moved = Distance(at, c.Was);
            var was = c.Was;
            c.Was = at;
            float speed = moved / dt * 3.6f;
            if (speed > 400f) continue; // the game put the car somewhere else
            c.Speed += (speed - c.Speed) * Math.Clamp(dt * 6f, 0f, 1f);
            if (c.Speed > WindSpeed && c.Shed < 1f)
            {
                c.Shed = MathF.Min(1f, c.Shed + (c.Speed - WindSpeed) * WindForce * dt);
                float per = moved > 0.00001f ? 1f / moved : 0f;
                Powder(c, new Vector3((at.x - was.x) * per, (at.y - was.y) * per, (at.z - was.z) * per), cam);
            }
            else if (c.Speed < 2f && c.Shed > 0f) c.Shed = MathF.Max(0f, c.Shed - dt / SnowedIn);
            Draw(c);
        }
    }

    private static void Draw(CarSnow c)
    {
        if (MathF.Abs(c.Shed - c.Drawn) < 0.004f && (c.Shed is > 0f and < 1f || c.Shed == c.Drawn)) return;
        c.Drawn = c.Shed;
        foreach (var part in c.Parts) ShowShed(part);
    }

    private static void ShowShed(Coat part)
    {
        if (part.Snow == null || part.Car == null) return;
        _block ??= new MaterialPropertyBlock();
        _block.SetFloat("_Shed", part.Car.Shed);
        _block.SetFloat("_Rides", 1f);
        part.Snow.SetPropertyBlock(_block);
    }

    // The snow that comes off: a cloud and crumbs behind the edge of a random part.
    private static void Powder(CarSnow c, Vector3 way, Vector3 cam)
    {
        if (Time.time < c.NextPuff || (c.Body.position - cam).sqrMagnitude > 50f * 50f) return;
        c.NextPuff = Time.time + 0.05f;
        var part = c.Parts[Random.Range(0, c.Parts.Count)].Renderer;
        if (part == null) return;
        var box = part.bounds;
        if (_powder == null)
        {
            _powder = Object.Instantiate(Bundle.Prefab("WheelSpray"));
            _powders = _powder.GetComponentsInChildren<ParticleSystem>();
        }
        var from = new Vector3(box.center.x + box.extents.x * Random.Range(-0.6f, 0.6f), box.max.y, box.center.z + box.extents.z * Random.Range(-0.6f, 0.6f));
        _powder.transform.SetPositionAndRotation(from, Quaternion.LookRotation(Vector3.up * 0.5f - way));
        foreach (var system in _powders) if (system != null) system.Emit(c.Speed > 30f ? 4 : 2);
    }

    /// <summary>How much every car has lost, the closest first.</summary>
    internal static string DescribeCars(Vector3 near) => string.Join("\n", Moving.Where(c => c.Body != null).OrderBy(c => (c.Body.position - near).sqrMagnitude).Take(12)
        .Select(c => $"{c.Body.name} at {c.Body.position}: {c.Speed:0} km/h, {c.Shed * 100:0} % blown off, {c.Parts.Count} parts"));

    private static void Add(MeshRenderer r, Vector3 at, float reach, int kind, Transform? moves) =>
        All.Add(new Coat { Renderer = r, At = at, Reach = reach, Kind = kind, Moves = moves });

    // The simpler stand-ins of models with levels of detail; snow lies on the finest one only.
    internal static HashSet<int> Coarse()
    {
        ReadGroups.Clear();
        ReadFine.Clear();
        ReadCoarse.Clear();
        ReadLevels.Clear();
        foreach (var group in Object.FindObjectsOfType<LODGroup>()) ReadGroup(group);
        return TakeLevels();
    }

    private static readonly HashSet<int> ReadGroups = new(), ReadFine = new(), ReadCoarse = new();
    private static readonly Dictionary<int, Level> ReadLevels = new();

    private static void ReadGroup(LODGroup group)
    {
        if (group != null && ReadGroups.Add(group.GetInstanceID())) SplitLevels(group, ReadFine, ReadCoarse, ReadLevels);
    }

    private static HashSet<int> TakeLevels()
    {
        Levels.Clear();
        foreach (var (id, level) in ReadLevels) Levels[id] = level;
        var coarse = new HashSet<int>(ReadCoarse);
        coarse.ExceptWith(ReadFine);
        return _coarse = coarse;
    }

    /// <summary>Like <see cref="Coarse"/> over several frames, for a look through the map while the game is played.</summary>
    internal static System.Collections.IEnumerator CoarseSlowly(HashSet<int> into)
    {
        var groups = Object.FindObjectsOfType<LODGroup>();
        for (int i = 0; i < groups.Length; i++)
        {
            if (i % 100 == 0) yield return null;
            ReadGroup(groups[i]);
        }
        into.UnionWith(TakeLevels());
    }

    private static void SplitLevels(LODGroup group, HashSet<int> fine, HashSet<int> coarse, Dictionary<int, Level>? shown = null)
    {
        var levels = group.GetLODs();
        for (int i = 0; i < levels.Length; i++)
        {
            var renderers = levels[i].renderers;
            for (int j = 0; renderers != null && j < renderers.Length; j++)
            {
                if (renderers[j] == null) continue;
                int id = renderers[j].GetInstanceID();
                (i == 0 ? fine : coarse).Add(id);
                if (i == 0 || shown == null) continue;
                if (!shown.TryGetValue(id, out var level))
                {
                    var scale = group.transform.lossyScale;
                    shown[id] = level = new Level
                    {
                        At = group.transform.TransformPoint(group.localReferencePoint), Below = levels[i - 1].screenRelativeTransitionHeight,
                        Size = group.size * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)),
                    };
                }
                level.AtLeast = levels[i].screenRelativeTransitionHeight;
            }
        }
    }

    // The lowest sky height around each of 1024 x 1024 spots, so that a model counts as covered only when all of it is.
    private static float[] ReadSky(HeightMap map, Material capture)
    {
        var a = HeightMap.Make("sky a", SkySize, 0, FilterMode.Point, RenderTextureFormat.RFloat);
        var b = HeightMap.Make("sky b", SkySize, 0, FilterMode.Point, RenderTextureFormat.RFloat);
        var cmd = new CommandBuffer { name = "WC sky" };
        try
        {
            HeightMap.SetArea(cmd, map.Rect, SkySize * 2);
            HeightMap.Filter(cmd, capture, map.Sky, a, 2, new Vector4(2, 1, 0, 0));
            HeightMap.Filter(cmd, capture, a, b, 2, new Vector4(2, 0, 1, 0));
            Graphics.ExecuteCommandBuffer(cmd);
            return HeightMap.Read(b);
        }
        finally
        {
            cmd.Release();
            HeightMap.Drop(a, b);
        }
    }

    private static bool Covered(HeightMap.Surface s, float[] sky, Vector4 rect)
    {
        int x0 = Spot(s.Min.x - rect.x), x1 = Spot(s.Max.x - rect.x), z0 = Spot(s.Min.z - rect.y), z1 = Spot(s.Max.z - rect.y);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                // Girders lie less than a hand below the road they carry.
                if (sky[z * SkySize + x] < s.Max.y + 0.12f) return false;
        return true;

        int Spot(float m) => Mathf.Clamp((int)(m * rect.w * SkySize), 0, SkySize - 1);
    }

    /// <summary>Goes through the models in turns and gives each the look for its distance.</summary>
    internal static void Tick(Vector3 cam)
    {
        FindCars();
        Blow(cam);
#if SNITCH
        using (Profiler.Sample("wc-shake.tick"))
#endif
        Shake(cam);
        if (All.Count == 0) return;
        int dressed = 0;
        bool apart = Worlds.Apart;
        float zoom = QualitySettings.lodBias * 0.5f / Mathf.Tan(PlayerSingleton<PlayerCamera>.Instance.Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        if (Distance(cam, _seenFrom) > 2f || MathF.Abs(zoom - _seenZoom) > zoom * 0.05f || All.Count != _seenCount)
        {
            (_seenFrom, _seenZoom, _seenCount) = (cam, zoom, All.Count);
            _due = All.Count;
        }
        int budget = _due > 0 ? PerFrame : PerStillFrame;
#if DEBUG
        if (SnowField.Unthrottled) budget = PerFrame;
#endif
        for (int i = 0; i < budget && i < All.Count; i++)
        {
            if (_due > 0) _due--;
            _next = (_next + 1) % All.Count;
            if (_next == 0) _round++;
            var c = All[_next];
            if (c.Renderer == null)
            {
                if (c.Moves == null && c.Reach >= Building && !SnowField.Looking) SnowField.Changed("a building that is gone");
                All[_next] = All[^1];
                All.RemoveAt(All.Count - 1);
                if (All.Count == 0) return;
                continue;
            }
            if (
#if DEBUG
                SnowField.Follows &&
#endif
                c.Now != Look.None && ShapeDue(c) && c.Snow != null && c.Filter != null && (c.Filter.sharedMesh?.Pointer ?? IntPtr.Zero) != c.Mesh)
            {
                c.NextShape = Time.unscaledTime + 1f;
                // Someone cut the model or gave it another shape, its snow still has the old one.
                Object.Destroy(c.Snow.gameObject);
                c.Snow = null;
                c.Now = Look.None;
                if (c.Moves == null && c.Reach >= Building) SnowField.Changed(c.Renderer.name + " with a new shape");
            }
            // A moving thing and its renderer go together, and the renderer was just seen alive.
            Vector3 at = c.Moves is not null ? c.Moves.position : c.At;
            float d = MathF.Max(0f, Distance(at, cam) - c.Reach);
            var want = d > (c.Reach < 1.1f ? SmallDistance : c.Reach < 3.1f ? MiddleDistance : 9999f) ? Look.None : d < SlabDistance + (c.Now == Look.Slab ? Slack : 0) ? Look.Slab : Look.Far;
            if (c.Level is { } level)
            {
                float high = level.Size * zoom / MathF.Max(0.1f, Distance(level.At, cam));
                // A little early, because the models take turns.
                want = high < level.Below * 1.04f && high >= level.AtLeast ? Look.Far : Look.None;
            }
            // A static model that is switched off is drawn somewhere else (the RV on its wheels), its snow must not stay behind.
            // Where the coat is switched off with it, whoever took the model draws the coat along.
            bool gone = c.Renderer.forceRenderingOff && (apart || c.Renderer.isPartOfStaticBatch && !(c.Snow != null && c.Snow.forceRenderingOff));
            if (gone || !c.Renderer.enabled) want = Look.None;
            if (want == c.Now) continue;
            Dress(c, want);
            if (++dressed == DressedPerFrame) return;
        }
    }

    private static float Distance(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
        return MathF.Sqrt(x * x + y * y + z * z);
    }

    private static int _round;

    // A shape changes rarely, so each model is asked every fourth round; one that keeps changing gets a new coat once a second.
    private static bool ShapeDue(Coat c)
    {
#if DEBUG
        if (SnowField.Unthrottled) return true;
#endif
        return ((_next + _round) & 3) == 0 && Time.unscaledTime >= c.NextShape;
    }

    private static void Dress(Coat c, Look look)
    {
        c.Now = look;
        if (look == Look.None) { if (c.Snow != null) c.Snow.gameObject.SetActive(false); return; }
        if (c.Snow == null)
        {
            try { c.Snow = Double(c); }
            catch (Exception e)
            {
                if (_failed++ == 0) Core.Log.Warning($"snow: {c.Renderer.name} gets no snow: {e.Message}");
            }
            if (c.Snow == null) { All.Remove(c); return; }
        }
        else c.Snow.gameObject.SetActive(true);
        var material = look == Look.Slab ? Slabs[c.Kind] : _far!;
        var all = new Material[c.Parts];
        for (int i = 0; i < all.Length; i++) all[i] = material;
        c.Snow.sharedMaterials = all;
        ShowShed(c);
    }

    // A renderer below the model, so that it disappears and moves with it.
    private static MeshRenderer? Double(Coat c)
    {
        var from = c.Renderer;
        var mesh = from.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null) return null;
        c.Filter = from.GetComponent<MeshFilter>();
        c.Mesh = mesh.Pointer;
        bool batched = from.isPartOfStaticBatch;
        if (batched && _setBatch == null) return null;
        var go = new GameObject(CoatName) { layer = from.gameObject.layer };
        go.transform.SetParent(from.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        Own.Add(r.GetInstanceID());
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.lightProbeUsage = LightProbeUsage.Off;
        int parts = Mathf.Max(1, from.sharedMaterials.Length);
        c.Parts = batched ? parts : Mathf.Min(parts, mesh.subMeshCount);
        if (!batched) return r;
        // A batched model is a range of parts in one large mesh, whose corners are in the space of the batch root.
        _setBatch!.Invoke(r, new object[] { from.subMeshStartIndex, c.Parts });
        var root = from.staticBatchRootTransform;
        r.staticBatchRootTransform = root != null ? root : _world;
        r.bounds = from.bounds;
        return r;
    }

    internal static string Describe() =>
        $"{All.Count} models carry snow ({All.Count(c => c.Now == Look.Slab)} thick, {All.Count(c => c.Now == Look.Far)} thin), {_covered} are covered, {Later.Count} wait for their world, {_failed} failed";

    /// <summary>The largest flat models that count as things and not as ground.</summary>
    internal static string Flats(Vector3 near) => string.Join("\n", All.Where(c => c.Renderer != null && c.Moves == null && c.Renderer.bounds.size.y < 1.5f && (c.At - near).magnitude < 90f + c.Reach)
        .OrderByDescending(c => c.Renderer.bounds.size.x * c.Renderer.bounds.size.z).Take(40)
        .Select(c => $"{c.Renderer.name} | {c.Renderer.sharedMaterial.name} | {c.Renderer.bounds.size} at {c.At}"));

    /// <summary>Everything drawn around a spot, with what the snow makes of it.</summary>
    internal static string Around(Vector3 spot, float range, List<HeightMap.Surface> surfaces)
    {
        var known = new Dictionary<int, string>();
        foreach (var s in surfaces) if (s.Renderer != null) known[s.Renderer.GetInstanceID()] = (s.Ground ? "ground " : "") + (s.Coat ? "coat " : "") + (s.Stops ? "stops" : "");
        return string.Join("\n", Object.FindObjectsOfType<MeshRenderer>().Where(r => r.enabled && r.bounds.SqrDistance(spot) < range * range && r.bounds.size.magnitude < 60f)
            .Select(r => $"{r.name} < {r.transform.parent?.name} | {r.sharedMaterial?.name}, {r.sharedMaterial?.shader.name} | {r.bounds.center} {r.bounds.size} | {(known.TryGetValue(r.GetInstanceID(), out var k) ? k : "-")}"));
    }

    internal static void End()
    {
        foreach (var c in All) if (c.Snow != null) Object.Destroy(c.Snow.gameObject);
        All.Clear();
        Own.Clear();
        _seenCount = _due = 0;
        Later.Clear();
        Moving.Clear();
        Bodies.Clear();
        Loose.Clear();
        if (_powder != null) Object.Destroy(_powder);
        _powder = null;
        _powders = Array.Empty<ParticleSystem>();
        if (_world != null) Object.Destroy(_world.gameObject);
        _world = null;
    }
}
