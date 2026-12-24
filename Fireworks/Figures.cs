namespace WhiteChristmas.Fireworks;

/// <summary>Sparks that move with something: a sparkler, a spinning wheel, a dragon, and the trail behind a flyer.</summary>
internal static partial class Sparks
{
    /// <summary>What can be moved while it burns.</summary>
    internal enum Figure { Sparkler, Wheel, DragonBody, DragonWing }

    /// <summary>One burning thing that follows its owner every frame.</summary>
    internal sealed class Flame
    {
        private readonly Effect _effect;

        private Flame(Effect effect) => _effect = effect;

        internal static Flame Of(object effect) => new((Effect)effect);

        // The material of something that went out may already draw something else.
        private bool Burns => _effect.Body != null && Live.Contains(_effect);

        internal void Move(Vector3 at, Quaternion turn)
        {
            if (!Burns) return;
            _effect.Paint.SetVector("_Centre", at);
            _effect.Paint.SetVector("_Turn", new Vector4(turn.x, turn.y, turn.z, turn.w));
        }

        internal void Brighten(float strength)
        {
            if (Burns) _effect.Paint.SetFloat("_Intensity", strength);
        }

        internal void Show(int layer)
        {
            if (_effect.Body != null) _effect.Body.layer = layer;
        }

        internal void Stop()
        {
            if (Burns) _effect.Until = Time.time;
        }
    }

    internal static Flame Burning(Figure what, Vector3 at, float seconds, Color a, Color b, float size = 1f)
    {
        Style s = what switch
        {
            Figure.Sparkler => new(7f, 2.5f, 0.3f, 0.5f, 0.05f, 0.0032f, Pop: 0.5f, Intensity: 5f),
            Figure.Wheel => new(2.6f, 3f, 0.55f, 0.4f, 0.12f, 0.028f, Twinkle: 0.3f, Intensity: 5.5f),
            // Every star glows in its place on the figure and drifts off a little.
            _ => new(1f, 1.2f, 1.1f, 0.5f, 0.1f, 0.105f, Mix: 1f, Twinkle: 0.6f, Intensity: 3f),
        };
        Mesh mesh = what switch
        {
            Figure.Sparkler => Loop("sparkler", 240, 3, _ => Random.onUnitSphere * Random.Range(0.35f, 1f)),
            Figure.Wheel => Loop("wheel", 420, 4, r => Quaternion.Euler(0f, Random.Range(0, 3) * 120f + r.x * 9f, 0f) * new Vector3(0.35f, 0.08f + 0.35f * r.y, 1f) * Random.Range(0.6f, 1f)),
            Figure.DragonBody => Loop("dragon body", 1300, 2, _ => BodyPoint()),
            _ => Loop("dragon wing", 1100, 2, _ => WingPoint()),
        };
        var e = Add(mesh, seconds, at, a, b, s);
        e.Paint.SetFloat("_Speed", what switch { Figure.Sparkler => 2.6f, Figure.Wheel => 7.5f, _ => 0.5f });
        if (what is Figure.DragonBody or Figure.DragonWing) e.Paint.SetFloat("_Stay", size);
        e.Paint.SetFloat("_Stop", seconds);
        e.Paint.SetFloat("_Loop", 1f);
        return Flame.Of(e);
    }

    // A long neck, a belly and a tail that thins out; the head looks along +z.
    private static Vector3 BodyPoint()
    {
        float t = Random.value;
        if (t > 0.88f)
        {
            // Head with open jaws and two horns.
            float u = Random.value;
            var bone = Random.Range(0, 4) switch
            {
                0 => Vector3.Lerp(new Vector3(0f, 0.2f, 0.78f), new Vector3(0f, 0.17f, 1f), u),
                1 => Vector3.Lerp(new Vector3(0f, 0.15f, 0.78f), new Vector3(0f, 0.06f, 0.95f), u),
                2 => Vector3.Lerp(new Vector3(0.03f, 0.22f, 0.78f), new Vector3(0.07f, 0.31f, 0.66f), u),
                _ => Vector3.Lerp(new Vector3(-0.03f, 0.22f, 0.78f), new Vector3(-0.07f, 0.31f, 0.66f), u),
            };
            return bone + Random.insideUnitSphere * 0.015f;
        }
        t /= 0.88f;
        float z = Mathf.Lerp(-1.15f, 0.8f, t), thick = t < 0.35f ? Mathf.Lerp(0.006f, 0.07f, t / 0.35f) : t < 0.72f ? 0.09f : Mathf.Lerp(0.08f, 0.035f, (t - 0.72f) / 0.28f);
        float rise = t > 0.72f ? 0.19f * Mathf.SmoothStep(0f, 1f, (t - 0.72f) / 0.28f) : 0.05f * Mathf.Sin(t * 9f) * (1f - t);
        float a = Random.value * Mathf.PI * 2f;
        return new Vector3(Mathf.Cos(a) * thick + 0.06f * Mathf.Sin(t * 11f) * Mathf.Clamp01(0.6f - t), rise + Mathf.Sin(a) * thick, z);
    }

