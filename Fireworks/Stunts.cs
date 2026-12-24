using DooDesch.Localization;
using WhiteChristmas.Snow;
using WhiteChristmas.Snowballs;
using Figure = WhiteChristmas.Fireworks.Sparks.Figure;

namespace WhiteChristmas.Fireworks;

/// <summary>
/// What the fireworks from the hardware stores do once the fuse has burnt down. Every method plans the whole run from
/// the same random numbers on every machine and tells after how many seconds the model on the ground goes away.
/// </summary>
internal static class Stunts
{
    // Runs every frame until it says that it is over.
    private static readonly List<Func<bool>> Acts = new();
    private static readonly List<Light> Suns = new();
    private static float? _hushed;

    private static float Next(System.Random r, float a, float b) => a + (b - a) * (float)r.NextDouble();
    private static Vector3 Eyes => PlayerSingleton<PlayerCamera>.Instance.transform.position;

    internal static void Tick()
    {
        for (int i = Acts.Count - 1; i >= 0; i--)
        {
            bool goesOn;
            try { goesOn = Acts[i](); }
            catch (Exception e) { Core.Log.Error("fireworks: one goes out early: " + e); goesOn = false; }
            if (!goesOn) Acts.RemoveAt(i);
        }
    }

    internal static void Run(float seconds, Action<float> eachFrame)
    {
        float born = Time.time;
        Acts.Add(() =>
        {
            float t = Time.time - born;
            if (t >= seconds) return false;
            eachFrame(t);
            return true;
        });
    }

    private static void Hide(GameObject body, params string[] but)
    {
        if (body == null) return;
        foreach (var part in body.GetComponentsInChildren<MeshRenderer>()) if (Array.IndexOf(but, part.name) < 0) part.enabled = false;
    }

    private static void Shake(Vector3 at, float most, float seconds, float within)
    {
        float near = 1f - Vector3.Distance(at, Eyes) / within;
        if (near > 0f) PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(most * near, seconds);
    }

    /// <summary>The case is pushed into the snow by a shot and springs back.</summary>
    internal static void Kick(GameObject body, float deep)
    {
        if (body == null) return;
        var parts = new List<(Transform Part, Vector3 Home)>();
        // The parts move and not the body, so that kicks that overlap do not add up.
        foreach (var part in body.GetComponentsInChildren<MeshRenderer>())
            if (part.transform != body.transform && !part.name.EndsWith("-ground")) parts.Add((part.transform, Rest(part.transform)));
        const float seconds = 0.2f;
        Run(seconds + 0.05f, t =>
        {
            float q = Mathf.Clamp01(t / seconds), down = deep * Mathf.Sin(q * Mathf.PI) * (1f - q);
            foreach (var (part, rest) in parts) if (part != null) part.position = part.parent.TransformPoint(rest) + Vector3.down * down;
        });
        Sparks.Later(seconds + 0.06f, () => { foreach (var (part, rest) in parts) if (part != null) part.localPosition = rest; });
    }

    private static readonly Dictionary<int, Vector3> Rests = new();

    // Where a part belongs, also while it still springs back from the shot before.
    private static Vector3 Rest(Transform part)
    {
        int id = part.GetInstanceID();
        if (!Rests.TryGetValue(id, out var rest)) Rests[id] = rest = part.localPosition;
        return rest;
    }

    // ---- small ones ----

    internal static float Cracker(GameObject body, Vector3 at, bool road, float fuse, System.Random r)
    {
        const int bangs = 16;
        float t = fuse;
        Vector3 from = at;
        for (int i = 0; i < bangs; i++)
        {
            float rest = Next(r, 0.16f, 0.42f), a = Next(r, 0f, Mathf.PI * 2f), far = Next(r, 0.5f, 1.5f), high = Next(r, 0.35f, 0.9f);
            Vector3 start = from, to = OnSnow(road, from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * far, from);
            var (one, two) = i % 4 == 0 ? (Palette.Red, Palette.Gold) : (Palette.Silver, Palette.Gold);
            bool last = i == bangs - 1;
            Sparks.Later(t, () =>
            {
                Sparks.Pop(start + Vector3.up * 0.1f, last ? 2.6f : 1.2f, one, two, "snap", last ? 1f : 0.75f, 90f);
                Tracks.Dent(start, 0.09f, 0.7f, 0.3f);
                Shake(start, 0.12f, 0.08f, 8f);
                if (last) Hide(body);
                else Run(rest, s =>
                {
                    if (body == null) return;
                    float q = s / rest;
                    body.transform.SetPositionAndRotation(Vector3.Lerp(start, to, q) + Vector3.up * (4f * high * q * (1f - q)), Quaternion.Euler(q * 540f, a * 57f, q * 300f));
                });
            });
            if (i % 5 == 0) Sparks.Later(t, () => Onlookers.Scare(start, 5f, null));
            from = to;
            t += rest;
        }
        return t + 0.5f;
    }

