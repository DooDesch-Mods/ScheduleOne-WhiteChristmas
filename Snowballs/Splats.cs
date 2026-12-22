using Il2CppScheduleOne.NPCs;

namespace WhiteChristmas.Snowballs;

/// <summary>Snow that sticks where a ball burst: on walls, cars, coats and faces. It slides, shrinks and is gone.</summary>
internal static class Splats
{
    private const int Most = 90;

    private sealed class Splat
    {
        internal Transform Body = null!;
        internal Vector3 Scale, Slide;
        internal float Born, Life;
    }

    private static readonly List<Splat> All = new();

    internal static void OnSurface(Transform on, Vector3 at, Vector3 normal, float size, bool yellow = false)
    {
        int bits = Random.Range(3, 6);
        for (int i = 0; i < bits; i++)
        {
            float s = (i == 0 ? 0.085f : Random.Range(0.018f, 0.045f)) * size;
            Vector3 side = Vector3.ProjectOnPlane(Random.onUnitSphere, normal).normalized * (i == 0 ? 0f : Random.Range(0.06f, 0.17f) * size);
            Add(on, at + side, normal, new Vector3(s * Random.Range(0.85f, 1.2f), s * Random.Range(0.85f, 1.2f), s * 0.32f), Random.Range(24f, 45f),
                Mathf.Abs(normal.y) < 0.5f ? Vector3.down * 0.002f : Vector3.zero, yellow);
        }
    }

    internal static void OnNpc(NPC npc, Vector3 at, Vector3 dir, bool face, float size, bool yellow = false)
    {
        var avatar = npc.Avatar;
        if (avatar == null) return;
        Transform? bone = face ? avatar.Effects?.HeadBone : avatar.MiddleSpine;
        if (bone == null) return;
        if (face)
        {
            // A mask of snow in the face, whatever side the ball came from, reads best from the front.
            Vector3 centre = bone.position + Vector3.up * 0.09f;
            Vector3 front = Vector3.Dot(-dir, avatar.transform.forward) > 0.1f ? Vector3.Lerp(avatar.transform.forward, -dir, 0.35f).normalized : -dir;
            for (int i = 0; i < 5; i++)
            {
                float s = (i == 0 ? 0.075f : Random.Range(0.02f, 0.042f)) * size;
                Vector3 side = i == 0 ? Vector3.zero : Vector3.ProjectOnPlane(Random.onUnitSphere, front).normalized * Random.Range(0.04f, 0.1f);
                Add(bone, centre + front * 0.125f + side, front, new Vector3(s * 1.1f, s, s * 0.45f), Random.Range(9f, 16f), Vector3.down * 0.0025f, yellow);
            }
        }
        else
            for (int i = 0; i < 4; i++)
            {
                float s = (i == 0 ? 0.075f : Random.Range(0.02f, 0.04f)) * size;
                Vector3 side = i == 0 ? Vector3.zero : Vector3.ProjectOnPlane(Random.onUnitSphere, dir).normalized * Random.Range(0.05f, 0.12f);
                Add(bone, at + side, -dir, new Vector3(s, s, s * 0.4f), Random.Range(10f, 18f), Vector3.down * 0.002f, yellow);
            }
    }

    private static void Add(Transform on, Vector3 at, Vector3 normal, Vector3 scale, float life, Vector3 slide, bool yellow)
    {
        if (All.Count >= Most) { Remove(0); }
        var body = Effects.Lump("snow splat", 0).transform;
        if (yellow) body.GetComponent<MeshRenderer>().sharedMaterial = YellowSnow.Material;
        body.SetPositionAndRotation(at, Quaternion.LookRotation(normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
        body.localScale = scale;
        body.SetParent(on, true);
        All.Add(new Splat { Body = body, Scale = body.localScale, Slide = slide, Born = Time.time, Life = life });
    }

    internal static void Tick()
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var s = All[i];
            float t = (Time.time - s.Born) / s.Life;
            if (s.Body == null || t >= 1f) { Remove(i); continue; }
            s.Body.localScale = s.Scale * Mathf.Sqrt(1f - t);
            s.Body.position += s.Slide * Time.deltaTime;
        }
    }

    private static void Remove(int i)
    {
        if (All[i].Body != null) Object.Destroy(All[i].Body.gameObject);
        All.RemoveAt(i);
    }

    internal static void End() { while (All.Count > 0) Remove(All.Count - 1); }
}