    // The right wing of a bat: an arm, four fingers and the scalloped edge between them.
    private static readonly Vector3[] Fingers = { new(1f, 0f, -0.02f), new(0.82f, 0f, -0.4f), new(0.52f, 0f, -0.52f), new(0.2f, 0f, -0.45f), new(0.03f, 0f, -0.3f) };

    private static Vector3 WingPoint()
    {
        Vector3 elbow = new(0.42f, 0f, 0.32f), shoulder = new(0.03f, 0f, 0.2f);
        float u = Random.value;
        int kind = Random.Range(0, 10), i = Random.Range(0, Fingers.Length - 1);
        var at = kind < 3 ? (u < 0.45f ? Vector3.Lerp(shoulder, elbow, u / 0.45f) : Vector3.Lerp(elbow, Fingers[0], (u - 0.45f) / 0.55f))
            : kind < 7 ? Vector3.Lerp(elbow, Fingers[i], u)
            : Vector3.Lerp(Fingers[i], Fingers[i + 1], u) + (elbow - Fingers[i]).normalized * (0.1f * Mathf.Sin(u * Mathf.PI));
        return at + Random.insideUnitSphere * 0.012f;
    }

    /// <summary>A piece of the trail behind something that flies: called again and again, the pieces join.</summary>
    internal static void Trail(Vector3 at, Vector3 speed, float seconds, Color a, Color b, float size, float spread = 1.2f, float life = 1f)
    {
        var s = new Style(2.5f, 4f, life, 0.5f, 0.08f, size, Twinkle: 0.5f, Intensity: 3.5f);
        var e = Add(Loop("trail", 520, 3, _ => Random.onUnitSphere * Random.Range(0.3f, 1f)), seconds + life, at, a, b, s);
        e.Paint.SetVector("_Vel", speed);
        e.Paint.SetFloat("_Speed", spread);
        e.Paint.SetFloat("_Stop", seconds);
        e.Paint.SetFloat("_Loop", 1f);
    }

    /// <summary>A small burst close by, such as a cracker or a coloured ball. It bangs with the given sound.</summary>
    internal static void Pop(Vector3 at, float radius, Color a, Color b, string? sound, float volume, float range)
    {
        var s = new Style(3.2f, 5f, 0.8f, 0.4f, 0.12f, 0.007f + 0.007f * radius, Intensity: 5f, Ember: 0.45f);
        var e = Add(Shape(Look.Strobe, 0), s.Life + 0.6f, at, a, b, s);
        e.Paint.SetFloat("_Speed", radius * s.Drag);
        e.Paint.SetFloat("_Flash", radius * 0.9f);
        e.Paint.SetFloat("_Rays", 1f);
        Shine(at, Color.Lerp(a, Color.white, 0.4f), radius * radius * 2.5f, 0.09f, 10f + radius * 7f);
        Effects.Burst("StepPuff", at, Vector3.up, 0.6f + radius * 0.5f);
        if (sound != null) Hear(at, () => Sounds.Play(sound, at, volume, Random.Range(0.85f, 1.2f), range));
    }

    /// <summary>A round glow that fades within that many seconds.</summary>
    internal static void Glow(Vector3 at, float radius, Color colour, float strength, float seconds)
    {
        // The clock of a flash ends at 0.8 seconds.
        Flare(at, radius, colour, strength, seconds).Rate = 0.8f / seconds;
    }

    /// <summary>A steady glow whose place and strength the caller sets.</summary>
    internal static Flame Glow(Vector3 at, float radius, Color colour, float seconds)
    {
        var e = Flare(at, radius, colour, 0f, seconds);
        e.Rate = 0f;
        return Flame.Of(e);
    }

    private static Effect Flare(Vector3 at, float radius, Color colour, float strength, float seconds)
    {
        var e = Add(Clouds("flare", 0), seconds, at, colour, colour, Styles[Look.Peony]);
        e.Paint.SetFloat("_Flash", radius);
        e.Paint.SetFloat("_Intensity", strength);
        return e;
    }
}
