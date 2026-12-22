using DooDesch.Localization;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.NPCs.Behaviour;
using Il2CppScheduleOne.Police;
using Il2CppScheduleOne.VoiceOver;
using WhiteChristmas.Net;
using AvatarAnimation = Il2CppScheduleOne.AvatarFramework.Animation.AvatarAnimation;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// What an NPC does after a snowball. The host decides; every machine shows it. Nobody is hurt, and neither the
/// relationship nor the wanted level changes.
/// </summary>
internal static class Reactions
{
    private enum Mood { Grumpy, Playful, Furious, Fleeing, Police, Chasing, Busy }

    private sealed class Struck
    {
        public int Npc;
        public float Dx, Dy, Dz;
        public Mood Mood;
        public int Line;
        public bool Head, Silent, Yellow;
    }

    private const string StruckNotice = "ball.struck";
    private const float ForgetSeconds = 45f, ChaseSeconds = 13f, ChaseEvery = 0.4f;

    private sealed class Grudge
    {
        internal NPC Npc = null!;
        internal Player? Against;
        internal int Hits, Throws;
        internal float Last, NextThrow, ChaseUntil, NextStep;
        internal bool Crouched;
    }

    private static readonly Dictionary<int, Grudge> Grudges = new();

    // English is the key of the translation tables.
    private static readonly Dictionary<Mood, string[]> Lines = new()
    {
        [Mood.Grumpy] = new[] { "Hey! What the hell?!", "Are you twelve?!", "That went down my neck!", "Do that again. I dare you.", "My coat! Seriously?!" },
        [Mood.Playful] = new[] { "Haha! Oh, it's on!", "You're gonna regret that!", "Snowball fight!", "Nice throw. Watch this!", "Hahaha, my turn!" },
        [Mood.Furious] = new[] { "That's it! Come here!", "You're dead, snowman!", "Enough! I'll stuff you into a snowdrift!" },
        [Mood.Fleeing] = new[] { "Leave me alone!", "Somebody stop this maniac!", "I'm out of here!" },
        [Mood.Police] = new[] { "Assaulting an officer? With snow?!", "Knock it off, kid.", "I'm warning you!" },
        [Mood.Chasing] = new[] { "Get back here!", "Now you've done it!", "Stop right there, Frosty!" },
    };

    private static readonly string[] YellowLines =
    {
        "Is that... yellow?!", "Oh, that's disgusting!", "Please tell me that was lemonade!", "It's in my mouth! It's in my MOUTH!",
        "You filthy animal!",
    };

    internal static void Begin()
    {
        Grudges.Clear();
        Bus.HandleEverywhere<Struck>(StruckNotice, Show);
    }

    /// <summary>Host: a player's ball hit an NPC.</summary>
    internal static void OnHit(Balls.NpcHit hit)
    {
        var npc = Balls.Find(hit.Npc);
        if (npc == null) { Core.Log.Warning($"snowballs: hit an NPC with id {hit.Npc} that this machine does not know"); return; }
        var by = Balls.PlayerOf(hit.Peer);
        if (!Grudges.TryGetValue(hit.Npc, out var g)) Grudges[hit.Npc] = g = new Grudge { Npc = npc };
        if (Time.time - g.Last > ForgetSeconds) g.Hits = 0;
        // Two hits within a moment count as one.
        bool again = Time.time - g.Last < 0.35f;
        g.Last = Time.time;
        g.Against = by;
        if (!again) g.Hits += hit.Size > 1.5f ? 2 : 1;

        var mood = Decide(npc, g);
        // Nobody finds yellow snow funny.
        if (hit.Yellow && mood == Mood.Playful) mood = Mood.Grumpy;
        var lines = hit.Yellow && mood != Mood.Busy ? YellowLines.Length : Lines.TryGetValue(mood, out var l) ? l.Length : 0;
        Bus.ToEveryone(StruckNotice, new Struck
        {
            Npc = hit.Npc, Dx = hit.Dx, Dy = hit.Dy, Dz = hit.Dz, Mood = mood, Head = hit.Head, Line = lines > 0 ? Random.Range(0, lines) : -1, Silent = again, Yellow = hit.Yellow,
        });
        if (by != null && !again) Act(npc, g, by, mood);
    }

