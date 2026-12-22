using MelonLoader;

namespace WhiteChristmas;

/// <summary>Decides whether it is winter: by date, or as the player set it.</summary>
internal static class Season
{
    internal enum Mode { Auto, On, Off }

    private static MelonPreferences_Entry<Mode> _mode = null!;
    private static MelonPreferences_Entry<float> _depth = null!, _flakes = null!;

    internal static void Init()
    {
        var cat = MelonPreferences.CreateCategory("WhiteChristmas", "White Christmas");
        _mode = cat.CreateEntry("Winter", Mode.Auto, "Winter", "Auto: December 1 to January 6. On: always. Off: never.");
        _depth = cat.CreateEntry("SnowDepth", 1f, "Snow depth", "1 is the default depth, 0.5 is half of it, 2 is the most.");
        _flakes = cat.CreateEntry("Snowfall", 1f, "Snowfall", "Share of the snowflakes that fall, 0 to 1.");
    }

    /// <summary>Set by the console for the running game only; null follows the preferences.</summary>
    internal static bool? Forced;

    internal static bool Active => Forced ?? (_mode.Value == Mode.On || (_mode.Value == Mode.Auto && InSeason(DateTime.Now)));
    internal static float Depth => Mathf.Clamp(_depth.Value, 0.1f, 2f);
    internal static float Flakes => Mathf.Clamp01(_flakes.Value);

    internal static bool InSeason(DateTime day) => day.Month == 12 || (day.Month == 1 && day.Day <= 6);

    internal static string Describe() => $"winter {_mode.Value}, active now: {Active}, depth {Depth}, snowfall {Flakes}";
}
