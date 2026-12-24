using S1API.Internal.Abstraction;
using S1API.Lifecycle;
using S1API.Saveables;

namespace WhiteChristmas.Rolling;

/// <summary>
/// The host's snowmen and large balls inside the game save (Modded/Saveables/WhiteChristmasSnowSave). Only numbers are
/// stored, so the save loads without the mod. The class name is the folder name.
/// </summary>
internal sealed class WhiteChristmasSnowSave : Saveable
{
    private static WhiteChristmasSnowSave? _instance;
    private static readonly Rolls.Everything Unbound = new();
    /// <summary>Rises with every load, so the balls are laid out again.</summary>
    internal static int Loads { get; private set; }

    [SaveableField("snow")] private Rolls.Everything _state = new();

    public WhiteChristmasSnowSave()
    {
        _instance = this;
        // S1API keeps one instance for the whole process, so a load starts from an empty state.
        GameLifecycle.OnPreLoad += () => { _state = new Rolls.Everything(); Loads++; };
        GameLifecycle.OnSaveStart += Take;
    }

    internal static Rolls.Everything Data => _instance?._state ?? Unbound;

    /// <summary>Writes down what lies around now. While the balls are off, the last state stays.</summary>
    internal static void Take()
    {
        if (_instance == null) { Core.Log.Warning("rolling: there is no save to write the balls into"); return; }
        if (!Rolls.Restored || !Net.Bus.IsHost) return;
        _instance._state = Rolls.ForSave();
    }

    protected override void OnLoaded()
    {
        _state ??= new Rolls.Everything();
        _state.Balls ??= new List<Rolls.BallState>();
        _state.Men ??= new List<Snowman.ManState>();
        Loads++;
        Core.Log.Msg($"rolling: loaded {_state.Balls.Count} balls and {_state.Men.Count} snowmen");
    }
}
