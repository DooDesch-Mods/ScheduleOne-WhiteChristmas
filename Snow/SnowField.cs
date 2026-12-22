using MelonLoader;
using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>The snow surface: grid tiles around the camera, small ones near and large ones far, all in one material.</summary>
internal static class SnowField
{
    internal const float MapSize = 800f;
    private const float NearSize = 96f, NearSlack = 18f;
    private const float RootTile = 128f, SmallestTile = 2f;
    /// <summary>A tile splits while the camera is closer than this many times its size.</summary>
    private const float SplitFactor = 1.75f;
    internal const float GroundDepth = 0.17f, RoadDepth = 0.085f, RimHeight = 0.075f;
    /// <summary>Tiles up to this size also draw the ground under covers.</summary>
    private const float LowTile = 8f;

    private static HeightMap? _far, _near;
    private static Cover? _cover;
    private static Material? _snow, _snowNear, _snowLow, _capture;
    private static GameObject? _root;
    private static readonly List<HeightMap.Surface> Surfaces = new();
    private static readonly Dictionary<(int, int, int), GameObject> Live = new();
    private static readonly Stack<GameObject> Pool = new();
    private static readonly HashSet<(int, int, int)> Wanted = new();
    private static object? _collecting;
    private static bool _ready;
    private static float _amount, _nextRefresh;
    private static Vector3 _tilesAt;
    private static int _nearDraws;
    private static double _nearMs;

    /// <summary>0 right after winter starts, 1 when the snow has reached its depth.</summary>
    internal static float Amount => _ready ? _amount : 0f;
    internal static bool Ready => _ready;

    internal static void Begin()
    {
        _snow = Bundle.Material("WhiteChristmas/Snow");
        _snowNear = Bundle.Material("WhiteChristmas/Snow");
        _snowNear.SetFloat("_HasLow", 1f);
        _snowLow = Bundle.Material("WhiteChristmas/Snow");
        _snowLow.SetFloat("_Layer", 1f);
        _capture = Bundle.Material("Hidden/WhiteChristmas/Capture");
        _root = new GameObject("WhiteChristmas Snow");
        _ready = false;
        _amount = 0f;
        Shader.SetGlobalFloat("_WC_Amount", 0f);
        Surfaces.Clear();
        _collecting = MelonCoroutines.Start(HeightMap.Collect(Surfaces, OnCollected));
    }

    private static void OnCollected(string summary)
    {
        _collecting = null;
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _far = new HeightMap("far", 3072, MapSize, RenderTextureFormat.RGHalf);
            int draws = _far.Capture(Vector3.zero, Surfaces, _capture!);
            Shader.SetGlobalTexture("_WC_HeightFar", _far.Texture);
            Shader.SetGlobalVector("_WC_FarRect", _far.Rect);
            _near = new HeightMap("near", 2048, NearSize, RenderTextureFormat.RGFloat);
            _cover = new Cover();
            Heat.Collect();
            Core.Log.Msg("snow: " + Heat.Describe());
            _ready = true;
            _tilesAt = Vector3.one * 1e6f;
            Core.Log.Msg($"snow: {summary}; map captured with {draws} draws in {watch.ElapsedMilliseconds} ms");
        }
        catch (Exception e) { Core.Log.Error("snow: the map could not be captured, no snow on the ground: " + e); }
    }

    internal static void Tick()
    {
        if (!_ready) return;
        // The town snows in within a few seconds instead of popping white.
        _amount = Mathf.MoveTowards(_amount, 1f, Time.deltaTime / 6f);
        Shader.SetGlobalFloat("_WC_Amount", Mathf.SmoothStep(0, 1, _amount) * Season.Depth);
        Shader.SetGlobalVector("_WC_Depth", new Vector4(GroundDepth, RoadDepth, RimHeight, 0));
    }

    internal static void LateTick()
    {
        if (!_ready) return;
        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        // The periodic refresh picks up what was built or switched on since.
        if (_near!.NeedsMove(cam, NearSlack) || Time.unscaledTime > _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + 60f;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _nearDraws = _near.Capture(cam, Surfaces, _capture!) + _cover!.Capture(_near, Surfaces, _capture!);
            _nearMs = watch.Elapsed.TotalMilliseconds;
            Shader.SetGlobalTexture("_WC_LowNear", _cover.Low);
            Shader.SetGlobalTexture("_WC_EdgeNear", _cover.Edge);
            Shader.SetGlobalTexture("_WC_HeightNear", _near.Texture);
            Shader.SetGlobalVector("_WC_NearRect", _near.Rect);
        }
        Shader.SetGlobalVector("_WC_Texel", new Vector4(_far!.Texel, _near.Texel, Tracks.Texel, 1f));

        if ((cam - _tilesAt).sqrMagnitude < 2.25f) return;
        _tilesAt = cam;
        Wanted.Clear();
        int half = Mathf.CeilToInt(MapSize * 0.5f / RootTile);
        for (int x = -half; x < half; x++)
            for (int z = -half; z < half; z++)
                Split(x * RootTile, z * RootTile, RootTile, cam);
        foreach (var key in Live.Keys.Where(k => !Wanted.Contains(k)).ToList())
        {
            Live[key].SetActive(false);
            Pool.Push(Live[key]);
            Live.Remove(key);
        }
        foreach (var key in Wanted)
            if (!Live.ContainsKey(key)) Live[key] = Place(key);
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
        go.GetComponent<MeshRenderer>().sharedMaterials = key.Size <= LowTile ? new[] { _snowNear!, _snowLow! } : new[] { _snow! };
        go.transform.position = new Vector3(key.X, 0, key.Z);
        go.transform.localScale = new Vector3(key.Size, 1, key.Size);
        return go;
    }

    internal static string Describe() =>
        $"ready {_ready}, amount {_amount:0.00}, {Surfaces.Count} surfaces, {Live.Count} tiles, near map at {(_near != null ? _near.Rect.ToString() : "-")} in {_nearDraws} draws, {_nearMs:0.0} ms | {Heat.Describe()}";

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
        _far?.Dispose(); _near?.Dispose(); _cover?.Dispose();
        _far = _near = null;
        _cover = null;
        Heat.Clear();
    }
}
