using DooDesch.Localization;
using Il2CppScheduleOne.Interaction;
using Il2CppScheduleOne.UI;
using Il2CppTMPro;
using WhiteChristmas.Gifts;

namespace WhiteChristmas.Tree;

/// <summary>
/// Every gift of <see cref="GiftService"/> as a parcel in the snow around the tree. A parcel's place follows from the
/// gift's id, so all machines lay them out alike.
/// </summary>
internal static class Parcels
{
    // Long enough for the word that a gift which left the list was opened, on a slow connection too.
    private const float LeaveAfter = 3f, PopSeconds = 0.5f, ShakeSeconds = 0.5f, LidSeconds = 0.9f, RestSeconds = 2.2f, ShrinkSeconds = 0.4f;
    private const float TextSeconds = 3.5f, SnowDepth = 0.05f, Foot = 0.3f, SlotLength = 1.2f;
    private static readonly float[] Rings = { 3.95f, 4.68f, 5.41f };

    private sealed class Parcel
    {
        internal string Id = "", From = "";
        internal int Slot;
        internal GameObject Root = null!;
        internal Wrapping.Box Box;
        internal InteractableObject? Touch;
        internal GameObject? Shimmer;
        internal float Born = -1f, LeaveAt, OpenedAt = -1f, NextPrompt;
        internal bool Burst;
        internal Vector3 LidFrom, LidFly;
    }

    private static readonly Dictionary<string, Parcel> All = new();
    private static readonly HashSet<int> Taken = new();
    private static readonly List<(GameObject Go, float Born)> Words = new();
    private static readonly List<string> Gone = new();
    private static bool _heard, _listening;
    private static Snow.SnowField.Patch? _heights;

    internal static void Begin()
    {
        _heard = false;
        if (_listening) return;
        _listening = true;
        GiftService.Changed += OnChanged;
        GiftService.Opened += OnOpened;
    }

    internal static void End()
    {
        if (_listening)
        {
            GiftService.Changed -= OnChanged;
            GiftService.Opened -= OnOpened;
            _listening = false;
        }
        foreach (var p in All.Values) Remove(p);
        foreach (var (go, _) in Words) if (go != null) Object.Destroy(go);
        All.Clear();
        Taken.Clear();
        Words.Clear();
        Wrapping.End();
        _heights = null;
    }

    // The first list is what was already lying there; only later gifts pop in.
    private static void OnChanged()
    {
        bool pop = _heard;
        _heard = true;
        Sync(pop);
    }

    internal static void Sync(bool pop)
    {
        if (!BigTree.Standing) return;
        // Colliders of the square also cover its lawns, so the parcels stand on the ground as it is drawn.
        _heights ??= Snow.SnowField.Heights(BigTree.Position, 16f, 256);
        if (_heights == null) return;
        var gifts = GiftService.Current;
        var listed = new HashSet<string>();
        for (int i = 0; i < gifts.Count; i++)
        {
            var gift = gifts[i];
            listed.Add(gift.Id);
            if (All.TryGetValue(gift.Id, out var known)) known.LeaveAt = 0f;
            else Lay(gift, pop);
        }
        foreach (var p in All.Values)
            if (!listed.Contains(p.Id) && p.OpenedAt < 0f && p.LeaveAt <= 0f) p.LeaveAt = Time.time + LeaveAfter;
    }

    private static uint Hash(string id)
    {
        uint h = 2166136261u;
        foreach (char c in id) h = (h ^ c) * 16777619u;
        return h;
    }

