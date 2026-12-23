using DooDesch.Compat;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Product;
using Il2CppScheduleOne.Product.Packaging;

namespace WhiteChristmas.Gifts;

/// <summary>Host only: what happens under the tree over a night.</summary>
internal static class GiftMorning
{
    internal const int Cap = 24;
    private const int MostUnits = 8;
    // Share of the weekly spend a gift is worth, from relationship 0 to 5.
    private const float LowShare = 0.05f, HighShare = 0.10f;
    // A single unit dearer than this share of the weekly spend is too much to give away.
    private const float DearestUnitShare = 0.25f;
    private const float ValuePerRelationPoint = 500f, LeastRelation = 0.02f, MostRelation = 0.5f;
    private static readonly string[] JunkIds = { "cuke", "donut", "banana", "paracetamol", "mouthwash", "energydrink" };

    internal static int Today => NetworkSingleton<TimeManager>.Instance.ElapsedDays;

    /// <summary>Runs the night. Without <paramref name="force"/> it runs once per elapsed day.</summary>
    internal static void Run(bool force)
    {
        if (!Season.Active) { Core.Log.Msg("gifts: no morning, winter is off"); return; }
        var state = WhiteChristmasGiftSave.Data;
        int day = Today;
        if (!force && day <= state.LastMorningDay) { Core.Log.Msg($"gifts: day {day} already had its morning"); return; }
        state.LastMorningDay = day;
        DealerCuts.Poll();
        var customers = Unlocked();
        HandOut(state, customers);
        DealerGifts(state, day);
        Friends.Lay(state, day);
        LayBell(state, day);
        CustomerGifts(state, day, customers);
        Core.Log.Msg($"gifts: morning of day {day} done, {state.Gifts.Count} gift(s) under the tree");
    }

    /// <summary>The golden gift with the bell that calls Santa: one a day, on top of the others. An unopened one stays the only one.</summary>
    internal static void LayBell(WhiteChristmasGiftSave.State state, int day)
    {
        if (!Options.Santa || !Season.Active || state.BellDay == day) return;
        state.BellDay = day;
        if (state.Gifts.Any(g => g.ItemId == Fireworks.Wares.Bell)) { Core.Log.Msg("gifts: yesterday's bell still lies under the tree"); return; }
        Add(state, new Gift { Kind = GiftKind.Friend, From = "Santa", Day = day, ItemId = Fireworks.Wares.Bell, Quantity = 1, Value = 1000f });
    }

    /// <summary>Removes the oldest customer gift laid before <paramref name="before"/>.</summary>
    internal static bool MakeRoom(List<Gift> gifts, int before = int.MaxValue)
    {
        var oldest = gifts.Where(g => g.Kind == GiftKind.Customer && g.Day < before).OrderBy(g => g.Day).FirstOrDefault();
        if (oldest == null) return false;
        gifts.Remove(oldest);
        Core.Log.Msg($"gifts: tree full, the gift of {oldest.From} from day {oldest.Day} is gone");
        return true;
    }

    private static List<Customer> Unlocked()
    {
        var result = new List<Customer>();
        var all = Customer.UnlockedCustomers;
        for (int i = 0; i < all.Count; i++)
        {
            var c = all[i];
            if (c != null && c.NPC != null && c.NPC.RelationData != null && c.CustomerData != null) result.Add(c);
        }
        return result;
    }

    private static void HandOut(WhiteChristmasGiftSave.State state, List<Customer> customers)
    {
        foreach (var gift in state.Gifts.Where(g => g.Kind == GiftKind.Player).ToList())
        {
            if (customers.Count == 0) { Core.Log.Msg($"gifts: no unlocked customer, the gift of {gift.From} stays"); continue; }
            var customer = customers[Random.Range(0, customers.Count)];
            float rise = Mathf.Clamp(gift.Value / ValuePerRelationPoint, LeastRelation, MostRelation);
            customer.NPC.RelationData.ChangeRelationship(rise, true);
            state.Gifts.Remove(gift);
            Core.Log.Msg($"gifts: {gift.From}'s {GiftItems.Describe(gift)} went to {GameCompat.NpcFullName(customer.NPC)}, relationship +{rise:0.00}");
        }
    }

    private static void DealerGifts(WhiteChristmasGiftSave.State state, int day)
    {
        foreach (var (id, sum) in state.DealerCuts.ToList())
        {
            float cash = Mathf.Floor(sum);
            if (cash < 1f) continue;
            state.DealerCuts[id] = sum - cash;
            // Cash is never dropped: with no customer gift to remove it joins the dealer's gift, or exceeds the cap.
            if (state.Gifts.Count >= Cap && !MakeRoom(state.Gifts))
            {
                var same = state.Gifts.Find(g => g.Kind == GiftKind.Dealer && g.FromId == id);
                if (same != null)
                {
                    same.Cash += cash;
                    same.Value += cash;
                    Core.Log.Msg($"gifts: {cash} added to the gift of {same.From}, now {same.Cash}");
                    continue;
                }
            }
            Add(state, new Gift { Kind = GiftKind.Dealer, From = DealerCuts.Name(id), FromId = id, Day = day, Cash = cash, Value = cash });
        }
    }

