namespace WhiteChristmas.Gifts;

internal enum GiftKind { Customer, Dealer, Player, Friend }

/// <summary>One gift under the tree. Travels as JSON, both over the network and into the save.</summary>
internal sealed class Gift
{
    public string Id = "";
    public GiftKind Kind;
    /// <summary>Display name of the giver.</summary>
    public string From = "";
    public string FromId = "";
    /// <summary>Elapsed day on which it was laid under the tree.</summary>
    public int Day;
    public string ItemId = "";
    public int Quantity;
    public string Quality = "";
    public string PackagingId = "";
    public float Cash;
    public bool Junk;
    /// <summary>Key in <see cref="Friends"/> when a card lies in the gift.</summary>
    public string Friend = "";
    /// <summary>Market value of the contents in dollars.</summary>
    public float Value;
}