    private static Parcel? Lay(Gift gift, bool pop)
    {
        uint hash = Hash(gift.Id);
        if (!Free(hash, out int slot, out Vector3 ground, out Vector3 up, out Vector3 outward))
        {
            Core.Log.Warning($"tree: no room left around the tree for the parcel of {gift.From}");
            return null;
        }
        var root = new GameObject("WhiteChristmas parcel");
        root.transform.position = ground + Vector3.up * SnowDepth;
        // The front with the name tag looks away from the tree, a little askew.
        root.transform.rotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.LookRotation(outward) * Quaternion.Euler(0f, (int)(hash % 33u) - 16, 0f);
        var p = new Parcel { Id = gift.Id, From = gift.From, Slot = slot, Root = root, Box = Wrapping.Wrap(gift, hash, root.transform) };
        Tag(gift, p);
        p.Touch = Make.Touch(p.Box.Body, new Vector3(0f, p.Box.High / 2f, 0f), new Vector3(p.Box.Wide + 0.08f, p.Box.High + 0.14f, p.Box.Deep + 0.08f),
            new Vector3(0f, p.Box.High / 2f + 0.2f, 0f), () => Prompt(p), () => GiftService.Open(p.Id));
        if (gift.Kind != GiftKind.Player)
        {
            p.Shimmer = Object.Instantiate(Bundle.Prefab("GiftShimmer"), root.transform.position + Vector3.up * (p.Box.High + 0.1f), Quaternion.LookRotation(Vector3.up));
            p.Shimmer.transform.localScale = Vector3.one * (gift.ItemId == Fireworks.Wares.Bell ? 1.3f : 0.6f);
        }
        All[p.Id] = p;
        Taken.Add(slot);
        if (pop)
        {
            p.Born = Time.time;
            root.transform.localScale = Vector3.one * 0.01f;
            Effects.Burst("GiftBurst", root.transform.position + Vector3.up * p.Box.High, Vector3.up, 0.5f);
        }
        return p;
    }

