using System.Reflection;
using DooDesch.Localization;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Equipping;
using Il2CppScheduleOne.ItemFramework;
using S1API.Items;
using S1API.Utils;
using ItemCreator = S1API.Items.Storable.ItemCreator;
using ItemInstance = Il2CppScheduleOne.ItemFramework.ItemInstance;

namespace WhiteChristmas.Snowballs;

/// <summary>Snowballs as items of the inventory: a white one and a yellow one, ten to a slot.</summary>
internal static class SnowItems
{
    internal const string White = "wc_snowball", Yellow = "wc_snowball_yellow";
    internal const int Stack = 10;

    /// <summary>Known before a save loads its inventories, in winter and out of it, so that no ball gets lost.</summary>
    internal static void Register()
    {
        Make(White, L10n.T("Snowball"), L10n.T("Fresh from the ground. Throw it or sniff it."), "snowball");
        Make(Yellow, L10n.T("Yellow Snowball"), L10n.T("Better not ask where it is from."), "yellow");
    }

    private static void Make(string id, string name, string description, string icon)
    {
        if (Registry.Instance._GetItem(id, false) != null) return;
        Forget(id);
        // Hands shows the ball itself, so the item brings no model. Right click belongs to sniffing.
        var inHand = ItemCreator.CreateEquippableBuilder().CreateBasicEquippable("WhiteChristmas " + icon).WithInteraction(true, false).Build();
        ItemCreator.CreateBuilder().WithBasicInfo(id, name, description, ItemCategory.Tools)
            .WithStackLimit(Stack).WithPricing(0f, 0f).WithLegalStatus(LegalStatus.Legal)
            .WithIcon(Icon(icon)).WithEquippable(inHand).Build();
        KeepOutOfFilters(id);
        Core.Log.Msg("items: registered " + id);
    }

    // An item from an earlier load can still be listed with its definition destroyed. The game keeps one item per id,
    // so that entry would turn the new item away.
    internal static void Forget(string id)
    {
        var registry = Registry.Instance;
        var dead = new List<Il2CppScheduleOne.ItemFramework.ItemDefinition>();
        foreach (var entry in registry.ItemRegistry)
            if (entry.ID == id && entry.Definition == null) dead.Add(entry.Definition);
        foreach (var definition in dead) registry.RemoveFromRegistry(definition);
        if (dead.Count > 0) Core.Log.Msg($"items: removed {dead.Count} destroyed entry of {id}");
    }

    /// <summary>
    /// A storage filter keeps the id of an item in the save. Without the mod the game does not know the id and cannot
    /// open that storage any more, so none of the mod's items is offered as a filter.
    /// </summary>
    internal static void KeepOutOfFilters(string id)
    {
        var item = Registry.Instance._GetItem(id, false);
        if (item != null) item.UsableInFilters = false;
        else Core.Log.Error("items: " + id + " can still be picked as a storage filter, it is not registered");
    }

    internal static Sprite Icon(string name) =>
        ImageUtils.LoadImageFromResource(Assembly.GetExecutingAssembly(), $"WhiteChristmas.icon-{name}.png")
        ?? throw new InvalidOperationException("the icon " + name + " did not load");

    private static PlayerInventory Bag => PlayerSingleton<PlayerInventory>.Instance;

    /// <summary>The slot with the snow the player holds, null for anything else.</summary>
    internal static HotbarSlot? Held(out bool yellow)
    {
        yellow = false;
        if (!Bag.EquippingEnabled || Bag.EquippedSlotIndex == -1) return null;
        var slot = Bag.equippedSlot;
        string? id = slot?.ItemInstance?.ID;
        yellow = id == Yellow;
        return id is White or Yellow ? slot : null;
    }

    internal static bool HoldsNothing => !Bag.isAnythingEquipped;

    /// <summary>True when the thing in the hand moves the game's arms itself.</summary>
    internal static bool OthersUseArms => Bag.Equippable != null && Bag.Equippable.TryCast<Equippable_AvatarViewmodel>() != null;

    private static ItemInstance? One(bool yellow) => Registry.Instance._GetItem(yellow ? Yellow : White, false)?.GetDefaultInstance(1);

    /// <summary>False when the game does not know the snowball, which has nothing to do with a full inventory.</summary>
    internal static bool Known(bool yellow)
    {
        if (One(yellow) != null) return true;
        Core.Log.Warning("items: the game does not know the snowball any more, it is registered again");
        try { Register(); }
        catch (Exception e) { Core.Log.Error("items: the snowball cannot be registered: " + e); }
        if (One(yellow) != null) return true;
        Core.Log.Error("items: no snow can be picked up, the snowball is not registered");
        return false;
    }

    internal static bool Fits(bool yellow) => One(yellow) is { } ball && Bag.CanItemFitInInventory(ball, 1);

    /// <summary>Puts one more ball into the bar and takes that slot into the hand.</summary>
    internal static bool Add(bool yellow)
    {
        var ball = One(yellow);
        if (ball == null) { Core.Log.Error("items: the snowball is not registered"); return false; }
        if (!Bag.CanItemFitInInventory(ball, 1)) return false;
        Bag.AddItemToInventory(ball);
        if (Held(out bool same) != null && same == yellow) return true;
        string id = yellow ? Yellow : White;
        foreach (var slot in Bag.hotbarSlots)
        {
            if (slot.ItemInstance?.ID != id) continue;
            // Equip does not put the previous item away.
            if (Bag.EquippedSlotIndex != -1) Bag.IndexAllSlots(Bag.EquippedSlotIndex).Deselect();
            Bag.Equip(slot);
            return true;
        }
        Core.Log.Warning("items: the new snowball is not in the bar");
        return false;
    }
}
