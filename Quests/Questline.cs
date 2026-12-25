using DooDesch.Localization;
using Il2CppScheduleOne.Map;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.Police;
using Il2CppScheduleOne.UI.Phone;
using Il2CppScheduleOne.UI.Phone.ContactsApp;
using S1API.Leveling;
using S1API.Money;
using S1API.Quests;
using S1API.Quests.Constants;
using WhiteChristmas.Gifts;
using WhiteChristmas.Net;
using WhiteChristmas.Snowballs;
using VanillaEntryState = Il2CppScheduleOne.Quests.EQuestState;
using VanillaQuest = Il2CppScheduleOne.Quests.Quest;
using DooDesch.Compat;

namespace WhiteChristmas.Quests;

/// <summary>
/// The three winter quests, shared by the team. The host owns the progress: every machine reports what its player did,
/// the host counts it, pays once and sends the progress back, and every machine writes its journal pages from that.
/// </summary>
internal static class Questline
{
    private const string Event = "quest.event", State = "quest.state", Reward = "quest.reward";
    private const int HitsNeeded = 10, FacesNeeded = 3;
    private const float TreeRange = 7f;
    internal static readonly Vector3 Square = new(44f, 1f, 31f);

    internal static readonly string TreeTitle = L10n.T("Oh Tannenbaum"), FightTitle = L10n.T("Snowball Fight"),
        YellowTitle = L10n.T("Don't Eat the Yellow Snow");

    private sealed class Payment
    {
        public string Quest = "";
        public int Cash;
    }

    private static Progress? _view;
    private static bool _ready;
    private static float _readyAt, _next, _escapedAt;
    private static bool _chased, _caught;

    internal static void Begin()
    {
        _view = null;
        _ready = false;
        _readyAt = 0;
        _chased = _caught = false;
        _escapedAt = 0;
        Bus.HandleOnHost<string>(Event, Count);
        Bus.HandleEverywhere<Progress>(State, p => _view = p);
        Bus.HandleEverywhere<Payment>(Reward, Pay);
        Bus.PeerJoined += SendTo;
        GiftService.Opened += OnOpened;
        GiftService.Added += OnAdded;
        Feedback.Landed += OnLanded;
        YellowSnow.Scooped += OnScooped;
        Sniff.Sniffed += OnSniffed;
        Sniff.Survived += OnSurvived;
    }

    internal static void End()
    {
        Bus.PeerJoined -= SendTo;
        GiftService.Opened -= OnOpened;
        GiftService.Added -= OnAdded;
        Feedback.Landed -= OnLanded;
        YellowSnow.Scooped -= OnScooped;
        Sniff.Sniffed -= OnSniffed;
        Sniff.Survived -= OnSurvived;
        _ready = false;
        _view = null;
        // Winter switched off takes the pages out of the journal; the progress stays and writes them again. When the map
        // is left, the game drops them itself.
        if (Season.Active) return;
        foreach (string title in new[] { TreeTitle, FightTitle, YellowTitle }) QuestManager.GetQuestByName(title)?.Cancel();
    }

