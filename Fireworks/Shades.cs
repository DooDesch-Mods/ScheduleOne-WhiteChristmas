using Il2CppScheduleOne.Core.Avatar;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Police;
using WhiteChristmas.Festive;
using WhiteChristmas.Net;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// Whoever saw the Komodo go off stumbles about for half a minute with rolling eyes. For two days of the game the eyes
/// stay strange, each in its own way, and some people hide them behind dark glasses.
/// Each machine dresses the people it shows, only the host makes them stumble, and nothing of it is saved.
/// </summary>
internal static class Shades
{
    private const float Within = 110f, WordsWithin = 5f, QuietSeconds = 14f, SamePersonSeconds = 90f, PassSeconds = 0.25f;
    private const int Days = 2, PerPass = 2;
    private static readonly Vector2 Squint = new(20f, 10f);

    /// <summary>What the flash did to the eyes. These are looks the game itself gives to people on its products.</summary>
    private enum Gaze { Burning, Electric, Huge, Pinned, Crossed, Blank, Rainbow }

    private static readonly int Gazes = Enum.GetValues(typeof(Gaze)).Length;

    // Mostly the plain ones; the silly ones are what was left in the drawer.
    private static readonly string[] Drawer = { "thelegendsunglasses", "goldaviators", "thelegendsunglasses", "brokeleys", "shuttershades", "goldaviators", "starshades", "thelegendsunglasses", "heartshades" };
    private static readonly Dictionary<string, Color> Frames = new()
    {
        ["thelegendsunglasses"] = new(0.04f, 0.04f, 0.05f), ["brokeleys"] = new(0.08f, 0.1f, 0.12f), ["shuttershades"] = new(0.1f, 0.75f, 0.25f),
        ["starshades"] = new(0.95f, 0.6f, 0.08f), ["heartshades"] = new(0.85f, 0.05f, 0.2f),
    };
    private static readonly HashSet<string> Glasses = new()
    {
        "goldaviators", "silveraviators", "batemanglasses", "commieglasses", "brokeleys", "rectangularframeglasses",
        "heartshades", "shuttershades", "starshades", "smallroundglasses", "thelegendsunglasses",
    };

    private sealed class Blinded
    {
        internal NPC Npc = null!;
        internal float DazedUntil, Spoke;
        internal int LastDay, LastTime;
        internal bool Dazed, Stumbles, Hides;
        internal Gaze Gaze;
        internal float Phase, NextLook;
        internal string Kind = "";
        internal AvatarObject? Worn;
        /// <summary>Glasses of their own that are switched off while ours are on.</summary>
        internal readonly List<AvatarObject> Covered = new();
    }

    private static readonly List<Blinded> All = new();
    private static float _nextPass, _lastWords;

    /// <summary>The flash went off over that place.</summary>
    internal static void Blind(Vector3 at)
    {
        var time = NetworkSingleton<TimeManager>.Instance;
        int stumbling = 0;
        foreach (var npc in Onlookers.Near(at, Within))
        {
            var one = All.Find(b => b.Npc == npc);
            if (one == null) All.Add(one = new Blinded { Npc = npc, Kind = Drawer[(npc.ObjectId & 0x7fffffff) % Drawer.Length], Gaze = (Gaze)((npc.ObjectId & 0x7fffffff) % Gazes), Hides = (npc.ObjectId & 0x7fffffff) % 4 == 3, Phase = Random.value * 6f });
            one.LastDay = time.ElapsedDays + Days;
            one.LastTime = time.CurrentTime;
            one.DazedUntil = Time.time + Random.Range(24f, 38f);
            // Somebody who stumbles for another reason goes on doing so without us.
            if (one.Dazed || npc.Movement.Disoriented) continue;
            one.Dazed = true;
            // Wide open, white hot, and it takes a while until they cool down.
            npc.Avatar.Eyes.SetEyelidRestingPosition(EyelidPosition.Alert);
            npc.Avatar.Eyes.SetPupilDilation(0f, false);
            Glow(npc, new Color(1f, 0.93f, 0.7f), 1f);
            npc.Avatar.EmotionManager.AddEmotionOverride("Concerned", "komodo", 0f, 3);
            if (!Bus.IsHost || npc.TryCast<PoliceOfficer>() != null || Reactions.HasBetterThingsToDo(npc)) continue;
            one.Stumbles = npc.Movement.Disoriented = true;
            stumbling++;
        }
        Core.Log.Msg($"fireworks: {All.Count} people saw the Komodo, {stumbling} stumble about");
    }

