using System.Collections;
using DooDesch.Localization;
using MelonLoader;
using S1API.Quests;
using S1API.Utils;

namespace WhiteChristmas.Quests;

/// <summary>
/// The journal pages of the winter quests. They hold no progress of their own: <see cref="Questline"/> sets their steps
/// from the progress. S1API rebuilds them from a save by their class names, and restores step states by index, so the
/// class names and the order of the steps stay as they are.
/// </summary>
public abstract class WinterQuest : Quest
{
    private const string IconResource = "WhiteChristmas.quest-icon.png";
    private static Sprite? _icon;
    private static bool _iconAbsent;

    protected override bool AutoBegin => true;

    protected override Sprite? QuestIcon
    {
        get
        {
            // Unity destroys runtime sprites when a save is left for the menu, so a destroyed one is built again.
            if (_icon != null || _iconAbsent) return _icon;
            var assembly = System.Reflection.Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream(IconResource))
                if (stream != null) _icon = ImageUtils.LoadImageFromResource(assembly, IconResource);
            if (_icon == null)
            {
                _iconAbsent = true;
                Core.Log.Warning("quests: " + IconResource + " is not in this build, the quests use the default icon");
            }
            return _icon;
        }
    }

    private protected abstract string[] Steps { get; }

    protected override void OnCreated()
    {
        base.OnCreated();
        // Every step needs a marker from the start: the game reads the location of each one every frame.
        foreach (string step in Steps) AddEntry(step, Questline.Square);
        // A save from a winter that is over brings its pages back.
        if (!Season.Active) MelonCoroutines.Start(Leave());
    }

    private IEnumerator Leave()
    {
        yield return new WaitForSeconds(3f);
        Core.Log.Msg($"quests: '{Title}' is cancelled, winter is off");
        Cancel();
    }
}

public sealed class TannenbaumQuest : WinterQuest
{
    protected override string Title => Questline.TreeTitle;
    protected override string Description => L10n.T("There is a big tree on the town square.");
    private protected override string[] Steps => Questline.TreeSteps(WhiteChristmasQuestSave.Data);
}

public sealed class SnowballFightQuest : WinterQuest
{
    protected override string Title => Questline.FightTitle;
    protected override string Description => L10n.T("Hyland Point has it coming.");
    private protected override string[] Steps => Questline.FightSteps(WhiteChristmasQuestSave.Data);
}

public sealed class YellowSnowQuest : WinterQuest
{
    protected override string Title => Questline.YellowTitle;
    protected override string Description => L10n.T("Some of the snow is not white.");
    private protected override string[] Steps => Questline.YellowSteps(WhiteChristmasQuestSave.Data);
}
