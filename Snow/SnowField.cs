using MelonLoader;
using UnityEngine.Rendering;

#if SNITCH
using Snitch.Api;
#endif

namespace WhiteChristmas.Snow;

/// <summary>The snow surface: grid tiles around the camera, small ones near and large ones far, all in one material.</summary>
internal static class SnowField
{
    internal const float MapSize = 800f;
    private const float NearSize = 96f, NearSlack = 18f;
    internal const float RootTile = 128f;
    private const float SmallestTile = 2f;
    /// <summary>A tile splits while the camera is closer than this many times its size.</summary>
    private const float SplitFactor = 1.75f;
    internal const float GroundDepth = 0.17f, RoadDepth = 0.085f, RimHeight = 0.075f;
    /// <summary>Tiles up to this size also draw the ground under covers.</summary>
    private const float LowTile = 8f;

    /// <summary>Milliseconds per frame for a new map while the camera moves.</summary>
    private const double Budget = 1.5;
    /// <summary>The same for the far map of another world.</summary>
    private const double DraftBudget = 3;

    private static HeightMap? _far, _near, _next;
    // The far map of every world seen so far, by its middle.
    private static readonly Dictionary<Vector2Int, HeightMap> Maps = new();
    private static Vector2Int _place, _wantedPlace;
    private static HeightMap? _drafted;
    private static System.Collections.IEnumerator? _drafting;
    private static float _settled, _nextWorld;
    private static System.Collections.IEnumerator? _painting;
    private static Cover? _cover;
    private static Material? _snow, _snowNear, _snowLow, _edge, _edgeLow, _capture;
    private static GameObject? _root;
    internal static readonly List<HeightMap.Surface> Surfaces = new();
    private static readonly List<MeshRenderer> WaitingMotel = new();
    private static float _nextMotel;
    private static readonly Dictionary<(int, int, int), GameObject> Live = new();
    private static readonly Stack<GameObject> Pool = new();
    private static readonly HashSet<(int, int, int)> Wanted = new();
    private static object? _collecting;
    private static bool _ready;
    private static float _amount, _nextRefresh, _roomsSince;
    private static int _rooms, _roomLooks;
    /// <summary>Seconds after a new or changed map at which the rooms are searched for once more.</summary>
    private static readonly float[] RoomLooks = { 3f, 8f, 20f };
    private static Vector3 _tilesAt;
    private static int _nearDraws;
    private static double _nearMs;
    private static int _nearFrames;

    /// <summary>0 right after winter starts, 1 when the snow has reached its depth.</summary>
    internal static float Amount => _ready ? _amount : 0f;
    internal static bool Ready => _ready;
    /// <summary>Share of the full depth that lies right now.</summary>
    internal static float Lying => Mathf.SmoothStep(0, 1, _amount) * Season.Depth;

    internal enum Map { Ground, Edge }

    /// <summary>One texel of a near map, or of one that says "open ground" where that map does not reach.</summary>
    internal static Color Texel(Map map, Vector3 at)
    {
        var from = map == Map.Ground ? _near?.Texture : _cover?.Edge;
        if (_near == null || from == null || !Inside(_near.Rect, at)) return map == Map.Ground ? Color.clear : new Color(1f, 0f, 1f);
        return Texel(from, _near.Rect, at);
    }

    internal static bool Inside(Vector4 rect, Vector3 at) =>
        at.x > rect.x + 0.1f && at.z > rect.y + 0.1f && at.x < rect.x + rect.z - 0.1f && at.z < rect.y + rect.z - 0.1f;

