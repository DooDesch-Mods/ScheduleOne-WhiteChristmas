global using UnityEngine;
global using Il2CppScheduleOne.DevUtilities;
global using Il2CppScheduleOne.PlayerScripts;
global using Object = UnityEngine.Object;
global using Random = UnityEngine.Random;

using MelonLoader;
#if SNITCH
using Snitch.Api;
#endif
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
        internal Func<bool>? Wanted;
        internal bool Broken, Off, AllYear;
#if DEBUG
        internal double Total, Longest;
#endif

        internal void Run(Action? action, string phase)
        {
            if (action == null || Off || (Broken && phase != "end")) return;
#if DEBUG
            long from = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
#if SNITCH
            using var section = Profiler.Sample("wc-" + Name + "." + phase);
#endif
            try { action(); }
            catch (Exception e)
            {
                Broken = true;
                Log.Error($"{Name} failed in {phase} and is off until the next load: {e}");
            }
#if DEBUG
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            Total += ms;
            Longest = Math.Max(Longest, ms);
#endif
        }
    }

    private enum Run { Nothing, Fireworks, Winter }

    private Run _running;
    private bool _inMap, _itemsKnown;
    private int _options;
#if DEBUG
    private static int _costFrom;

    /// <summary>Time each part took since the last call, per frame and in its longest call.</summary>
    internal static string Cost()
    {
        int frames = Mathf.Max(1, Time.frameCount - _costFrom);
        _costFrom = Time.frameCount;
        string text = $"{frames} frames, {Parts.Sum(p => p.Total) / frames:0.000} ms per frame in all\n" + string.Join("\n", Parts.OrderByDescending(p => p.Total)
            .Select(p => $"{p.Name}: {p.Total / frames:0.000} ms, longest {p.Longest:0.00} ms"));
        foreach (var p in Parts) p.Total = p.Longest = 0;
        return text + "\nlongest of snow: " + SnowField.Slow();
    }
#endif

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;
        Season.Init();
        Options.Init();
        Hands.Init();
#if DEBUG
        Debugging.DevConsole.Init();
