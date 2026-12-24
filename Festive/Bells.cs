using Il2CppScheduleOne.GameTime;
using MelonLoader;
using WhiteChristmas.Snow;

namespace WhiteChristmas.Festive;

/// <summary>Sleigh bells far off, a carol from the big tree, and a ding there on the full hour.</summary>
internal static class Bells
{
    private const float TreeRange = 45f, CarolSeconds = 180f, DingRange = 60f;
    private static readonly Vector3 Tree = new(44f, 4f, 31f);

    private static MelonPreferences_Entry<bool>? _music;
    private static float _nextJingle, _nextCarol, _nextLook;
    private static int _hour;

    internal static void Begin()
    {
        _music ??= MelonPreferences.CreateCategory("WhiteChristmas")
            .CreateEntry("Music", true, "Music", "Sleigh bells, the carol and the hour chime.");
        _nextJingle = Time.time + Random.Range(40f, 90f);
        _nextCarol = 0;
        _hour = -1;
    }

    internal static void Tick()
    {
        if (Time.time < _nextLook) return;
        _nextLook = Time.time + 1f;
        // The hour is followed with the music off too, so switching it on does not ring for a past hour.
        bool newHour = false;
        if (NetworkSingleton<TimeManager>.InstanceExists)
        {
            int hour = NetworkSingleton<TimeManager>.Instance.CurrentTime / 100;
            newHour = _hour >= 0 && hour == (_hour + 1) % 24;
            _hour = hour;
        }
        if (!_music!.Value || !Options.Christmas) return;

        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        float toTree = (cam - Tree).sqrMagnitude;
        if (Options.Tree && newHour && toTree < DingRange * DingRange) Ding();
        if (Options.Tree && toTree < TreeRange * TreeRange && Time.time >= _nextCarol)
        {
            _nextCarol = Time.time + CarolSeconds * Random.Range(0.9f, 1.1f);
            Carol();
        }
        if (Time.time >= _nextJingle)
        {
            _nextJingle = Time.time + Random.Range(70f, 160f);
            if (Tracks.UnderOpenSky(cam + Vector3.down)) Jingle(cam);
        }
    }

    private static void Jingle(Vector3 cam)
    {
        Vector2 side = Random.insideUnitCircle.normalized * Random.Range(20f, 32f);
        Sounds.Play("jingle", cam + new Vector3(side.x, 8f, side.y), 0.3f, Random.Range(0.95f, 1.05f), 70f);
    }

    private static void Carol() => Sounds.Play("carol", Tree, 0.5f, 1f, TreeRange);

    private static void Ding()
    {
        Sounds.Play("ding", Tree, 0.6f, 1f, DingRange);
        Effects.Burst("StepPuff", Tree + Vector3.up * 3f, Vector3.up, 4f);
    }

    /// <summary>For the console: everything at once, wherever the player is.</summary>
    internal static string PlayAll()
    {
        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        Jingle(cam);
        Carol();
        Ding();
        return $"jingle, carol and ding played, the tree is {Vector3.Distance(cam, Tree):0} m away, music {(_music?.Value == true ? "on" : "off")}";
    }

    internal static void End() => _nextLook = 0;
}