    internal static float Spinner(GameObject body, Vector3 at, bool road, float fuse, System.Random r)
    {
        const float seconds = 7f;
        float wide = Next(r, 0.7f, 1.2f), way = r.Next(2) == 0 ? 1f : -1f, turn = Next(r, 0f, 6f);
        var (a, b) = Palette.Pair(r);
        var (c, d) = Palette.Pair(r);
        Sparks.Later(fuse, () =>
        {
            var first = Sparks.Burning(Figure.Wheel, at, seconds * 0.5f, Color.Lerp(a, Color.white, 0.2f), b);
            Sparks.Flame? second = null;
            float nextLight = 0f, nextPop = 0.9f;
            Vector3 now = at;
            Run(seconds, t =>
            {
                // A spiral that grows and shrinks again.
                float q = t / seconds, far = wide * Mathf.Sin(q * Mathf.PI), angle = turn + way * t * 3.2f;
                now = OnSnow(road, at + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * far, now) + Vector3.up * (0.04f + 0.02f * Mathf.Abs(Mathf.Sin(t * 13f)));
                var spin = Quaternion.Euler(0f, way * t * 900f * Mathf.Min(1f, t + 0.3f), 0f);
                if (t > seconds * 0.5f) second ??= Sparks.Burning(Figure.Wheel, now, seconds * 0.5f, Color.Lerp(c, Color.white, 0.2f), d);
                (second ?? first).Move(now, spin);
                if (second != null) first.Stop();
                if (body != null) body.transform.SetPositionAndRotation(now, spin);
                if (t >= nextPop)
                {
                    // It spits out little stars, faster and faster.
                    nextPop = t + Mathf.Lerp(0.8f, 0.22f, q);
                    Vector3 off = Random.insideUnitSphere * 0.7f;
                    Sparks.Pop(now + new Vector3(off.x, 0.7f + Mathf.Abs(off.y), off.z), 1.3f, second != null ? c : a, second != null ? d : b, "bang1", 0.16f, 60f);
                }
                if (t < nextLight) return;
                nextLight = t + 0.08f;
                Sparks.Shine(now + Vector3.up * 0.4f, second != null ? c : a, Random.Range(0.7f, 1.3f), 0.12f, 13f);
                Tracks.Dent(now, 0.1f, 0.5f, 0.2f);
            });
            Sparks.Hiss("whirr", at, seconds, 0.8f, 45f);
            Sparks.Later(seconds, () => { Hide(body); Sparks.Blast(now, 0.6f, d); Sparks.Shell(Look.Crackle, now + Vector3.up * 3f, 6f, d, c); });
            Sparks.Later(2f, () => Onlookers.Awe(at, 1, 20f));
        });
        return fuse + seconds + 0.5f;
    }

