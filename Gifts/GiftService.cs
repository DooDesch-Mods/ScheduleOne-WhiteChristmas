using DooDesch.Localization;
using Il2CppInterop.Runtime;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.Product;
using WhiteChristmas.Net;

namespace WhiteChristmas.Gifts;

/// <summary>
/// The gifts under the tree. The host owns the state; every machine holds a copy of the list. A gift only leaves one
/// side once the other has it: an opened gift stays in transit until the opener confirms, and a gift a player put
/// down returns to the inventory unless the host takes it.
/// </summary>
internal static class GiftService
{
    private const string List = "gifts.list", OpenRequest = "gifts.open", Give = "gifts.give", Received = "gifts.received",
        Return = "gifts.return", OpenedNotice = "gifts.opened", PutRequest = "gifts.put", PutReply = "gifts.putreply", AddedNotice = "gifts.added";
#if DEBUG
    private const string TestRequest = "gifts.test";
#endif
    private const float AnswerSeconds = 20f;

    private sealed class Notice { public Gift Gift = new(); public int Peer; }
    private sealed class Reply { public string Id = ""; public bool Accepted; public string Reason = ""; }

    private static List<Gift> _view = new();
    private static bool _synced, _published;
    private static int _publishedLoad;
    // Client side: the gift taken out of the inventory that the host has not answered for.
    private static Gift? _putting;
    private static float _putDeadline;
    // Gifts that belong back into this inventory and did not fit yet.
    private static readonly List<Gift> Owed = new();
    private static float _nextRetry;
    // Host side: gift id to (opener, deadline).
    private static readonly Dictionary<string, (int Peer, float Deadline)> Waiting = new();
    private static SleepController? _sleep;
    private static Il2CppSystem.Action? _onSleepEnd;

    internal static IReadOnlyList<Gift> Current => _view;
    internal static event Action? Changed;
    internal static event Action<Gift, bool>? Opened;
    internal static event Action<Gift, bool>? Added;

    private static WhiteChristmasGiftSave.State State => WhiteChristmasGiftSave.Data;

    internal static string DescribeContents(Gift g) => GiftItems.Describe(g);

    internal static void Begin()
    {
        _view = new List<Gift>();
        _synced = _published = false;
        Waiting.Clear();
        DealerCuts.Reset();
        Bus.PeerJoined += SendList;
        Bus.HandleOnHost<string>(OpenRequest, HostOpen);
        Bus.HandleOnHost<string>(Received, HostReceived);
        Bus.HandleOnHost<string>(Return, HostReturn);
        Bus.HandleOnHost<Gift>(PutRequest, HostPut);
        Bus.HandleEverywhere<List<Gift>>(List, gifts =>
        {
            _view = gifts;
            _synced = true;
            RaiseChanged();
        });
        Bus.HandleEverywhere<Gift>(Give, Receive);
        Bus.HandleEverywhere<Notice>(OpenedNotice, n => Raise(Opened, n, "opened"));
        Bus.HandleEverywhere<Notice>(AddedNotice, n => Raise(Added, n, "added"));
        Bus.HandleEverywhere<Reply>(PutReply, Answered);
#if DEBUG
        Commands();
#endif
    }

    internal static void Tick()
    {
        if (_putting != null && Time.realtimeSinceStartup > _putDeadline) TakeBack("the host did not answer");
        if (Owed.Count > 0 && Time.realtimeSinceStartup > _nextRetry)
        {
            _nextRetry = Time.realtimeSinceStartup + 2f;
            Owed.RemoveAll(GiftItems.TryReceive);
        }
        if (!Bus.IsHost) return;
        AttachSleep();
        DealerCuts.Poll();
        foreach (var (id, wait) in Waiting.ToList())
            if (Time.realtimeSinceStartup > wait.Deadline)
            {
                Core.Log.Warning($"gifts: player {wait.Peer} did not confirm gift {id}");
                HostReturn(wait.Peer, id);
            }
        // Before the game is loaded the save is not in yet, and an empty list would stay until the next change.
        var load = LoadManager.Instance;
        if (load == null || !load.IsGameLoaded || load.IsLoading) return;
        if (!_published || _publishedLoad != WhiteChristmasGiftSave.Loads) Publish();
    }

    internal static void End()
    {
        Bus.PeerJoined -= SendList;
        if (_putting != null) TakeBack("the gifts were switched off");
        foreach (var gift in Owed.Where(g => !GiftItems.TryReceive(g)))
            Core.Log.Error($"gifts: could not give {GiftItems.Describe(gift)} back to the player");
        Owed.Clear();
        // Gifts nobody confirmed go back under the tree, so the next save keeps them.
        State.Gifts.AddRange(State.InTransit);
        State.InTransit.Clear();
        Waiting.Clear();
        if (_sleep != null && NetworkSingleton<SleepController>.InstanceExists) _sleep.remove_OnSleepEnd(_onSleepEnd);
        _sleep = null;
        _view = new List<Gift>();
        _synced = false;
        RaiseChanged();
    }

