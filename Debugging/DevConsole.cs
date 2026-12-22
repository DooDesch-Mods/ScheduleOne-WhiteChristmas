#if DEBUG
using HarmonyLib;
using WhiteChristmas.Snow;
using GameConsole = Il2CppScheduleOne.Console;

namespace WhiteChristmas.Debugging;

/// <summary>Dev console command <c>wc</c>. Answers go to the MelonLoader log. Compiled out of Release.</summary>
internal static class DevConsole
{
    private static readonly SortedDictionary<string, (string Help, Action<string[]> Run)> Commands = new();
    private static int _frame = -1;
    private static string _line = "";

    internal static void Add(string name, string help, Action<string[]> run) => Commands[name] = (help, run);

    internal static void Init()
    {
        Add("help", "lists the commands", _ => Help());
        Add("winter", "on | off | auto", a => { Season.Forced = Arg(a, 0) switch { "on" => true, "off" => false, _ => null }; Say(Season.Describe()); });
        Add("snow", "state of the snow", _ => Say(SnowField.Describe() + " | " + Tracks.Describe() + $" | snowfall {Snowfall.Strength:0.00}"));
        Add("throw", "[power 0..1] [size 1..1.8] throws a snowball where you look", a => Snowballs.Hands.ThrowNow(Number(a, 0, 0.6f), Number(a, 1, 1f)));
        Add("atme", "the nearest NPC throws at you", _ => Nearest(n => Snowballs.Reactions.ThrowAt(n, Player.Local)));
        Add("hit", "[times] hits the nearest NPC with your snowballs", a => Nearest(n =>
        {
            for (int i = 0; i < (int)Number(a, 0, 1); i++)
                Net.Bus.ToHost("ball.hit", new Snowballs.Balls.NpcHit { Npc = n.ObjectId, Dx = 0, Dz = 1, Size = 1f });
        }));
        Add("grudges", "who is angry about snowballs", _ => Say(Snowballs.Reactions.Describe()));
        Add("dent", "a round dent at the player", _ => Tracks.Dent(Player.Local.transform.position, 0.6f, 1f, 1f));
    }

    internal static string Arg(string[] a, int i) => i < a.Length ? a[i].ToLowerInvariant() : "";
    internal static float Number(string[] a, int i, float otherwise) =>
        i < a.Length && float.TryParse(a[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : otherwise;
    internal static void Say(string text) => Core.Log.Msg("[wc] " + text);

    private static void Nearest(Action<Il2CppScheduleOne.NPCs.NPC> then)
    {
        Il2CppScheduleOne.NPCs.NPC? best = null;
        float near = float.MaxValue;
        var all = Il2CppScheduleOne.NPCs.NPCManager.NPCRegistry;
        for (int i = 0; i < all.Count; i++)
        {
            var n = all[i];
            if (n == null || !n.gameObject.activeInHierarchy || !n.IsConscious || n.isInBuilding) continue;
            float d = (n.transform.position - Player.Local.transform.position).sqrMagnitude;
            if (d < near) { near = d; best = n; }
        }
        if (best == null) { Say("no NPC around"); return; }
        Say($"{best.FullName}, {Mathf.Sqrt(near):0.0} m away at {best.transform.position}");
        then(best);
    }

    private static void Help()
    {
        foreach (var (name, c) in Commands) Say($"wc {name} - {c.Help}");
    }

    private static bool Dispatch(string[] parts)
    {
        if (parts.Length == 0) return false;
        string head = parts[0].ToLowerInvariant();
        if (head != "wc" && head != "wchelp") return false;
        // Both overloads of SubmitCommand can fire for one submission.
        string line = string.Join(" ", parts);
        if (Time.frameCount == _frame && line == _line) return true;
        _frame = Time.frameCount; _line = line;
        string name = head == "wchelp" || parts.Length < 2 ? "help" : parts[1].ToLowerInvariant();
        if (!Commands.TryGetValue(name, out var command)) { Say("unknown command " + name); Help(); return true; }
        try { command.Run(parts.Skip(2).ToArray()); }
        catch (Exception e) { Core.Log.Error($"[wc] {name} failed: {e}"); }
        return true;
    }

    [HarmonyPatch(typeof(GameConsole), nameof(GameConsole.SubmitCommand), typeof(string))]
    private static class TextPatch
    {
        private static bool Prefix(string __0) =>
            string.IsNullOrWhiteSpace(__0) || !Dispatch(__0.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
    }

    [HarmonyPatch(typeof(GameConsole), nameof(GameConsole.SubmitCommand), typeof(Il2CppSystem.Collections.Generic.List<string>))]
    private static class ListPatch
    {
        private static bool Prefix(Il2CppSystem.Collections.Generic.List<string> __0)
        {
            if (__0 == null || __0.Count == 0) return true;
            var parts = new string[__0.Count];
            for (int i = 0; i < parts.Length; i++) parts[i] = __0[i];
            return !Dispatch(parts);
        }
    }
}
#endif
