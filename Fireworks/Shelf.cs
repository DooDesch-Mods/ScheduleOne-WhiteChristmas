using DooDesch.Compat;
using Il2CppScheduleOne;
using Il2CppScheduleOne.UI.Shop;
using S1API.Items;
using StorableItemDefinition = Il2CppScheduleOne.ItemFramework.StorableItemDefinition;
using ShopManager = S1API.Shops.ShopManager;

namespace WhiteChristmas.Fireworks;

/// <summary>Puts the fireworks on the shelves of both hardware stores in winter or all year, as the player set it, and takes them off again.</summary>
internal static class Shelf
{
    // Shop codes are the same in every game language, shop names are translated from 0.4.8 on.
    private static readonly string[] Stores = { "handy_hanks", "dans_hardware" };
    private static readonly HashSet<string> Filled = new();
    private static float _next, _since;
    private static bool _warned;

    internal static void Begin()
    {
        Filled.Clear();
        _next = 0f;
        _since = Time.unscaledTime;
        _warned = false;
        // Here, behind the loading screen, and not when the stores appear in front of the player.
        Casts.Load();
    }

    // The stores appear some time after the map, so this looks again until both are filled.
    internal static void Tick()
    {
        if (Filled.Count == Stores.Length || Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 2f;
        foreach (string store in Stores)
        {
            if (Filled.Contains(store)) continue;
            var shop = Find(store);
            if (shop == null) continue;
            Filled.Add(store);
            int added = 0;
            foreach (string id in Wares.All)
            {
                if (shop.HasItem(id)) continue;
                ShowUnderTools(id);
                var item = ItemManager.GetDefinition(id);
                if (item != null && shop.AddItem(item)) added++;
                else Core.Log.Error($"fireworks: {store} cannot sell {id}, {(item == null ? "the item is unknown" : "S1API refused it")}");
            }
            Core.Log.Msg($"fireworks: {store} sells {added} kinds");
        }
        if (_warned || Filled.Count == Stores.Length || Time.unscaledTime - _since < 60f) return;
        _warned = true;
        Core.Log.Warning("fireworks: no such store: " + string.Join(", ", Stores.Where(s => !Filled.Contains(s))) + "; there are " + string.Join(", ", ShopManager.GetAllShops().Select(s => s.Name)));
    }

    private static ShopInterface? Window(string code)
    {
        foreach (var window in ShopInterface.AllShops)
            if (window != null && GameCompat.Get<string>(window, "ShopCode") == code) return window;
        return null;
    }

    // S1API finds a shop by its name only, so it gets the name the game shows right now.
    private static S1API.Shops.Shop? Find(string code)
    {
        var window = Window(code);
        return window == null ? null : ShopManager.GetShopByName(GameCompat.Get<string>(window, "ShopName"));
    }

    // S1API has no call for the tabs of a shop, so the item names its tab itself.
    private static void ShowUnderTools(string id)
    {
        var item = Registry.GetItem(id)?.TryCast<StorableItemDefinition>();
        if (item == null) { Core.Log.Warning($"fireworks: {id} has no tab in the shop"); return; }
        item.ShopCategories ??= new();
        foreach (var tab in item.ShopCategories) if (tab.Category == EShopCategory.Tools) return;
        item.ShopCategories.Add(new ShopListing.CategoryInstance { Category = EShopCategory.Tools });
    }

    internal static void End()
    {
        foreach (string store in Filled)
        {
            var shop = Find(store);
            // When the map goes, its stores go first.
            if (shop == null) { Core.Log.Msg($"fireworks: {store} is gone already"); continue; }
            int gone = Wares.All.Count(id => shop.RemoveItem(id));
            Core.Log.Msg($"fireworks: {store} put {gone} kinds away");
        }
        Filled.Clear();
    }

#if DEBUG
    /// <summary>Uses the window of a store the way a customer does.</summary>
    internal static string Try(string[] words)
    {
        string store = words.Contains("dan") ? Stores[1] : Stores[0];
        ShopInterface? window = Window(store);
        switch (Debugging.DevConsole.Arg(words, 0))
        {
            case "open":
                if (window == null) return store + " is missing";
                window.Open();
                window.CategorySelected(EShopCategory.Tools);
                break;
            case "buy":
                var listing = window?.GetListing(Debugging.DevConsole.Arg(words, 1));
                if (window == null || listing == null) return store + " does not sell it";
                window.Cart.AddItem(listing, (int)Debugging.DevConsole.Number(words, 2, 1f));
                float price = window.Cart.GetPriceSum();
                window.Cart.Buy();
                return $"bought {listing.Item.Name} at {store} for {price}";
            case "close": window?.Close(); break;
        }
        return string.Join("; ", Stores.Select(name =>
        {
            var shop = Find(name);
            return shop == null ? name + ": missing" : $"{name}: {Wares.All.Count(shop.HasItem)} of {Wares.All.Length}";
        }));
    }
#endif
}
