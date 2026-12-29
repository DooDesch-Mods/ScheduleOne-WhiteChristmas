using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppScheduleOne.Core.Weather;
using UnityEngine.Rendering;

namespace WhiteChristmas.Snow;

/// <summary>
/// What the height map alone cannot tell, for the square around the camera: the ground under roofs and bridges and how
/// far each spot lies from the open sky, where the snow has an edge, and where something warm melts it.
/// </summary>
internal sealed class Cover
{
    private const int Resolution = 1024, EdgeResolution = 2048;
    /// <summary>Metres under a cover up to which the ground is found; wheels carry snow that far.</summary>
    private const float Reach = 9f;
    private const float GuessRadius = 2.5f;

    internal RenderTexture Low { get; private set; }
    internal RenderTexture Edge { get; }
    /// <summary>The rooms over each spot, for flakes and haze.</summary>
    internal RenderTexture Rooms3D { get; }
    internal readonly RenderTexture Guess, Peel, Walls;
    private readonly RenderTexture _half;
    private RenderTexture _work, _back;
    private readonly Material _under;

    internal Cover()
    {
        _under = Bundle.Material("Hidden/WhiteChristmas/Under");
        Low = HeightMap.Make("low", Resolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBFloat);
        _work = HeightMap.Make("low work", Resolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBFloat);
        _back = HeightMap.Make("low back", Resolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBFloat);
        _half = HeightMap.Make("guess half", Resolution, 0, FilterMode.Point, RenderTextureFormat.RGFloat);
        Guess = HeightMap.Make("guess", Resolution, 0, FilterMode.Point, RenderTextureFormat.RGFloat);
        Peel = HeightMap.Make("peel", Resolution, 32, FilterMode.Point, RenderTextureFormat.RGFloat);
        Walls = HeightMap.Make("walls", Resolution, 0, FilterMode.Point, RenderTextureFormat.RGFloat);
        Edge = HeightMap.Make("edge", EdgeResolution, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf);
        Rooms3D = HeightMap.Make("rooms", Resolution, 0, FilterMode.Point, RenderTextureFormat.ARGBFloat);
    }

    /// <summary>Works on a finished near map in small steps. Low and Edge change in the last one.</summary>
    internal System.Collections.IEnumerator Paint(HeightMap near, Material capture)
    {
        Vector4 rect = near.Rect;
        float texel = rect.z / Resolution;
        // The step: size of a texel in the map and in metres, 1 = through walls, distance to write or 0 to add up.
        void Aim(CommandBuffer cmd, float through = 0, float write = 0)
        {
            HeightMap.SetArea(cmd, rect, Resolution);
            cmd.SetGlobalTexture("_WC_Raw", new RenderTargetIdentifier(near.Texture));
            cmd.SetGlobalTexture("_WC_Sky", new RenderTargetIdentifier(near.Sky));
            cmd.SetGlobalTexture("_WC_Guess", new RenderTargetIdentifier(Guess));
            cmd.SetGlobalTexture("_WC_Peel", new RenderTargetIdentifier(Peel));
            cmd.SetGlobalTexture("_WC_Walls", new RenderTargetIdentifier(Walls));
            cmd.SetGlobalVector("_WC_Step", new Vector4(1f / Resolution, texel, through, write));
        }
        // A texture that is drawn into must not be bound for reading.
        void Into(CommandBuffer cmd, RenderTexture target, string slot)
        {
            Aim(cmd);
            cmd.SetGlobalTexture(slot, new RenderTargetIdentifier(BuiltinRenderTextureType.None));
            cmd.SetRenderTarget(new RenderTargetIdentifier(target));
        }

        HeightMap.Run("cover ground", cmd =>
        {
            HeightMap.SetArea(cmd, rect, Resolution);
            int r = Mathf.RoundToInt(GuessRadius / texel);
            HeightMap.Filter(cmd, capture, near.Texture, _half, 2, new Vector4(r, 1, 0, 0));
            HeightMap.Filter(cmd, capture, _half, Guess, 2, new Vector4(r, 0, 1, 0));
            Into(cmd, Peel, "_WC_Peel");
            cmd.ClearRenderTarget(true, true, new Color(-1000f, 0, 0, 0));
            HeightMap.DrawTerrain(cmd, _under, 1);
        });
        yield return null;
        var pieces = HeightMap.DrawSurfaces(near.Inside, _under, 0, s => s.Ground, cmd => Into(cmd, Peel, "_WC_Peel"));
        while (pieces.MoveNext()) yield return null;

        HeightMap.Run("cover walls", cmd =>
        {
            Into(cmd, Walls, "_WC_Walls");
            cmd.ClearRenderTarget(false, true, new Color(1000f, 1000f, 0, 0));
        });
        pieces = HeightMap.DrawSurfaces(near.Inside, _under, 2, s => s.Stops, cmd => Into(cmd, Walls, "_WC_Walls"));
        while (pieces.MoveNext()) yield return null;

        int steps = Mathf.CeilToInt(Reach / texel);
        for (int done = 0; done < steps; done += StepsAtOnce)
        {
            int from = done;
            HeightMap.Run("cover spread", cmd =>
            {
                Aim(cmd);
                if (from == 0) Pass(cmd, null, _work, 3);
                for (int i = from; i < Mathf.Min(steps, from + StepsAtOnce); i++) Swap(cmd);
            });
            yield return null;
        }
        var rooms = Rooms();
        var built = BuiltRooms();
        HeightMap.Run("cover end", cmd =>
        {
            // Into the wall itself, so that the snow touches it, then flat ground behind it without snow.
            Aim(cmd, 1);
            Swap(cmd);
            Aim(cmd, 1, 10);
            for (int i = 0; i < 3; i++) Swap(cmd);
            Clear(cmd, rect, rooms, built);
            Mark(cmd, rect, rooms, built);
            Heat.Publish(cmd, rect);
            Pass(cmd, _work, Edge, 5);
            Pass(cmd, _work, _back, 6);
        });
        (_work, _back) = (_back, _work);
        (Low, _work) = (_work, Low);
    }