    internal static float Candle(GameObject body, Vector3 from, float fuse, System.Random r)
    {
        const int balls = 10;
        float t = fuse;
        Sparks.Later(fuse, () => { Sparks.Fountain(from, 0.25f, balls * 1.15f, Palette.Gold, Palette.Gold, false); Sparks.Hiss("fuse", from, balls * 1.15f, 0.6f, 30f); });
        for (int i = 0; i < balls; i++)
        {
            var (a, b) = Palette.Pair(r);
            bool last = i == balls - 1;
            Vector3 to = from + new Vector3(Next(r, -2.5f, 2.5f), Next(r, 17f, 23f) + (last ? 6f : 0f), Next(r, -2.5f, 2.5f));
            float climb = Next(r, 0.75f, 0.95f);
            Sparks.Later(t, () => { Sparks.Climb(from, to, climb, a, last, 0.24f); Sparks.Blast(from, last ? 0.5f : 0.2f, a); Kick(body, 0.05f); });
            Sparks.Later(t + climb, () => { if (last) { Sparks.Shell(Look.Willow, to, 17f, Palette.Gold, Palette.Gold, 0, 0f, true); Sparks.Shell(Look.Crackle, to, 15f, a, b); } else Sparks.Pop(to, 8f, a, b, "bang1", 0.45f, 260f); });
            if (i % 4 == 2) Sparks.Later(t, () => Onlookers.Awe(from, 1));
            t += 1.15f;
        }
        return t + 3f;
    }

    // ---- the big crate ----

    /// <summary>A hundred shots in five acts, one bigger than the other.</summary>
    internal static float Crate(GameObject body, Vector3 from, Quaternion turn, float fuse, System.Random r)
    {
        float t = fuse;
        int tube = 0;
        void Shot(float at, float side, float deep, float high, float size, Look look, Color a, Color b, bool whistle = false, float light = 1f)
        {
            Vector3 mouth = from + turn * new Vector3((tube % 10 - 4.5f) * 0.064f, 0f, (tube / 10 % 10 - 4.5f) * 0.064f);
            tube++;
            size *= 1.25f;
            Vector3 to = from + turn * new Vector3(side, high, deep);
            float climb = 0.75f + high * 0.0085f;
            Sparks.Later(at, () => { Sparks.Climb(mouth, to, climb, Color.Lerp(b, Palette.Gold, 0.4f), whistle, 0.24f); Sparks.Blast(mouth, 0.28f, Color.Lerp(b, Palette.Gold, 0.5f)); Kick(body, 0.05f); });
            Sparks.Later(at + climb, () => Sparks.Shell(look, to, size, a, b, 0, light));
        }

        // 1: a fan that sweeps from side to side, one colour per sweep.
        for (int sweep = 0; sweep < 4; sweep++)
        {
            var (a, b) = Palette.Pair(r);
            for (int i = 0; i < 7; i++, t += 0.24f) Shot(t, (i - 3) * 7f * (sweep % 2 == 0 ? 1f : -1f), Next(r, -3f, 3f), 40f - Mathf.Abs(i - 3) * 3f, 11f, Look.Peony, a, b);
            t += 0.7f;
        }
        // 2: pairs of palms with a whistle between them.
        for (int i = 0; i < 6; i++, t += 1.05f)
        {
            var (a, b) = Palette.Pair(r);
            foreach (float side in new[] { -1f, 1f }) Shot(t, side * (9f + i * 2.5f), Next(r, -4f, 4f), 46f, 17f, Look.Palm, a, Palette.Gold);
            Shot(t + 0.5f, 0f, 0f, 34f, 8f, Look.Crackle, b, Palette.Silver, true);
        }
        // 3: rings, hearts and flakes, slow enough to look at.
        for (int i = 0; i < 9; i++, t += 0.95f)
        {
            var (a, b) = Palette.Pair(r);
            var look = (i % 3) switch { 0 => Look.Ring, 1 => Look.Heart, _ => Look.Flake };
            Shot(t, Next(r, -16f, 16f), Next(r, -5f, 5f), Next(r, 48f, 58f), 18f, look, look == Look.Heart ? Palette.Red : a, look == Look.Heart ? Palette.Pink : b);
        }
        // 4: a volley like a zip, twice there and back.
        for (int i = 0; i < 21; i++, t += 0.13f)
        {
            float side = Mathf.PingPong(i * 0.2f, 2f) - 1f;
            Shot(t, side * 24f, 0f, 36f, 9f, Look.Strobe, i % 2 == 0 ? Palette.Silver : Palette.Ice, Palette.Silver, i % 5 == 0);
        }
        // 5: a breath of silence, then everything that is left at once, under a golden crown.
        t += 2.2f;
        while (tube < 95)
        {
            var (a, b) = Palette.Pair(r);
            Shot(t, Next(r, -24f, 24f), Next(r, -10f, 10f), Next(r, 34f, 62f), Next(r, 13f, 20f), Palette.Any(r), a, b, tube % 6 == 0);
            t += 0.12f;
        }
        for (int i = 0; i < 5; i++) Shot(t + 0.5f, (i - 2) * 15f, 0f, 66f - Mathf.Abs(i - 2) * 5f, 28f, Look.Willow, Palette.Gold, i == 2 ? Palette.Silver : Palette.Gold, false, 0.35f);
        for (float w = fuse + 2f; w < t + 3f; w += 3f) Sparks.Later(w, () => Onlookers.Awe(from, 2, 70f));
        return t + 8f;
    }

