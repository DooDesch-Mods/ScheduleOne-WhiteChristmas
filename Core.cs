global using UnityEngine;
global using Il2CppScheduleOne.DevUtilities;
global using Il2CppScheduleOne.PlayerScripts;
global using Object = UnityEngine.Object;
global using Random = UnityEngine.Random;

using MelonLoader;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;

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
        Hands.Init();
#if DEBUG
        Debugging.DevConsole.Init();
#endif
        Register("net", Net.Bus.Begin, Net.Bus.Tick, null, Net.Bus.End);
        Register("gifts", Gifts.GiftService.Begin, Gifts.GiftService.Tick, null, Gifts.GiftService.End);
        Register("snow", SnowField.Begin, SnowField.Tick, SnowField.LateTick, SnowField.End);
        Register("ice", Ice.Begin, null, null, Ice.End);
        Register("firs", Firs.Begin, Firs.Tick, null, Firs.End);
        Register("tracks", Tracks.Begin, null, Tracks.LateTick, Tracks.End);
        Register("effects", null, Effects.Tick, null, () => { Effects.End(); Sounds.End(); });
        Register("snowballs", Balls.Begin, Balls.Tick, null, Balls.End);
        Register("splats", null, Splats.Tick, null, Splats.End);
        Register("reactions", Reactions.Begin, Reactions.Tick, null, Reactions.End);
        Register("feedback", Feedback.Begin, Feedback.Tick, null, Feedback.End);
        Register("hands", Hands.Begin, Hands.Tick, null, Hands.End);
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