    internal static void Tick()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.5f;
        if (!_ready && !Ready()) return;
        WatchPlayer();
        GiveTitleSources();
        if (_view == null) return;
        if (Page(TreeTitle)) Sync(TreeTitle, typeof(TannenbaumQuest), TreeSteps(_view), TreeDone(_view), _ => Square);
        if (Page(FightTitle))
        {
            Vector3 officer = Officer(Player.Local.PlayerBasePosition);
            Sync(FightTitle, typeof(SnowballFightQuest), FightSteps(_view), FightDone(_view), i => i == 2 ? officer : Square);
        }
        if (!Page(YellowTitle)) return;
        Vector3 patch = YellowSnow.Nearest(Player.Local.PlayerBasePosition, out var at) ? at : Square;
        Sync(YellowTitle, typeof(YellowSnowQuest), YellowSteps(_view), YellowDone(_view), _ => patch);
    }

    /// <summary>False for a quest that is switched off or needs a part that is.</summary>
    internal static bool Wanted(string title) =>
        Options.Quests && (title != TreeTitle || Options.Gifts) && (title != YellowTitle || Options.Yellow);

    // Takes the page of a quest that is switched off out of the journal. The progress stays and writes it again.
    private static bool Page(string title)
    {
        if (Wanted(title)) return true;
        if (QuestManager.GetQuestByName(title) is { } quest && FindVanilla(title)?.State == VanillaEntryState.Active)
        {
            quest.Cancel();
            Core.Log.Msg($"quests: '{title}' is cancelled, it is switched off");
        }
        return false;
    }

    // The journal and the save have to be there before a page is looked for, or a second one would be made.
    private static bool Ready()
    {
        if (!Singleton<LoadManager>.InstanceExists || !Singleton<LoadManager>.Instance.IsGameLoaded || Singleton<LoadManager>.Instance.IsLoading
            || !PlayerSingleton<JournalApp>.InstanceExists || !PlayerSingleton<ContactsApp>.InstanceExists)
        {
            _readyAt = 0;
            return false;
        }
        if (_readyAt == 0) _readyAt = Time.unscaledTime + 4f;
        if (Time.unscaledTime < _readyAt) return false;
        _ready = true;
        if (Bus.IsHost) Publish();
        return true;
    }

    private static void WatchPlayer()
    {
        var p = Player.Local;
        if (_view != null && !_view.Visited)
        {
            Vector3 off = p.PlayerBasePosition - Square;
            if (off.x * off.x + off.z * off.z < TreeRange * TreeRange) Report("visit");
        }

        // A chase is over when the police give up while the player is neither down nor under arrest.
        // The type of the level sits in another place since 0.4.8; its numbers are the same, 2 is an arrest.
        bool hunted = GameCompat.Get<int>(p.CrimeData, "CurrentPursuitLevel") >= 2;
        if (hunted && !_chased) { _chased = true; _caught = false; _escapedAt = 0; }
        if (!_chased) return;
        if (p.IsArrested || !p.Health.IsAlive) _caught = true;
        if (hunted) { _escapedAt = 0; return; }
        if (_escapedAt == 0) _escapedAt = Time.unscaledTime + 3f;
        if (Time.unscaledTime < _escapedAt) return;
        _chased = false;
        if (_caught) Core.Log.Msg("quests: the chase ended with the player caught");
        else Report("escaped");
    }

    /// <summary>Host: an officer who ran after a player because of snowballs has lost them.</summary>
    internal static void ShookOff(int peer) => Count(peer, "escaped");

    // The officer to throw at, or the one to run from; the station when nobody is on the street.
    private static Vector3 Officer(Vector3 near)
    {
        if (Reactions.Police().Chaser is { } chaser) return chaser.transform.position;
        Vector3 best = Square;
        float least = float.MaxValue;
        var all = PoliceOfficer.Officers;
        for (int i = 0; i < all.Count; i++)
        {
            var o = all[i];
            if (o == null || !o.gameObject.activeInHierarchy || !o.IsConscious || o.isInBuilding || o.IsInVehicle) continue;
            float d = (o.transform.position - near).sqrMagnitude;
            if (d < least) { least = d; best = o.transform.position; }
        }
        if (least < float.MaxValue) return best;
        var station = PoliceStation.GetClosestPoliceStation(near);
        return station != null ? station.transform.position : Square;
    }

    // What there is to do about the police right now.
    private static string PoliceStep(Progress p)
    {
        if (p.Escaped || _chased) return L10n.T("Get away from the police");
        var (hits, chaser) = Reactions.Police();
        if (chaser == null) return L10n.T("Hit an officer until you are chased ({0}/{1})", hits, Reactions.HitsForAChase);
        int lead = (int)(chaser.transform.position - Player.Local.PlayerBasePosition).magnitude;
        return L10n.T("Run from the officer ({0}/{1} m)", Mathf.Min(lead, Reactions.EscapeMetres), Reactions.EscapeMetres);
    }

    private static void Report(string what)
    {
        if (Options.Quests) Bus.ToHost(Event, what);
    }

    private static void OnOpened(Gift gift, bool mine) { if (mine) Report("opened"); }
    private static void OnAdded(Gift gift, bool mine) { if (mine) Report("put"); }
    private static void OnLanded(bool head) => Report(head ? "face" : "hit");
    private static void OnScooped() => Report("found");
    private static void OnSniffed(bool yellow) { if (yellow) Report("sniffed"); }
    private static void OnSurvived() => Report("survived");

    // Host only.
    private static void Count(int peer, string what)
    {
        if (!_ready) { Core.Log.Msg($"quests: {what} of player {peer} came before the save was ready"); return; }
        var s = WhiteChristmasQuestSave.Data;
        switch (what)
        {
            case "visit": s.Visited = true; break;
            case "opened": s.Opened = true; break;
            case "put": s.Put = true; break;
            case "hit": s.Hits = Mathf.Min(HitsNeeded, s.Hits + 1); break;
            case "face": s.Hits = Mathf.Min(HitsNeeded, s.Hits + 1); s.Faces = Mathf.Min(FacesNeeded, s.Faces + 1); break;
            case "escaped": s.Escaped = true; break;
            case "found": s.Found = true; break;
            case "sniffed": s.Found = s.Sniffed = true; break;
            case "survived":
                if (!s.Sniffed) { Core.Log.Warning("quests: a trip was survived that nobody reported starting"); return; }
                s.Survived = true;
                break;
            default: Core.Log.Warning("quests: unknown event " + what); return;
        }
        if (TreeDone(s) && !s.TreePaid) { s.TreePaid = true; Award(peer, TreeTitle, 250, 100); }
        if (FightDone(s) && !s.FightPaid) { s.FightPaid = true; Award(peer, FightTitle, 500, 150); }
        if (YellowDone(s) && !s.YellowPaid) { s.YellowPaid = true; Award(peer, YellowTitle, 420, 100); }
        Publish();
    }

    // Host only: the XP counts for the team, the cash goes to whoever took the last step.
    private static void Award(int peer, string quest, int cash, int xp)
    {
        LevelManager.AddXP(xp);
        Core.Log.Msg($"quests: '{quest}' done, {xp} XP, {cash} cash to player {peer}");
        Bus.ToPeer(peer, Reward, new Payment { Quest = quest, Cash = cash });
    }

    private static void Pay(Payment payment)
    {
        Money.ChangeCashBalance(payment.Cash, true, true);
        Core.Log.Msg($"quests: received {payment.Cash} cash for '{payment.Quest}'");
    }

    private static void Publish() => Bus.ToEveryone(State, WhiteChristmasQuestSave.Data);

    private static void SendTo(int peer)
    {
        if (_ready) Bus.ToPeer(peer, State, WhiteChristmasQuestSave.Data);
    }

    private static bool TreeDone(Progress p) => p.Visited && p.Opened && p.Put;
    private static bool FightDone(Progress p) => p.Hits >= HitsNeeded && p.Faces >= FacesNeeded && p.Escaped;
    private static bool YellowDone(Progress p) => p.Found && p.Sniffed && p.Survived;

    internal static string[] TreeSteps(Progress p) => new[]
    {
        L10n.T("Walk to the big tree on the town square"), L10n.T("Open a gift"), L10n.T("Put a gift under the tree"),
    };

    internal static string[] FightSteps(Progress p) => new[]
    {
        L10n.T("Hit people with snowballs ({0}/{1})", p.Hits, HitsNeeded),
        L10n.T("Hit them in the face ({0}/{1})", p.Faces, FacesNeeded),
        PoliceStep(p),
    };

    internal static string[] YellowSteps(Progress p) => new[]
    {
        L10n.T("Find yellow snow"), L10n.T("Sniff it"), L10n.T("Live through it"),
    };

    // Which steps are done, in the order of the titles.
    private static bool[] Done(string title, Progress p) =>
        title == TreeTitle ? new[] { p.Visited, p.Opened, p.Put }
        : title == FightTitle ? new[] { p.Hits >= HitsNeeded, p.Faces >= FacesNeeded, p.Escaped }
        : new[] { p.Found, p.Sniffed, p.Survived };

    private static void Sync(string title, Type type, string[] titles, bool complete, Func<int, Vector3> marker)
    {
        Quest? quest = QuestManager.GetQuestByName(title);
        if (quest == null)
        {
            if (complete) return;
            // A page the player finished or the game ended stays ended; a cancelled one comes back with the winter.
            var old = FindVanilla(title);
            if (old != null && old.State is VanillaEntryState.Completed or VanillaEntryState.Failed) return;
            QuestManager.CreateQuest(type);
            Core.Log.Msg($"quests: '{title}' started");
            return;
        }
        // S1API adds the steps a frame or two after the quest was created.
        if (quest.QuestEntries.Count != titles.Length) return;
        var vanilla = FindVanilla(title);
        if (vanilla == null || vanilla.Entries.Count != titles.Length)
        {
            Core.Log.Warning($"quests: '{title}' has no matching quest in the game");
            return;
        }
        var done = Done(title, _view!);
        // The tree's steps follow each other, the others run side by side.
        bool inTurn = title != FightTitle;
        int first = Array.IndexOf(done, false);
        // Open steps first: the game completes a quest as soon as all of its steps are complete.
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < titles.Length; i++)
            {
                var want = done[i] ? QuestState.Completed : !inTurn || i == first ? QuestState.Active : QuestState.Inactive;
                if ((want == QuestState.Completed) != (pass == 1)) continue;
                var entry = quest.QuestEntries[i];
                if (entry.Title != titles[i]) entry.Title = titles[i];
                if (want == QuestState.Active)
                {
                    Vector3 at = marker(i);
                    if ((entry.POIPosition - at).sqrMagnitude > 4f) entry.POIPosition = at;
                }
                if (entry.State == want) continue;
                Core.Log.Msg($"quests: '{title}' step {i}: {entry.State} -> {want}");
                // The game's own setter without its network message: the quest's id differs between machines.
                vanilla.Entries[i].SetState((VanillaEntryState)(int)want, false);
            }
        // In case the last step did not end the quest by itself.
        if (complete && QuestManager.GetQuestByName(title) != null) quest.Complete();
    }

    // On 0.4.8 the game's Quest.GetQuest reads the localized title source of every quest it passes, and an S1API quest
    // has none: the lookup throws and the story's own quests stop moving. The source given here names an entry that
    // the game's quest table does not hold, so it answers without matching any quest. The lookup is inlined into its
    // callers, so a patch cannot reach it.
    private static void GiveTitleSources()
    {
        foreach (string title in new[] { TreeTitle, FightTitle, YellowTitle })
        {
            var quest = FindVanilla(title);
            var holder = quest == null ? null : TitleHolder(quest);
            var source = holder?.GetType().GetProperty("_stringSource");
            // Game 0.4.7 has no holder.
            if (source == null || source.GetValue(holder) != null) continue;
            var table = StoryTable();
            if (table == null) continue;
            var made = Activator.CreateInstance(source.PropertyType)!;
            var set = source.PropertyType.GetMethods().First(m => m.Name == "SetReference" && m.GetParameters().Length == 2);
            var key = set.GetParameters()[1].ParameterType.GetMethod("op_Implicit", new[] { typeof(string) })!;
            set.Invoke(made, new[] { table, key.Invoke(null, new object[] { "white_christmas " + title }) });
            source.SetValue(holder, made);
            Core.Log.Msg($"quests: '{title}' got a title source");
        }
    }

    private static object? TitleHolder(VanillaQuest quest) => typeof(VanillaQuest).GetProperty("_localizedTitle")?.GetValue(quest);

    // The table the titles of the story's quests come from.
    private static object? StoryTable()
    {
        foreach (var quest in VanillaQuest.Quests)
        {
            if (quest == null || quest.StaticGUID.Length == 0) continue;
            var holder = TitleHolder(quest);
            var source = holder?.GetType().GetProperty("_stringSource")?.GetValue(holder);
            var table = source?.GetType().GetProperty("TableReference")?.GetValue(source);
            if (table != null) return table;
        }
        return null;
    }

    // Read from the list, without the game's lookup.
    private static VanillaQuest? FindVanilla(string title)
    {
        foreach (var quest in VanillaQuest.Quests)
            if (quest != null && string.Equals(GameCompat.Get<string>(quest, "Title", "title"), title, StringComparison.OrdinalIgnoreCase)) return quest;
        return null;
    }

    internal static string Describe()
    {
        var p = _view;
        return p == null ? "no progress yet"
            : $"tree {p.Visited}/{p.Opened}/{p.Put}, fight {p.Hits} hits {p.Faces} faces escaped {p.Escaped}, yellow {p.Found}/{p.Sniffed}/{p.Survived}";
    }
}
