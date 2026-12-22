using HarmonyLib;
using Il2CppScheduleOne.FX;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Lighting;
using Il2CppScheduleOne.Map.Infrastructure;
using Il2CppScheduleOne.ObjectScripts;
using Il2CppScheduleOne.Reflections;
using Il2CppScheduleOne.Weather;

namespace WhiteChristmas.Snow;

/// <summary>
/// Short winter days. The clock runs as always; only what the sky shows at an hour is moved, so the sun rises at 8:00
/// instead of 6:00 and sets at 16:30 instead of 19:00. Lamps that wait for the dark move with it.
/// </summary>
internal static class WinterDays
{
    // An hour of the clock and the hour the sky shows then. Between them the sky runs evenly.
    private static readonly (float Clock, float Sky)[] Hours =
        { (0f, 0f), (7f, 5f), (8f, 6f), (9f, 7f), (12f, 12f), (15f, 17f), (16.5f, 19f), (17.5f, 20f), (24f, 24f) };

    private static readonly List<Action> Restore = new();
    private static bool _on, _drawing;

    /// <summary>The hour the sky shows at an hour of the clock.</summary>
    internal static float Sky(float clock) => _on ? Move(clock, false) : clock;

    internal static void Begin()
    {
        _on = true;
        int lamps = 0;
        foreach (var lamp in Object.FindObjectsOfType<StreetLight>(true))
        {
            var l = lamp;
            int start = l.StartTime, end = l.EndTime;
            if (!Night(start)) continue;
            l.StartTime = Later(start);
            l.EndTime = Later(end);
            Restore.Add(() => { if (l != null) { l.StartTime = start; l.EndTime = end; } });
            lamps++;
        }
        foreach (var timer in Object.FindObjectsOfType<LightTimer>(true))
        {
            var t = timer;
            int start = t.StartTime, end = t.EndTime;
            // Lights that burn by day belong to opening hours, not to the dark.
            if (!Night(start)) continue;
            t.StartTime = Later(start);
            t.EndTime = Later(end);
            Restore.Add(() => { if (t != null) { t.StartTime = start; t.EndTime = end; } });
            lamps++;
        }
        foreach (var machine in Object.FindObjectsOfType<VendingMachine>(true))
        {
            var m = machine;
            int start = m.LitStartTime, end = m.LitOnEndTime;
            m.LitStartTime = Later(start);
            m.LitOnEndTime = Later(end);
            Restore.Add(() => { if (m != null) { m.LitStartTime = start; m.LitOnEndTime = end; } });
            lamps++;
        }
        int pictures = 0;
        foreach (var manager in Object.FindObjectsOfType<ReflectionProbeManager>(true))
            foreach (var weather in manager.WeatherProbes)
                foreach (var probe in weather.Probes)
                {
                    var p = probe;
                    int time = p.TimeOfDay;
                    p.TimeOfDay = Clock(Move(Hour(time), true));
                    Restore.Add(() => p.TimeOfDay = time);
                    pictures++;
                }
        Show();
        Core.Log.Msg($"days: sunrise 8:00, sunset 16:30, {lamps} lamps and {pictures} reflections follow");
    }

    internal static void End()
    {
        _on = false;
        foreach (var undo in Restore) undo();
        Restore.Clear();
        Show();
    }

    // Turns the sun to the new hour at once instead of letting it sweep over the map.
    private static void Show()
    {
        if (!NetworkSingleton<TimeManager>.InstanceExists) return;
        foreach (var sky in Object.FindObjectsOfType<DayNightController>())
            sky.OnTimeSet(NetworkSingleton<TimeManager>.Instance.NormalizedTimeOfDay);
    }

    private static bool Night(int start) => start >= 1500;

    /// <summary>The time at which the winter sky looks as it does at <paramref name="time"/> otherwise, for dusk and dawn.</summary>
    private static int Later(int time) => time is (>= 1500 and <= 2000) or (>= 500 and <= 900) ? Clock(Move(Hour(time), true)) : time;

    private static float Hour(int time) => time / 100 + time % 100 / 60f;

    private static int Clock(float hour)
    {
        int minutes = Mathf.RoundToInt(hour * 60f) % 1440;
        return minutes / 60 * 100 + minutes % 60;
    }

    private static float Move(float hour, bool back)
    {
        for (int i = 1; i < Hours.Length; i++)
        {
            var (from, to) = back ? (Hours[i - 1].Sky, Hours[i].Sky) : (Hours[i - 1].Clock, Hours[i].Clock);
            var (low, high) = back ? (Hours[i - 1].Clock, Hours[i].Clock) : (Hours[i - 1].Sky, Hours[i].Sky);
            if (hour <= to) return Mathf.Lerp(low, high, (hour - from) / (to - from));
        }
        return hour;
    }

    private static float Share(float share) => Move(share * 24f, false) / 24f;

    [HarmonyPatch(typeof(DayNightController), nameof(DayNightController.OnUpdateTime))]
    private static class SkyRuns
    {
        private static void Prefix(ref float normalisedTime) { if (_on) normalisedTime = Share(normalisedTime); }
    }

    [HarmonyPatch(typeof(DayNightController), nameof(DayNightController.OnTimeSet))]
    private static class SkyIsSet
    {
        private static void Prefix(ref float normalisedTime) { if (_on) normalisedTime = Share(normalisedTime); }
    }

    // Fog, contrast, exposure and the brightness that hides a player read the time themselves. Clocks read the same
    // property, so it moves only while one of these runs.
    [HarmonyPatch(typeof(TimeManager), nameof(TimeManager.NormalizedTimeOfDay), MethodType.Getter)]
    private static class TimeOfDay
    {
        private static void Postfix(ref float __result) { if (_drawing) __result = Share(__result); }
    }

    [HarmonyPatch(typeof(EnvironmentFX), nameof(EnvironmentFX.UpdateVisuals))]
    private static class Air
    {
        private static void Prefix() => _drawing = _on;
        private static void Finalizer() => _drawing = false;
    }

    [HarmonyPatch(typeof(EnvironmentFX), nameof(EnvironmentFX.normalizedEnvironmentalBrightness), MethodType.Getter)]
    private static class Brightness
    {
        private static void Prefix() => _drawing = _on;
        private static void Finalizer() => _drawing = false;
    }

    [HarmonyPatch(typeof(PostProcessingManager), nameof(PostProcessingManager.Update))]
    private static class Exposure
    {
        private static void Prefix() => _drawing = _on;
        private static void Finalizer() => _drawing = false;
    }
}