    internal static Color Texel(RenderTexture from, Vector4 rect, Vector3 at)
    {
        var before = RenderTexture.active;
        var tex = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
        RenderTexture.active = from;
        tex.ReadPixels(new Rect((int)((at.x - rect.x) * rect.w * from.width), (int)((at.z - rect.y) * rect.w * from.height), 1, 1), 0, 0, false);
        tex.Apply(false, false);
        RenderTexture.active = before;
        var c = tex.GetPixel(0, 0);
        Object.Destroy(tex);
        return c;
    }

#if DEBUG
    /// <summary>Draws the near map again at once.</summary>
    internal static void Redraw() => _nextRefresh = 0f;

#endif
    internal static void Begin()
    {
        _snow = Bundle.Material("WhiteChristmas/Snow");
        _snowNear = Bundle.Material("WhiteChristmas/Snow");
        _snowNear.SetFloat("_HasLow", 1f);
        _snowLow = Bundle.Material("WhiteChristmas/Snow");
        _snowLow.SetFloat("_Layer", 1f);
        _edge = Bundle.Material("WhiteChristmas/SnowEdge");
        _edge.SetFloat("_HasLow", 1f);
        _edgeLow = Bundle.Material("WhiteChristmas/SnowEdge");
        _edgeLow.SetFloat("_Layer", 1f);
        _capture = Bundle.Material("Hidden/WhiteChristmas/Capture");
        _root = new GameObject("WhiteChristmas Snow");
        _ready = false;
        _amount = 0f;
        _roomLooks = RoomLooks.Length;
        Shader.SetGlobalFloat("_WC_Amount", 0f);
        Surfaces.Clear();
        _nextMotel = 0f;
        _collecting = MelonCoroutines.Start(HeightMap.Collect(Surfaces, WaitingMotel, OnCollected));
    }

    private static void OnCollected(string summary)
    {
        _collecting = null;
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // A stand-in is a plain box around its house: it would cover a sunken roof and wall off what is below the eaves.
            var coarse = Coats.Coarse();
            foreach (var s in Surfaces) s.StandIn = !s.Ground && s.Renderer != null && coarse.Contains(s.Renderer.GetInstanceID());
            var standIns = Surfaces.FindAll(s => s.StandIn);
            Surfaces.RemoveAll(s => s.StandIn);
            _place = _wantedPlace = Worlds.Middle(PlayerSingleton<PlayerCamera>.Instance.transform.position);
            _far = FarMap();
            int draws = _far.Capture(new Vector3(_place.x, 0, _place.y), Surfaces, _capture!);
            Maps[_place] = _far;
            ShowFar();
            // The sky has two channels as well: it says which cover is a bridge.
            _near = new HeightMap("near", 2048, NearSize, RenderTextureFormat.RGFloat, RenderTextureFormat.RGFloat);
            _next = new HeightMap("next", 2048, NearSize, RenderTextureFormat.RGFloat, RenderTextureFormat.RGFloat);
            _cover = new Cover();
            Plants.Begin();
            Coats.Begin(Surfaces, standIns, _far, _capture!);
            Heat.Collect();
            FindRooms();
            Core.Log.Msg("snow: " + Heat.Describe());
            _ready = true;
            _rv = null;
            _nextRv = 0f;
            _changed = null;
            _stale = false;
            Worlds.Listen();
            _tilesAt = Vector3.one * 1e6f;
            Core.Log.Msg($"snow: {summary}, {standIns.Count} are stand-ins; map captured with {draws} draws in {watch.ElapsedMilliseconds} ms");
        }
        catch (Exception e) { Core.Log.Error("snow: the map could not be captured, no snow on the ground: " + e); }
    }

    internal static void Tick()
    {
        if (!_ready) return;
        // The town snows in within a few seconds instead of popping white.
        _amount = Mathf.MoveTowards(_amount, 1f, Time.deltaTime / 6f);
        Shader.SetGlobalFloat("_WC_Amount", Lying);
        Shader.SetGlobalVector("_WC_Depth", new Vector4(GroundDepth, RoadDepth, RimHeight, 0));
    }

    internal static void LateTick()
    {
        if (!_ready) return;
        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
#if DEBUG
        Clock(null);
#endif
        WatchRv();
        WatchMotel();
        WatchBuilders();
        WatchWorld(cam);
        // A mod puts the box of a room in some seconds after its walls: no snow may blow into it.
        if (_roomLooks < RoomLooks.Length && Time.unscaledTime >= _roomsSince + RoomLooks[_roomLooks])
        {
            _roomLooks++;
            int rooms = Cover.Search();
            if (rooms != _rooms)
            {
                _nextRefresh = 0f;
                Core.Log.Msg($"snow: {rooms} rooms now keep the snow out, {_rooms} before");
            }
            _rooms = rooms;
        }
        // The periodic refresh picks up what was built or switched on since.
        if (_painting == null && (_near!.NeedsMove(cam, NearSlack) || Time.unscaledTime > _nextRefresh))
        {
            _nextRefresh = Time.unscaledTime + 60f;
            _painting = Paint(cam);
            _nearDraws = HeightMap.Draws;
            _nearMs = _nearFrames = 0;
        }
        if (_painting != null)
        {
            // After a jump across the map there is nothing to show meanwhile.
            bool now = _near!.NeedsMove(cam, NearSize * 0.5f);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool more;
            do more = _painting.MoveNext(); while (more && (now || watch.Elapsed.TotalMilliseconds < Budget));
            _nearMs += watch.Elapsed.TotalMilliseconds;
            _nearFrames++;
            if (!more) { _painting = null; _nearDraws = HeightMap.Draws - _nearDraws; }
        }
        Shader.SetGlobalVector("_WC_Texel", new Vector4(_far!.Texel, _near.Texel, Tracks.Texel, 1f));

#if DEBUG
        Clock("map");
#endif
#if SNITCH
        using (Profiler.Sample("wc-coats.tick"))
#endif
        Coats.Tick(cam);
#if DEBUG
        Clock("coats");
#endif
        if ((cam - _tilesAt).sqrMagnitude < 2.25f) return;
        _tilesAt = cam;
        Wanted.Clear();
        int half = Mathf.CeilToInt(MapSize * 0.5f / RootTile);
        for (int x = -half; x < half; x++)
            for (int z = -half; z < half; z++)
                Split(_place.x + x * RootTile, _place.y + z * RootTile, RootTile, cam);
        foreach (var key in Live.Keys.Where(k => !Wanted.Contains(k)).ToList())
        {
            Live[key].SetActive(false);
            Pool.Push(Live[key]);
            Live.Remove(key);
        }
        foreach (var key in Wanted)
            if (!Live.ContainsKey(key)) Live[key] = Place(key);
#if DEBUG
        Clock("tiles");
#endif
    }