    // The host saves right after this event, so the night's gifts are part of that save.
    private static void AttachSleep()
    {
        if (_sleep != null || !NetworkSingleton<SleepController>.InstanceExists) return;
        _onSleepEnd ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(() =>
        {
            try { if (Bus.IsHost) { GiftMorning.Run(false); Publish(); } }
            catch (Exception e) { Core.Log.Error("gifts: the morning failed: " + e); }
        }));
        _sleep = NetworkSingleton<SleepController>.Instance;
        _sleep.add_OnSleepEnd(_onSleepEnd);
        Core.Log.Msg("gifts: waiting for the night's sleep");
    }

    private static void Publish()
    {
        // The first visit to the tree is no walk for nothing.
        if (!_published && State.Friends.Count == 0) Friends.Lay(State, GiftMorning.Today);
        // A save that already had its morning gets the day's bell on loading.
        if (_publishedLoad != WhiteChristmasGiftSave.Loads || !_published) GiftMorning.LayBell(State, GiftMorning.Today);
        _published = true;
        _publishedLoad = WhiteChristmasGiftSave.Loads;
        Bus.ToEveryone(List, State.Gifts);
    }

    private static void SendList(int peer)
    {
        Bus.ToPeer(peer, List, State.Gifts);
        Core.Log.Msg($"gifts: sent {State.Gifts.Count} gift(s) to player {peer}");
    }

    internal static bool CanOpen(string id, out string reason)
    {
        reason = "";
        var gift = _view.Find(g => g.Id == id);
        if (gift == null) { reason = L10n.T("This gift is gone."); return false; }
        if (gift.Kind == GiftKind.Player) { reason = L10n.T("This gift is for someone else."); return false; }
        var item = gift.Cash > 0f ? null : GiftItems.Create(gift);
        if (item == null && gift.Cash <= 0f) { reason = L10n.T("This gift cannot be opened."); return false; }
        if (!GiftItems.Fits(gift, item)) { reason = L10n.T("Your inventory is full."); return false; }
        return true;
    }

    internal static void Open(string id)
    {
        if (!CanOpen(id, out string reason)) { Core.Log.Msg($"gifts: not opening {id}: {reason}"); return; }
        Bus.ToHost(OpenRequest, id);
    }

    private static void HostOpen(int peer, string id)
    {
        var gift = State.Gifts.Find(g => g.Id == id);
        if (gift == null || gift.Kind == GiftKind.Player)
        {
            Core.Log.Msg($"gifts: player {peer} cannot open {id}, it is {(gift == null ? "gone" : "a player's gift")}");
            return;
        }
        State.Gifts.Remove(gift);
        State.InTransit.Add(gift);
        Waiting[id] = (peer, Time.realtimeSinceStartup + AnswerSeconds);
        Publish();
        Bus.ToPeer(peer, Give, gift);
    }

    private static void Receive(Gift gift)
    {
        bool got = GiftItems.TryReceive(gift);
        Core.Log.Msg($"gifts: {(got ? "received" : "returning")} {GiftItems.Describe(gift)} from {gift.From}");
        Bus.ToHost(got ? Received : Return, gift.Id);
    }

    private static void HostReceived(int peer, string id)
    {
        var gift = State.InTransit.Find(g => g.Id == id);
        if (gift == null) { Core.Log.Warning($"gifts: player {peer} confirmed {id}, which is not in transit"); return; }
        State.InTransit.Remove(gift);
        Waiting.Remove(id);
        Core.Log.Msg($"gifts: player {peer} opened the gift of {gift.From}");
        Bus.ToEveryone(OpenedNotice, new Notice { Gift = gift, Peer = peer });
    }

    private static void HostReturn(int peer, string id)
    {
        Waiting.Remove(id);
        var gift = State.InTransit.Find(g => g.Id == id);
        if (gift == null) { Core.Log.Warning($"gifts: player {peer} returned {id}, which is not in transit"); return; }
        State.InTransit.Remove(gift);
        State.Gifts.Add(gift);
        Core.Log.Msg($"gifts: the gift of {gift.From} is back under the tree");
        Publish();
    }

    internal static bool CanPut(out string reason) => Held(out _, out _, out reason);

    private static bool Held(out ItemSlot? slot, out ProductItemInstance? product, out string reason)
    {
        slot = null;
        product = null;
        reason = "";
        if (!_synced) { reason = L10n.T("The tree is not ready."); return false; }
        if (_putting != null) { reason = L10n.T("Your last gift is still on its way."); return false; }
        if (PlayerSingleton<PlayerInventory>.InstanceExists) slot = PlayerSingleton<PlayerInventory>.Instance.equippedSlot;
        product = slot?.ItemInstance?.TryCast<ProductItemInstance>();
        if (product == null || product.AppliedPackaging == null) { reason = L10n.T("Hold a packaged product."); return false; }
        if (slot!.IsLocked || slot.IsRemovalLocked) { reason = L10n.T("This item is locked."); return false; }
        if (_view.Count >= GiftMorning.Cap && !_view.Any(g => g.Kind == GiftKind.Customer)) { reason = L10n.T("There is no room under the tree."); return false; }
        return true;
    }

    internal static void PutHeld(bool wholeStack)
    {
        if (!Held(out var slot, out var product, out string reason)) { Core.Log.Msg("gifts: not putting anything down: " + reason); return; }
        int quantity = wholeStack ? product!.Quantity : 1;
        var gift = new Gift
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = GiftKind.Player,
            From = Player.Local.PlayerName,
            ItemId = product!.ID,
            PackagingId = product.AppliedPackaging.ID,
            Quality = product.Quality.ToString(),
            Quantity = quantity,
        };
        int before = slot!.Quantity;
        slot.ChangeQuantity(-quantity, false);
        if (slot.Quantity != before - quantity) { Core.Log.Warning("gifts: the held item could not be taken out of the slot"); return; }
        _putting = gift;
        _putDeadline = Time.realtimeSinceStartup + AnswerSeconds;
        Core.Log.Msg($"gifts: putting {GiftItems.Describe(gift)} under the tree");
        if (!Bus.ToHost(PutRequest, gift)) TakeBack("there is no connection to the host");
    }

    private static void HostPut(int peer, Gift gift)
    {
        var item = GiftItems.Create(gift);
        string refusal = "";
        if (!Season.Active) refusal = "winter is off";
        else if (item == null) refusal = "the host does not know this item";
        else if (State.Gifts.Count >= GiftMorning.Cap && !GiftMorning.MakeRoom(State.Gifts)) refusal = "the tree is full";
        if (refusal.Length == 0)
        {
            gift.Kind = GiftKind.Player;
            gift.FromId = peer.ToString();
            gift.Day = GiftMorning.Today;
            gift.Cash = 0f;
            gift.Value = item!.GetMonetaryValue();
            State.Gifts.Add(gift);
            Core.Log.Msg($"gifts: {gift.From} put {GiftItems.Describe(gift)} under the tree, worth {gift.Value:0}");
        }
        else Core.Log.Msg($"gifts: refused the gift of {gift.From}: {refusal}");
        Bus.ToPeer(peer, PutReply, new Reply { Id = gift.Id, Accepted = refusal.Length == 0, Reason = refusal });
        if (refusal.Length > 0) return;
        Publish();
        Bus.ToEveryone(AddedNotice, new Notice { Gift = gift, Peer = peer });
    }

    private static void Answered(Reply reply)
    {
        if (_putting == null || _putting.Id != reply.Id) { Core.Log.Warning($"gifts: late answer for {reply.Id}, accepted: {reply.Accepted}"); return; }
        if (reply.Accepted) _putting = null;
        else TakeBack(reply.Reason);
    }

    private static void TakeBack(string why)
    {
        var gift = _putting!;
        _putting = null;
        Core.Log.Warning($"gifts: {GiftItems.Describe(gift)} goes back to the inventory, {why}");
        if (!GiftItems.TryReceive(gift)) Owed.Add(gift);
    }

    private static void RaiseChanged()
    {
        try { Changed?.Invoke(); }
        catch (Exception e) { Core.Log.Error("gifts: a listener of Changed failed: " + e); }
    }

    private static void Raise(Action<Gift, bool>? listeners, Notice n, string what)
    {
        try { listeners?.Invoke(n.Gift, n.Peer == Bus.LocalPeer); }
        catch (Exception e) { Core.Log.Error($"gifts: a listener of {what} failed: {e}"); }
    }

