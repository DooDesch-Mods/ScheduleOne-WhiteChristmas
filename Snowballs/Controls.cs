using DooDesch.Localization;
using Il2CppScheduleOne.UI.Input;
using Bindings = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.UI.Input.InputPromptsBindingData>;
using Labels = Il2CppSystem.Collections.Generic.List<string>;

namespace WhiteChristmas.Snowballs;

/// <summary>The keys for snowballs in the game's own list at the bottom left.</summary>
internal static class Controls
{
    internal enum Show { Nothing, PickUp, Ball, Firework, Bell }

    private const string Panel = "whitechristmas.snow", LeftButton = "<Mouse>/leftButton", RightButton = "<Mouse>/rightButton";
    private static InputPromptsUI? _ui;
    private static Show _now;
    private static bool _failed;

    internal static void Set(Show want, KeyCode key)
    {
        if (_failed || (want == _now && (want == Show.Nothing || _ui != null))) return;
        try
        {
            Remove();
            if (want == Show.Nothing || !Singleton<InputPromptsManager>.InstanceExists) return;
            var manager = Singleton<InputPromptsManager>.Instance;
            var known = manager._bindingDataList;
            if (known == null || known.Count == 0 || manager._inputPromptsUI == null) return;
            _ui = manager._inputPromptsUI;
            if (!_ui.AddPanel(Panel, EInputPromptPosition.BottomLeftInGame)) throw new InvalidOperationException("the panel exists already");
            if (want is Show.Firework or Show.Bell)
            {
                Row(known, want == Show.Bell ? L10n.T("Ring it") : L10n.T("Light it"), LeftButton, "");
                _now = want;
                return;
            }
            if (want == Show.Ball)
            {
                Row(known, L10n.T("Throw"), LeftButton, "");
                Row(known, L10n.T("Sniff"), RightButton, "");
            }
            // A key without its own picture borrows the blank one that all letters share.
            string path = "<Keyboard>/" + key.ToString().ToLowerInvariant();
            Row(known, L10n.T("Pick up snow"), Find(known, path) != null ? path : "<Keyboard>/z", key.ToString());
            _now = want;
        }
        catch (Exception e)
        {
            _failed = true;
            Core.Log.Warning("snowballs: the keys cannot be shown at the bottom left: " + e);
            if (_ui != null) _ui.RemovePanel(Panel);
            _ui = null;
            _now = Show.Nothing;
        }
    }

    private static InputPromptsBindingData? Find(Bindings known, string path)
    {
        for (int i = 0; i < known.Count; i++)
            if (known[i] != null && string.Equals(known[i].ControlPath, path, StringComparison.OrdinalIgnoreCase)) return known[i];
        return null;
    }

    private static void Row(Bindings known, string label, string path, string key)
    {
        var keys = new Bindings();
        keys.Add(Find(known, path) ?? throw new InvalidOperationException("there is no picture for " + path));
        var names = new Labels();
        names.Add(key);
        _ui!.AddPrompt(Panel, label, Color.white, keys, false, names);
    }

    private static void Remove()
    {
        if (_ui != null) _ui.RemovePanel(Panel);
        _ui = null;
        _now = Show.Nothing;
    }

    internal static void End()
    {
        try { Remove(); }
        catch (Exception e) { Core.Log.Warning("snowballs: the list of keys was gone already: " + e.Message); _ui = null; }
        _failed = false;
    }
}
