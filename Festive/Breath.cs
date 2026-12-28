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
    private const float Range = 14f, ScanSeconds = 0.5f;

    private sealed class Breather
    {
        internal GameAvatar? Avatar;
        internal NPC? Npc;
        internal Player? Player;
        internal Vector3 Last;
        internal float Next, LastAt, Speed;
        internal bool Seen;
        internal Transform Body = null!;
    }

    private static readonly Dictionary<int, Breather> All = new();
    private static readonly PuffPool Pool = new("Breath", 16, 2.6f);
    private static float _nextScan;
    // A cloud moves with the body that blew it, so that nobody walks into their own breath; turning or looking around
    // does not swing it.
    private static readonly PuffPool Own = new("BreathOwn", 4, 2.6f);
    private static readonly List<(Transform Cloud, Transform Body, Vector3 At, Vector3 From, float Until)> Carried = new();
    private const float OwnScale = 0.7f, CarrySeconds = 2.6f;

    /// <summary>A breath from the player's own mouth, just below the eyes.</summary>
    internal static void BlowOwn()
    {
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
        Vector3 at = cam.position + cam.forward * 0.11f - cam.up * 0.11f;
        Carry(Own.Play(at, cam.forward - cam.up * 0.12f, OwnScale), Player.Local.transform, at);
    }

    private static void Carry(Transform? cloud, Transform body, Vector3 at)
    {
        if (cloud == null) return;
        Carried.RemoveAll(c => c.Cloud == cloud);
        Carried.Add((cloud, body, at, body.position, Time.time + CarrySeconds));
    }

    private static void MoveCarried()
    {
        for (int i = Carried.Count - 1; i >= 0; i--)
        {
            var c = Carried[i];
            if (c.Cloud == null || c.Body == null || Time.time >= c.Until) Carried.RemoveAt(i);
            else c.Cloud.position = c.At + (c.Body.position - c.From);
        }
    }

    internal static void Begin() => _nextScan = 0;

    internal static void Tick()
    {
        if (Time.time >= _nextScan) { _nextScan = Time.time + ScanSeconds; Scan(); }
        foreach (var b in All.Values)
            if (Time.time >= b.Next) Breathe(b);
#if DEBUG
        if (Time.time < _holdUntil && Time.time >= _holdNext)
        {
            _holdNext = Time.time + 0.6f;
            foreach (var b in All.Values) Breathe(b);
        }
#endif
        MoveCarried();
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
        b.Body = body;
        b.Seen = true;
    }

    private static void Breathe(Breather b)
    {
        float run = Mathf.Clamp01((b.Speed - 2f) / 3f);
        b.Next = Time.time + Mathf.Lerp(Random.Range(2.5f, 4f), Random.Range(1f, 1.4f), run);

        if (!Mouth(b, out Vector3 at, out Vector3 to, out float size)) return;
        if (b.Player != null && b.Player == Player.Local) { BlowOwn(); return; }
        if (b.Body != null) Carry(Pool.Play(at, to, size), b.Body, at);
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
            return true;
        }
        if (b.Npc != null && (b.Npc.IsInVehicle || b.Npc.isInBuilding)) return false;
        if (b.Player != null && b.Player.CurrentVehicle != null) return false;
        var avatar = b.Avatar;
        if (avatar == null || avatar.IsCulled || avatar.Effects == null) return false;
        var head = avatar.Effects.HeadBone;
        if (head == null || !Tracks.UnderOpenSky(avatar.transform.position)) return false;
        Vector3 forward = avatar.transform.forward;
        at = head.position + Vector3.up * 0.04f + forward * 0.15f;
        to = forward + Vector3.down * 0.15f;
        return true;
    }

#if DEBUG
    private static float _holdUntil, _holdNext;

    /// <summary>Keeps everybody around breathing without a break, so that any picture shows the clouds.</summary>
    internal static void Hold(float seconds) => _holdUntil = Time.time + seconds;

    /// <summary>Lets everybody around breathe out at once and tells where the closest face is and where it looks.</summary>
    internal static string Now()
    {
        foreach (var b in All.Values) Breathe(b);
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform.position;
        var head = All.Values.Where(b => b.Npc != null && b.Avatar?.Effects?.HeadBone != null && !b.Npc.isInBuilding).OrderBy(b => b.Speed > 0.5f ? 0 : 1).ThenBy(b => (b.Last - cam).sqrMagnitude).FirstOrDefault();
        if (head == null) return $"{All.Count} breathe, no NPC";
        Vector3 at = head.Avatar!.Effects.HeadBone.position, to = head.Avatar.transform.forward;
        return FormattableString.Invariant($"{All.Count} breathe, face {at.x:0.00} {at.y:0.00} {at.z:0.00} looks {to.x:0.00} {to.z:0.00} walks {head.Speed:0.0}");
    }
#endif

    internal static void End()
    {
        All.Clear();
        Carried.Clear();
        Pool.Clear();
        Own.Clear();
    }
}
