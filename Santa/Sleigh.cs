using Il2CppTMPro;
using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Santa;

/// <summary>The sleigh as every machine draws it: Santa, five reindeer, lights, sparks, bells and what he shouts.</summary>
internal static class Sleigh
{
    internal const float Size = 1.35f;
    private const float WindUp = 0.45f, BubbleSeconds = 3.2f, BellRange = 150f, Reach = 0.35f;
    private const int MostLumps = 14;
    // Metres ahead of the sleigh and to the side, in the size of the model.
    private static readonly Vector2[] Places = { new(-0.62f, 3.7f), new(0.62f, 3.7f), new(-0.62f, 6.3f), new(0.62f, 6.3f), new(0f, 8.8f) };
    private static readonly Vector3 SeatAt = new(0f, 0.81f, -0.05f);

    private sealed class Deer
    {
        internal Transform Root = null!, Body = null!, Head = null!;
        internal readonly Transform[] Upper = new Transform[4], Lower = new Transform[4];
        internal float Phase;
    }

    private static GameObject? _root;
    private static Transform _sleigh = null!, _seat = null!, _sack = null!, _torn = null!;
    private static readonly List<Deer> Team = new();
    private static readonly List<Transform> Straps = new(), Halos = new();
    private static readonly List<GameObject> Lumps = new();
    private static AudioSource? _bells;
    private static GameObject? _smoke;
    private static TextMeshPro? _bubble;
    private static float _bubbleBorn = -100f, _throwAt = -100f, _hitAt = -100f, _look, _nextLaugh;
    private static Vector3 _throwTo;
    private static Material? _glow;
    private static Mesh? _warm, _red;

    internal static bool Flying => _root != null;
    internal static bool Ripped { get; private set; }
    /// <summary>Where the throwing hand is.</summary>
    internal static Vector3 Hand => Figure.Hand(1);
    internal static Vector3 Sack => _sleigh.TransformPoint(new Vector3(0f, 1.8f, -0.95f));
    internal static Vector3 Position => _sleigh.position;

    internal static void Show()
    {
        End();
        _root = new GameObject("WhiteChristmas santa");
        _sleigh = Tree.Make.Node("sleigh", _root.transform, Vector3.zero).transform;
        _sleigh.localScale = Vector3.one * Size;
        Models.Add("sleigh", _sleigh);
        _sack = Models.Add("sack", _sleigh);
        _torn = Models.Add("sack-torn", _sleigh);
        _torn.gameObject.SetActive(false);
        _seat = Tree.Make.Node("seat", _sleigh, SeatAt).transform;
        Figure.Add(_seat);
        for (int i = 0; i < Places.Length; i++) Team.Add(Harness(i == Places.Length - 1, i * 1.7f));
        for (int i = 0; i < 8; i++) Straps.Add(Models.Strap(_root.transform));

        _glow = Bundle.Material("WhiteChristmas/Glow");
        _glow.name = "WhiteChristmas santa glow";
        _glow.SetFloat("_Billboard", 0f);
        _glow.SetFloat("_Intensity", 1.6f);
        _warm = Halo(new Color(1f, 0.62f, 0.22f));
        _red = Halo(new Color(1f, 0.08f, 0.04f));
        foreach (float x in new[] { -0.66f, 0.66f }) Glow(_sleigh, new Vector3(x, 1.37f, 1.5f), 1.5f, _warm);
        Glow(Team[^1].Head, new Vector3(0f, 1.435f, 1.175f) - Models.Pivot("deer-head"), 1.3f, _red);
        // He has to be seen from the street at night.
        Lamp(_sleigh, new Vector3(0f, 2.9f, 1.9f), new Color(1f, 0.78f, 0.5f), 9f, 7f);
        Lamp(_sleigh, new Vector3(0f, -1.6f, 0.6f), new Color(1f, 0.72f, 0.42f), 12f, 7f);
        Lamp(Team[1].Root, new Vector3(-0.6f, -1.1f, 1.5f), new Color(1f, 0.75f, 0.45f), 12f, 7f);
        Lamp(Team[^1].Root, new Vector3(0f, 1.3f, 1.9f), new Color(1f, 0.16f, 0.1f), 8f, 5f);
        foreach (float x in new[] { -0.6f, 0.6f }) Object.Instantiate(Bundle.Prefab("SleighDust"), _sleigh).transform.localPosition = new Vector3(x, 0.1f, -1.6f);
        foreach (var d in Team) Object.Instantiate(Bundle.Prefab("HoofDust"), d.Root).transform.localPosition = new Vector3(0f, 0.1f, -0.3f);

        _bells = Sounds.Source("WhiteChristmas santa bells");
        _bells.transform.SetParent(_root.transform, false);
        _bells.clip = Sounds.Clip("sleigh");
        _bells.loop = true;
        _bells.spatialBlend = 1f;
        _bells.minDistance = 8f;
        _bells.maxDistance = BellRange;
        _bells.dopplerLevel = 0.4f;
        _bells.volume = 0f;
        _bells.Play();
        Ripped = false;
        _nextLaugh = 6f;
    }