#if DEBUG
    private static long _clock;
    private static readonly Dictionary<string, double> Longest = new();

    // Keeps the longest time of each part of a frame since the last look.
    internal static void Clock(string? part)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = (now - _clock) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (part != null) Longest[part] = Math.Max(ms, Longest.GetValueOrDefault(part));
        _clock = now;
    }

    internal static string Slow()
    {
        string text = string.Join(", ", Longest.Select(l => $"{l.Key} {l.Value:0.0} ms"));
        Longest.Clear();
        return text;
    }
#endif

    private static HeightMap FarMap() => new("far", 3072, MapSize, RenderTextureFormat.RGHalf, RenderTextureFormat.RHalf);

    private static void ShowFar()
    {
        Shader.SetGlobalTexture("_WC_HeightFar", _far!.Texture);
        Shader.SetGlobalTexture("_WC_SkyFar", _far.Sky);
        Shader.SetGlobalVector("_WC_FarRect", _far.Rect);
        _tilesAt = Vector3.one * 1e6f;
    }

    // Changes the far map when the camera goes to another world. A new one is drawn over some seconds and then kept.
    private static void WatchWorld(Vector3 cam)
    {
        if (_drafting == null && Time.unscaledTime < _nextWorld) return;
        _nextWorld = Time.unscaledTime + 0.25f;
        var place = Worlds.Middle(cam);
        if (place != _wantedPlace)
        {
            _wantedPlace = place;
            _settled = Time.unscaledTime + 0.5f; // the renderers of the two worlds change over some frames
            _drafting = null;
            _drafted?.Dispose();
            _drafted = null;
        }
        if (_wantedPlace == _place && !_stale || Time.unscaledTime < _settled) return;
        if (!Maps.TryGetValue(_wantedPlace, out var map) || _stale)
        {
            if (_drafting == null)
            {
                _drafted = FarMap();
                _drafting = _drafted.Paint(new Vector3(_wantedPlace.x, 0, _wantedPlace.y), Surfaces, _capture!);
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool more;
            do more = _drafting.MoveNext(); while (more && watch.Elapsed.TotalMilliseconds < DraftBudget);
            if (more) return;
            map?.Dispose();
            map = Maps[_wantedPlace] = _drafted!;
            _stale = false;
            _drafted = null;
            _drafting = null;
            Coats.Judge(map, _capture!);
        }
        _far = map;
        _place = _wantedPlace;
        ShowFar();
        _nextRefresh = 0f;
        Core.Log.Msg($"snow: the camera is in the world around {_place}, {Maps.Count} maps kept");
    }

    private static Transform? _rv, _wreck, _model;
    private static bool _wrecked, _shown;

    /// <summary>
    /// What makes up the rooms of the RV below <paramref name="car"/>, when a mod has made the RV drivable by hanging it
    /// on that car: its furniture, its floor and whatever was placed inside. Empty for every other car.
    /// </summary>
    internal static List<Transform> RvRooms(Transform car)
    {
        var rooms = new List<Transform>();
        if (_model == null || !_model.IsChildOf(car)) return rooms;
        foreach (var name in new[] { "rv/Main/Interior", "rv/Main/Floor" })
        {
            var part = _model.Find(name);
            if (part != null) rooms.Add(part);
            else Core.Log.Warning($"snow: {name} of the RV was not found, snow can lie on it");
        }
        var items = _rv == null ? null : _rv.GetComponent<Il2CppScheduleOne.Property.RV>()?.Container;
        if (items != null) rooms.Add(items.transform);
        return rooms;
    }
    private static float _nextRv;

    // The game swaps the RV for a wreck when the story blows it up, in a loaded save shortly after the start.
    // The opening of a new game hides it, together with some things around it.
    private static void WatchRv()
    {
        if (Time.unscaledTime < _nextRv || _painting != null) return;
        _nextRv = Time.unscaledTime + 2f;
        bool first = _rv == null;
        if (first)
        {
            var rv = Object.FindObjectOfType<Il2CppScheduleOne.Property.RV>();
            _rv = rv?.transform;
            _model = rv?.ModelContainer;
            _wreck = _rv == null ? null : _rv.Find("Destroyed RV");
            if (_wreck == null)
            {
                Core.Log.Warning("snow: the wreck of the RV was not found, it stays without snow");
                _nextRv = float.MaxValue;
                return;
            }
        }
        bool wrecked = _wreck!.gameObject.activeInHierarchy;
        bool shown = _model != null && _model.gameObject.activeInHierarchy;
        if (!first && wrecked == _wrecked && shown == _shown) return;
        if (!first && shown && !_shown) Changed("the end of the opening");
        _wrecked = wrecked;
        _shown = shown;
        int gone = Surfaces.RemoveAll(s => s.Renderer == null || s.Renderer.transform.IsChildOf(_rv));
        var judge = new HeightMap.Judge();
        var now = new List<HeightMap.Surface>();
        foreach (var r in _rv!.GetComponentsInChildren<MeshRenderer>())
            if (judge.Look(r) is { } surface) now.Add(surface);
        Surfaces.AddRange(now);
        int coats = Coats.AddLate(_rv, now);
        _nextRefresh = 0f;
        Core.Log.Msg($"snow: the RV is {(wrecked ? "a wreck" : shown ? "whole" : "hidden")}, {gone} models out, {now.Count} in, {coats} new ones carry snow");
    }

#if DEBUG
    /// <summary>Off leaves the snow as it was when the game was loaded, whatever is built.</summary>
    internal static bool Follows = true;
#endif
    /// <summary>The map is being looked through again, or will be shortly.</summary>
    internal static bool Looking => _changed != null || _collecting != null;
    private static string? _changed;
    private static float _changedAt, _rebuiltAt = -1e6f;
    private static bool _stale;
    // Seconds between two looks through the map, so that a mod that keeps building cannot keep it busy.
    private const float RebuildGap = 10f;
#if DEBUG
    /// <summary>On runs the costly paths as version 1.1.0 did, to measure both in one run.</summary>
    internal static bool Unthrottled;
    private static int _changes, _rebuilds;
#endif

    /// <summary>A building was changed: once it is quiet for two seconds the map is looked through again.</summary>
    internal static void Changed(string what)
    {
        if (!_ready) return;
#if DEBUG
        if (!Follows) return;
#endif
#if DEBUG
        _changes++;
        if (Unthrottled) Coats.DropCopies();
#endif
        _changed ??= what;
        _changedAt = Time.unscaledTime + 2f;
    }

    // Check only the models missed during collection, not the whole scene again.
    private static void WatchMotel()
    {
        if (WaitingMotel.Count == 0 || Looking || Time.unscaledTime < _nextMotel) return;
#if DEBUG
        if (!Follows) return;
#endif
        _nextMotel = Time.unscaledTime + 1f;
        string? appeared = null;
        for (int i = WaitingMotel.Count - 1; i >= 0; i--)
        {
            var r = WaitingMotel[i];
            if (r == null) { WaitingMotel.RemoveAt(i); continue; }
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            WaitingMotel.RemoveAt(i);
            int id = r.GetInstanceID();
            if (Surfaces.Any(s => s.Renderer != null && s.Renderer.GetInstanceID() == id))
                _nextRefresh = 0f;
            else
                appeared ??= r.name;
        }
        if (appeared != null) Changed(appeared + " came into view");
    }

    // Mods build on while the game runs. Snow of what is gone has to go, and new roofs carry it and keep it out.
    private static void WatchBuilders()
    {
        if (_changed == null || Time.unscaledTime < _changedAt || _collecting != null || _drafting != null) return;
        float gap = RebuildGap;
#if DEBUG
        if (Unthrottled) gap = 0f;
#endif
        if (Time.unscaledTime < _rebuiltAt + gap) return;
        _rebuiltAt = Time.unscaledTime;
        string why = _changed;
        _changed = null;
        var now = new List<HeightMap.Surface>();
        _collecting = MelonCoroutines.Start(HeightMap.Collect(now, WaitingMotel, _ => _collecting = MelonCoroutines.Start(OnRebuilt(now, why)), 400));
    }

    private static System.Collections.IEnumerator OnRebuilt(List<HeightMap.Surface> now, string why)
    {
        var coarse = new HashSet<int>();
        var slowly = Coats.CoarseSlowly(coarse);
        while (slowly.MoveNext()) yield return null;
        yield return null;
        _collecting = null;
        Swap(now, coarse, why);
    }

    private static void Swap(List<HeightMap.Surface> now, HashSet<int> coarse, string why)
    {
#if SNITCH
        using var section = Profiler.Sample("wc-rebuild.swap");
#endif
#if DEBUG
        _rebuilds++;
#endif
        try
        {
            now.RemoveAll(s => s.Renderer == null || !s.Ground && coarse.Contains(s.Renderer.GetInstanceID()));
            // The game switches buildings off that are far from the player. They are still there and keep the snow out.
            var found = new HashSet<int>(now.Select(s => s.Renderer.GetInstanceID()));
            var away = Surfaces.FindAll(s => s.Renderer != null && !s.Shown && !found.Contains(s.Renderer.GetInstanceID()));
            now.AddRange(away);
            if (away.Count > 0) Core.Log.Msg($"snow: {away.Count} models are switched off for now and stay in the map");
            var before = new HashSet<int>(Surfaces.Where(s => s.Renderer != null).Select(s => s.Renderer.GetInstanceID()));
            int gone = Surfaces.Count, came = now.Count(s => !before.Contains(s.Renderer.GetInstanceID()));
            gone -= now.Count - came;
            Surfaces.Clear();
            Surfaces.AddRange(now);
            Coats.Renew(Surfaces);
            foreach (var place in Maps.Keys.Where(p => p != _place).ToList())
            {
                Maps[place].Dispose();
                Maps.Remove(place);
            }
            _stale = true;
            _nextWorld = _nextRefresh = 0f;
            FindRooms();
            Core.Log.Msg($"snow: looked through the map again because of {why}: {came} models came, {gone} went");
        }
        catch (Exception e) { Core.Log.Error($"snow: the map could not be looked through again after {why}: {e}"); }
    }

    // Searches for the rooms of a new or changed map, and a few times after it for those that come later.
    private static void FindRooms()
    {
        _rooms = Cover.Search();
        _roomsSince = Time.unscaledTime;
        _roomLooks = 0;
    }

    private static System.Collections.IEnumerator Paint(Vector3 cam)
    {
        var map = _next!.Paint(cam, Surfaces, _capture!);
        while (map.MoveNext()) yield return null;
        var cover = _cover!.Paint(_next, _capture!);
        while (cover.MoveNext()) yield return null;
        (_near, _next) = (_next, _near!);
        Shader.SetGlobalTexture("_WC_LowNear", _cover.Low);
        Shader.SetGlobalTexture("_WC_EdgeNear", _cover.Edge);
        Shader.SetGlobalTexture("_WC_RoomNear", _cover.Rooms3D);
        Shader.SetGlobalTexture("_WC_HeightNear", _near.Texture);
        Shader.SetGlobalTexture("_WC_SkyNear", _near.Sky);
        Shader.SetGlobalVector("_WC_NearRect", _near.Rect);
    }

    private static void Split(float x, float z, float size, Vector3 cam)
    {
        float dx = Mathf.Max(Mathf.Max(x - cam.x, cam.x - x - size), 0), dz = Mathf.Max(Mathf.Max(z - cam.z, cam.z - z - size), 0);
        if (size > SmallestTile && dx * dx + dz * dz < size * size * SplitFactor * SplitFactor)
        {
            float h = size * 0.5f;
            Split(x, z, h, cam); Split(x + h, z, h, cam); Split(x, z + h, h, cam); Split(x + h, z + h, h, cam);
        }
        else Wanted.Add((Mathf.RoundToInt(x), Mathf.RoundToInt(z), Mathf.RoundToInt(size)));
    }

    private static GameObject Place((int X, int Z, int Size) key)
    {
        GameObject go;
        if (Pool.Count > 0) { go = Pool.Pop(); go.SetActive(true); }
        else
        {
            go = new GameObject("tile");
            go.transform.SetParent(_root!.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = Shapes.Tile;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        // An extra material on a mesh with one part draws that part once more.
        go.GetComponent<MeshRenderer>().sharedMaterials = key.Size <= LowTile ? new[] { _snowNear!, _snowLow!, _edge!, _edgeLow! } : new[] { _snow! };
        go.transform.position = new Vector3(key.X, 0, key.Z);
        go.transform.localScale = new Vector3(key.Size, 1, key.Size);
        return go;
    }

    /// <summary>Heights of the drawn ground in a square around a spot, or null before the map is there.</summary>
    internal static Patch? Heights(Vector3 centre, float size, int resolution)
    {
        if (!_ready) return null;
        var map = new HeightMap("patch", resolution, size, RenderTextureFormat.RFloat, RenderTextureFormat.RFloat);
        try
        {
            map.Capture(centre, Surfaces, _capture!);
            return new Patch(map.Rect, resolution, HeightMap.Read(map.Texture));
        }
        finally { map.Dispose(); }
    }

    internal sealed record Patch(Vector4 Rect, int Resolution, float[] Heights)
    {
        internal float At(Vector3 spot)
        {
            int x = Mathf.Clamp((int)((spot.x - Rect.x) * Rect.w * Resolution), 0, Resolution - 1), z = Mathf.Clamp((int)((spot.z - Rect.y) * Rect.w * Resolution), 0, Resolution - 1);
            return Heights[z * Resolution + x];
        }
    }

#if DEBUG
    /// <summary>The properties and where their rooms are.</summary>
    internal static string Homes()
    {
        var lines = new List<string>();
        foreach (var p in Il2CppScheduleOne.Property.Property.Properties)
        {
            if (p == null || p.InteriorSpawnPoint == null) continue;
            var box = new Bounds(p.InteriorSpawnPoint.position, Vector3.zero);
            foreach (var part in p.BoundingBox.GetComponentsInChildren<BoxCollider>(true)) box.Encapsulate(part.bounds);
            lines.Add($"home {p.PropertyCode} at {p.InteriorSpawnPoint.position} from {box.min} to {box.max}");
        }
        return string.Join("\n", lines);
    }

    /// <summary>How much covered ground in a rectangle of the near map the snow reaches, in square metres.</summary>
    internal static string Indoors(float x0, float z0, float x1, float z1)
    {
        if (!_ready || _near == null) return "no map yet";
        var low = _cover!.Low;
        float scale = _near.Rect.w * low.width;
        int left = Mathf.Max(0, (int)((x0 - _near.Rect.x) * scale)), down = Mathf.Max(0, (int)((z0 - _near.Rect.y) * scale));
        int wide = Mathf.Min(low.width, (int)((x1 - _near.Rect.x) * scale)) - left, deep = Mathf.Min(low.width, (int)((z1 - _near.Rect.y) * scale)) - down;
        if (wide <= 0 || deep <= 0) return "outside the near map";
        var before = RenderTexture.active;
        var tex = new Texture2D(wide, deep, TextureFormat.RGBAFloat, false, true);
        RenderTexture.active = low;
        tex.ReadPixels(new Rect(left, down, wide, deep), 0, 0, false);
        tex.Apply(false, false);
        RenderTexture.active = before;
        var all = tex.GetPixels();
        Object.Destroy(tex);
        int covered = 0;
        List<int> snowed = new(), dry = new();
        for (int i = 0; i < all.Length; i++)
        {
            float way = all[i].b;
            if (way <= 0f) continue;
            covered++;
            (way > 1.5f ? dry : snowed).Add(i);
        }
        float area = 1f / (scale * scale);
        return $"covered {covered * area:0.0} m2, snow reaches {snowed.Count * area:0.0} m2, snow at {Middle(snowed)}, dry at {Middle(dry)}";

        Vector3 Middle(List<int> spots)
        {
            if (spots.Count == 0) return Vector3.zero;
            var mean = new Vector2((float)spots.Average(i => i % wide), (float)spots.Average(i => i / wide));
            int best = spots.OrderBy(i => (new Vector2(i % wide, i / wide) - mean).sqrMagnitude).First();
            return new Vector3(_near!.Rect.x + (left + best % wide) / scale, all[best].r, _near.Rect.y + (down + best / wide) / scale);
        }
    }

    internal static string Probe(float x, float z, float length)
    {
        if (!_ready || _near == null) return "no map yet";
        var lines = new List<string> { "x: ground road | sky bridge | under road way deck | edge | guess peel wall" };
        for (int i = 0; i < 24; i++)
        {
            float at = x + length * i / 23f;
            Vector4 g = One(_near.Texture), s = One(_near.Sky), low = One(_cover!.Low), e = One(_cover.Edge), guess = One(_cover.Guess), peel = One(_cover.Peel), wall = One(_cover.Walls);
            lines.Add($"{at:0.00}: {g.x:0.00} {g.y:0} | {s.x:0.00} {s.y:0} | {low.x:0.00} {low.y:0} {low.z:0.00} {low.w:0} | {e.x:0.00} {e.y:0.00} {e.z:0.00} | {guess.x:0.00} {peel.x:0.00} {wall.x:0.00} {wall.y:0.00}");

            Vector4 One(RenderTexture from)
            {
                var before = RenderTexture.active;
                var tex = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
                RenderTexture.active = from;
                tex.ReadPixels(new Rect((int)((at - _near.Rect.x) * _near.Rect.w * from.width), (int)((z - _near.Rect.y) * _near.Rect.w * from.height), 1, 1), 0, 0, false);
                tex.Apply(false, false);
                RenderTexture.active = before;
                Color c = tex.GetPixel(0, 0);
                Object.Destroy(tex);
                return c;
            }
        }
        return string.Join("\n", lines);
    }
#endif

    internal static string Describe() =>
#if DEBUG
        $"changes {_changes}, rebuilds {_rebuilds}, unthrottled {Unthrottled}, " +
#endif
        $"ready {_ready}, amount {_amount:0.00}, {Surfaces.Count} surfaces, {Live.Count} tiles, near map at {(_near != null ? _near.Rect.ToString() : "-")} in {_nearDraws} draws, {_nearMs:0.0} ms over {_nearFrames} frames | {Coats.Describe()} | {Heat.Describe()}";

    internal static void End()
    {
        if (_collecting != null) { MelonCoroutines.Stop(_collecting); _collecting = null; }
        _ready = false;
        Shader.SetGlobalFloat("_WC_Amount", 0f);
        if (_root != null) Object.Destroy(_root);
        _root = null;
        Live.Clear();
        Pool.Clear();
        Surfaces.Clear();
        WaitingMotel.Clear();
        _nextMotel = 0f;
        _painting = null;
        foreach (var map in Maps.Values) map.Dispose();
        Maps.Clear();
        _drafting = null;
        _drafted?.Dispose(); _drafted = null;
        _near?.Dispose(); _next?.Dispose(); _cover?.Dispose();
        _far = _near = _next = null;
        _cover = null;
        Heat.Clear();
        Cover.Forget();
        Coats.End();
        Plants.End();
    }
}
