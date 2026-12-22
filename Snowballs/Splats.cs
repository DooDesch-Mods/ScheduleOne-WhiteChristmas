using Il2CppScheduleOne.NPCs;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// Snow that sticks where a ball burst: on walls, cars, coats and faces. On a wall the heap in the middle lets go after
/// a while, slides down and falls off; the crust melts away.
/// </summary>
internal static class Splats
{
    private const int Most = 50;
    private const float PopSeconds = 0.11f;

    private sealed class Splat
    {
        internal Transform Body = null!;
        internal Mesh Shape = null!;
        internal Vector3 Scale, Slide;
        internal float Born, Life;
    }

    private sealed class Clump
    {
        internal Transform Body = null!;
        internal Vector3 Normal, Scale;
        internal float LetsGo, Speed, Way, Room, Size;
        internal bool Yellow;
    }

    private static readonly List<Splat> All = new();
    private static readonly List<Clump> Clumps = new();

    internal static void OnSurface(Transform on, Vector3 at, Vector3 normal, float size, bool yellow = false)
    {
        bool wall = Mathf.Abs(normal.y) < 0.5f;
        var turn = Quaternion.LookRotation(normal, wall ? Vector3.up : Random.onUnitSphere);
        Add(on, at, turn, 0.17f * size, 0.05f * size, true, 0f, Random.Range(28f, 50f), Vector3.zero, yellow);
        if (wall) AddClump(on, at, normal, size, yellow);
    }

    internal static void OnNpc(NPC npc, Vector3 at, Vector3 dir, bool face, float size, bool yellow = false)
    {
        var avatar = npc.Avatar;
        if (avatar == null) return;
        Transform? bone = face ? avatar.Effects?.HeadBone : avatar.MiddleSpine;
        if (bone == null) return;
        if (!face)
        {
            Add(bone, at, Quaternion.LookRotation(-dir), 0.115f * size, 0.035f * size, false, 3f, Random.Range(10f, 18f), Vector3.down * 0.002f, yellow);
            return;
        }
        // A mask of snow in the face, whatever side the ball came from, reads best from the front.
        Vector3 centre = bone.position + Vector3.up * 0.09f;
        Vector3 front = Vector3.Dot(-dir, avatar.transform.forward) > 0.1f ? Vector3.Lerp(avatar.transform.forward, -dir, 0.35f).normalized : -dir;
        Add(bone, centre + front * 0.12f, Quaternion.LookRotation(front), 0.115f * size, 0.045f * size, false, 4.5f, Random.Range(9f, 16f), Vector3.down * 0.0025f, yellow);
    }

    private static void Add(Transform on, Vector3 at, Quaternion turn, float radius, float thick, bool fit, float bend, float life, Vector3 slide, bool yellow)
    {
        if (All.Count >= Most) Remove(0);
        var body = new GameObject("snow splat").transform;
        body.SetPositionAndRotation(at, turn);
        var shape = SplatMesh.Make(radius, thick, fit ? body : null, bend);
        body.gameObject.AddComponent<MeshFilter>().sharedMesh = shape;
        var look = body.gameObject.AddComponent<MeshRenderer>();
        look.sharedMaterial = yellow ? YellowSnow.Material : Effects.Snow;
        look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        body.SetParent(on, true);
        All.Add(new Splat { Body = body, Shape = shape, Scale = body.localScale, Slide = slide, Born = Time.time, Life = life });
    }

    private static void AddClump(Transform on, Vector3 at, Vector3 normal, float size, bool yellow)
    {
        if (Clumps.Count >= Most) RemoveClump(0);
        float wide = 0.075f * size * Random.Range(0.85f, 1.2f);
        var body = Effects.Lump("snow clump", 0).transform;
        if (yellow) body.GetComponent<MeshRenderer>().sharedMaterial = YellowSnow.Material;
        body.SetPositionAndRotation(at + normal * wide * 0.3f, Quaternion.LookRotation(normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
        body.localScale = new Vector3(wide, wide, wide * 0.62f);
        body.SetParent(on, true);
        // It must not slide into the ground.
        float room = Physics.Raycast(at + normal * 0.06f, Vector3.down, out RaycastHit hit, 3f, ~LayerMask.GetMask("Ignore Raycast", "Player", "NPC"), QueryTriggerInteraction.Ignore) ? hit.distance - 0.08f : 3f;
        Clumps.Add(new Clump { Body = body, Normal = normal, Scale = body.localScale, Size = size, Yellow = yellow, LetsGo = Time.time + Random.Range(0.9f, 4.5f), Room = Mathf.Min(room, Random.Range(0.12f, 0.5f)) });
    }

    internal static void Tick()
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var s = All[i];
            float age = Time.time - s.Born, t = age / s.Life;
            if (s.Body == null || t >= 1f) { Remove(i); continue; }
            // It shoots out over its size, settles, and in the end sinks into the wall.
            float pop = Mathf.Clamp01(age / PopSeconds), wide = Mathf.Lerp(0.35f, 1f, 1f - (1f - pop) * (1f - pop)) + 0.12f * Mathf.Sin(pop * Mathf.PI);
            float melt = Mathf.Clamp01((t - 0.6f) / 0.4f);
            wide *= 1f - 0.22f * melt;
            s.Body.localScale = Vector3.Scale(s.Scale, new Vector3(wide, wide, Mathf.Lerp(1.9f, 1f, pop) * (1f - 0.92f * melt)));
            s.Body.position += s.Slide * Time.deltaTime;
        }
        for (int i = Clumps.Count - 1; i >= 0; i--)
        {
            var c = Clumps[i];
            if (c.Body == null) { Clumps.RemoveAt(i); continue; }
            if (Time.time < c.LetsGo) continue;
            // Wet snow sticks and slips in turns, faster each time.
            c.Speed += Time.deltaTime * 0.16f;
            float step = c.Speed * (0.35f + 0.65f * Mathf.PerlinNoise(Time.time * 3.1f, i * 7.7f)) * Time.deltaTime;
            c.Way += step;
            c.Body.position += Vector3.down * step;
            c.Body.localScale = c.Scale * Mathf.Lerp(1f, 0.72f, c.Way / Mathf.Max(0.01f, c.Room));
            if (c.Way < c.Room) continue;
            Crumbs.Scatter(c.Body.position, c.Normal, 0.4f * c.Size, c.Yellow, 0.25f);
            RemoveClump(i);
        }
    }

    private static void Remove(int i)
    {
        if (All[i].Body != null) Object.Destroy(All[i].Body.gameObject);
        if (All[i].Shape != null) Object.Destroy(All[i].Shape);
        All.RemoveAt(i);
    }

    private static void RemoveClump(int i)
    {
        if (Clumps[i].Body != null) Object.Destroy(Clumps[i].Body.gameObject);
        Clumps.RemoveAt(i);
    }

    internal static void End()
    {
        while (All.Count > 0) Remove(All.Count - 1);
        while (Clumps.Count > 0) RemoveClump(Clumps.Count - 1);
    }
}
