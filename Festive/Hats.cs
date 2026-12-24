using Il2CppScheduleOne.Core.Avatar;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Police;
using MelonLoader;
using AvatarObjectLibrary = Il2CppScheduleOne.Avatar.AvatarObjectLibrary;
using GameAvatar = Il2CppScheduleOne.AvatarFramework.Avatar;

namespace WhiteChristmas.Festive;

/// <summary>
/// Santa hats. The game's own hat is put on the avatar beside its appearance, so nothing about it is saved or sent;
/// every machine dresses what it sees. The hat hangs on the head bone and is culled with the body.
/// </summary>
internal static class Hats
{
    private const string Santa = "santahat";
    private const float PassSeconds = 1f;
    private const int Share = 60, PerFrame = 4;

    private static readonly HashSet<string> HatIds = new()
    {
        "flagbandana", "beanie", "beerhat", "buckethat", "cap", "chefhat", "cowboyhat", "flatcap", "jethelmet", "mushroomhat",
        "panzerhelmet", "policecap", "porkpiehat", "santahat", "saucepan", "tacoticklerscap", "testhat", "trashcrown",
    };

    private sealed class Wearer
    {
        internal GameAvatar Avatar = null!;
        internal AvatarObject? Hat;
        internal Renderer[] Meshes = Array.Empty<Renderer>();
        /// <summary>Hats of the avatar's own that are switched off while ours is on.</summary>
        internal readonly List<AvatarObject> Covered = new();
        internal bool Wants, Replaces;
    }

    private static readonly Dictionary<int, Wearer> All = new();
    private static readonly Queue<int> Due = new();
    private static MelonPreferences_Entry<bool>? _wanted;
    private static float _nextPass;
    private static bool _missingLogged;

    internal static void Begin()
    {
        _wanted ??= MelonPreferences.CreateCategory("WhiteChristmas")
            .CreateEntry("SantaHats", true, "Santa hats", "Santa hats on townspeople and players.");
        _nextPass = 0;
        _missingLogged = false;
    }

    internal static void Tick()
    {
        if (!_wanted!.Value || !Options.Christmas)
        {
            if (All.Count > 0) Undress();
            return;
        }
        if (Due.Count == 0 && Time.unscaledTime >= _nextPass)
        {
            _nextPass = Time.unscaledTime + PassSeconds;
            Find();
        }
        for (int i = 0; i < PerFrame && Due.Count > 0; i++)
            if (All.TryGetValue(Due.Dequeue(), out var w)) Dress(w);
    }

    // NPCs and players that spawn later are picked up by the next pass.
    private static void Find()
    {
        foreach (int id in All.Where(p => p.Value.Avatar == null).Select(p => p.Key).ToList()) All.Remove(id);
        bool holidays = DateTime.Now is { Month: 12, Day: >= 24 and <= 26 };
        var npcs = NPCManager.NPCRegistry;
        for (int i = 0; npcs != null && i < npcs.Count; i++)
        {
            var n = npcs[i];
            if (n == null || n.Avatar == null) continue;
            bool police = holidays && n.TryCast<PoliceOfficer>() != null;
            Note(n.Avatar, police || Hash(n.ID) % 100 < Share, police);
        }
        var players = Player.PlayerList;
        for (int i = 0; players != null && i < players.Count; i++)
        {
            var p = players[i];
            if (p != null && p.Avatar != null) Note(p.Avatar, true, false);
        }
    }

    private static void Note(GameAvatar avatar, bool wants, bool replaces)
    {
        int id = avatar.GetInstanceID();
        if (!All.TryGetValue(id, out var w)) All[id] = w = new Wearer { Avatar = avatar };
        w.Wants = wants;
        w.Replaces = replaces;
        Due.Enqueue(id);
    }

    // The same id gives the same number on every machine and in every session.
    private static uint Hash(string? text)
    {
        uint hash = 2166136261;
        foreach (char c in text ?? "") hash = (hash ^ c) * 16777619;
        return hash;
    }

    private static void Dress(Wearer w)
    {
        if (w.Avatar == null) return;
        var appearance = w.Avatar.Appearance;
        if (appearance == null) return;

        bool own = false;
        var applied = appearance._appliedObjects;
        for (int i = 0; applied != null && i < applied.Count; i++)
        {
            var o = applied[i];
            if (o == null || !HatIds.Contains(o.Id)) continue;
            own = true;
            if (w.Wants && w.Replaces && !w.Covered.Contains(o))
            {
                o.SetEnabled(false);
                w.Covered.Add(o);
            }
        }
        if (!w.Replaces) Uncover(w);

        bool show = w.Wants && (!own || w.Replaces);
        if (!show) { TakeOff(w); return; }
        if (w.Hat == null) PutOn(w);
        if (w.Hat == null) return;
        // The own player's body is on a layer the camera skips; the hat has to be on it too.
        var layer = w.Avatar.gameObject.layer;
        foreach (var r in w.Meshes) if (r != null) r.gameObject.layer = layer;
    }

    private static void PutOn(Wearer w) => w.Hat = Wear(w.Avatar, Santa, out w.Meshes);

    /// <summary>Puts a piece of the game on an avatar beside its appearance, or returns null with a line in the log.</summary>
    internal static AvatarObject? Wear(GameAvatar avatar, string id, out Renderer[] renderers)
    {
        renderers = Array.Empty<Renderer>();
        var appearance = avatar.Appearance;
        if (appearance == null) return null;
        var source = AvatarObjectLibrary.GetAvatarObjectById(id);
        var target = avatar.TryCast<IAvatar>();
        if (source == null || target == null || appearance._avatarObjectsContainer == null)
        {
            if (!_missingLogged)
                Core.Log.Warning($"hats: {id} cannot be put on (found: {source != null}, avatar usable: {target != null})");
            _missingLogged = true;
            return null;
        }
        var hat = Object.Instantiate(source, appearance._avatarObjectsContainer);
        // Listed before Initialize, which moves the meshes from the hat to the head.
        var meshes = hat.GetComponentsInChildren<Renderer>(true);
        renderers = new Renderer[meshes.Length];
        for (int i = 0; i < meshes.Length; i++) renderers[i] = meshes[i];
        hat.Initialize(target);
        var naked = appearance.AppliedNakedAppearance;
        if (naked != null)
        {
            hat.ApplyGender(naked.Gender);
            hat.ApplyWeight(naked.Weight);
        }
        return hat;
    }

    private static void TakeOff(Wearer w)
    {
        if (w.Hat != null) w.Hat.Destroy();
        w.Hat = null;
        w.Meshes = Array.Empty<Renderer>();
    }

    private static void Uncover(Wearer w)
    {
        foreach (var o in w.Covered) if (o != null) o.SetEnabled(true);
        w.Covered.Clear();
    }

    private static void Undress()
    {
        foreach (var w in All.Values) { TakeOff(w); Uncover(w); }
        All.Clear();
        Due.Clear();
    }

    internal static string Describe() =>
        $"santa hats {(_wanted?.Value == true ? "on" : "off")}: {All.Values.Count(w => w.Hat != null)} worn of {All.Count} avatars, "
        + $"{All.Values.Count(w => w.Covered.Count > 0)} replace their own hat";

    internal static void End() => Undress();
}