    private static Mood Decide(NPC npc, Grudge g)
    {
        if (!npc.IsConscious || npc.IsInVehicle || npc.Avatar.Ragdolled || HasBetterThingsToDo(npc)) return Mood.Busy;
        if (npc.TryCast<PoliceOfficer>() != null) return g.Hits >= 3 ? Mood.Chasing : Mood.Police;
        float character = Character(npc);
        if (g.Hits >= (character < 0.35f ? 6 : 4)) return npc.Aggression + (character > 0.8f ? 0.4f : 0f) > 0.5f ? Mood.Furious : Mood.Fleeing;
        return character < 0.35f ? Mood.Playful : Mood.Grumpy;
    }

    // The same person always has the same temper: below 0.35 playful, above 0.8 short-tempered.
    private static float Character(NPC npc)
    {
        uint h = 2166136261;
        foreach (char c in npc.ID ?? npc.name) h = (h ^ c) * 16777619;
        return (h >> 8 & 0xffff) / 65535f;
    }

    private static bool HasBetterThingsToDo(NPC npc)
    {
        var active = npc.Behaviour?.activeBehaviour;
        if (active == null) return false;
        return active.TryCast<Il2CppScheduleOne.Combat.CombatBehaviour>() != null
            || active.TryCast<FleeBehaviour>() != null || active.TryCast<CoweringBehaviour>() != null || active.TryCast<CallPoliceBehaviour>() != null
            || active.TryCast<DeadBehaviour>() != null || active.TryCast<UnconsciousBehaviour>() != null || active.TryCast<RagdollBehaviour>() != null;
    }

    private static void Act(NPC npc, Grudge g, Player by, Mood mood)
    {
        switch (mood)
        {
            case Mood.Playful:
            case Mood.Grumpy:
                Face(npc, by, 5f);
                g.Throws = mood == Mood.Playful ? Random.Range(1, 4) : Random.value < 0.75f ? 1 : 0;
                g.NextThrow = Time.time + Random.Range(1.1f, 1.7f);
                break;
            case Mood.Police:
                Face(npc, by, 4f);
                g.Throws = 0;
                break;
            case Mood.Chasing:
                Face(npc, by, ChaseSeconds);
                if (g.ChaseUntil < Time.time) npc.Movement.SpeedController.AddSpeedControl("whitechristmas", 0.62f, 60);
                g.ChaseUntil = Time.time + ChaseSeconds;
                g.NextStep = 0;
                g.Throws = 3;
                g.NextThrow = Time.time + 2.2f;
                break;
            case Mood.Furious:
                npc.Behaviour.CombatBehaviour.SetTargetAndEnable_Server(by.NetworkObject);
                g.Hits = 0;
                break;
            case Mood.Fleeing:
                npc.Behaviour.FleeBehaviour.SetEntityToFlee(by.NetworkObject);
                npc.Behaviour.FleeBehaviour.Enable_Networked();
                g.Hits = 0;
                break;
        }
    }

    private static void Face(NPC npc, Player by, float seconds)
    {
        var face = npc.Behaviour.FaceTargetBehaviour;
        face.SetTarget(by.NetworkObject, seconds);
        face.Enable_Networked();
    }

    internal static void Tick()
    {
        if (!Bus.IsHost || Grudges.Count == 0) return;
        List<int>? done = null;
        foreach (var (id, g) in Grudges)
        {
            if (g.Npc == null || Time.time - g.Last > ForgetSeconds * 2) { (done ??= new List<int>()).Add(id); continue; }
            if (g.Against == null) continue;
            if (g.ChaseUntil > 0) Chase(g);
            if (g.Throws <= 0) continue;
            float left = g.NextThrow - Time.time;
            // Bends down for snow, then throws.
            if (left < 0.65f && left > 0.25f && !g.Crouched) { g.Crouched = true; g.Npc.SetCrouched_Networked(true); }
            if (left < 0.25f && g.Crouched) { g.Crouched = false; g.Npc.SetCrouched_Networked(false); }
            if (left > 0) continue;
            g.Throws--;
            g.NextThrow = Time.time + Random.Range(1.1f, 1.9f);
            if (!g.Npc.IsConscious || g.Npc.Avatar.Ragdolled || HasBetterThingsToDo(g.Npc)) { g.Throws = 0; continue; }
            ThrowAt(g.Npc, g.Against);
        }
        if (done != null) foreach (int id in done) Grudges.Remove(id);
    }