    // ---- the four with a story ----

    /// <summary>Takes off, thinks about it, turns and comes back to whoever lit it.</summary>
    internal static float Desert(GameObject body, Vector3 at, float fuse, Player? by, bool mine, System.Random r)
    {
        const float top = 1.5f, chase = 7f;
        float side = r.Next(2) == 0 ? 1f : -1f;
        Sparks.Later(fuse, () =>
        {
            Vector3 now = at + Vector3.up * 0.2f, speed = Vector3.up * 9f;
            Vector3 aside = Quaternion.Euler(0f, Next(r, 0f, 360f), 0f) * Vector3.forward;
            float nextPiece = 0f, last = 0f;
            bool over = false;
            Sparks.Blast(at, 0.9f, Palette.Gold);
            Sounds.Play("launch", at, 0.9f, 0.9f, 200f);
            Run(top + chase + 0.1f, t =>
            {
                if (over) return;
                float step = Mathf.Min(0.05f, t - last);
                last = t;
                Vector3 aim = by != null ? by.PlayerBasePosition + Vector3.up * 1.2f : at;
                if (t < top)
                {
                    // Up, slower and slower, with a wobble.
                    float q = t / top;
                    speed = Vector3.up * Mathf.Lerp(17f, 1.2f, q) + aside * (Mathf.Sin(t * 9f) * 2.5f * q);
                }
                else
                {
                    float q = Mathf.Clamp01((t - top) / 2f);
                    Vector3 want = (aim - now).normalized * Mathf.Lerp(5f, 13f, q);
                    // Swings around in a bow and gets better at it.
                    want += Vector3.Cross(want.normalized, Vector3.up) * (side * 5f * (1f - q));
                    speed = Vector3.MoveTowards(speed, want, Mathf.Lerp(14f, 34f, q) * step);
                }
                now += speed * step;
                float floor = Ground(now, now + Vector3.down * 100f).y + 0.5f;
                if (now.y < floor && now.y > floor - 3f) { now.y = floor; speed.y = Mathf.Max(speed.y, 0.5f); }
                if (body != null) body.transform.SetPositionAndRotation(now, Quaternion.FromToRotation(Vector3.up, speed.normalized) * Quaternion.Euler(0f, t * 500f, 0f));
                if (t >= nextPiece) { nextPiece = t + 0.09f; Sparks.Trail(now, speed, 0.1f, Palette.Gold, Palette.Red, 0.05f, 1.6f, 0.8f); Sparks.Shine(now, Palette.Gold, 2.2f, 0.12f, 14f); }
                if (Mathf.Abs(t - top) < step) { Sounds.Play("rocket", now, 0.9f, 1.25f, 200f); if (mine) Feedback.Say(L10n.T("Oh no...")); }
                if ((aim - now).sqrMagnitude > 1.4f && t < top + chase) return;
                over = true;
                Hide(body);
                Sparks.Shell(Look.Twin, now, 7f, Palette.Gold, Palette.Red);
                Sparks.Pop(now, 2.5f, Color.white, Palette.Gold, "kaboom", 0.6f, 320f);
                Shake(now, 0.8f, 0.4f, 20f);
                Onlookers.Scare(now, 8f, null);
                if (!mine || (aim - now).sqrMagnitude > 9f) return;
                Feedback.Soot(12, 0.6f);
                Feedback.Say(L10n.T("Always finds its target"), Palette.Gold);
            });
        });
        return fuse + top + chase + 0.2f;
    }

