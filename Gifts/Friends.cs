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
        new("Estonia", "energydrink", 5, 0f, "I brought winter! Well... DooDesch did. Mine is almost done. These keep me awake until then.",
            "For the winter mod you almost forgot about. No pressure, it is only nearly Christmas!"),
        new("Elfrige", "fertilizer", 5, 0f, "Fertilize thirty times in a row, they said. It will be fun, they said. Your turn!",
            "Fertilizer, but no sprayer yet. Happy clicking and merry Christmas!"),
        new("B.A.", "jukebox", 1, 0f, "Turn it up. Everything grows better with the right song.",
            "For your music picks and your workers' morale. Merry Christmas!"),
        new("mikołek", "skateboard", 1, 0f, "I saw Mr. Vance slide across the floor on his knees like Ronaldo. Now it is your turn.",
            "So you can slide like Mr. Vance, just with wheels. Merry Christmas!"),
        new("Noyuwp", "trashbag", 10, 0f, "Found an abandoned bunker. Great view, zero windows. Bring these and we renovate.",
            "Every abandoned bunker needs a cleanup crew first. Merry Christmas!"),
        new("Silabell", "donut", 3, 0f, "If it does not work, put it straight into the Mods folder. Works for donuts too.",
            "For the patience it takes to move one DLL into the right folder. Merry Christmas!"),
        new("Nala_the_Phantom", "acunit", 1, 0f, "For your first shroom. My empire needs one with ten times the range.",
            "Not 10x the range, but it is a start for your shroom empire. Merry Christmas!"),
        new("the-izy", "flashlight", 1, 0f, "Meet me in the sewer. It is nicer than it sounds.",
            "For your favourite tunnels. Watch your step down there and merry Christmas!"),
        new("TimmyB358", "fullspectrumgrowlight", 1, 0f, "I humbly ask you to put up more lights.",
            "You humbly asked about lights. Here is one while you wait. Merry Christmas!"),
        new("Unimaginable C", "suspensionrack", 1, 0f, "Do not hang it in the sunroof. Trust me.",
            "One rack for your sunroof. Mind the ceiling! Merry Christmas!"),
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
