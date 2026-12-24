namespace WhiteChristmas.Snowballs;

/// <summary>Lumps of snow that break off where a ball bursts, tumble, bounce once and melt away.</summary>
internal static class Crumbs
{
    private const int Most = 90;

    private sealed class Crumb
    {
        internal Transform Body = null!;
        internal MeshRenderer Look = null!;
        internal MeshFilter Shape = null!;
        internal Mesh Lump = null!;
        internal Vector3 Velocity, Spin;
        internal float Size, Until, Floor;
        internal bool Bounced, Live;
    }

    private static readonly List<Crumb> All = new();
    private static int _next;

    internal static void Scatter(Vector3 at, Vector3 normal, float size, bool yellow, float force = 1f)
    {
        float floor = Physics.Raycast(at + normal * 0.15f + Vector3.up * 0.05f, Vector3.down, out var hit, 4f, ~LayerMask.GetMask("Ignore Raycast", "Player", "NPC"), QueryTriggerInteraction.Ignore) ? hit.point.y + 0.05f : at.y - 4f;
        int count = Mathf.RoundToInt(13 * size);
        for (int i = 0; i < count; i++)
        {
            var c = Next();
            // Small ones are common and fast, a few large ones stay close.
            float big = Mathf.Pow(Random.value, 2.6f);
            Vector3 way = Vector3.Slerp(normal, Random.onUnitSphere, Random.Range(0.25f, 0.62f));
            if (Vector3.Dot(way, normal) < 0.05f) way += normal * 0.4f;
            c.Velocity = way.normalized * Mathf.Lerp(4.6f, 1.6f, big) * Random.Range(0.6f, 1.15f) * force + Vector3.up * 0.9f * force;
            c.Spin = Random.onUnitSphere * Random.Range(200f, 900f);
            c.Size = Mathf.Lerp(0.007f, 0.032f, big) * size;
            c.Until = Time.time + Random.Range(0.7f, 1.5f);
            c.Floor = floor;
            c.Bounced = false;
            c.Live = true;
            c.Shape.sharedMesh = c.Lump;
            c.Look.sharedMaterial = yellow ? YellowSnow.Material : Effects.Snow;
            c.Body.position = at + normal * 0.03f + Random.insideUnitSphere * 0.04f;
            c.Body.rotation = Random.rotation;
            c.Body.localScale = Vector3.one * c.Size;
            c.Body.gameObject.SetActive(true);
        }
    }

    /// <summary>Lumps of a chosen size out of something large; <paramref name="within"/> is how far around the place they start.</summary>
    internal static void Pieces(Vector3 at, Vector3 way, float size, int count, float force, float within = 0.05f)
    {
        float floor = Physics.Raycast(at + Vector3.up * 0.2f, Vector3.down, out var hit, 30f, LayerMask.GetMask("Default", "Terrain"), QueryTriggerInteraction.Ignore) ? hit.point.y + 0.05f : at.y - 4f;
        for (int i = 0; i < count; i++)
        {
            var c = Next();
            float big = Mathf.Pow(Random.value, 1.8f);
            Vector3 out3 = Random.onUnitSphere;
            c.Velocity = (Vector3.Slerp(way, out3, Random.Range(0.3f, 0.8f)) * Mathf.Lerp(4.8f, 1.8f, big) + Vector3.up * 1.1f) * force * Random.Range(0.6f, 1.2f);
            c.Spin = Random.onUnitSphere * Mathf.Lerp(700f, 120f, big);
            c.Size = Mathf.Lerp(0.25f, 1f, big) * size;
            c.Until = Time.time + Random.Range(1.2f, 2.4f) + size * 3f;
            c.Floor = floor + c.Size * 0.4f;
            c.Bounced = false;
            c.Live = true;
            // Close up a large lump shows the same packed snow as the ball it came from.
            bool large = c.Size > 0.07f;
            c.Shape.sharedMesh = large ? Rolling.Looks.Shape("ball") : c.Lump;
            c.Look.sharedMaterial = large ? Rolling.Looks.Snow : Effects.Snow;
            c.Body.position = at + out3 * within * Random.value;
            c.Body.rotation = Random.rotation;
            c.Body.localScale = Vector3.one * c.Size;
            c.Body.gameObject.SetActive(true);
        }
    }

    private static Crumb Next()
    {
        if (All.Count < Most)
        {
            var body = Effects.Lump("snow crumb", 0);
            var shape = body.GetComponent<MeshFilter>();
            All.Add(new Crumb { Body = body.transform, Look = body.GetComponent<MeshRenderer>(), Shape = shape, Lump = shape.sharedMesh });
            return All[^1];
        }
        _next = (_next + 1) % All.Count;
        return All[_next];
    }

    internal static void Tick()
    {
        float dt = Time.deltaTime;
        foreach (var c in All)
        {
            if (!c.Live) continue;
            float left = c.Until - Time.time;
            if (left <= 0f || c.Body == null)
            {
                c.Live = false;
                if (c.Body != null) c.Body.gameObject.SetActive(false);
                continue;
            }
            c.Velocity += Vector3.down * 9.2f * dt;
            var at = c.Body.position + c.Velocity * dt;
            if (at.y < c.Floor && c.Velocity.y < 0f)
            {
                at.y = c.Floor;
                c.Velocity = c.Bounced ? Vector3.zero : new Vector3(c.Velocity.x * 0.35f, -c.Velocity.y * 0.22f, c.Velocity.z * 0.35f);
                c.Spin *= c.Bounced ? 0f : 0.4f;
                c.Bounced = true;
            }
            c.Body.position = at;
            c.Body.Rotate(c.Spin * dt, Space.Self);
            c.Body.localScale = Vector3.one * c.Size * Mathf.Clamp01(left * 3f);
        }
    }

    internal static void End()
    {
        foreach (var c in All) if (c.Body != null) Object.Destroy(c.Body.gameObject);
        All.Clear();
    }
}
