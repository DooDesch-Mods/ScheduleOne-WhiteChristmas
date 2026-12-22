using DooDesch.Localization;

namespace WhiteChristmas.Gifts;

/// <summary>Gifts with a card, from the maker of the mod and from people of its community. Each comes once per save.</summary>
internal static class Friends
{
    internal const string Maker = "DooDesch";
    private const int PerMorning = 2;

    // Own is the joke for the day that person opens the gift with their own name on it.
    private sealed record Friend(string Name, string ItemId, int Quantity, float Cash, string Card, string Own = "");

    private static readonly Friend[] All =
    {
        new(Maker, "", 0, 1224f, "You downloaded my mods this year, and that still blows my mind.\n\n"
            + "Thank you for playing, for every bug report, every crazy idea and every kind word. You made this a great year for me.\n\n"
            + "Have a wonderful Christmas, and stay away from the yellow snow."),
    };

    internal static IEnumerable<string> Names => All.Select(f => f.Name);

    /// <summary>What the card says to the player who reads it.</summary>
    internal static string Card(string name)
    {
        if (All.FirstOrDefault(f => f.Name == name) is not { } friend) return "";
        bool self = friend.Own.Length > 0 && Player.Local != null && string.Equals(Player.Local.PlayerName.Trim(), name, StringComparison.OrdinalIgnoreCase);
        return L10n.T(self ? friend.Own : friend.Card);
    }

    /// <summary>Host only: lays the next cards under the tree. The maker's comes first.</summary>
    internal static void Lay(WhiteChristmasGiftSave.State state, int day)
    {
        int laid = 0;
        foreach (var f in All)
        {
            if (laid == PerMorning) return;
            if (state.Friends.Contains(f.Name)) continue;
            if (state.Gifts.Count >= GiftMorning.Cap && !GiftMorning.MakeRoom(state.Gifts)) { Core.Log.Msg($"gifts: tree full, {f.Name}'s gift waits"); return; }
            var gift = new Gift { Id = Guid.NewGuid().ToString("N"), Kind = GiftKind.Friend, From = f.Name, Friend = f.Name, Day = day, ItemId = f.ItemId, Quantity = f.Quantity, Cash = f.Cash };
            gift.Value = f.Cash > 0f ? f.Cash : GiftItems.Create(gift)?.GetMonetaryValue() ?? 0f;
            state.Friends.Add(f.Name);
            state.Gifts.Add(gift);
            laid++;
            Core.Log.Msg($"gifts: {f.Name} left {GiftItems.Describe(gift)} with a card");
        }
    }
}