    private static void CustomerGifts(WhiteChristmasGiftSave.State state, int day, List<Customer> customers)
    {
        if (customers.Count == 0) { Core.Log.Msg("gifts: no unlocked customer, no customer gifts"); return; }
        int wanted = Mathf.Min(customers.Count, Mathf.Clamp(2 + customers.Count / 10, 2, 6));
        var products = Products();
        var left = new List<Customer>(customers);
        for (int n = 0; n < wanted; n++)
        {
            var customer = PickGiver(left);
            left.Remove(customer);
            var gift = From(customer, day, products);
            if (gift == null) continue;
            if (state.Gifts.Count >= Cap && !MakeRoom(state.Gifts, day)) { Core.Log.Msg("gifts: tree full, no more customer gifts today"); return; }
            Add(state, gift);
        }
    }

    private static void Add(WhiteChristmasGiftSave.State state, Gift gift)
    {
        gift.Id = Guid.NewGuid().ToString("N");
        state.Gifts.Add(gift);
        Core.Log.Msg($"gifts: {gift.From} left {GiftItems.Describe(gift)}{(gift.Junk ? " (junk)" : "")}, worth {gift.Value:0}");
    }

    private static float Weekly(Customer c) => c.CustomerData.GetAdjustedWeeklySpend(c.NPC.RelationData.RelationDelta / 5f);

    // Better friends and bigger spenders give more often.
    private static Customer PickGiver(List<Customer> from)
    {
        var weights = from.Select(c => 0.2f + c.NPC.RelationData.RelationDelta / 5f + Weekly(c) / 1000f).ToList();
        float roll = Random.value * weights.Sum();
        for (int i = 0; i < from.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0f) return from[i];
        }
        return from[^1];
    }

    private static List<ProductDefinition> Products()
    {
        var result = new Dictionary<string, ProductDefinition>();
        foreach (var list in new[] { ProductManager.DiscoveredProducts, ProductManager.ListedProducts })
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && list[i].ValidPackaging != null && list[i].ValidPackaging.Length > 0) result[list[i].ID] = list[i];
        return result.Values.ToList();
    }

    private static Gift? From(Customer customer, int day, List<ProductDefinition> products)
    {
        float relation = customer.NPC.RelationData.RelationDelta;
        float weekly = Weekly(customer);
        float junkChance = relation < 1.5f || weekly < 300f ? 0.5f : relation < 2.5f ? 0.2f : 0.05f;
        var gift = new Gift { Kind = GiftKind.Customer, From = GameCompat.NpcFullName(customer.NPC), FromId = customer.NPC.ID, Day = day };

        var affordable = products.Where(p => p.MarketValue <= weekly * DearestUnitShare).ToList();
        if (affordable.Count == 0 || Random.value < junkChance) return Junk(gift);

        var liked = Favourites(customer, affordable);
        var pool = liked.Count > 0 && Random.value < 0.7f ? liked : affordable;
        var product = pool[Random.Range(0, pool.Count)];

        float budget = weekly * Mathf.Lerp(LowShare, HighShare, relation / 5f);
        int units = Mathf.Clamp(Mathf.RoundToInt(budget / Mathf.Max(1f, product.MarketValue)), 1, MostUnits);
        // The largest packaging that the units fill, else the smallest there is.
        PackagingDefinition? packaging = null;
        foreach (var p in product.ValidPackaging)
            if (p != null && (packaging == null || (p.Quantity <= units && p.Quantity > packaging.Quantity) || (packaging.Quantity > units && p.Quantity < packaging.Quantity)))
                packaging = p;
        if (packaging == null) { Core.Log.Warning($"gifts: {product.ID} has no usable packaging, {gift.From} gives junk"); return Junk(gift); }

        gift.ItemId = product.ID;
        gift.PackagingId = packaging.ID;
        gift.Quantity = Mathf.Clamp(units / Mathf.Max(1, packaging.Quantity), 1, Mathf.Max(1, product.StackLimit));
        gift.Quality = StandardsMethod.GetCorrespondingQuality(customer.CustomerData.Standards).ToString();
        gift.Value = product.MarketValue * gift.Quantity * packaging.Quantity;
        return gift;
    }

    private static List<ProductDefinition> Favourites(Customer customer, List<ProductDefinition> products)
    {
        var affinities = customer.currentAffinityData?.ProductAffinities;
        if (affinities == null) return new List<ProductDefinition>();
        var score = new Dictionary<EDrugType, float>();
        for (int i = 0; i < affinities.Count; i++) score[affinities[i].DrugType] = affinities[i].Affinity;
        float best = products.Max(p => score.GetValueOrDefault(p.DrugType));
        return products.Where(p => score.GetValueOrDefault(p.DrugType) >= best).ToList();
    }

    // The coal of the stingy: a cheap vanilla item.
    private static Gift? Junk(Gift gift)
    {
        var known = JunkIds.Where(id => GiftItems.Definition(id) != null).ToList();
        if (known.Count == 0) { Core.Log.Warning($"gifts: no junk item exists, {gift.From} gives nothing"); return null; }
        gift.ItemId = known[Random.Range(0, known.Count)];
        gift.Quantity = 1;
        gift.Junk = true;
        gift.Value = GiftItems.Create(gift)?.GetMonetaryValue() ?? 0f;
        return gift;
    }
}