    internal static void Tick()
    {
        if (All.Count == 0) return;
        foreach (var b in All)
        {
            if (b.Npc == null || b.Npc.Avatar == null) continue;
            if (b.Dazed)
            {
                // The eyes roll, each in its own direction.
                float a = Time.time * 5f + b.Phase, wide = 26f;
                b.Npc.Avatar.Eyes.LeftEye.SetPupilOffset(new Vector2(Mathf.Sin(a) * 14f, Mathf.Cos(a) * wide), false);
                b.Npc.Avatar.Eyes.RightEye.SetPupilOffset(new Vector2(Mathf.Sin(-a) * 14f, Mathf.Cos(-a + 1f) * wide), false);
            }
            else if (b.Gaze == Gaze.Rainbow) Glow(b.Npc, Color.HSVToRGB(Mathf.Repeat(Time.time * 0.35f + b.Phase, 1f), 0.85f, 1f), 0.7f);
        }
        if (Time.time < _nextPass) return;
        _nextPass = Time.time + PassSeconds;
        var time = NetworkSingleton<TimeManager>.Instance;
        int day = time.ElapsedDays, now = time.CurrentTime, dressed = 0;
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var b = All[i];
            if (b.Npc == null || b.Npc.Avatar == null) { All.RemoveAt(i); continue; }
            if (day > b.LastDay || day == b.LastDay && now >= b.LastTime) { Clear(b); All.RemoveAt(i); continue; }
            if (b.Dazed && Time.time >= b.DazedUntil) Sober(b);
            if (b.Dazed) continue;
            // Changing clothes gives them their old eyes back.
            if (Time.time > b.NextLook) { b.NextLook = Time.time + 3f; Stare(b); }
            if (!b.Hides) { Chat(b); continue; }
            if (b.Worn == null && dressed < PerPass) { PutOn(b); dressed++; }
            else if (b.Worn != null) Chat(b);
        }
    }

    private static void Glow(NPC npc, Color colour, float strength)
    {
        npc.Avatar.Eyes.SetEyeballColor(colour, strength);
        npc.Avatar.Eyes.SetEyeLight(colour, strength);
    }

    private static void Stare(Blinded b)
    {
        var eyes = b.Npc.Avatar.Eyes;
        switch (b.Gaze)
        {
            case Gaze.Burning: Glow(b.Npc, new Color(1f, 0.32f, 0.06f), 0.9f); break;
            case Gaze.Electric: Glow(b.Npc, new Color(0.25f, 0.75f, 1f), 0.9f); break;
            case Gaze.Huge: eyes.SetEyelidRestingPosition(EyelidPosition.Alert); eyes.SetPupilDilation(1f, false); break;
            case Gaze.Pinned: eyes.SetEyelidRestingPosition(EyelidPosition.Alert); eyes.SetPupilDilation(0f, false); break;
            case Gaze.Crossed:
                eyes.SetEyelidRestingPosition(EyelidPosition.Alert);
                eyes.LeftEye.SetPupilOffset(Squint, false);
                eyes.RightEye.SetPupilOffset(-Squint, false);
                break;
            case Gaze.Blank:
                eyes.LeftEye.SetPupilEnabled(false);
                eyes.RightEye.SetPupilEnabled(false);
                eyes.SetEyeballColor(new Color(0.85f, 0.9f, 0.95f), 0.35f);
                break;
        }
    }

    private static void OwnEyes(NPC npc)
    {
        var eyes = npc.Avatar.Eyes;
        eyes.ResetEyelidRestingPosition();
        eyes.ResetEyeballColor();
        eyes.SetEyeLight(Color.white, 0f);
        eyes.ResetPupilDilation();
        foreach (var eye in new[] { eyes.LeftEye, eyes.RightEye })
        {
            eye.ResetPupilOffset();
            eye.SetPupilEnabled(true);
        }
    }

    private static void PutOn(Blinded b)
    {
        var applied = b.Npc.Avatar.Appearance?._appliedObjects;
        for (int i = 0; applied != null && i < applied.Count; i++)
        {
            var o = applied[i];
            if (o == null || !Glasses.Contains(o.Id) || b.Covered.Contains(o)) continue;
            o.SetEnabled(false);
            b.Covered.Add(o);
        }
        b.Worn = Hats.Wear(b.Npc.Avatar, b.Kind, out _);
        if (b.Worn == null || !Frames.TryGetValue(b.Kind, out var colour)) return;
        // The glasses paint themselves with it on their first frame.
        var paint = b.Worn.PropertyCollection.GetFirstColorProperty();
        if (paint != null) paint.SetValue(colour);
        else Core.Log.Warning($"fireworks: {b.Kind} have no colour to change");
    }

    private static void Chat(Blinded b)
    {
        if (Time.time - _lastWords < QuietSeconds || b.Spoke > 0f && Time.time - b.Spoke < SamePersonSeconds) return;
        var npc = b.Npc;
        if (!npc.IsConscious || npc.isInBuilding || npc.IsInVehicle || Reactions.HasBetterThingsToDo(npc)) return;
        if ((npc.Avatar.transform.position - Player.Local.transform.position).sqrMagnitude > WordsWithin * WordsWithin) return;
        _lastWords = b.Spoke = Time.time;
        Onlookers.StillBlind(npc);
    }

    private static void Sober(Blinded b)
    {
        if (!b.Dazed) return;
        b.Dazed = false;
        if (b.Stumbles) b.Npc.Movement.Disoriented = false;
        b.Stumbles = false;
        OwnEyes(b.Npc);
        b.NextLook = 0f;
        b.Npc.Avatar.EmotionManager.RemoveEmotionOverride("komodo");
    }

    private static void Clear(Blinded b)
    {
        Sober(b);
        OwnEyes(b.Npc);
        if (b.Worn != null) b.Worn.Destroy();
        b.Worn = null;
        foreach (var o in b.Covered) if (o != null) o.SetEnabled(true);
        b.Covered.Clear();
    }

    internal static void End()
    {
        foreach (var b in All) if (b.Npc != null && b.Npc.Avatar != null) Clear(b);
        All.Clear();
        _lastWords = 0f;
    }

