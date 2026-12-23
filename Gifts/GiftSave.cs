using S1API.Internal.Abstraction;
using S1API.Lifecycle;
using S1API.Saveables;

namespace WhiteChristmas.Gifts;

/// <summary>
/// The host's gift state inside the game save (Modded/Saveables/WhiteChristmasGiftSave). Only strings and numbers are
/// stored, so the save loads without the mod. The class name is the folder name.
/// </summary>
internal sealed class WhiteChristmasGiftSave : Saveable
{
    internal sealed class State
    {
        public int LastMorningDay = -1;
        public List<Gift> Gifts = new();
        /// <summary>Gifts sent to an opener who has not confirmed yet.</summary>
        public List<Gift> InTransit = new();
        /// <summary>Dealer id to the cut that dealer kept and has not given back as a gift.</summary>
        public Dictionary<string, float> DealerCuts = new();
        /// <summary>People whose gift with a card was already laid in this save.</summary>
        public List<string> Friends = new();
        /// <summary>Elapsed day of the last night on which Santa came.</summary>
        public int SantaDay = -1;
        /// <summary>Elapsed day of the last golden gift with a bell.</summary>
        public int BellDay = -1;
        /// <summary>The last night of the game with fireworks at midnight, and the last year that was welcomed.</summary>
        public int ShowNight = -1, ShowYear;
    }

    private static WhiteChristmasGiftSave? _instance;
    private static readonly State Unbound = new();
    /// <summary>Rises with every load, so the list is sent out again.</summary>
    internal static int Loads { get; private set; }

    [SaveableField("gifts")] private State _state = new();

    public WhiteChristmasGiftSave()
    {
        _instance = this;
        // S1API keeps one instance for the whole process, so a load starts from an empty state. OnCreated is no place
        // for that: it can run after the fields were loaded.
        GameLifecycle.OnPreLoad += () => _state = new State();
    }

    internal static State Data => _instance?._state ?? Unbound;

    protected override void OnLoaded()
    {
        _state ??= new State();
        _state.Gifts ??= new List<Gift>();
        _state.InTransit ??= new List<Gift>();
        _state.DealerCuts ??= new Dictionary<string, float>();
        _state.Friends ??= new List<string>();
        // Nobody is waiting for a gift that was in transit when the game was saved.
        _state.Gifts.AddRange(_state.InTransit);
        _state.InTransit.Clear();
        Loads++;
        Core.Log.Msg($"gifts: loaded {_state.Gifts.Count} gift(s), {_state.DealerCuts.Count} dealer sum(s), last morning day {_state.LastMorningDay}");
    }
}
