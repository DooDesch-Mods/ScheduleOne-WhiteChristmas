using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Fireworks;

/// <summary>The shapes a shell can burst into.</summary>
internal enum Look { Peony, Twin, Ring, Palm, Willow, Crackle, Strobe, Heart, Flake, Year }

/// <summary>
/// Draws everything that burns: shells, climbing rockets, fountains and fuses. Spark.shader moves the stars; this class
/// only owns the meshes, the running effects, the light they throw on the snow and the bangs, which arrive late from afar.
/// </summary>
internal static partial class Sparks
{
    private const float SoundSpeed = 343f, Far = 900f;
    private const int Lamps = 5, Tail = 8;
    private const float StarBright = 0.85f, StarSize = 0.95f;

    /// <summary>How a shape flies: seconds and metres; Speed is worked out from the radius and the drag.</summary>
    private readonly record struct Style(float Drag, float Gravity, float Life, float Vary, float Trail, float Size, float Mix = 0f, float Twinkle = 0f, float Pop = 0f, float Intensity = 4f, float Ember = 0f);

    private static readonly Dictionary<Look, Style> Styles = new()
    {
        [Look.Peony] = new(1.9f, 3.2f, 2.6f, 0.25f, 0.5f, 0.3f, Ember: 1.7f),
        [Look.Twin] = new(1.8f, 3f, 2.7f, 0.25f, 0.46f, 0.32f, Mix: 1f, Ember: 1.7f),
        [Look.Ring] = new(2f, 2.6f, 2.5f, 0.1f, 0.42f, 0.36f, Ember: 1.6f),
        [Look.Palm] = new(1.15f, 5.5f, 2.8f, 0.2f, 0.85f, 0.62f, Intensity: 3.4f, Ember: 1.5f),
        [Look.Willow] = new(1.35f, 4.6f, 4.2f, 0.3f, 1.25f, 0.26f, Twinkle: 0.65f, Intensity: 3.4f, Ember: 2.4f),
        [Look.Crackle] = new(1.8f, 3.4f, 2.4f, 0.1f, 0.4f, 0.24f, Pop: 1f, Ember: 1f),
        [Look.Strobe] = new(2.1f, 2.2f, 3.2f, 0.4f, 0.12f, 0.36f, Twinkle: 1f, Intensity: 5f, Ember: 0.6f),
        [Look.Heart] = new(2.6f, 1.2f, 2.7f, 0.12f, 0.14f, 0.5f, Ember: 0.6f),
        [Look.Flake] = new(2.6f, 1.2f, 2.9f, 0.12f, 0.14f, 0.46f, Ember: 0.6f),
        [Look.Year] = new(2.8f, 0.8f, 4.2f, 0.12f, 0.1f, 0.72f, Mix: 1f, Twinkle: 0.4f, Intensity: 4.5f, Ember: 0.5f),
    };

    private sealed class Effect
    {
        internal GameObject Body = null!;
        internal Material Paint = null!;
        internal float Born, Until, Rate = 1f;
    }

    private sealed class Lamp
    {
        internal Light Light = null!;
        internal float Born = -100f, Strength, Fade = 0.4f;
    }

    private static readonly List<Effect> Live = new();
    private static readonly List<Material> Spare = new();
    private static readonly List<Lamp> Lights = new();
    private static readonly Dictionary<string, Mesh> Meshes = new();
    private static readonly List<(float At, Action Do)> Queue = new();
    private static readonly List<AudioSource> Loops = new();

    internal static int Count => Live.Count;
    internal static int Waiting => Queue.Count;

    /// <summary>Does something after that many seconds.</summary>
    internal static void Later(float seconds, Action what) => Queue.Add((Time.time + seconds, what));

    // ---- what can burn ----