#if DEBUG
    private static void Commands()
    {
        Debugging.DevConsole.Add("gifts", "lists the gifts under the tree", _ =>
        {
            Debugging.DevConsole.Say($"{_view.Count} gift(s)");
            for (int i = 0; i < _view.Count; i++)
                Debugging.DevConsole.Say($"{i}: {_view[i].Kind} from {_view[i].From}, day {_view[i].Day}: {DescribeContents(_view[i])}{(_view[i].Junk ? " (junk)" : "")}");
            if (Bus.IsHost)
                foreach (var (id, sum) in State.DealerCuts) Debugging.DevConsole.Say($"saved up by {DealerCuts.Name(id)}: {sum:0.00}");
        });
        Debugging.DevConsole.Add("giftmorning", "runs the morning now (host)", _ =>
        {
            if (!Bus.IsHost) { Debugging.DevConsole.Say("only the host can run the morning"); return; }
            GiftMorning.Run(true);
            Publish();
        });
        Debugging.DevConsole.Add("giftopen", "<index> opens a gift", a =>
        {
            int i = (int)Debugging.DevConsole.Number(a, 0, -1f);
            if (i < 0 || i >= _view.Count) { Debugging.DevConsole.Say("no gift with that index"); return; }
            Open(_view[i].Id);
        });
        Debugging.DevConsole.Add("giftput", "[one] puts the held product under the tree", a => PutHeld(Debugging.DevConsole.Arg(a, 0) != "one"));
        Bus.HandleOnHost<int>(TestRequest, (peer, n) => TestGifts(n));
        Debugging.DevConsole.Add("gifttest", "<n> asks the host for n random gifts", a =>
            Bus.ToHost(TestRequest, Mathf.Clamp((int)Debugging.DevConsole.Number(a, 0, 6f), 1, GiftMorning.Cap)));
        Debugging.DevConsole.Add("hold", "<item id> takes that item from the bar into the hand", a =>
        {
            var bag = PlayerSingleton<PlayerInventory>.Instance;
            foreach (var slot in bag.hotbarSlots)
                if (slot.ItemInstance?.ID == Debugging.DevConsole.Arg(a, 0)) { bag.Equip(slot); Debugging.DevConsole.Say("holding " + slot.ItemInstance.Name); return; }
            Debugging.DevConsole.Say("there is no such item in the bar");
        });
        Debugging.DevConsole.Add("giftcard", "<name> reads the card of a person's gift, off puts it away", a => { if (Debugging.DevConsole.Arg(a, 0) == "off") Tree.Note.End(); else Tree.Note.Show(string.Join(" ", a), 0f); });
        Debugging.DevConsole.Add("giftfriend", "<name> lays the gift of that person again (host)", a =>
        {
            State.Friends.Remove(string.Join(" ", a));
            Friends.Lay(State, GiftMorning.Today);
            Publish();
        });
        Debugging.DevConsole.Add("bag", "lists the bar", _ => Debugging.DevConsole.Say("bar: " + string.Join(", ",
            Enumerable.Range(0, PlayerSingleton<PlayerInventory>.Instance.hotbarSlots.Count).Select(i => PlayerSingleton<PlayerInventory>.Instance.hotbarSlots[i])
                .Select(s => s.ItemInstance == null ? "-" : $"{s.ItemInstance.ID} x{s.Quantity}"))));
        Debugging.DevConsole.Add("hang", "<name> hangs that person's letter on the nearest wall you own", a => Debugging.DevConsole.Say(Letters.Hang(string.Join(" ", a))));
        Debugging.DevConsole.Add("letters", "lists the letters on walls", _ => Debugging.DevConsole.Say("hanging: " + Letters.Hanging()));
        Debugging.DevConsole.Add("giftclear", "removes all gifts (host)", _ =>
        {
            if (!Bus.IsHost) { Debugging.DevConsole.Say("only the host can clear the tree"); return; }
            Debugging.DevConsole.Say($"removed {State.Gifts.Count} gift(s)");
            State.Gifts.Clear();
            Publish();
        });
    }

    // Gifts of every kind and size with no night in between; the cash ones are real money when opened.
    private static void TestGifts(int count)
    {
        string[] names = { "Test Kyle", "Test Austin", "Test Beth", "Test Mrs. Ming" };
        string[] items = { "cuke", "donut", "banana", "energydrink" };
        int made = 0;
        for (; made < count && State.Gifts.Count < GiftMorning.Cap; made++)
        {
            int kind = Random.Range(0, 4);
            float cash = kind == 1 ? Random.Range(20, 400) : 0f;
            State.Gifts.Add(new Gift
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = kind == 1 ? GiftKind.Dealer : kind == 2 ? GiftKind.Player : GiftKind.Customer,
                From = kind == 2 ? Player.Local.PlayerName : names[Random.Range(0, names.Length)],
                Day = GiftMorning.Today,
                ItemId = cash > 0f ? "" : items[Random.Range(0, items.Length)],
                Quantity = cash > 0f ? 0 : 1,
                Cash = cash,
                Junk = kind == 3,
                Value = cash > 0f ? cash : kind == 3 ? 5f : Mathf.Pow(10f, Random.Range(1f, 3.5f)),
            });
        }
        Publish();
        Debugging.DevConsole.Say($"made {made} test gift(s), {State.Gifts.Count} under the tree");
    }
#endif
}