    // What the last search found, switched off ones included: the game switches buildings off that are far away.
    private static readonly List<BasicEnclosure> GameRooms = new();
    private static readonly List<(Component Part, object Volume)> BuiltParts = new();

    /// <summary>
    /// Searches the scene for rooms and says how many there are. A search like this can take over a tenth of a second on a
    /// big save, so it runs only when the map is new or was changed, never on a timer or for every near map.
    /// </summary>
    internal static int Search()
    {
        GameRooms.Clear();
        foreach (var room in Object.FindObjectsOfType<BasicEnclosure>(true))
            if (room != null && !room.IsBlendZone) GameRooms.Add(room);
        SearchBuilt();
        return GameRooms.Count + BuiltParts.Count;
    }

    internal static void Forget()
    {
        GameRooms.Clear();
        BuiltParts.Clear();
    }

    /// <summary>The rooms of the game itself, the boxes in which it muffles the rain. Openings are left out.</summary>
    internal static List<BasicEnclosure> Rooms() => GameRooms.FindAll(room => room != null && room.gameObject.activeInHierarchy);

    private static Type? _volumeType;
    private static bool _volumeLooked;

    // The rooms Based builds, which it marks with the game's interior boxes. The game's own boxes of that kind are left out.
    private static void SearchBuilt()
    {
        BuiltParts.Clear();
        try
        {
            if (!_volumeLooked)
            {
                _volumeLooked = true;
                _volumeType = AccessTools.TypeByName("Il2CppScheduleOne.Reflections.InteriorVolume");
                if (_volumeType == null) Core.Log.Msg("snow: this game version has no interior boxes; rooms Based builds are not told apart");
            }
            if (_volumeType == null) return;
            foreach (var found in Object.FindObjectsOfType(Il2CppType.From(_volumeType), true))
            {
                var part = found.TryCast<Component>();
                if (part == null || !part.name.StartsWith("Based_RoomLight ")) continue;
                BuiltParts.Add((part, Activator.CreateInstance(_volumeType, part.Pointer)!));
            }
        }
        catch (Exception e)
        {
            Core.Log.Warning($"snow: the rooms Based builds could not be read, snow may blow into them: {e.Message}");
            _volumeType = null;
        }
    }

    private static List<Bounds> BuiltRooms()
    {
        var boxes = new List<Bounds>();
        if (_volumeType == null) return boxes;
        var size = AccessTools.DeclaredProperty(_volumeType, "_size");
        foreach (var (part, volume) in BuiltParts)
            if (part != null && part.gameObject.activeInHierarchy) boxes.Add(new Bounds(part.transform.position, (Vector3)size.GetValue(volume)!));
        return boxes;
    }