    /// <summary>A shell that bursts now. The radius is in metres; flat shapes face the player. Light is the share of its
    /// usual light on the town.</summary>
    internal static void Shell(Look look, Vector3 at, float radius, Color a, Color b, int year = 0, float light = 1f, bool silent = false)
    {
        var s = Styles[look];
        float clouds = radius > 14f ? 6f : 3.5f;
        var e = Add(Shape(look, year), Mathf.Max(s.Life + s.Ember + 0.1f, clouds), at, a, b, s);
        e.Paint.SetFloat("_Speed", radius * s.Drag);
        e.Paint.SetFloat("_Flash", radius * 0.9f);
        e.Paint.SetFloat("_Rays", 1f);
        e.Paint.SetFloat("_Intensity", s.Intensity * StarBright);
        e.Paint.SetFloat("_Size", StarSize * s.Size * Mathf.Clamp(radius / 26f, 0.4f, 1.6f));
        e.Paint.SetVector("_Turn", Flat(look) ? Facing(at) : Any());
        e.Paint.SetFloat("_Smoke", silent ? 0f : radius * 0.62f);
        e.Paint.SetFloat("_SmokeLife", clouds);
        // A second, smaller heart in the other colour.
        if ((look is Look.Peony or Look.Ring) && radius > 14f)
        {
            var inner = Add(Shape(Look.Peony, 0), s.Life + s.Ember, at, b, b, s);
            inner.Paint.SetFloat("_Speed", radius * 0.45f * s.Drag);
            inner.Paint.SetFloat("_Size", StarSize * s.Size * 0.8f);
            inner.Paint.SetFloat("_Intensity", s.Intensity * StarBright);
            inner.Paint.SetVector("_Turn", Any());
        }
        // Snow throws back every colour, so a pure one would drown the whole square in it.
        if (light > 0f) Shine(at, Color.Lerp(a, Color.white, 0.5f), Mathf.Min(radius * radius, 550f) * 0.55f * light, look == Look.Willow ? 0.9f : 0.32f, radius * 7f);
        if (!silent) Bang(at, radius, look);
    }

    /// <summary>A comet that climbs from one point to another and slows down on the way.</summary>
    internal static void Climb(Vector3 from, Vector3 to, float seconds, Color colour, bool whistle, float size = 0.3f)
    {
        var s = new Style(3f, 5f, 0.95f, 0.5f, 0.1f, size * 0.2f, Twinkle: 0.5f, Intensity: 3.2f);
        var e = Add(Loop("comet", 420, 3, _ => Random.onUnitSphere * Random.Range(0.3f, 1f)), seconds + s.Life, from, colour, new Color(1f, 0.34f, 0.08f), s);
        Move(e, from, to, seconds);
        e.Paint.SetFloat("_Speed", 1.9f);
        // The burning head: stars that stay with it because they live for a moment only.
        var head = Add(Loop("head", 40, 3, _ => Random.onUnitSphere), seconds, from, Color.Lerp(colour, Color.white, 0.5f), colour, new Style(3f, 0f, 0.09f, 0.2f, 0.05f, size * 0.6f, Intensity: 5f));
        Move(head, from, to, seconds);
        head.Paint.SetFloat("_Speed", 0.5f);
        // The column of smoke it leaves behind.
        const float hangs = 4.5f;
        var plume = Add(Clouds("plume", 44), seconds + hangs, from, colour, colour, s);
        Move(plume, from, to, seconds);
        plume.Paint.SetFloat("_Loop", 0f);
        plume.Paint.SetFloat("_Smoke", 0.5f + 3f * size);
        plume.Paint.SetFloat("_SmokeLife", hangs);
        if (whistle) Hear(from, () => Sounds.Play("rocket", Vector3.Lerp(from, to, 0.4f), 0.75f, Random.Range(0.9f, 1.12f) * Mathf.Clamp(1.3f / seconds, 0.75f, 1.25f), 260f));
        else Hear(from, () => Sounds.Play("mortar", from, 0.8f, Random.Range(0.9f, 1.12f), 320f));
    }

    private static void Move(Effect e, Vector3 from, Vector3 to, float seconds)
    {
        Vector3 way = to - from;
        e.Paint.SetVector("_Vel", way * (2f / seconds));
        e.Paint.SetVector("_Bend", way * (-1f / (seconds * seconds)));
        e.Paint.SetFloat("_Stop", seconds);
        e.Paint.SetFloat("_Loop", 1f);
    }