    /// <summary>Far too loud for its size.</summary>
    internal static float Thud(GameObject body, Vector3 at, float fuse)
    {
        // The fuse is out, nothing happens for a moment, then everything does.
        const float pause = 0.9f;
        Vector3 mid = at + Vector3.up * 0.8f;
        Sparks.Later(fuse + pause, () =>
        {
            Hide(body);
            Sparks.Shell(Look.Ring, mid, 9f, Palette.Gold, Color.white);
            Sparks.Pop(mid, 4.5f, Color.white, Palette.Gold, "kaboom", 1f, 900f);
            Sparks.Shine(mid + Vector3.up * 2f, new Color(1f, 0.9f, 0.7f), 420f, 0.35f, 130f);
            Sparks.Glow(mid, 26f, new Color(1f, 0.8f, 0.5f), 5f, 0.6f);
            Sparks.Blast(at, 5f, Palette.Gold);
            Effects.Burst("ShellSmoke", at + Vector3.up * 1.5f, Vector3.up, 0.6f, 7f);
            Tracks.Dent(at, 2.6f, 1f, 1f);
            Shake(at, 1.6f, 0.7f, 60f);
            float far = Vector3.Distance(Eyes, at);
            if (far < 16f)
            {
                Feedback.Flash(0.85f * (1f - far / 22f), 0.7f);
                Sounds.Play("ringing", null, 0.45f * (1f - far / 20f));
                if (far < 6f) Feedback.Soot(8, 1.2f);
            }
            Onlookers.Scare(at, 22f, null);
        });
        return fuse + pause + 0.2f;
    }

    /// <summary>A short choir, silence, and a golden bang.</summary>
    internal static float Orb(GameObject body, Vector3 at, float fuse)
    {
        const float choir = 2.3f, silence = 0.7f;
        Vector3 mid = at + Vector3.up * 1f;
        Sparks.Later(fuse, () =>
        {
            Sounds.Play("choir", at, 0.95f, 1f, 90f);
            Run(choir + silence, t =>
            {
                // Rises a little while the choir sings.
                if (body != null) body.transform.SetPositionAndRotation(at + Vector3.up * (0.7f * Mathf.SmoothStep(0f, 1f, t / choir)), Quaternion.Euler(0f, t * 150f, 0f));
            });
            Sparks.Glimmer(at + Vector3.up * 1.3f, Palette.Gold, 2.4f, choir);
            Sparks.Fountain(at + Vector3.up * 0.1f, 1.6f, choir, Palette.Gold, Color.white, false);
        });
        Sparks.Later(fuse + choir + silence, () =>
        {
            Hide(body);
            Sparks.Shell(Look.Willow, mid + Vector3.up * 3f, 24f, Palette.Gold, Palette.Gold);
            Sparks.Shell(Look.Palm, mid, 20f, Palette.Gold, Color.white);
            Sparks.Shell(Look.Ring, mid + Vector3.up * 1f, 15f, Color.white, Palette.Gold);
            Sparks.Pop(mid, 5f, Color.white, Palette.Gold, "kaboom", 0.9f, 900f);
            Sparks.Shine(mid + Vector3.up * 3f, Palette.Gold, 520f, 0.8f, 150f);
            Sparks.Glow(mid, 40f, Palette.Gold, 4f, 1.4f);
            Sparks.Blast(at, 5f, Palette.Gold);
            Tracks.Dent(at, 2.8f, 1f, 1f);
            Shake(at, 1.3f, 0.8f, 70f);
            if (Vector3.Distance(Eyes, at) < 25f) Feedback.Flash(0.6f, 0.9f);
            Onlookers.Scare(at, 12f, null);
            Onlookers.Awe(at, 2, 60f);
        });
        return fuse + choir + silence + 0.2f;
    }

    // Metres to the right, up and ahead of where it was lit; one point after the other in the same time.
    private static readonly Vector3[] Flight =
    {
        new(0f, 36f, 0f), new(22f, 40f, -14f), new(20f, 34f, -46f), new(0f, 22f, -56f), new(-2f, 10f, -30f), new(0f, 6.5f, 0f),
        new(2f, 9f, 28f), new(-10f, 24f, 50f), new(-26f, 40f, 34f), new(-12f, 50f, 8f), new(4f, 58f, 10f),
    };

