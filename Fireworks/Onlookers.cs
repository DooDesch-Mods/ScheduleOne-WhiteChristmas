using DooDesch.Localization;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Police;
using Il2CppScheduleOne.VoiceOver;
using WhiteChristmas.Net;
using WhiteChristmas.Snowballs;
using AvatarAnimation = Il2CppScheduleOne.AvatarFramework.Animation.AvatarAnimation;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// The people on the street: they look up at what is beautiful and jump at what bangs next to them. Each machine shows
/// its own words and faces; only the host makes somebody run. Nobody is hurt and nobody calls the police.
/// </summary>
internal static class Onlookers
{
    private const float QuietSeconds = 6f, RunWithin = 4.5f;

    private static readonly Dictionary<int, float> Spoke = new();

    // English is the key of the translation tables.
    private static readonly string[] Wonder = { "Whoa!", "Look at that!", "Ooooh!", "Do another one!", "That one was pretty!", "Better than TV!" };
    private static readonly string[] Shock = { "Jesus!", "Are you out of your mind?!", "My ears!", "Not next to me!", "I just had my heart fixed!" };
    private static readonly string[] Dazzled = { "I can't see!", "Is it morning already?", "My eyes! Worth it.", "Was that legal?", "What was THAT?!" };

    private static readonly string[] Shaded = { "Two days, the box said.", "Who is there? Oh, you.", "I still see the dragon.", "Nice voice. Do I know you?", "Is it dark, or is it just me?", "Best two days of my life. I think." };

    /// <summary>Somebody behind dark glasses has something to say.</summary>
    internal static void StillBlind(NPC npc) => Say(npc, "Happy", EVOLineType.Greeting, Shaded);

    /// <summary>A few people close by look up and like it.</summary>
    internal static void Awe(Vector3 at, int most, float within = 45f)
    {
        foreach (var npc in Near(at, within).OrderBy(_ => Random.value).Take(most)) Say(npc, "Happy", EVOLineType.Surprised, Wonder);
    }

    /// <summary>Everybody that close jumps; whoever stands right next to it runs.</summary>
    internal static void Scare(Vector3 at, float within, Player? by)
    {
        int words = 0;
        foreach (var npc in Near(at, within).OrderBy(n => (n.Avatar.transform.position - at).sqrMagnitude))
        {
            Vector3 away = Vector3.ProjectOnPlane(npc.Avatar.transform.position - at, Vector3.up);
            if (!npc.Avatar.Ragdolled) npc.Avatar.Animation.Flinch(away.normalized, AvatarAnimation.EFlinchType.Light);
            // Three at once are enough to read.
            if (words++ < 3) Say(npc, "Scared", EVOLineType.Scared, Shock);
            if (!Bus.IsHost || away.magnitude > RunWithin || npc.TryCast<PoliceOfficer>() != null || Reactions.HasBetterThingsToDo(npc)) continue;
            var from = by ?? Player.Local;
            npc.Behaviour.FleeBehaviour.SetEntityToFlee(from.NetworkObject);
            npc.Behaviour.FleeBehaviour.Enable_Networked();
            Core.Log.Msg($"fireworks: {DooDesch.Compat.GameCompat.NpcFullName(npc)} runs from the bang");
        }
    }

    /// <summary>After the biggest of all shots: everybody around the player has something to say.</summary>
    internal static void Stunned(Vector3 at)
    {
        float wait = 1.5f;
        foreach (var npc in Near(at, 50f).OrderBy(_ => Random.value).Take(6))
        {
            var one = npc;
            Sparks.Later(wait, () => { if (one != null && one.Avatar != null) Say(one, "Scared", EVOLineType.Surprised, Dazzled); });
            wait += Random.Range(0.4f, 1f);
        }
    }

    private static void Say(NPC npc, string face, EVOLineType voice, string[] lines)
    {
        if (Spoke.TryGetValue(npc.ObjectId, out float last) && Time.time - last < QuietSeconds) return;
        Spoke[npc.ObjectId] = Time.time;
        npc.Avatar.EmotionManager.AddEmotionOverride(face, "fireworks", 5f, 4);
        npc.PlayVO(voice);
        npc.DialogueHandler.WorldspaceRend.ShowText(L10n.T(lines[Random.Range(0, lines.Length)]), 3f);
    }

    internal static List<NPC> Near(Vector3 at, float within)
    {
        var found = new List<NPC>();
        for (int i = 0; i < NPCManager.NPCRegistry.Count; i++)
        {
            var n = NPCManager.NPCRegistry[i];
            if (n == null || n.Avatar == null || !n.IsConscious || n.isInBuilding || n.IsInVehicle) continue;
            if ((n.Avatar.transform.position - at).sqrMagnitude < within * within) found.Add(n);
        }
        return found;
    }

    internal static void End() => Spoke.Clear();
}