    /// <summary>Sparks that spray upwards in a narrow cone, that many metres high.</summary>
    internal static void Fountain(Vector3 at, float high, float seconds, Color a, Color b, bool crackle)
    {
        var s = new Style(0.9f, 9f, 1.5f, 0.35f, 0.16f, 0.045f, Twinkle: 0.3f, Pop: crackle ? 1f : 0f, Intensity: 3.5f);
        var e = Add(Loop("fountain", 420, 4, r => (Vector3.up + 0.24f * new Vector3(r.x, 0f, r.y)) * Random.Range(0.55f, 1f)), seconds + s.Life, at, a, b, s);
        e.Paint.SetFloat("_Speed", Mathf.Sqrt(2f * s.Gravity * high) * 1.3f);
        e.Paint.SetFloat("_Stop", seconds);
        e.Paint.SetFloat("_Loop", 1f);
        var core = Add(Loop("jet", 90, 3, r => Vector3.up + 0.1f * new Vector3(r.x, 0f, r.y)), seconds + 0.3f, at, Color.Lerp(a, Color.white, 0.7f), a, new Style(2f, 2f, 0.3f, 0.4f, 0.1f, 0.05f, Intensity: 5f));
        core.Paint.SetFloat("_Speed", 5.5f);
        core.Paint.SetFloat("_Stop", seconds);
        core.Paint.SetFloat("_Loop", 1f);
    }

    /// <summary>What tears out of the ground when something heavy leaves it: sparks to all sides, smoke that rolls away
    /// over the snow, light, and a push that is felt. The power is 1 for a rocket.</summary>
    internal static void Blast(Vector3 at, float power, Color colour)
    {
        float root = Mathf.Sqrt(power);
        var s = new Style(3.4f, 7f, 0.75f, 0.5f, 0.09f, 0.013f * root, Twinkle: 0.4f, Intensity: 4.5f);
        var e = Add(Loop("blast", 260, 4, r => new Vector3(r.x, Random.Range(0.02f, 0.55f), r.y).normalized * Random.Range(0.25f, 1f)), s.Life + 0.3f, at, Color.Lerp(colour, Color.white, 0.3f), colour, s);
        e.Paint.SetFloat("_Speed", 9f * root);
        e.Paint.SetFloat("_Stop", 0.25f);
        e.Paint.SetFloat("_Loop", 1f);
        var smoke = Add(Clouds("roll", 30), 5f, at + Vector3.up * 0.25f, colour, colour, s);
        smoke.Paint.SetFloat("_Smoke", 1.5f * root);
        smoke.Paint.SetFloat("_SmokeLife", 5f);
        smoke.Paint.SetFloat("_Stop", 0.3f);
        Shine(at + Vector3.up * 0.8f, Color.Lerp(colour, Color.white, 0.5f), 6f * power, 0.14f, 18f + 8f * power);
        Effects.Burst("BallBurst", at, Vector3.up, 1.2f * root);
        int puffs = power < 0.5f ? 3 : 8;
        for (int i = 0; i < puffs; i++)
        {
            Vector3 away = Quaternion.Euler(0f, i * 360f / puffs, 0f) * Vector3.forward;
            Effects.Burst("StepPuff", at + away * 0.35f, away + Vector3.up * 0.4f, 1.8f * root);
        }
        float near = 1f - Vector3.Distance(at, Ears) / (10f + 12f * power);
        if (near > 0f) PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(0.5f * Mathf.Min(2f, power) * near, 0.28f);
    }

    /// <summary>The spitting flame on a fuse. It burns faster, brighter and shriller the closer it comes to the charge.</summary>
    internal static void Fuse(Vector3 at, float seconds)
    {
        var gold = new Color(1f, 0.62f, 0.2f);
        void Spit(float begins, float size, float speed, float bright) => Later(begins, () =>
        {
            var e = Add(Loop("fuse", 110, 3, _ => Random.onUnitSphere * Random.Range(0.3f, 1f)), seconds - begins + 0.3f, at, Color.Lerp(gold, Color.white, 0.4f), gold, new Style(4f, 4f, 0.32f, 0.5f, 0.05f, size, Intensity: bright));
            e.Paint.SetFloat("_Speed", speed);
            e.Paint.SetFloat("_Stop", seconds - begins);
            e.Paint.SetFloat("_Loop", 1f);
        });
        Spit(0f, 0.0045f, 1.5f, 4f);
        Spit(seconds * 0.45f, 0.005f, 2.6f, 5f);
        Spit(seconds * 0.8f, 0.006f, 4.2f, 6f);
        var smoke = Add(Clouds("wisp", 16), seconds + 2f, at, gold, gold, Styles[Look.Peony]);
        smoke.Paint.SetFloat("_Smoke", 0.22f);
        smoke.Paint.SetFloat("_SmokeLife", 2f);
        smoke.Paint.SetFloat("_Stop", seconds);
        var hiss = Hiss("fuse", at, seconds, 0.7f, 26f);
        if (hiss != null)
        {
            float full = hiss.volume;
            Stunts.Run(seconds, t =>
            {
                if (hiss == null) return;
                float q = t / seconds;
                hiss.pitch = 0.85f + 0.85f * q * q;
                hiss.volume = full * (0.55f + 0.45f * q);
            });
        }
        Glimmer(at + Vector3.up * 0.15f, gold, 0.5f, seconds);
    }