    /// <summary>A shell that hatches a dragon, which dives over the head of whoever lit it.</summary>
    internal static float Dragon(GameObject body, Vector3 at, Quaternion turn, float fuse, System.Random r)
    {
        const float climb = 1.7f, each = 1.05f, size = 10f;
        float flight = (Flight.Length - 1) * each;
        Vector3 Point(int i) => at + turn * Flight[Mathf.Clamp(i, 0, Flight.Length - 1)];
        Vector3 Way(float t)
        {
            float f = Mathf.Clamp(t / each, 0f, Flight.Length - 1.001f), q = f - (int)f;
            int i = (int)f;
            Vector3 a = Point(i - 1), b = Point(i), c = Point(i + 1), d = Point(i + 2);
            return 0.5f * (2f * b + (c - a) * q + (2f * a - 5f * b + 4f * c - d) * (q * q) + (3f * b - a - 3f * c + d) * (q * q * q));
        }
        Color skin = new(1f, 0.36f, 0.08f), belly = Palette.Gold;
        Sparks.Later(fuse, () =>
        {
            Hide(body);
            Sparks.Blast(at, 1.5f, Palette.Green);
            Sounds.Play("launch", at, 1f, 0.85f, 260f);
            // Whoever stayed right next to it gets the soot.
            if (Vector3.Distance(Eyes, at) < 3.5f) Feedback.Soot(10, 0.5f);
            Sparks.Climb(at + Vector3.up * 0.3f, Point(0), climb, Palette.Green, true, 0.34f);
        });
        Sparks.Later(fuse + climb, () =>
        {
            Sparks.Shell(Look.Peony, Point(0), 30f, Palette.Green, Palette.Gold);
            Sparks.Shell(Look.Willow, Point(0), 26f, Palette.Gold, Palette.Gold, 0, 0f, true);
            var trunk = Sparks.Burning(Figure.DragonBody, Point(0), flight, skin, belly, size);
            var right = Sparks.Burning(Figure.DragonWing, Point(0), flight, skin, Palette.Red, size);
            var left = Sparks.Burning(Figure.DragonWing, Point(0), flight, skin, Palette.Red, size);
            float nextPiece = 0f, nextFlap = 0f;
            var facing = turn;
            Run(flight, t =>
            {
                Vector3 now = Way(t), ahead = Way(t + 0.12f) - now, before = Way(Mathf.Max(0f, t - 0.35f)) - Way(Mathf.Max(0f, t - 0.47f));
                if (ahead.sqrMagnitude > 0.0001f)
                {
                    // Leans into the turn.
                    float bend = Vector3.SignedAngle(Vector3.ProjectOnPlane(before, Vector3.up), Vector3.ProjectOnPlane(ahead, Vector3.up), Vector3.up);
                    facing = Quaternion.Slerp(facing, Quaternion.LookRotation(ahead) * Quaternion.Euler(0f, 0f, Mathf.Clamp(-bend * 1.6f, -55f, 55f)), 8f * Time.deltaTime);
                }
                // It glides in the dive and flaps when it climbs.
                float effort = Mathf.Clamp01(0.35f + ahead.normalized.y), flap = 12f + Mathf.Sin(t * 7.5f) * Mathf.Lerp(10f, 38f, effort);
                trunk.Move(now, facing);
                right.Move(now, facing * Quaternion.Euler(0f, 0f, flap));
                // The left wing is the right one turned upside down.
                left.Move(now, facing * Quaternion.Euler(0f, 0f, 180f - flap));
                if (t >= nextFlap) { nextFlap = t + Mathf.PI * 2f / 7.5f; Sounds.Play("wing", now, 0.8f, Random.Range(0.9f, 1.1f), 90f); }
                if (t < nextPiece) return;
                nextPiece = t + 0.1f;
                Vector3 speed = ahead / 0.12f;
                Sparks.Trail(now - facing * Vector3.forward * (size * 1.1f), speed, 0.14f, Palette.Gold, skin, 0.08f, 1.6f, 1.6f);
                foreach (float side in new[] { flap, 180f - flap })
                    Sparks.Trail(now + facing * Quaternion.Euler(0f, 0f, side) * Vector3.right * size, speed, 0.14f, skin, Palette.Red, 0.05f, 0.7f, 0.9f);
                Sparks.Shine(now, skin, 26f, 0.16f, 45f);
            });
            Sparks.Hiss("fountain", Point(5), flight, 0.35f, 90f);
        });
        Sparks.Later(fuse + climb + 2.4f * each, () => Sounds.Play("roar", Way(3.4f * each), 1f, 1f, 420f));
        Sparks.Later(fuse + climb + 4.7f * each, () =>
        {
            Shake(at, 0.5f, 0.6f, 40f);
            Onlookers.Scare(at, 14f, null);
        });
        Sparks.Later(fuse + climb + flight, () =>
        {
            Vector3 end = Way(flight);
            Sounds.Play("roar", end, 0.7f, 1.2f, 420f);
            Sparks.Shell(Look.Willow, end, 42f, Palette.Gold, Palette.Red, 0, 0.35f);
            Sparks.Shell(Look.Twin, end, 32f, Palette.Red, Palette.Gold, 0, 0.35f);
            Onlookers.Awe(at, 3, 70f);
        });
        return fuse + 0.6f;
    }