#endif
        Register("net", Net.Bus.Begin, Net.Bus.Tick, null, Net.Bus.End, allYear: true);
        Register("gifts", Gifts.GiftService.Begin, Gifts.GiftService.Tick, null, Gifts.GiftService.End, () => Options.Gifts);
        Register("snow", SnowField.Begin, SnowField.Tick, SnowField.LateTick, SnowField.End);
        Register("days", WinterDays.Begin, null, null, WinterDays.End, () => Options.Days);
        Register("fog", Mist.Begin, null, Mist.LateTick, Mist.End);
        Register("glare", null, Glare.Tick, null, Glare.End);
        Register("ice", Ice.Begin, null, null, Ice.End, () => Options.Ice);
        Register("firs", Firs.Begin, Firs.Tick, null, Firs.End);
        Register("tracks", Tracks.Begin, null, Tracks.LateTick, Tracks.End);
        Register("steps", Festive.Steps.Begin, null, null, Festive.Steps.End);
        Register("effects", null, Effects.Tick, null, () => { Effects.End(); Sounds.End(); }, allYear: true);
        Register("tree", Tree.BigTree.Begin, Tree.BigTree.Tick, null, Tree.BigTree.End, () => Options.Tree);
        Register("snowballs", Balls.Begin, Balls.Tick, null, Balls.End);
        Register("rolling", Rolling.Rolls.Begin, Rolling.Rolls.Tick, Rolling.Rolls.LateTick, Rolling.Rolls.End, () => Options.Rolling);
        Register("splats", null, Splats.Tick, null, Splats.End);
        Register("crumbs", null, Crumbs.Tick, null, Crumbs.End);
        Register("reactions", Reactions.Begin, Reactions.Tick, null, Reactions.End);
        Register("feedback", Feedback.Begin, Feedback.Tick, null, Feedback.End, allYear: true);
        Register("hands", Hands.Begin, Hands.Tick, null, Hands.End);
        Register("yellow snow", YellowSnow.Begin, YellowSnow.Tick, null, YellowSnow.End, () => Options.Yellow);
        Register("sniff", Sniff.Begin, Sniff.Tick, Sniff.LateTick, Sniff.End);
        Register("lights", Festive.Lights.Begin, Festive.Lights.Tick, null, Festive.Lights.End);
        Register("hats", Festive.Hats.Begin, Festive.Hats.Tick, null, Festive.Hats.End);
        Register("shades", null, Fireworks.Shades.Tick, null, Fireworks.Shades.End, allYear: true);
        Register("breath", Festive.Breath.Begin, Festive.Breath.Tick, null, Festive.Breath.End);
        Register("bells", Festive.Bells.Begin, Festive.Bells.Tick, null, Festive.Bells.End);
        // Without a switch here: a machine that does not show Santa still hears the host.
        Register("santa", Santa.SantaNight.Begin, Santa.SantaNight.Tick, null, Santa.SantaNight.End);
        Register("bell", Santa.HandBell.Begin, null, null, null);
        Register("sparks", null, Fireworks.Sparks.Tick, null, Fireworks.Sparks.End, allYear: true);
        Register("fireworks", Fireworks.Lighting.Begin, Fireworks.Lighting.Tick, Fireworks.Lighting.LateTick, Fireworks.Lighting.End, allYear: true);
        Register("firework shop", Fireworks.Shelf.Begin, Fireworks.Shelf.Tick, null, Fireworks.Shelf.End, () => Options.Shop, allYear: true);
        Register("new year", Fireworks.NewYear.Begin, Fireworks.NewYear.Tick, null, Fireworks.NewYear.End);
        Register("quests", Quests.Questline.Begin, Quests.Questline.Tick, null, Quests.Questline.End);
        Register("snowfall", Snowfall.Begin, Snowfall.Tick, null, Snowfall.End);
        Register("shafts", Snow.Shafts.Begin, Snow.Shafts.Tick, null, Snow.Shafts.Begin);
        Register("steam", Snow.Steam.Begin, Snow.Steam.Tick, null, Snow.Steam.End);
        Log.Msg("White Christmas loaded, " + Season.Describe() + ", " + Options.Describe());
    }

    internal static void Register(string name, Action? begin, Action? tick, Action? lateTick, Action? end, Func<bool>? wanted = null, bool allYear = false) =>
        Parts.Add(new Part { Name = name, Begin = begin, Tick = tick, LateTick = lateTick, End = end, Wanted = wanted, AllYear = allYear });

    public override void OnSceneWasInitialized(int buildIndex, string sceneName) => _inMap = sceneName == "Main";

    public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
    {
        if (sceneName != "Main") return;
        _inMap = _itemsKnown = false;
        Stop("the map was unloaded");
        Gifts.Letters.End();
    }

    // Snowballs, fireworks and letters lie in saves, so their items are known in summer too, before the save fills the inventories.
    private void Items()
    {
        if (_itemsKnown) return;
        _itemsKnown = true;
        try { SnowItems.Register(); }
        catch (Exception e) { Log.Error("the snowball items are missing: " + e); }
        try { Fireworks.Wares.Register(); }
        catch (Exception e) { Log.Error("the fireworks are missing: " + e); }
        try { Gifts.Letters.Register(); }
        catch (Exception e) { Log.Error("the letters are missing: " + e); }
    }

    public override void OnUpdate()
    {
        if (_inMap)
        {
            Items();
            try { Gifts.Letters.Tick(); }
            catch (Exception e) { Log.Error("letters: " + e); Gifts.Letters.End(); }
        }
        bool ready = _inMap && Player.Local != null && PlayerSingleton<PlayerCamera>.InstanceExists;
        var want = !ready ? Run.Nothing : Season.Active ? Run.Winter : Options.ShopAllYear ? Run.Fireworks : Run.Nothing;
        // The parts lean on each other, so a switch that is turned during the game starts all of them again.
        if (_options != Options.State) Stop("the settings changed");
        if (want != _running) Stop(ready ? "the season or a setting changed" : "the map is gone");
        if (want != _running) StartParts(want);
        if (_running != Run.Nothing) foreach (var p in Parts) p.Run(p.Tick, "tick");
    }

    public override void OnLateUpdate()
    {
        if (_running != Run.Nothing) foreach (var p in Parts) p.Run(p.LateTick, "late tick");
    }

    private void StartParts(Run what)
    {
        _running = what;
        _options = Options.State;
        foreach (var p in Parts) { p.Broken = false; p.Off = what == Run.Fireworks && !p.AllYear || p.Wanted?.Invoke() == false; p.Run(p.Begin, "start"); }
        Log.Msg((what == Run.Winter ? "Winter begins: " : "No winter, but fireworks: ") + string.Join(", ", Parts.Where(p => !p.Broken && !p.Off).Select(p => p.Name)) + "; " + Options.Describe());
    }

    private void Stop(string why)
    {
        if (_running == Run.Nothing) return;
        bool winter = _running == Run.Winter;
        _running = Run.Nothing;
        for (int i = Parts.Count - 1; i >= 0; i--) Parts[i].Run(Parts[i].End, "end");
        Log.Msg((winter ? "Winter ends: " : "The fireworks end: ") + why);
    }
}
