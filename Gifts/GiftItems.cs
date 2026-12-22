using Il2CppScheduleOne;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.Product;
using Il2CppScheduleOne.Product.Packaging;

namespace WhiteChristmas.Gifts;

/// <summary>Turns gift contents into game items and into the local player's inventory.</summary>
internal static class GiftItems
{
    internal static ItemDefinition? Definition(string id) =>
        string.IsNullOrEmpty(id) ? null : Registry.Instance._GetItem(id, false);

    /// <summary>The item a gift holds; null, with a log line, when this game does not know it.</summary>
    internal static ItemInstance? Create(Gift g)
    {
        var definition = Definition(g.ItemId);
        if (definition == null || g.Quantity <= 0)
        {
            Core.Log.Warning($"gifts: item '{g.ItemId}' x{g.Quantity} of gift {g.Id} cannot be created here");
            return null;
        }
        bool hasQuality = Enum.TryParse(g.Quality, out EQuality quality);
        var product = definition.TryCast<ProductDefinition>();
        if (product != null)
        {
            var packaging = Definition(g.PackagingId)?.TryCast<PackagingDefinition>();
            if (packaging == null && !string.IsNullOrEmpty(g.PackagingId))
            {
                Core.Log.Warning($"gifts: packaging '{g.PackagingId}' of gift {g.Id} cannot be created here");
                return null;
            }
            return new ProductItemInstance(product, g.Quantity, hasQuality ? quality : EQuality.Standard, packaging);
        }
        var item = definition.GetDefaultInstance(g.Quantity);
        var graded = item?.TryCast<QualityItemInstance>();
        if (graded != null && hasQuality) graded.Quality = quality;
        return item;
    }

    internal static bool Fits(ItemInstance item) =>
        PlayerSingleton<PlayerInventory>.InstanceExists && PlayerSingleton<PlayerInventory>.Instance.CanItemFitInInventory(item, item.Quantity);

    /// <summary>The letter that lies in the gift of a person, null for other gifts.</summary>
    private static ItemInstance? Letter(Gift g) => g.Friend.Length == 0 ? null : Definition(Letters.IdOf(g.Friend))?.GetDefaultInstance(1);

    /// <summary>True when the contents and the letter find room in the bar together.</summary>
    internal static bool Fits(Gift g, ItemInstance? item)
    {
        var letter = Letter(g);
        if (item != null && !Fits(item)) return false;
        if (letter == null) return true;
        int free = 0, left = item?.Quantity ?? 0;
        foreach (var slot in PlayerSingleton<PlayerInventory>.Instance.hotbarSlots)
        {
            var there = slot.ItemInstance;
            if (there == null) free++;
            else if (item != null && there.CanStackWith(item, false)) left -= there.StackLimit - there.Quantity;
        }
        int slots = left > 0 ? Mathf.CeilToInt(left / (float)item!.StackLimit) : 0;
        return free > slots;
    }

    /// <summary>Adds the whole contents to the local player, or nothing.</summary>
    internal static bool TryReceive(Gift g)
    {
        if (g.Friend.Length > 0)
        {
            var held = g.Cash > 0f ? null : Create(g);
            if (g.Cash <= 0f && held == null) return false;
            if (!Fits(g, held)) { Core.Log.Msg($"gifts: {Describe(g)} and the letter do not fit into the inventory"); return false; }
        }
        if (!TryReceiveContents(g)) return false;
        if (g.Friend.Length == 0) return true;
        var letter = Letter(g);
        if (letter == null) Core.Log.Warning($"gifts: there is no letter of {g.Friend} to hand out");
        else PlayerSingleton<PlayerInventory>.Instance.AddItemToInventory(letter);
        return true;
    }

    private static bool TryReceiveContents(Gift g)
    {
        if (g.Cash > 0f)
        {
            if (!NetworkSingleton<MoneyManager>.InstanceExists) { Core.Log.Warning("gifts: no money manager, the cash goes back"); return false; }
            NetworkSingleton<MoneyManager>.Instance.ChangeCashBalance(g.Cash, true, true);
            return true;
        }
        var item = Create(g);
        if (item == null) return false;
        if (!Fits(item)) { Core.Log.Msg($"gifts: {Describe(g)} does not fit into the inventory"); return false; }
        PlayerSingleton<PlayerInventory>.Instance.AddItemToInventory(item);
        return true;
    }

    internal static string Describe(Gift g)
    {
        if (g.Cash > 0f) return MoneyManager.FormatAmount(g.Cash);
        int units = g.Quantity;
        var packaging = Definition(g.PackagingId)?.TryCast<PackagingDefinition>();
        if (packaging != null) units *= packaging.Quantity;
        return $"{units}x {Definition(g.ItemId)?.Name ?? g.ItemId}";
    }
}