#if DEBUG
    /// <summary>"up" turns the eyes of the player to the sky, "sober" ends the stumbling, "pass" lets the two days go by.</summary>
    internal static string Try(string word)
    {
        var eyes = PlayerSingleton<PlayerCamera>.Instance;
        if (word == "up") eyes.LookAt(eyes.transform.position + Vector3.ProjectOnPlane(eyes.transform.forward, Vector3.up).normalized * 20f + Vector3.up * 28f);
        foreach (var b in All)
        {
            if (word == "sober") b.DazedUntil = 0f;
            if (word == "pass") b.LastDay = -1;
        }
        var near = All.Where(b => b.Npc != null).OrderBy(b => (b.Npc.Avatar.transform.position - Player.Local.transform.position).sqrMagnitude).FirstOrDefault();
        var kinds = string.Join(" | ", All.Where(b => b.Npc != null && b.Worn != null).GroupBy(b => b.Kind).Select(g => g.First().Npc.Avatar.transform)
            .Zip(All.Where(b => b.Npc != null && b.Worn != null).GroupBy(b => b.Kind), (t, g) => FormattableString.Invariant($"{g.Key} {t.position.x:0.0} {t.position.y:0.0} {t.position.z:0.0} {t.eulerAngles.y:0}")));
        if (word == "kinds") return kinds;
        if (word == "eyes") return string.Join(" | ", All.Where(b => b.Npc != null && b.Worn == null && !b.Npc.isInBuilding).GroupBy(b => b.Gaze).Select(g => (g.Key, At: g.First().Npc.Avatar.Eyes.LeftEye.transform, Body: g.First().Npc.Avatar.transform))
            .Select(e => FormattableString.Invariant($"{e.Key} {e.At.position.x:0.00} {e.At.position.y:0.00} {e.At.position.z:0.00} {e.Body.eulerAngles.y:0}")));
        return $"{All.Count} blinded, {All.Count(b => b.Dazed)} dazed, {All.Count(b => b.Stumbles)} stumble, {All.Count(b => b.Worn != null)} wear glasses"
            + (near == null ? "" : FormattableString.Invariant($", nearest {near.Npc.ID} with {near.Kind} at {near.Npc.Avatar.transform.position.x:0.0} {near.Npc.Avatar.transform.position.y:0.0} {near.Npc.Avatar.transform.position.z:0.0} facing {near.Npc.Avatar.transform.eulerAngles.y:0}"));
    }
#endif
}
