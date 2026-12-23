namespace WhiteChristmas.Santa;

/// <summary>
/// The way of the sleigh: points with the second at which it is there, joined by a smooth curve. All machines hold the
/// same points and the same clock, so they see the sleigh in the same place.
/// </summary>
internal sealed class Route
{
    internal sealed class Stop { public float T, X, Y, Z; internal Vector3 At => new(X, Y, Z); }

    /// <summary>A swerve after a hit, laid over the curve.</summary>
    internal sealed class Dodge { public float T; public int Kind; public float Side = 1f; }

    internal const int DodgeKinds = 3;
    private const float DodgeSeconds = 2.2f;

    internal readonly List<Stop> Stops = new();
    internal readonly List<Dodge> Dodges = new();

    internal float End => Stops.Count == 0 ? 0f : Stops[^1].T;

    /// <summary>Index of the stop that was passed last.</summary>
    internal int Passed(float t)
    {
        int i = 0;
        while (i + 1 < Stops.Count && Stops[i + 1].T <= t) i++;
        return i;
    }

    /// <summary>Replaces everything from an index on.</summary>
    internal void Lay(int from, IEnumerable<Stop> stops)
    {
        if (from < Stops.Count) Stops.RemoveRange(from, Stops.Count - from);
        Stops.AddRange(stops);
    }

    private Vector3 Tangent(int i)
    {
        int a = Mathf.Max(i - 1, 0), b = Mathf.Min(i + 1, Stops.Count - 1);
        return b == a ? Vector3.zero : (Stops[b].At - Stops[a].At) / Mathf.Max(0.01f, Stops[b].T - Stops[a].T);
    }

    private Vector3 Curve(float t)
    {
        if (Stops.Count == 0) return Vector3.zero;
        int i = Passed(t);
        if (i + 1 >= Stops.Count) return Stops[^1].At + Tangent(Stops.Count - 1) * Mathf.Max(0f, t - Stops[^1].T);
        Stop a = Stops[i], b = Stops[i + 1];
        float h = Mathf.Max(0.01f, b.T - a.T), s = Mathf.Clamp01((t - a.T) / h), s2 = s * s, s3 = s2 * s;
        return a.At * (2f * s3 - 3f * s2 + 1f) + Tangent(i) * (h * (s3 - 2f * s2 + s)) + b.At * (3f * s2 - 2f * s3) + Tangent(i + 1) * (h * (s3 - s2));
    }

    internal Vector3 At(float t)
    {
        Vector3 at = Curve(t);
        foreach (var d in Dodges)
        {
            float u = (t - d.T) / DodgeSeconds;
            if (u <= 0f || u >= 1f) continue;
            float swing = Mathf.Sin(Mathf.PI * u);
            Vector3 ahead = Vector3.ProjectOnPlane(Curve(t + 0.1f) - Curve(t - 0.1f), Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead);
            at += d.Kind switch
            {
                0 => right * (d.Side * 5.5f * Mathf.Sin(2f * Mathf.PI * u) * swing) + Vector3.up * (0.8f * swing),
                1 => Vector3.up * (4.5f * swing * swing),
                _ => Vector3.up * (2f * swing) + right * (d.Side * 2.5f * swing * swing),
            };
        }
        return at;
    }

    /// <summary>Metres per second.</summary>
    internal Vector3 Velocity(float t) => (At(t + 0.12f) - At(t - 0.12f)) / 0.24f;

    /// <summary>Looks along the way and leans into the turn.</summary>
    internal Quaternion Facing(float t)
    {
        Vector3 ahead = Velocity(t);
        if (ahead.sqrMagnitude < 0.00001f) return Quaternion.identity;
        Vector3 pull = (At(t + 0.4f) - 2f * At(t) + At(t - 0.4f)) / 0.16f;
        var flat = Quaternion.LookRotation(ahead);
        float roll = Mathf.Clamp(-Vector3.Dot(pull, flat * Vector3.right) * 2.6f, -42f, 42f);
        foreach (var d in Dodges)
        {
            float u = (t - d.T) / (DodgeSeconds * 0.7f);
            // Once around the own axis.
            if (d.Kind == 2 && u > 0f && u < 1f) roll -= d.Side * 360f * Mathf.SmoothStep(0f, 1f, u);
        }
        return flat * Quaternion.Euler(0f, 0f, roll);
    }
}
