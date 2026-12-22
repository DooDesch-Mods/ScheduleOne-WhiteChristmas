global using UnityEngine;
global using Il2CppScheduleOne.DevUtilities;
global using Il2CppScheduleOne.PlayerScripts;
global using Object = UnityEngine.Object;
global using Random = UnityEngine.Random;

using MelonLoader;
using WhiteChristmas.Snow;

[assembly: MelonInfo(typeof(WhiteChristmas.Core), "White Christmas", DooDesch.ModVersion.Current, "DooDesch", "https://github.com/DooDesch-Mods/ScheduleOne-WhiteChristmas")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace WhiteChristmas;

public sealed class Core : MelonMod
{
    internal static MelonLogger.Instance Log { get; private set; } = null!;

    /// <summary>Parts of the mod that live while the map is loaded. A part that throws is switched off alone.</summary>
    private static readonly List<Part> Parts = new();

    private sealed class Part
    {
        internal string Name = "";
        internal Action? Begin, Tick, LateTick, End;
        internal bool Broken;

        internal void Run(Action? action, string phase)
        {
            if (action == null || (Broken && phase != "end")) return;
            try { action(); }
            catch (Exception e)
            {
                Broken = true;
                Log.Error($"{Name} failed in {phase} and is off until the next load: {e}");
            }
        }
    }

    private bool _inMap, _running;

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;
        Season.Init();
#if DEBUG
        Debugging.DevConsole.Init();
#endif
        Register("net", Net.Bus.Begin, Net.Bus.Tick, null, Net.Bus.End);
        Register("snow", SnowField.Begin, SnowField.Tick, SnowField.LateTick, SnowField.End);
        Register("tracks", Tracks.Begin, null, Tracks.LateTick, Tracks.End);
        Register("snowfall", Snowfall.Begin, Snowfall.Tick, null, Snowfall.End);
        Log.Msg("White Christmas loaded, " + Season.Describe());
    }

    internal static void Register(string name, Action? begin, Action? tick, Action? lateTick, Action? end) =>
        Parts.Add(new Part { Name = name, Begin = begin, Tick = tick, LateTick = lateTick, End = end });

    public override void OnSceneWasInitialized(int buildIndex, string sceneName) => _inMap = sceneName == "Main";

    public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
    {
        if (sceneName != "Main") return;
        _inMap = false;
        Stop("the map was unloaded");
    }

    public override void OnUpdate()
    {
        bool want = _inMap && Season.Active && Player.Local != null && PlayerSingleton<PlayerCamera>.InstanceExists;
        if (want && !_running) StartParts();
        else if (!want && _running) Stop(_inMap ? "winter was switched off" : "the map is gone");
        if (_running) foreach (var p in Parts) p.Run(p.Tick, "tick");
    }

    public override void OnLateUpdate()
    {
        if (_running) foreach (var p in Parts) p.Run(p.LateTick, "late tick");
    }

    private void StartParts()
    {
        _running = true;
        foreach (var p in Parts) { p.Broken = false; p.Run(p.Begin, "start"); }
        Log.Msg("Winter begins: " + string.Join(", ", Parts.Where(p => !p.Broken).Select(p => p.Name)));
    }

    private void Stop(string why)
    {
        if (!_running) return;
        _running = false;
        for (int i = Parts.Count - 1; i >= 0; i--) Parts[i].Run(Parts[i].End, "end");
        Log.Msg("Winter ends: " + why);
    }
}
