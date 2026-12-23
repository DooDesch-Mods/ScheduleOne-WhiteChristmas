using DooDesch.Localization;
using WhiteChristmas.Fireworks;
using WhiteChristmas.Net;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Santa;

/// <summary>
/// The bell from the golden gift under the tree. Rung under the open sky it calls Santa; it is used up only when the
/// host lets him come.
/// </summary>
internal static class HandBell
{
    internal enum Answer { Comes, AlreadyHere, SwitchedOff }

    private const string Ring = "santa.ring", Reply = "santa.rung";
    private const float SwingSeconds = 1.1f, AnswerSeconds = 6f;
    private static float _rung = -10f, _askedAt = -10f;

    internal static void Begin()
    {
        _askedAt = _rung = -10f;
        Bus.HandleOnHost<int>(Ring, (peer, _) =>
        {
            var answer = SantaNight.Call(peer);
            Core.Log.Msg($"santa: player {peer} rings the bell, {answer}");
            Bus.ToPeer(peer, Reply, (int)answer);
        });
        Bus.HandleEverywhere<int>(Reply, Answered);
    }

    /// <summary>Degrees the bell leans to the side while it is rung.</summary>
    internal static float Swing
    {
        get
        {
            float t = Time.time - _rung;
            return t < 0f || t > SwingSeconds ? 0f : Mathf.Sin(t * 18f) * 38f * (1f - t / SwingSeconds);
        }
    }

    internal static void Use()
    {
        if (Time.time - _rung < SwingSeconds) return;
        _rung = Time.time;
        Sounds.Play("handbell", null, 0.8f);
        if (Sleigh.Flying) { Feedback.Say(L10n.T("Santa is already here")); return; }
        if (!Tracks.UnderOpenSky(Player.Local.PlayerBasePosition)) { Feedback.Say(L10n.T("Only under the open sky")); return; }
        // One question at a time, so two quick rings do not cost two bells.
        if (Time.time - _askedAt < AnswerSeconds) return;
        if (Bus.ToHost(Ring, 0)) _askedAt = Time.time;
    }

    private static void Answered(int answer)
    {
        _askedAt = -10f;
        if (answer == (int)Answer.AlreadyHere) { Feedback.Say(L10n.T("Santa is already here")); return; }
        if (answer != (int)Answer.Comes) { Feedback.Say(L10n.T("Santa is switched off")); return; }
        var bag = PlayerSingleton<PlayerInventory>.Instance;
        for (int i = 0; i < bag.hotbarSlots.Count; i++)
        {
            var slot = bag.hotbarSlots[i];
            if (slot.ItemInstance?.ID != Wares.Bell) continue;
            slot.ChangeQuantity(-1, false);
            Core.Log.Msg("santa: the bell is used up");
            return;
        }
        Core.Log.Warning("santa: the bell that called him is no longer in the bar");
    }
}