    private static Deer Harness(bool first, float phase)
    {
        var d = new Deer { Phase = phase, Root = Tree.Make.Node("reindeer", _root!.transform, Vector3.zero).transform };
        d.Root.localScale = Vector3.one * Size;
        d.Body = Tree.Make.Node("body", d.Root, Vector3.zero).transform;
        Models.Add("deer-body", d.Body);
        d.Head = Models.Add("deer-head", d.Body);
        Models.Add(first ? "deer-rednose" : "deer-nose", d.Head, Models.Pivot("deer-head"), false);
        for (int i = 0; i < 4; i++)
        {
            string leg = i < 2 ? "deer-fore-" : "deer-hind-";
            d.Upper[i] = Models.Add(leg + "upper", d.Body, default, false);
            d.Upper[i].localPosition += Vector3.right * ((i % 2 == 0 ? 1f : -1f) * (i < 2 ? 0.11f : 0.12f));
            d.Lower[i] = Models.Add(leg + "lower", d.Upper[i], Models.Pivot(leg + "upper"), false);
        }
        return d;
    }

    private static Mesh Halo(Color colour)
    {
        var mesh = new Mesh { name = "WhiteChristmas santa halo", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f) };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        mesh.colors = new[] { colour, colour, colour, colour };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        return mesh;
    }

    private static void Glow(Transform parent, Vector3 at, float size, Mesh mesh)
    {
        var halo = Tree.Make.Show("halo", parent, at, mesh, _glow!, false).transform;
        halo.localScale = Vector3.one * size;
        Halos.Add(halo);
    }

    private static void Lamp(Transform parent, Vector3 at, Color colour, float range, float strength)
    {
        var light = Tree.Make.Node("lamp", parent, at).AddComponent<Light>();
        light.type = LightType.Point;
        light.color = colour;
        light.range = range * Size;
        light.intensity = strength;
        light.shadows = LightShadows.None;
    }

    /// <summary>Puts everything where it is at that second of the flight.</summary>
    internal static void Tick(Route route, float t)
    {
        if (_root == null) return;
        Vector3 at = route.At(t);
        float speed = Mathf.Max(4f, route.Velocity(t).magnitude);
        float shaken = Mathf.Clamp01(1f - (t - _hitAt) / 0.9f), wobble = shaken * shaken * Mathf.Sin((t - _hitAt) * 26f);
        _sleigh.SetPositionAndRotation(at, route.Facing(t) * Quaternion.Euler(wobble * 5f + Mathf.Sin(t * 2.1f) * 1.5f, 0f, wobble * 9f));
        for (int i = 0; i < Team.Count; i++)
        {
            float then = t + Places[i].y * Size / speed;
            var facing = route.Facing(then);
            Team[i].Root.SetPositionAndRotation(route.At(then) + facing * new Vector3(Places[i].x * Size, 0.3f, 0f), facing);
        }
        Pose(t);
        Ears(t);
        Talk();
    }

    private static void Pose(float t)
    {
        foreach (var d in Team)
        {
            float beat = t * 11.5f + d.Phase;
            d.Body.localPosition = Vector3.up * (0.07f * Mathf.Sin(beat));
            d.Body.localRotation = Quaternion.Euler(4f * Mathf.Cos(beat), 0f, 0f);
            d.Head.localRotation = Quaternion.Euler(5f * Mathf.Cos(beat + 0.6f), 0f, 0f);
            for (int i = 0; i < 4; i++)
            {
                float leg = beat + (i < 2 ? i * 0.5f : 2.1f + i * 0.5f - 0.5f), bend = Mathf.Max(0f, Mathf.Cos(leg)) * Mathf.Rad2Deg;
                d.Upper[i].localRotation = Quaternion.Euler(-Mathf.Sin(leg) * 36f, 0f, 0f);
                d.Lower[i].localRotation = Quaternion.Euler(i < 2 ? bend * 1.1f : -bend * 0.9f, 0f, 0f);
            }
        }
        Drive(t);

        // Two traces from the sleigh over both pairs to the first reindeer, and the reins.
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? -1f : 1f;
            Vector3 front = _sleigh.TransformPoint(new Vector3(x * 0.42f, 0.85f, 1.25f)), hand = Figure.Hand(side == 0 ? -1 : 1);
            Span(side, front, Flank(side, x, -0.75f));
            Span(2 + side, Flank(side, x, 0.45f), Flank(2 + side, x, -0.75f));
            Span(4 + side, Flank(2 + side, x, 0.45f), Flank(4, x, -0.75f));
            Span(6 + side, hand, Team[side].Body.TransformPoint(new Vector3(x * 0.1f, 1.38f, 0.75f)));
        }
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform.rotation;
        foreach (var halo in Halos) halo.rotation = cam;
    }

    // He drives with both hands and looks at whoever is closest. To throw he lets go with the right hand and turns to the target.
    private static void Drive(float t)
    {
        Vector3 to = _seat.InverseTransformPoint(t < _throwAt + 1f ? _throwTo : Closest(_sleigh.position)) - Vector3.up * 0.85f;
        float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, since = t - _throwAt;
        float throwing = Mathf.Clamp01((since + WindUp) / 0.2f) * Mathf.Clamp01((0.7f - since) / 0.3f);
        // The short way round leads over his front, never through his back.
        _look = Mathf.MoveTowards(_look, want, 260f * Time.deltaTime);
        float down = Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -20f, 34f);
        float beat = Mathf.Sin(t * 11.5f), shaken = Mathf.Clamp01(1f - (t - _hitAt) / 0.9f);

        Vector3 Rein(float side) => _seat.TransformPoint(new Vector3(side * 0.17f, 0.42f + 0.025f * beat, 0.52f + 0.02f * Mathf.Cos(t * 11.5f)));
        Vector3 right = Rein(1f);
        if (throwing > 0f)
        {
            float turned = Mathf.Clamp(_look, -80f, 80f);
            // Back over the shoulder, then forward and through.
            float swing = since < 0f ? Mathf.SmoothStep(0f, 1f, 1f + since / WindUp) : 1f - Mathf.Clamp01(since / 0.16f);
            Vector3 back = new(0.42f, 1.28f, -0.22f), front = new(0.12f, 0.98f, 0.68f);
            Vector3 arc = Vector3.Lerp(front, back, swing) + Vector3.up * (0.22f * Mathf.Sin(Mathf.PI * swing) * (since < 0f ? 0.4f : 1f));
            right = Vector3.Lerp(right, _seat.TransformPoint(Quaternion.Euler(0f, turned, 0f) * arc), throwing);
        }
        Figure.Move(_look, down + 2f * Mathf.Sin(t * 5f), Mathf.Lerp(0.35f, 1f, throwing), 6f + 1.5f * beat - 14f * shaken * shaken, Rein(-1f), right);
    }

    private static Vector3 Flank(int deer, float side, float along) => Team[deer].Body.TransformPoint(new Vector3(side * 0.24f, 0.95f, along));

    private static void Span(int strap, Vector3 from, Vector3 to)
    {
        var way = to - from;
        if (way.sqrMagnitude < 0.0001f) return;
        Straps[strap].SetPositionAndRotation(from, Quaternion.LookRotation(way));
        Straps[strap].localScale = new Vector3(Size, Size, way.magnitude);
    }

    private static Vector3 Closest(Vector3 to)
    {
        Vector3 best = to + Vector3.forward * 10f;
        float near = float.MaxValue;
        var all = Player.PlayerList;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] == null || all[i].Avatar == null) continue;
            Vector3 there = all[i].Avatar.transform.position + Vector3.up * 1.5f;
            if ((there - to).sqrMagnitude >= near) continue;
            near = (there - to).sqrMagnitude;
            best = there;
        }
        return best;
    }

    private static void Ears(float t)
    {
        if (_bells == null) return;
        _bells.transform.position = _sleigh.position;
        _bells.volume = 0.75f * Mathf.Clamp01(t / 4f) * Sounds.GameVolume();
        if (t < _nextLaugh || Ripped) return;
        _nextLaugh = t + 17f;
        if (t > _hitAt + 5f) Sounds.PlayAny("hoho", 2, Mouth, 1f, 1f, 170f);
    }

    private static Vector3 Mouth => Figure.Mouth;

    /// <summary>A ball on its way from one point to the next; true when it meets the sleigh, Santa or a reindeer.</summary>
    internal static bool Meets(Vector3 from, Vector3 to, float radius, out Vector3 where, out bool face)
    {
        where = to;
        face = false;
        if (_root == null || (from - _sleigh.position).sqrMagnitude > 40f * 40f) return false;
        for (int k = 0; k <= 5; k++)
        {
            Vector3 at = Vector3.Lerp(from, to, k / 5f);
            if ((Figure.Head - at).magnitude < 0.55f * Size + radius) { where = at; return face = true; }
            // Generous, as he is quick and high up.
            bool hit = Within(_sleigh, at, new Vector3(0f, 1.25f, 0f), new Vector3(0.95f, 1.25f, 1.8f), radius);
            foreach (var d in Team) hit |= Within(d.Root, at, new Vector3(0f, 1.2f, 0f), new Vector3(0.35f, 1.1f, 1.1f), radius);
            if (!hit) continue;
            where = at;
            return true;
        }
        return false;
    }

    private static bool Within(Transform of, Vector3 at, Vector3 centre, Vector3 half, float radius)
    {
        Vector3 p = of.InverseTransformPoint(at) - centre;
        float more = (Reach + radius) / Size;
        return Mathf.Abs(p.x) < half.x + more && Mathf.Abs(p.y) < half.y + more && Mathf.Abs(p.z) < half.z + more;
    }

    /// <summary>The snow of a ball stays on what it hit.</summary>
    internal static void Stick(Vector3 at, float size)
    {
        if (_root == null) return;
        var lump = Effects.Lump("snow on the sleigh", 0);
        Vector3 inside = _sleigh.InverseTransformPoint(at);
        lump.transform.SetParent(_sleigh, false);
        lump.transform.localPosition = new Vector3(Mathf.Clamp(inside.x, -0.75f, 0.75f), Mathf.Clamp(inside.y, 0.6f, 1.2f), Mathf.Clamp(inside.z, -1.35f, 1.1f));
        lump.transform.localScale = new Vector3(0.17f, 0.12f, 0.17f) * size;
        lump.transform.localRotation = Random.rotation;
        Lumps.Add(lump);
        if (Lumps.Count <= MostLumps) return;
        if (Lumps[0] != null) Object.Destroy(Lumps[0]);
        Lumps.RemoveAt(0);
    }

    /// <summary>He reels from a hit and complains.</summary>
    internal static void Reel(float t, string words, bool face)
    {
        if (_root == null) return;
        _hitAt = t;
        Figure.Feel("Angry", 3f);
        Say(words);
        Sounds.Play(face ? "oof2" : "oof1", Mouth, 1f, Random.Range(0.94f, 1.06f), 150f);
    }

    /// <summary>He lifts the arm so that a piece of coal leaves it at <paramref name="release"/>.</summary>
    internal static void Throw(float release, Vector3 at)
    {
        _throwAt = release;
        _throwTo = at;
    }

    internal static float ThrowLead => WindUp;

    /// <summary>The sack tears; without <paramref name="loud"/> it already is.</summary>
    internal static void Rip(bool loud)
    {
        if (_root == null || Ripped) return;
        Ripped = true;
        _sack.gameObject.SetActive(false);
        _torn.gameObject.SetActive(true);
        _smoke = Object.Instantiate(Bundle.Prefab("SantaSmoke"), _sleigh);
        _smoke.transform.localPosition = new Vector3(0f, 1f, -1.5f);
        if (!loud) return;
        Sounds.Play("rip", Sack, 1f, 1f, 150f);
        Effects.Burst("GiftBurst", Sack, Vector3.up, 3f);
        Effects.Burst("BallBurst", Sack, Vector3.up, 3f);
    }

    internal static void Say(string words)
    {
        if (_root == null) return;
        if (_bubble == null)
        {
            _bubble = Tree.Parcels.Text(_root.transform, Vector3.zero, "", new Color(1f, 0.93f, 0.8f), 6f, new Vector2(16f, 3f));
            _bubble.gameObject.name = "WhiteChristmas santa speaks";
        }
        _bubble.text = words;
        _bubble.gameObject.SetActive(true);
        _bubbleBorn = Time.time;
    }

    private static void Talk()
    {
        if (_bubble == null || !_bubble.gameObject.activeSelf) return;
        float age = Time.time - _bubbleBorn;
        if (age > BubbleSeconds) { _bubble.gameObject.SetActive(false); return; }
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
        Vector3 at = _sleigh.position + Vector3.up * (3.9f * Size);
        float far = Vector3.Distance(at, cam.position), pop = age < 0.12f ? Mathf.Lerp(0.4f, 1.15f, age / 0.12f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((age - 0.12f) / 0.1f));
        // Readable from the street, wherever he is.
        _bubble.transform.position = at + Vector3.up * (far * 0.03f);
        _bubble.transform.rotation = Quaternion.LookRotation(at - cam.position);
        _bubble.transform.localScale = Vector3.one * (Mathf.Clamp(far / 22f, 0.5f, 6f) * pop);
        _bubble.alpha = Mathf.Clamp01((BubbleSeconds - age) / 0.4f);
    }

    internal static void End()
    {
        if (_root != null)
        {
            // Sparks and smoke hang on in the air for a moment.
            foreach (var ps in _root.GetComponentsInChildren<ParticleSystem>())
            {
                if (ps.transform.parent != null && ps.transform.parent.GetComponent<ParticleSystem>() != null) continue;
                ps.transform.SetParent(null, true);
                ps.Stop();
                Object.Destroy(ps.gameObject, 4f);
            }
            Figure.End();
            Object.Destroy(_root);
        }
        foreach (Object? made in new Object?[] { _glow, _warm, _red }) if (made != null) Object.Destroy(made);
        _root = null;
        _glow = null;
        _warm = _red = null;
        _bells = null;
        _bubble = null;
        _smoke = null;
        Team.Clear();
        Straps.Clear();
        Halos.Clear();
        Lumps.Clear();
        Ripped = false;
        _throwAt = _hitAt = _bubbleBorn = -100f;
        _look = 0f;
    }

#if DEBUG
    internal static string Describe() => _root == null ? "no sleigh"
        : $"sleigh at {_sleigh.position}, ahead {_sleigh.forward}, {Vector3.Distance(_sleigh.position, Player.Local.transform.position):0} m away, {Team.Count} reindeer, sack {(Ripped ? "torn" : "whole")}, {Lumps.Count} lumps of snow on it, " +
          $"says '{(_bubble != null && _bubble.gameObject.activeSelf ? _bubble.text : "")}'";
#endif
}