    /// <summary>A sound that goes on for a while at one place.</summary>
    internal static AudioSource? Hiss(string name, Vector3 at, float seconds, float volume, float range)
    {
        var clip = Sounds.Clip(name);
        if (clip == null || Sounds.Beyond(at, range)) return null;
        var source = Sounds.Source("WhiteChristmas " + name);
        source.transform.position = at;
        source.clip = clip;
        source.loop = true;
        source.spatialBlend = 1f;
        Sounds.Reach(source, range);
        source.volume = volume * Sounds.GameVolume();
        source.Play();
        Loops.Add(source);
        Later(seconds, () => { Loops.Remove(source); if (source != null) Object.Destroy(source.gameObject); });
        return source;
    }

    /// <summary>A flickering light close to the ground.</summary>
    internal static void Glimmer(Vector3 at, Color colour, float strength, float seconds)
    {
        for (float t = 0f; t < seconds; t += 0.07f)
        {
            float s = strength * Random.Range(0.6f, 1.25f);
            Later(t, () => Shine(at, colour, s, 0.12f, 14f));
        }
    }

    // ---- one effect ----

    private static Effect Add(Mesh mesh, float seconds, Vector3 at, Color a, Color b, Style s)
    {
        Material paint;
        if (Spare.Count > 0) { paint = Spare[^1]; Spare.RemoveAt(Spare.Count - 1); }
        else { paint = Bundle.Material("WhiteChristmas/Spark"); paint.name = "WhiteChristmas spark"; }
        var body = new GameObject("WhiteChristmas sparks") { hideFlags = HideFlags.HideAndDontSave };
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = body.AddComponent<MeshRenderer>();
        r.sharedMaterial = paint;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        paint.SetVector("_Centre", at);
        paint.SetVector("_Vel", Vector4.zero);
        paint.SetVector("_Bend", Vector4.zero);
        paint.SetVector("_Turn", new Vector4(0f, 0f, 0f, 1f));
        paint.SetColor("_ColA", a);
        paint.SetColor("_ColB", b);
        paint.SetFloat("_Intensity", s.Intensity);
        paint.SetFloat("_Age", 0f);
        paint.SetFloat("_Speed", 1f);
        paint.SetFloat("_Drag", s.Drag);
        paint.SetFloat("_Gravity", s.Gravity);
        paint.SetFloat("_Life", s.Life);
        paint.SetFloat("_Vary", s.Vary);
        paint.SetFloat("_Trail", s.Trail);
        paint.SetFloat("_Size", s.Size);
        paint.SetFloat("_Mix", s.Mix);
        paint.SetFloat("_Twinkle", s.Twinkle);
        paint.SetFloat("_Pop", s.Pop);
        paint.SetFloat("_Loop", 0f);
        paint.SetFloat("_Stop", 0f);
        paint.SetFloat("_Flash", 0f);
        paint.SetFloat("_Stay", 0f);
        paint.SetFloat("_Ember", s.Ember);
        paint.SetFloat("_Smoke", 0f);
        paint.SetFloat("_SmokeLife", 1f);
        paint.SetFloat("_Rays", 0f);
        var e = new Effect { Body = body, Paint = paint, Born = Time.time, Until = Time.time + seconds };
        Live.Add(e);
        return e;
    }

