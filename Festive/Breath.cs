using Il2CppScheduleOne.NPCs;
using WhiteChristmas.Snow;
using GameAvatar = Il2CppScheduleOne.AvatarFramework.Avatar;

namespace WhiteChristmas.Festive;

/// <summary>A few particle systems of one prefab that are played again and again, so frequent effects make no garbage.</summary>
internal sealed class PuffPool
{
    private sealed class Item
    {
        internal GameObject Go = null!;
        internal ParticleSystem System = null!;
        internal float Free;
    }

    private readonly string _prefab;
    private readonly int _most;
    private readonly float _seconds;
    private readonly List<Item> _items = new();

    internal PuffPool(string prefab, int most, float seconds) { _prefab = prefab; _most = most; _seconds = seconds; }

    /// <summary>Plays one burst and gives what it comes from; does nothing while all systems are busy.</summary>
    internal Transform? Play(Vector3 at, Vector3 direction, float scale)
    {
        _items.RemoveAll(i => i.Go == null);
        Item? item = null;
        foreach (var i in _items)
            if (Time.time >= i.Free) { item = i; break; }
        bool fresh = item == null;
        if (fresh)
        {
            if (_items.Count >= _most) return null;
            var go = Object.Instantiate(Bundle.Prefab(_prefab), at, Quaternion.LookRotation(direction));
            item = new Item { Go = go, System = go.GetComponent<ParticleSystem>() };
            _items.Add(item);
        }
        item!.Go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(direction));
        item.Go.transform.localScale = Vector3.one * scale;
        item.Free = Time.time + _seconds;
        // A new system plays on its own.
        if (!fresh) item.System.Play(true);
        return item.Go.transform;
    }

    internal void Clear()
    {
        foreach (var i in _items) if (i.Go != null) Object.Destroy(i.Go);
        _items.Clear();
    }
}

/// <summary>Breath clouds in front of the mouths of everybody outdoors near the camera, and one of your own.</summary>
internal static class Breath
{
    private const float Range = 14f, ScanSeconds = 0.5f, BlowSeconds = 0.55f;

    private sealed class Breather
    {
        internal GameAvatar? Avatar;
        internal NPC? Npc;
        internal Player? Player;
        internal Vector3 Last;
        internal float Next, LastAt, Speed;
        internal bool Seen;
        internal Transform? Cloud;
        internal float Blows;
    }

    private static readonly Dictionary<int, Breather> All = new();
    private static readonly PuffPool Pool = new("Breath", 16, 2.6f);
    private static float _nextScan;

    internal static void Begin() => _nextScan = 0;

    internal static void Tick()
    {
        if (Time.time >= _nextScan) { _nextScan = Time.time + ScanSeconds; Scan(); }
        foreach (var b in All.Values)
        {
            if (Time.time >= b.Next) Breathe(b);
            // Whoever walks takes the mouth along while it still blows.
            if (b.Cloud == null) continue;
            if (Time.time < b.Blows && Mouth(b, out Vector3 at, out Vector3 to, out _)) b.Cloud.SetPositionAndRotation(at, Quaternion.LookRotation(to));
            else b.Cloud = null;
        }
    }

    private static void Scan()
    {
        Vector3 cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        foreach (var b in All.Values) b.Seen = false;
        var npcs = NPCManager.NPCRegistry;
        for (int i = 0; npcs != null && i < npcs.Count; i++)
        {
            var n = npcs[i];
            if (n != null && n.gameObject.activeInHierarchy && n.Avatar != null) Keep(n.transform, cam, n, null, n.Avatar);
        }
        var players = Player.PlayerList;
        for (int i = 0; players != null && i < players.Count; i++)
        {
            var p = players[i];
            if (p != null) Keep(p.transform, cam, null, p, p.Avatar);
        }
        foreach (int id in All.Where(p => !p.Value.Seen).Select(p => p.Key).ToList()) All.Remove(id);
    }

    private static void Keep(Transform body, Vector3 cam, NPC? npc, Player? player, GameAvatar? avatar)
    {
        Vector3 at = body.position;
        if ((at - cam).sqrMagnitude > Range * Range) return;
        int id = body.GetInstanceID();
        if (!All.TryGetValue(id, out var b))
            All[id] = b = new Breather { Npc = npc, Player = player, Avatar = avatar, Last = at, LastAt = Time.time, Next = Time.time + Random.Range(0.3f, 3.5f) };
        else if (Time.time > b.LastAt)
        {
            b.Speed = (at - b.Last).magnitude / (Time.time - b.LastAt);
            b.Last = at;
            b.LastAt = Time.time;
        }
        b.Seen = true;
    }

    private static void Breathe(Breather b)
    {
        float run = Mathf.Clamp01((b.Speed - 2f) / 3f);
        b.Next = Time.time + Mathf.Lerp(Random.Range(2.5f, 4f), Random.Range(1f, 1.4f), run);

        if (!Mouth(b, out Vector3 at, out Vector3 to, out float size)) return;
        b.Cloud = Pool.Play(at, to, size);
        b.Blows = Time.time + BlowSeconds;
    }

    /// <summary>Where the breath leaves and where to; false for everybody whose breath nobody would see.</summary>
    private static bool Mouth(Breather b, out Vector3 at, out Vector3 to, out float size)
    {
        at = to = default;
        size = 1f;
        if (b.Player != null && b.Player == Player.Local)
        {
            if (b.Player.CurrentVehicle != null) return false;
            var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
            if (!Tracks.UnderOpenSky(cam.position + Vector3.down)) return false;
            at = cam.position + cam.forward * 0.6f - cam.up * 0.17f;
            to = cam.forward + cam.up * 0.08f;
            size = 1.5f;
            return true;
        }
        if (b.Npc != null && (b.Npc.IsInVehicle || b.Npc.isInBuilding)) return false;
        if (b.Player != null && b.Player.CurrentVehicle != null) return false;
        var avatar = b.Avatar;
        if (avatar == null || avatar.IsCulled || avatar.Effects == null) return false;
        var head = avatar.Effects.HeadBone;
        if (head == null || !Tracks.UnderOpenSky(avatar.transform.position)) return false;
        Vector3 forward = avatar.transform.forward;
        // Fast walkers would run into their own cloud, so it starts further ahead of them.
        at = head.position + Vector3.up * 0.04f + forward * (0.15f + Mathf.Clamp(b.Speed, 0f, 5f) * 0.06f);
        to = forward + Vector3.down * 0.15f;
        return true;
    }

#if DEBUG
    /// <summary>Lets everybody around breathe out at once and tells where the closest face is and where it looks.</summary>
    internal static string Now()
    {
        foreach (var b in All.Values) Breathe(b);
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        var head = All.Values.Where(b => b.Npc != null && b.Avatar?.Effects?.HeadBone != null && !b.Npc.isInBuilding).OrderBy(b => (b.Last - cam).sqrMagnitude).FirstOrDefault();
        if (head == null) return $"{All.Count} breathe, no NPC";
        Vector3 at = head.Avatar!.Effects.HeadBone.position, to = head.Avatar.transform.forward;
        return FormattableString.Invariant($"{All.Count} breathe, face {at.x:0.00} {at.y:0.00} {at.z:0.00} looks {to.x:0.00} {to.z:0.00}");
    }
#endif

    internal static void End()
    {
        All.Clear();
        Pool.Clear();
    }
}