    // ---- Komodo 3000 ----

    /// <summary>One shot. It goes quiet, then it is day for a few seconds.</summary>
    internal static float Komodo(GameObject body, Vector3 at, float fuse, System.Random r)
    {
        const float climb = 3.2f, hush = 1.3f, day = 7f;
        Vector3 mouth = at + Casts.Point(Wares.Komodo, "muzzle", Vector3.up * 0.95f), high = at + new Vector3(Next(r, -12f, 12f), 135f, Next(r, -12f, 12f));
        Sparks.Later(fuse, () =>
        {
            Hide(body, "box", "barrel", "hoop", "sash", Wares.Komodo + "-ground");
            Sounds.Play("kaboom", mouth, 0.8f, 1.5f, 500f);
            Sparks.Blast(mouth, 6f, Palette.Gold);
            Tracks.Dent(at, 1.4f, 0.9f, 1f);
            Shake(at, 1f, 0.4f, 40f);
            Sparks.Climb(mouth, high, climb, Palette.Gold, false, 0.7f);
            Onlookers.Awe(at, 2, 40f);
        });
        // The whole world holds its breath.
        Sparks.Later(fuse + climb, () => Hush(hush));
        Sparks.Later(fuse + climb + hush, () =>
        {
            Vector3 way = high - Eyes;
            bool open = !Physics.Raycast(Eyes, way.normalized, Mathf.Min(way.magnitude, 90f), LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore);
            float looks = Vector3.Angle(PlayerSingleton<PlayerCamera>.Instance.transform.forward, way);
            // Whoever looked at it sees nothing for a while.
            bool blinded = open && looks < 65f;
            // White for a blink only, so that the burst itself is seen; what it does to the eyes comes after.
            Feedback.Flash(blinded ? 1f : open ? 0.7f : 0.3f, blinded ? 0.75f : 0.5f);
            if (open) Trip.Start(blinded ? 1f : 0.55f, blinded ? 21f : 12f);
            if (blinded)
            {
                Sounds.Play("ringing", null, 0.4f);
                Vector3 spot = PlayerSingleton<PlayerCamera>.Instance.Camera.WorldToViewportPoint(high);
                // Whoever looked past it has the spot at the edge of the view, not outside.
                Feedback.Afterimage(new Vector2(Mathf.Clamp(spot.x, 0.12f, 0.88f), Mathf.Clamp(spot.y, 0.15f, 0.85f)), 12f);
                Sparks.Later(5f, () => Feedback.Say(L10n.T("Two days, according to the box"), Palette.Gold));
            }
            Daylight(high, day);
            Sparks.Glow(high, 90f, new Color(1f, 0.97f, 0.88f), 9f, day * 0.8f);
            Sparks.Shell(Look.Willow, high, 130f, Palette.Gold, Palette.Gold, 0, 0f);
            Sparks.Shell(Look.Willow, high, 85f, Palette.Gold, Palette.Silver, 0, 0f);
            Sparks.Shell(Look.Palm, high, 120f, Palette.Gold, Color.white, 0, 0f);
            Sparks.Shell(Look.Twin, high, 100f, Color.white, Palette.Gold, 0, 0f);
            Sparks.Later(0.4f, () => { Sounds.Play("komodo", null, 1f); PlayerSingleton<PlayerCamera>.Instance.StartCameraShake(1.8f, 1.6f); });
            Onlookers.Stunned(Eyes);
            Shades.Blind(at);
        });
        // What is left of it crackles down over the roofs.
        for (int i = 0; i < 22; i++)
        {
            Vector3 off = new(Next(r, -85f, 85f), Next(r, -55f, 25f), Next(r, -85f, 85f));
            float wait = Next(r, 2.2f, 6.5f), size = Next(r, 12f, 22f);
            Sparks.Later(fuse + climb + hush + wait, () => Sparks.Shell(Look.Crackle, high + off, size, Palette.Gold, Palette.Silver, 0, 0.3f));
        }
        return fuse + climb + hush + day + 4f;
    }