    // No snow gets onto a floor inside a room, whatever its walls and windows are built of. The floor the map found can lie
    // below the box of the room, where a house stands on a raised floor.
    private void Clear(CommandBuffer cmd, Vector4 rect, List<BasicEnclosure> rooms, List<Bounds> built)
    {
        if (rooms.Count == 0 && built.Count == 0) return;
        HeightMap.SetArea(cmd, rect, Resolution);
        cmd.CopyTexture(new RenderTargetIdentifier(_work), new RenderTargetIdentifier(_back));
        cmd.SetRenderTarget(new RenderTargetIdentifier(_back));
        cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(_work));
        foreach (var room in rooms)
        {
            var t = room.transform;
            float middle = t.TransformPoint(room.Center).y, half = Mathf.Abs(room.Size.y * t.lossyScale.y) / 2f;
            cmd.SetGlobalVector("_WC_Room", new Vector4(middle - half - 1.5f, middle + half, 0, 0));
            cmd.DrawMesh(Floor, t.localToWorldMatrix * Matrix4x4.TRS(room.Center, Quaternion.identity, room.Size), _under, 0, 7);
        }
        foreach (var box in built)
        {
            cmd.SetGlobalVector("_WC_Room", new Vector4(box.min.y - 1.5f, box.max.y, 0, 0));
            cmd.DrawMesh(Floor, Matrix4x4.TRS(box.center, Quaternion.identity, box.size), _under, 0, 7);
        }
        (_work, _back) = (_back, _work);
    }

    /// <summary>How far in m the air of a room reaches past its box, which closes the doorway to the room next to it: the box
    /// of the game and the one Based builds both end at their walls.</summary>
    private const float AirReach = 0.45f;
    internal static float Seal = AirReach;

    // The same boxes with their height, so that nothing falls inside one, also where the map has no roof over it.
    private void Mark(CommandBuffer cmd, Vector4 rect, List<BasicEnclosure> rooms, List<Bounds> built)
    {
        HeightMap.SetArea(cmd, rect, Resolution);
        cmd.SetRenderTarget(new RenderTargetIdentifier(Rooms3D));
        cmd.ClearRenderTarget(false, true, new Color(-10000f, -10000f, -10000f, -10000f));
        foreach (var room in rooms)
        {
            var t = room.transform;
            float middle = t.TransformPoint(room.Center).y, half = Mathf.Abs(room.Size.y * t.lossyScale.y) / 2f;
            cmd.SetGlobalVector("_WC_Room", new Vector4(middle - half - 0.5f, middle + half, 0, 0));
            var scale = t.lossyScale;
            var size = room.Size + new Vector3(Seal * 2f / Mathf.Max(Mathf.Abs(scale.x), 0.01f), 0f, Seal * 2f / Mathf.Max(Mathf.Abs(scale.z), 0.01f));
            cmd.DrawMesh(Floor, t.localToWorldMatrix * Matrix4x4.TRS(room.Center, Quaternion.identity, size), _under, 0, 8);
        }
        foreach (var box in built)
        {
            cmd.SetGlobalVector("_WC_Room", new Vector4(box.min.y - 0.5f, box.max.y, 0, 0));
            cmd.DrawMesh(Floor, Matrix4x4.TRS(box.center, Quaternion.identity, box.size + new Vector3(Seal * 2f, 0f, Seal * 2f)), _under, 0, 8);
        }
    }

    private static Mesh? _floor;
    private static Mesh Floor
    {
        get
        {
            if (_floor != null) return _floor;
            _floor = new Mesh
            {
                vertices = new Vector3[] { new(-0.5f, 0, -0.5f), new(0.5f, 0, -0.5f), new(0.5f, 0, 0.5f), new(-0.5f, 0, 0.5f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            _floor.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _floor;
        }
    }

    private const int StepsAtOnce = 8;

    private void Swap(CommandBuffer cmd)
    {
        Pass(cmd, _work, _back, 4);
        (_work, _back) = (_back, _work);
    }

    private void Pass(CommandBuffer cmd, RenderTexture? from, RenderTexture to, int pass)
    {
        cmd.SetRenderTarget(new RenderTargetIdentifier(to));
        if (from != null) cmd.SetGlobalTexture("_MainTex", new RenderTargetIdentifier(from));
        cmd.DrawMesh(Shapes.FullScreen, Matrix4x4.identity, _under, 0, pass);
    }

    internal void Dispose() => HeightMap.Drop(Low, _work, _back, _half, Guess, Peel, Walls, Edge, Rooms3D);
}