    internal static void Shine(Vector3 at, Color colour, float strength, float fade, float range)
    {
        Lamp? lamp = null;
        foreach (var l in Lights) if (lamp == null || l.Born + l.Fade * 3f < lamp.Born + lamp.Fade * 3f) lamp = l;
        if (Lights.Count < Lamps)
        {
            var light = new GameObject("WhiteChristmas firework light") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            lamp = new Lamp { Light = light };
            Lights.Add(lamp);
        }
        lamp!.Light.transform.position = at;
        lamp.Light.color = colour;
        lamp.Light.range = range;
        lamp.Strength = strength;
        lamp.Fade = fade;
        lamp.Born = Time.time;
    }

    private static void Bang(Vector3 at, float radius, Look look)
    {
        string name = radius > 17f ? "boom" : "bang";
        Hear(at, () =>
        {
            Sounds.PlayAny(name, 3, at, Mathf.Clamp(0.45f + radius / 45f, 0.5f, 1f), 1f, Far);
            float near = Vector3.Distance(at, Ears);
            if (near < 90f && radius > 9f) PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(0.22f * (1f - near / 90f), 0.18f);
        });
        if (look is Look.Crackle or Look.Willow) Later(look == Look.Crackle ? 1.35f : 2f, () => Hear(at, () => Sounds.Play("crackle", at, 0.6f, Random.Range(0.92f, 1.08f), Far * 0.6f)));
    }

    private static Vector3 Ears => PlayerSingleton<PlayerCamera>.Instance.transform.position;

    // First the light, then the sound.
    internal static void Hear(Vector3 at, Action play) => Later(Mathf.Min(1.5f, Vector3.Distance(at, Ears) / SoundSpeed), play);

    // ---- shapes ----

    private static bool Flat(Look look) => look is Look.Heart or Look.Flake or Look.Year;

    private static Vector4 Any()
    {
        var q = Random.rotationUniform;
        return new Vector4(q.x, q.y, q.z, q.w);
    }

    private static Vector4 Facing(Vector3 at)
    {
        Vector3 away = Vector3.ProjectOnPlane(at - Ears, Vector3.up);
        var q = away.sqrMagnitude > 1f ? Quaternion.LookRotation(away) : Quaternion.identity;
        return new Vector4(q.x, q.y, q.z, q.w);
    }