    // Turns the sound of the whole game down and back up. It is given back in any case when the fireworks end.
    private static void Hush(float seconds)
    {
        float before = _hushed ?? AudioListener.volume;
        _hushed = before;
        Run(seconds, t => AudioListener.volume = before * Mathf.Lerp(1f, 0.04f, Mathf.Clamp01(t / 0.25f)));
        Sparks.Later(seconds, Unhush);
    }

    private static void Unhush()
    {
        if (_hushed is not float before) return;
        AudioListener.volume = before;
        _hushed = null;
    }

    // One sun that shines down from the burst, and a weaker one from below that brightens the shadows.
    private static void Daylight(Vector3 from, float seconds)
    {
        PutOut();
        Vector3 down = Vector3.ProjectOnPlane(Eyes - from, Vector3.up).normalized * 0.35f + Vector3.down;
        foreach (var (way, share) in new[] { (down, 1f), (-down, 0.28f) })
        {
            var sun = new GameObject("WhiteChristmas daylight") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.None;
            sun.color = new Color(1f, 0.97f, 0.9f);
            sun.transform.rotation = Quaternion.LookRotation(way);
            Suns.Add(sun);
            Run(seconds, t =>
            {
                if (sun == null) return;
                sun.intensity = Mathf.Pow(3f * share * Left(t), 1f / 2.2f);
            });
        }
        Sparks.Later(seconds, PutOut);
        // The sky itself turns blue: a wide glow that stays behind the houses, wherever the player looks.
        var cam = PlayerSingleton<PlayerCamera>.Instance.transform;
        var sky = Sparks.Glow(cam.position + cam.forward * 450f, 4500f, new Color(0.22f, 0.5f, 1f), seconds);
        Run(seconds, t =>
        {
            sky.Move(cam.position + cam.forward * 450f, Quaternion.identity);
            sky.Brighten(2.4f * Left(t));
        });

        // Full for more than three seconds, then down with a flicker.
        float Left(float t) => !Options.Bright ? 0.3f * Mathf.Clamp01(t / 1.5f) * Mathf.Clamp01((seconds - t) / 2f) : t < 3.4f ? 1f : Mathf.Pow(1f - (t - 3.4f) / (seconds - 3.4f), 2f) * Random.Range(0.92f, 1.03f);
    }

    private static void PutOut()
    {
        foreach (var s in Suns) if (s != null) Object.Destroy(s.gameObject);
        Suns.Clear();
    }

    /// <summary>The ground below a point, or the same height as before where there is none close by.</summary>
    // The top of the untouched snow, for things that move over it.
    private static Vector3 OnSnow(bool road, Vector3 at, Vector3 before)
    {
        var floor = Ground(at, before);
        return floor + Vector3.up * (Bed.Untouched(floor, road) * 0.9f);
    }

    private static Vector3 Ground(Vector3 at, Vector3 before) =>
        Physics.Raycast(new Vector3(at.x, Mathf.Max(at.y, before.y) + 0.6f, at.z), Vector3.down, out var hit, 40f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore)
            ? hit.point : new Vector3(at.x, before.y, at.z);

    internal static int Count => Acts.Count;

    internal static void End()
    {
        Acts.Clear();
        Rests.Clear();
        PutOut();
        Unhush();
    }
}
