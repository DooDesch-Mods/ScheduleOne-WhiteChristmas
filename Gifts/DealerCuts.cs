using DooDesch.Compat;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.Persistence;

namespace WhiteChristmas.Gifts;

/// <summary>
/// Host only. A dealer's cash grows by payment * (1 - cut) per sale, so the kept share follows from each rise.
/// Watching the cash avoids patching Dealer.SubmitPayment, which IL2CPP may inline.
/// </summary>
internal static class DealerCuts
{
    private static readonly Dictionary<string, float> LastCash = new();

    internal static void Reset() => LastCash.Clear();

    internal static void Poll()
    {
        // While the save loads, the dealers get their stored cash, which is not a sale.
        var load = LoadManager.Instance;
        if (load == null || !load.IsGameLoaded || load.IsLoading) { LastCash.Clear(); return; }
        var dealers = Dealer.AllPlayerDealers;
        for (int i = 0; i < dealers.Count; i++)
        {
            var dealer = dealers[i];
            if (dealer == null) continue;
            string id = dealer.ID;
            if (!dealer.IsRecruited) { LastCash.Remove(id); continue; }
            float cash = dealer.Cash;
            if (LastCash.TryGetValue(id, out float before) && cash > before + 0.01f)
            {
                float cut = dealer.DealerData.SalesCutPercentage;
                if (cut > 0f && cut < 1f)
                {
                    float kept = (cash - before) / (1f - cut) * cut;
                    var sums = WhiteChristmasGiftSave.Data.DealerCuts;
                    sums[id] = sums.GetValueOrDefault(id) + kept;
                    Core.Log.Msg($"gifts: {GameCompat.NpcFullName(dealer)} kept {kept:0.00} of a sale, {sums[id]:0.00} saved up");
                }
                else Core.Log.Warning($"gifts: {GameCompat.NpcFullName(dealer)} has a cut of {cut}, nothing is saved up for a gift");
            }
            LastCash[id] = cash;
        }
    }

    internal static string Name(string id)
    {
        var dealers = Dealer.AllPlayerDealers;
        for (int i = 0; i < dealers.Count; i++)
            if (dealers[i] != null && dealers[i].ID == id) return GameCompat.NpcFullName(dealers[i]);
        return id;
    }
}