    private static Mesh Shape(Look look, int year)
    {
        string name = look == Look.Year ? "year " + year : look.ToString();
        if (Meshes.TryGetValue(name, out var known) && known != null) return known;
        var stars = new List<Vector3>();
        switch (look)
        {
            case Look.Ring:
                for (int i = 0; i < 64; i++) stars.Add(Quaternion.Euler(0f, i * 360f / 64f, 0f) * Vector3.forward);
                break;
            case Look.Palm:
                for (int i = 0; i < 34; i++) stars.Add((Ball(i, 34) + Vector3.up * 0.25f).normalized);
                break;
            case Look.Heart:
                for (int i = 0; i < 72; i++)
                {
                    float t = i * Mathf.PI * 2f / 72f, x = 16f * Mathf.Pow(Mathf.Sin(t), 3f);
                    float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t);
                    stars.Add(new Vector3(x, y + 2f, 0f) / 16f);
                }
                break;
            case Look.Flake: Flake(stars); break;
            case Look.Year: Digits(stars, year.ToString()); break;
            default:
                int n = look switch { Look.Willow => 130, Look.Crackle => 170, Look.Strobe => 110, _ => 240 };
                for (int i = 0; i < n; i++) stars.Add((Ball(i, n) + Random.insideUnitSphere * 0.09f) * Random.Range(0.84f, 1.05f));
                break;
        }
        // How many glitter sparks each star sheds on its way.
        int shed = look switch { Look.Palm => 110, Look.Willow => 36, Look.Ring => 24, Look.Crackle => 14, Look.Strobe => 5, Look.Heart or Look.Flake => 8, Look.Year => 4, _ => 18 };
        return Meshes[name] = Build(name, stars, look is Look.Palm or Look.Willow ? Tail * 2 : Tail, shed, 34);
    }

    private static Mesh Loop(string name, int stars, int segments, Func<Vector2, Vector3> way)
    {
        if (Meshes.TryGetValue(name, out var known) && known != null) return known;
        var list = new List<Vector3>();
        for (int i = 0; i < stars; i++) list.Add(way(Random.insideUnitCircle));
        return Meshes[name] = Build(name, list, segments);
    }

    private static Mesh Clouds(string name, int count)
    {
        if (Meshes.TryGetValue(name, out var known) && known != null) return known;
        return Meshes[name] = Build(name, new List<Vector3>(), 1, 0, count);
    }

    // Evenly spread over a ball.
    private static Vector3 Ball(int i, int n)
    {
        float y = 1f - 2f * (i + 0.5f) / n, r = Mathf.Sqrt(1f - y * y), a = i * 2.399963f;
        return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
    }

    private static void Flake(List<Vector3> stars)
    {
        for (int arm = 0; arm < 6; arm++)
        {
            var turn = Quaternion.Euler(0f, 0f, arm * 60f);
            for (int i = 1; i <= 9; i++) stars.Add(turn * new Vector3(0f, i / 9f, 0f));
            foreach (var (from, length) in new[] { (0.45f, 0.24f), (0.7f, 0.2f) })
                for (int i = 1; i <= 3; i++)
                    foreach (float side in new[] { -1f, 1f })
                        stars.Add(turn * (new Vector3(0f, from, 0f) + Quaternion.Euler(0f, 0f, side * 55f) * Vector3.up * (length * i / 3f)));
        }
    }

    private static readonly string[] Font =
    {
        "01110 10001 10001 10001 10001 10001 01110", "00100 01100 00100 00100 00100 00100 01110", "01110 10001 00001 00110 01000 10000 11111",
        "11110 00001 00001 01110 00001 00001 11110", "00010 00110 01010 10010 11111 00010 00010", "11111 10000 11110 00001 00001 10001 01110",
        "01110 10000 10000 11110 10001 10001 01110", "11111 00001 00010 00100 01000 01000 01000", "01110 10001 10001 01110 10001 10001 01110",
        "01110 10001 10001 01111 00001 00001 01110",
    };

    // The dots of the digits, and one between neighbours so that a stroke reads as a line.
    private static void Digits(List<Vector3> stars, string text)
    {
        float wide = text.Length * 6f - 1f, scale = 2f / wide;
        for (int d = 0; d < text.Length; d++)
        {
            string[] rows = Font[text[d] - '0'].Split(' ');
            bool On(int x, int y) => x is >= 0 and < 5 && y is >= 0 and < 7 && rows[y][x] == '1';
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 5; x++)
                {
                    if (!On(x, y)) continue;
                    void Star(float fx, float fy) => stars.Add(new Vector3((d * 6f + fx - wide / 2f + 0.5f) * scale, (3f - fy) * scale, 0f));
                    Star(x, y);
                    if (On(x + 1, y)) Star(x + 0.5f, y);
                    if (On(x, y + 1)) Star(x, y + 0.5f);
                    if (On(x + 1, y + 1) && !On(x + 1, y) && !On(x, y + 1)) Star(x + 0.5f, y + 0.5f);
                    if (On(x - 1, y + 1) && !On(x - 1, y) && !On(x, y + 1)) Star(x - 0.5f, y + 0.5f);
                }
        }
    }

    // Drawn in this order: smoke, glitter, stars, flash.
    private static Mesh Build(string name, List<Vector3> stars, int segments, int shed = 0, int clouds = 0)
    {
        int rows = segments + 1, glitter = stars.Count * shed, count = (clouds + glitter + 1) * 4 + stars.Count * rows * 2;
        var at = new Vector3[count];
        var uv = new Vector2[count];
        var extra = new Vector2[count];
        var tris = new int[(clouds + glitter + 1 + stars.Count * segments) * 6];
        int t = 0, next = 0;
        void Quad(Vector3 place, float low, Vector2 own)
        {
            for (int k = 0; k < 4; k++)
            {
                at[next + k] = place;
                uv[next + k] = new Vector2(k is 0 or 3 ? -1f : 1f, k < 2 ? low : 1f);
                extra[next + k] = own;
            }
            tris[t++] = next; tris[t++] = next + 2; tris[t++] = next + 1; tris[t++] = next; tris[t++] = next + 3; tris[t++] = next + 2;
            next += 4;
        }
        for (int i = 0; i < clouds; i++) Quad(Random.insideUnitSphere, -1f, new Vector2(Random.value, -2f - (i + 0.5f) / clouds));
        var seeds = new float[stars.Count];
        for (int i = 0; i < stars.Count; i++)
        {
            seeds[i] = Random.value;
            for (int k = 0; k < shed; k++) Quad(stars[i], 0f, new Vector2(seeds[i], 2f + (k + Random.value) / shed));
        }
        for (int i = 0; i < stars.Count; i++)
        {
            var mine = new Vector2(seeds[i], (i + Random.value) / stars.Count);
            for (int row = 0; row < rows; row++)
                for (int side = 0; side < 2; side++)
                {
                    int v = next + row * 2 + side;
                    at[v] = stars[i];
                    uv[v] = new Vector2(side * 2f - 1f, row / (float)segments);
                    extra[v] = mine;
                }
            for (int row = 0; row < segments; row++)
            {
                int v = next + row * 2;
                tris[t++] = v; tris[t++] = v + 2; tris[t++] = v + 1;
                tris[t++] = v + 1; tris[t++] = v + 2; tris[t++] = v + 3;
            }
            next += rows * 2;
        }
        int f = next;
        Quad(Vector3.zero, -1f, new Vector2(0f, -1f));
        for (int k = 0; k < 4; k++) at[f + k] = new Vector3(uv[f + k].x, uv[f + k].y, 0f);
        var mesh = new Mesh { name = "WhiteChristmas " + name, hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = at;
        mesh.uv = uv;
        mesh.uv2 = extra;
        mesh.triangles = tris;
        // The shader moves the stars away from here, so the mesh is always drawn.
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
        return mesh;
    }

    // ---- every frame ----

#if DEBUG
    /// <summary>Stops every star at that age, to look at a shape.</summary>
    internal static float? Hold;
#endif

    internal static void Tick()
    {
        // Something that is due may queue up more.
        for (int i = 0; i < Queue.Count; i++)
        {
            if (Time.time < Queue[i].At) continue;
            var what = Queue[i].Do;
            Queue.RemoveAt(i--);
            what();
        }
        for (int i = Live.Count - 1; i >= 0; i--)
        {
            var e = Live[i];
#if DEBUG
            if (Hold is float age) { e.Paint.SetFloat("_Age", Mathf.Min(Time.time - e.Born, age)); continue; }
#endif
            if (Time.time < e.Until) { e.Paint.SetFloat("_Age", (Time.time - e.Born) * e.Rate); continue; }
            Object.Destroy(e.Body);
            Spare.Add(e.Paint);
            Live.RemoveAt(i);
        }
        // Several shells at once must not wash out the picture, and by day the sun is already there.
        float share = 0f;
        foreach (var l in Lights) share += Left(l);
        float dim = Mathf.Lerp(0.05f, 1f, Mathf.Clamp01(Shader.GetGlobalFloat("_WC_LightsOn"))) / Mathf.Max(1f, share);
        foreach (var l in Lights)
        {
            float left = Left(l), now = l.Strength * left * dim;
            bool on = left > 0.02f && now > 0.01f;
            if (l.Light.enabled != on) l.Light.enabled = on;
            // Strength counts linearly here, but the game reads the intensity of a light as a gamma value.
            if (on) l.Light.intensity = Mathf.Pow(now, 1f / 2.2f);
        }
    }

    private static float Left(Lamp l) => Mathf.Exp(-(Time.time - l.Born) / l.Fade);

    /// <summary>Takes back what is planned and puts out what burns.</summary>
    internal static void Clear()
    {
        Queue.Clear();
        foreach (var e in Live) { if (e.Body != null) Object.Destroy(e.Body); Spare.Add(e.Paint); }
        Live.Clear();
        foreach (var s in Loops) if (s != null) Object.Destroy(s.gameObject);
        Loops.Clear();
    }

    internal static void End()
    {
        Clear();
        foreach (var m in Spare) if (m != null) Object.Destroy(m);
        Spare.Clear();
        foreach (var m in Meshes.Values) if (m != null) Object.Destroy(m);
        Meshes.Clear();
        foreach (var l in Lights) if (l.Light != null) Object.Destroy(l.Light.gameObject);
        Lights.Clear();
    }
}