    private static void Chase(Grudge g)
    {
        bool over = Time.time >= g.ChaseUntil || !g.Npc.IsConscious || HasBetterThingsToDo(g.Npc);
        if (over)
        {
            g.ChaseUntil = 0;
            g.Hits = 0;
            g.Throws = 0;
            g.Npc.Movement.SpeedController.RemoveSpeedControl("whitechristmas");
            g.Npc.Movement.Stop();
            return;
        }
        if (Time.time < g.NextStep) return;
        g.NextStep = Time.time + ChaseEvery;
        Vector3 to = g.Against!.PlayerBasePosition;
        if ((to - g.Npc.transform.position).magnitude > 2.2f) g.Npc.Movement.SetDestination(to);
        else g.Npc.Movement.Stop();
    }

    /// <summary>Host: an NPC throws at a player, leading a runner and not quite exact.</summary>
    internal static void ThrowAt(NPC npc, Player at)
    {
        Vector3 from = npc.transform.position + Vector3.up * 1.5f + npc.transform.right * 0.25f + npc.transform.forward * 0.35f;
        Vector3 target = at.PlayerBasePosition + Vector3.up * (at.Crouched ? 0.8f : 1.35f);
        float distance = (target - from).magnitude;
        if (distance > 32f) return;
        float speed = Mathf.Lerp(12f, 17f, distance / 25f), time = distance / speed;
        target += at.VelocityCalculator.Velocity * time * 0.75f + Random.insideUnitSphere * Mathf.Lerp(0.12f, 0.9f, distance / 25f);
        Vector3 velocity = (target - from) / time + Vector3.up * 0.5f * Balls.Gravity * time;
        npc.SetAnimationTrigger_Networked(null, "Punch");
        Balls.ThrowFrom(npc, from, velocity, Random.Range(0.95f, 1.2f));
    }

    // Every machine: flinch, face, voice and speech bubble.
    private static void Show(Struck s)
    {
        var npc = Balls.Find(s.Npc);
        if (npc == null || npc.Avatar == null) return;
        if (!npc.Avatar.Ragdolled && npc.IsConscious)
            npc.Avatar.Animation.Flinch(new Vector3(s.Dx, 0, s.Dz).normalized, AvatarAnimation.EFlinchType.Light);
        if (s.Silent || s.Mood == Mood.Busy) return;
        bool happy = s.Mood == Mood.Playful;
        npc.Avatar.EmotionManager.AddEmotionOverride(happy ? "Smile" : s.Mood == Mood.Fleeing ? "Scared" : "Angry", "snowball", 6f, 5);
        npc.PlayVO(s.Mood switch
        {
            Mood.Playful => EVOLineType.Surprised,
            Mood.Fleeing => EVOLineType.Scared,
            Mood.Furious => EVOLineType.Angry,
            Mood.Chasing => EVOLineType.Command,
            Mood.Police => EVOLineType.Command,
            _ => s.Head ? EVOLineType.Hurt : EVOLineType.Annoyed,
        });
        var lines = s.Yellow ? YellowLines : Lines.TryGetValue(s.Mood, out var known) ? known : null;
        if (lines != null && s.Line >= 0 && s.Line < lines.Length) npc.ShowWorldSpaceDialogue(L10n.T(lines[s.Line]), 3.5f);
    }

    internal static string Describe() => Grudges.Count == 0 ? "no grudges" : string.Join("; ", Grudges.Values.Where(g => g.Npc != null)
        .Select(g => $"{g.Npc.FullName}: {g.Hits} hits, {g.Throws} throws left, character {Character(g.Npc):0.00}, aggression {g.Npc.Aggression:0.00}"));

    internal static void End()
    {
        foreach (var g in Grudges.Values)
            if (g.Npc != null && g.ChaseUntil > 0) g.Npc.Movement.SpeedController.RemoveSpeedControl("whitechristmas");
        Grudges.Clear();
    }
}