    // Searches the rings from the place the id points at for one that is empty and has open ground.
    private static bool Free(uint hash, out int slot, out Vector3 ground, out Vector3 up, out Vector3 outward)
    {
        int total = 0, mask = LayerMask.GetMask("Default", "Terrain");
        foreach (float r in Rings) total += (int)(2f * Mathf.PI * r / SlotLength);
        for (int n = 0; n < total; n++)
        {
            // 7 shares no factor with the number of places, so every one is visited.
            slot = (int)((hash + (uint)n * 7u) % (uint)total);
            if (Taken.Contains(slot)) continue;
            int left = slot, ring = 0;
            while (left >= (int)(2f * Mathf.PI * Rings[ring] / SlotLength)) left -= (int)(2f * Mathf.PI * Rings[ring++] / SlotLength);
            float angle = (left + ring * 0.33f) * Mathf.PI * 2f / (int)(2f * Mathf.PI * Rings[ring] / SlotLength);
            outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            up = Vector3.up;
            var from = BigTree.Position + outward * Rings[ring] + Vector3.up * 2.2f;
            ground = On(BigTree.Position + outward * Rings[ring]);
            // A bench, a post or a hole is no place for a parcel.
            if (ground.y < BigTree.Position.y - 0.6f || ground.y > BigTree.Position.y + 0.45f) continue;
            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 4f, mask, QueryTriggerInteraction.Ignore) && hit.point.y > ground.y + 0.3f) continue;
            var along = Vector3.Cross(Vector3.up, outward);
            Vector3 front = On(ground + outward * Foot), back = On(ground - outward * Foot), right = On(ground + along * Foot), left_ = On(ground - along * Foot);
            up = Vector3.Cross(front - back, right - left_).normalized;
            if (up.y < 0f) up = -up;
            float middle = (front.y + back.y + right.y + left_.y) / 4f;
            // A step runs through this place, or it is too steep.
            if (up.y < 0.96f || Mathf.Abs(middle - ground.y) > 0.06f || Mathf.Abs(front.y + back.y - right.y - left_.y) > 0.12f) continue;
            up = (up + Vector3.up).normalized;
            return true;
        }
        slot = -1;
        ground = outward = Vector3.zero;
        up = Vector3.up;
        return false;
    }

    private static Vector3 On(Vector3 spot) => new(spot.x, _heights!.At(spot), spot.z);

    private static void Tag(Gift gift, Parcel p)
    {
        bool mine = gift.Kind == GiftKind.Player && Player.Local != null && gift.From == Player.Local.PlayerName;
        float wide = p.Box.TagWide, high = Mathf.Min(0.13f, wide * 0.55f);
        var card = Make.Show("tag", p.Box.Body, p.Box.TagAt,
            Wrapping.CardMesh(wide, high), Wrapping.Card, false).transform;
        card.localRotation = Quaternion.Euler(0f, p.Box.TagTurn, 0f) * Quaternion.Euler(0f, 0f, (int)(Hash(gift.Id) % 17u) - 8);
        var text = Text(card, new Vector3(0f, 0f, 0.006f), mine ? L10n.T("From you") : gift.From, new Color(0.16f, 0.07f, 0.05f), 0.42f,
            new Vector2(wide * 0.92f, high * 0.92f));
        // Readable from outside, where the front looks to.
        text.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        text.enableAutoSizing = true;
        text.fontSizeMin = 0.16f;
        text.fontSizeMax = 0.42f;
    }

    internal static TextMeshPro Text(Transform parent, Vector3 at, string content, Color colour, float size, Vector2 area)
    {
        var go = Make.Node("text", parent, at);
        var text = go.AddComponent<TextMeshPro>();
        if (Singleton<HUD>.InstanceExists) text.font = Singleton<HUD>.Instance.selectedItemLabel.font;
        else Core.Log.Warning("tree: no HUD font yet, the name tags use the default font");
        text.fontSize = size;
        text.color = colour;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = area;
        text.text = content;
        return text;
    }

    private static void Prompt(Parcel p)
    {
        if (p.Touch == null || Time.unscaledTime < p.NextPrompt) return;
        // Checking a gift builds its item, so not every frame.
        p.NextPrompt = Time.unscaledTime + 0.25f;
        bool can = GiftService.CanOpen(p.Id, out string reason);
        p.Touch.SetMessage(can ? string.Format(L10n.T("Open gift from {0}"), p.From) : reason);
        p.Touch.SetInteractableState(can ? InteractableObject.EInteractableState.Default : InteractableObject.EInteractableState.Invalid);
    }

    // Raised on every machine once the opener has the contents.
    private static void OnOpened(Gift gift, bool mine)
    {
        if (!BigTree.Standing) return;
        if (!All.TryGetValue(gift.Id, out var p) && _heights != null) p = Lay(gift, false);
        if (mine && gift.Friend.Length > 0) Note.Show(gift.Friend, ShakeSeconds + 1.1f);
        if (p == null || p.OpenedAt >= 0f) return;
        p.OpenedAt = Time.time;
        p.LeaveAt = 0f;
        p.Born = -1f;
        p.Root.transform.localScale = Vector3.one;
        Quiet(p);
        Sounds.Play("rustle", p.Root.transform.position, 0.9f);
        p.LidFrom = p.Box.Lid.localPosition;
        uint hash = Hash(p.Id);
        p.LidFly = new Vector3((hash % 100u) / 100f - 0.5f, 1.6f, -0.5f - (hash % 37u) / 100f);
        Words.RemoveAll(w => w.Go == null);
        var word = new GameObject("WhiteChristmas gift contents");
        word.transform.position = p.Root.transform.position + Vector3.up * (p.Box.High + 0.35f);
        Text(word.transform, Vector3.zero, GiftService.DescribeContents(gift), new Color(1f, 0.86f, 0.45f), 1.6f, new Vector2(3f, 0.5f));
        word.SetActive(false);
        Words.Add((word, Time.time + ShakeSeconds));
    }

    private static void Quiet(Parcel p)
    {
        if (p.Touch != null) Object.Destroy(p.Touch.gameObject);
        if (p.Shimmer != null) Object.Destroy(p.Shimmer);
        p.Touch = null;
        p.Shimmer = null;
    }

    private static void Remove(Parcel p)
    {
        Quiet(p);
        if (p.Root != null) Object.Destroy(p.Root);
        Taken.Remove(p.Slot);
    }

    internal static void Tick()
    {
        float now = Time.time;
        if (_heights == null && Snow.SnowField.Ready) Sync(false);
        Gone.Clear();
        foreach (var p in All.Values)
        {
            if (p.Born >= 0f)
            {
                float s = Mathf.Clamp01((now - p.Born) / PopSeconds), back = s - 1f;
                // Overshoots and settles.
                p.Root.transform.localScale = Vector3.one * Mathf.Max(0.01f, 1f + 3.2f * back * back * back + 2.2f * back * back);
                if (s >= 1f) p.Born = -1f;
            }
            if (p.OpenedAt >= 0f) { if (Opening(p, now - p.OpenedAt)) Gone.Add(p.Id); }
            else if (p.LeaveAt > 0f && now > p.LeaveAt) Gone.Add(p.Id);
        }
        foreach (string id in Gone)
        {
            Remove(All[id]);
            All.Remove(id);
        }
        Float(now);
    }

    // Shake, then the lid flies off, then the box sinks away. True when it is over.
    private static bool Opening(Parcel p, float since)
    {
        if (since < ShakeSeconds)
        {
            float strength = 3f + 9f * since / ShakeSeconds;
            p.Box.Body.localRotation = Quaternion.Euler(Mathf.Sin(since * 47f) * strength * 0.5f, 0f, Mathf.Sin(since * 61f) * strength);
            return false;
        }
        if (!p.Burst)
        {
            p.Burst = true;
            p.Box.Body.localRotation = Quaternion.identity;
            var top = p.Root.transform.position + Vector3.up * p.Box.High;
            Effects.Burst("GiftBurst", top, Vector3.up);
            Sounds.Play("gift", top);
        }
        float t = since - ShakeSeconds;
        if (p.Box.Lid != null && p.Box.Lid.gameObject.activeSelf)
        {
            p.Box.Lid.localPosition = p.LidFrom + p.LidFly * t + Vector3.down * (2.4f * t * t);
            p.Box.Lid.localRotation = Quaternion.Euler(-290f * t, 80f * t, 140f * t);
            if (t > LidSeconds) p.Box.Lid.gameObject.SetActive(false);
        }
        float shrink = (t - RestSeconds) / ShrinkSeconds;
        if (shrink > 0f) p.Root.transform.localScale = Vector3.one * Mathf.Max(0.01f, 1f - shrink);
        return shrink >= 1f;
    }

    // The contents rise over the parcel and face the camera.
    private static void Float(float now)
    {
        for (int i = Words.Count - 1; i >= 0; i--)
        {
            var (go, born) = Words[i];
            if (go == null || now - born > TextSeconds)
            {
                if (go != null) Object.Destroy(go);
                Words.RemoveAt(i);
                continue;
            }
            if (now < born) continue;
            if (!go.activeSelf) go.SetActive(true);
            var at = go.transform.position + Vector3.up * (0.22f * Time.deltaTime);
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(at - PlayerSingleton<PlayerCamera>.Instance.transform.position);
        }
    }

#if DEBUG
    internal static void Describe()
    {
        Debugging.DevConsole.Say($"{All.Count} parcel(s) for {GiftService.Current.Count} gift(s)");
        foreach (var p in All.Values)
            Debugging.DevConsole.Say($"  {p.Id[..Math.Min(8, p.Id.Length)]} from {p.From} at {p.Root.transform.position}, place {p.Slot}, " +
                $"{p.Box.Wide:0.00} x {p.Box.High:0.00} x {p.Box.Deep:0.00} m{(p.OpenedAt >= 0f ? ", opening" : p.LeaveAt > 0f ? ", leaving" : "")}");
    }
#endif
}
