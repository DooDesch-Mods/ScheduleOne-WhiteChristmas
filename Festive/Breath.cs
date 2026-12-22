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

    /// <summary>Plays one burst; does nothing while all systems are busy.</summary>
    internal void Play(Vector3 at, Vector3 direction, float scale)
    {
        _items.RemoveAll(i => i.Go == null);
        Item? item = null;
        foreach (var i in _items)
            if (Time.time >= i.Free) { item = i; break; }
        bool fresh = item == null;
        if (fresh)
        {
            if (_items.Count >= _most) return;
            var go = Object.Instantiate(Bundle.Prefab(_prefab), at, Quaternion.LookRotation(direction));
            item = new Item { Go = go, System = go.GetComponent<ParticleSystem>() };
            _items.Add(item);
        }
        item!.Go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(direction));
        item.Go.transform.localScale = Vector3.one * scale;
        item.Free = Time.time + _seconds;
        // A new system plays on its own.
        if (!fresh) item.System.Play(true);
    }

    internal void Clear()
    {
        foreach (var i in _items) if (i.Go != null) Object.Destroy(i.Go);
        _items.Clear();
    }
}

/// <summary>Breath clouds in front of the mouths of everybody outdoors near the camera, and a faint one of your own.</summary>
internal static class Breath
{
    private const float Range = 14f, ScanSeconds = 0.5f;

    private sealed class Breather
    {
        internal GameAvatar? Avatar;
        internal NPC? Npc;
        internal Player? Player;
        internal Vector3 Last;
        internal float Next, LastAt, Speed;
        internal bool Seen;
    }

    private static readonly Dictionary<int, Breather> All = new();
    private static readonly PuffPool Pool = new("Breath", 16, 2.6f);
    private static float _nextScan;

    internal static void Begin() => _nextScan = 0;

    internal static void Tick()
    {
        if (Time.time >= _nextScan) { _nextScan = Time.time + ScanSeconds; Scan(); }
        foreach (var b in All.Values)
            if (Time.time >= b.Next) Breathe(b);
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

        if (b.Player != null && b.Player == Player.Local)
        {
            if (b.Player.CurrentVehicle != null) return;
            var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
            if (!Tracks.UnderOpenSky(cam.position + Vector3.down)) return;
            Vector3 mouth = cam.position + cam.forward * 0.5f - cam.up * 0.24f;
            Pool.Play(mouth, cam.forward - cam.up * 0.15f, 0.55f);
            return;
        }
        if (b.Npc != null && (b.Npc.IsInVehicle || b.Npc.isInBuilding)) return;
        if (b.Player != null && b.Player.CurrentVehicle != null) return;
        var avatar = b.Avatar;
        if (avatar == null || avatar.IsCulled || avatar.Effects == null) return;
        var head = avatar.Effects.HeadBone;
        if (head == null || !Tracks.UnderOpenSky(avatar.transform.position)) return;
        Vector3 forward = avatar.transform.forward;
        Pool.Play(head.position + Vector3.up * 0.04f + forward * 0.15f, forward + Vector3.down * 0.25f, 1f);
    }

    internal static void End()
    {
        All.Clear();
        Pool.Clear();
    }
}
