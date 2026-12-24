using WhiteChristmas.Snowballs;

namespace WhiteChristmas.Rolling;

/// <summary>What is seen, heard and felt when a ball loses a piece or falls apart.</summary>
internal static class Breaking
{
    internal static void Chip(Roll r, Rolls.Blow b)
    {
        var at = new Vector3(b.X, b.Y, b.Z);
        var way = new Vector3(b.Dx, b.Dy, b.Dz);
        Vector3 outwards = (at - r.At).normalized;
        if (outwards == Vector3.zero) outwards = -way;
        if (r.Man == null && b.R > 0f && b.R < r.Radius)
        {
            r.At.y -= r.Radius - b.R;
            r.TargetRadius = b.R;
            Rolls.Resize(r, b.R);
            r.Target = r.At;
            r.Body.position = r.At;
        }
        if (r.Man != null) Snowman.Wobble(r.Man, 1f);
        Motion.Squeeze(r, 0.13f);
        Effects.Burst("BallBurst", at, outwards, 1f + Mathf.Min(1.5f, r.Radius));
        Crumbs.Pieces(at, outwards, Mathf.Clamp(r.Radius * 0.16f, 0.04f, 0.3f), 10, 1f);
        Sounds.Play("chunk", at, 0.9f, Random.Range(0.9f, 1.1f) * Mathf.Lerp(1.2f, 0.7f, Mathf.Clamp01(r.Radius / 2f)), 35f);
        Motion.Shake(at, 0.35f, 0.15f);
    }

    internal static void Burst(Roll r, Vector3 way)
    {
        float radius = r.Radius, heavy = Mathf.Clamp01(radius / 1.8f);
        way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.up;
        if (radius < 0.2f)
        {
            Effects.Burst("BallBurst", r.At, Vector3.up - way * 0.5f, 1.1f);
            Crumbs.Scatter(r.At, Vector3.up, 1f + radius * 4f, false);
            Sounds.PlayAny("splat", 3, r.At, 0.95f, 1f, 35f);
            return;
        }
        // Clouds all over the body, lumps that fly the way of the blow, and what is left falls straight down.
        int clouds = Mathf.Clamp(Mathf.RoundToInt(3 + radius * 5f), 3, 12);
        for (int i = 0; i < clouds; i++)
        {
            Vector3 d = Random.onUnitSphere;
            d.y = Mathf.Abs(d.y) * 0.8f;
            Effects.Burst("BallBurst", r.At + d * radius * 0.6f, d + way * 0.6f, 1.2f + radius * 2.2f, 4f);
        }
        Crumbs.Pieces(r.At, (way * 0.7f + Vector3.up).normalized, Mathf.Clamp(radius * 0.22f, 0.05f, 0.45f), 48, 1f + radius * 0.8f, radius * 0.7f);
        Snow.Tracks.Dent(r.At, radius * 1.2f, 0.6f, 1f);
        Sounds.PlayAny("crumble", 2, r.At, 1f, Mathf.Lerp(1.35f, 0.62f, heavy), 40f + radius * 25f);
        if (heavy > 0.4f) Sounds.Play("chunk", r.At, 1f, 0.55f, 60f);
        Motion.Shake(r.At, 0.45f + radius * 0.6f, 0.3f + heavy * 0.4f);
    }
}
