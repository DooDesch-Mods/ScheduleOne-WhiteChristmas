using S1API.Internal.Abstraction;
using S1API.Lifecycle;
using S1API.Saveables;

namespace WhiteChristmas.Quests;

/// <summary>What the team has done in the winter quests. The host's copy is saved; clients receive it.</summary>
internal sealed class Progress
{
    public bool Visited, Opened, Put;
    public int Hits, Faces;
    public bool Escaped;
    public bool Found, Sniffed, Survived;
    public bool TreePaid, FightPaid, YellowPaid;
}

/// <summary>
/// The host's quest progress inside the game save (Modded/Saveables/WhiteChristmasQuestSave). Only booleans and numbers,
/// so the save loads without the mod. The class name is the folder name.
/// </summary>
internal sealed class WhiteChristmasQuestSave : Saveable
{
    private static WhiteChristmasQuestSave? _instance;
    private static readonly Progress Unbound = new();

    [SaveableField("quests")] private Progress _state = new();

    public WhiteChristmasQuestSave()
    {
        _instance = this;
        // S1API keeps one instance for the whole process, so a load starts from an empty state.
        GameLifecycle.OnPreLoad += () => _state = new Progress();
    }

    internal static Progress Data => _instance?._state ?? Unbound;

    protected override void OnLoaded()
    {
        _state ??= new Progress();
        Core.Log.Msg($"quests: loaded, hits {_state.Hits}, faces {_state.Faces}, paid {_state.TreePaid}/{_state.FightPaid}/{_state.YellowPaid}");
    }
}
