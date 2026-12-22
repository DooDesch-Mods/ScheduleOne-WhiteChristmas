using WhiteChristmas.Snow;

namespace WhiteChristmas.Snowballs;

/// <summary>
/// The shape snow takes where a ball burst: a lumpy heap in the middle, a torn crust with long fingers around it and
/// drops beyond. Every one is different, ends at the edges of what it hit and follows its surface.
/// </summary>
internal static class SplatMesh
{
    private const int Around = 64, Rings = 11, Ways = 12, Steps = 3;
    // How far a surface may jump before the snow ends there, and how far it is looked for.
    private const float Jump = 0.045f, Look = 0.07f;

    /// <summary>
    /// Built around the origin with +z as the way out of the surface. With <paramref name="frame"/> the snow is fitted
    /// to the colliders behind it; without, it bends back by <paramref name="bend"/> x distance², like around a head.
    /// </summary>
    internal static Mesh Make(float radius, float thick, Transform? frame, float bend)
    {
        var drop = new float[Ways, Steps + 1];
        var limit = new float[Ways];
        Fit(radius, frame, drop, limit);

        var edge = new float[Around];
        for (int a = 0; a < Around; a++) edge[a] = radius * Random.Range(0.56f, 0.6f);
        int fingers = Random.Range(8, 13);
        for (int f = 0; f < fingers; f++)
        {
            float at = Random.value * Mathf.PI * 2f, wide = Random.Range(0.13f, 0.3f), lengthOf = radius * Random.Range(0.05f, 0.4f);
            for (int a = 0; a < Around; a++)
            {
                float d = Mathf.DeltaAngle(at * Mathf.Rad2Deg, a * 360f / Around) * Mathf.Deg2Rad / wide;
                edge[a] += lengthOf * Mathf.Exp(-d * d);
            }
        }
        for (int a = 0; a < Around; a++) edge[a] = Mathf.Min(edge[a], Between(limit, a / (float)Around));

        var verts = new List<Vector3>();
        var tris = new List<int>();
        float o = Random.value * 90f;
        verts.Add(new Vector3(0, 0, Height(0, 0, 0, radius, thick, o) + Behind(drop, 0, 0, radius)));
        for (int i = 1; i <= Rings; i++)
            for (int a = 0; a < Around; a++)
            {
                float turn = a / (float)Around, angle = turn * Mathf.PI * 2f, share = i / (float)Rings, r = share * edge[a];
                float x = Mathf.Cos(angle) * r, y = Mathf.Sin(angle) * r;
                float h = i == Rings ? -0.004f : Height(x, y, share, radius, thick, o);
                verts.Add(new Vector3(x, y, h + Behind(drop, turn, r, radius) - bend * r * r));
            }
        for (int a = 0; a < Around; a++)
        {
            int b = (a + 1) % Around;
            tris.AddRange(new[] { 0, 1 + a, 1 + b });
            for (int i = 0; i < Rings - 1; i++)
            {
                int p = 1 + i * Around, q = p + Around;
                tris.AddRange(new[] { p + a, q + a, q + b, p + a, q + b, p + b });
            }
        }

        int drops = Random.Range(9, 16);
        for (int n = 0; n < drops; n++)
        {
            float turn = Random.value, angle = turn * Mathf.PI * 2f;
            float r = edge[(int)(turn * Around) % Around] + radius * Random.Range(0.06f, 0.55f), size = radius * Random.Range(0.025f, 0.085f);
            if (r + size * 1.6f > Between(limit, turn)) continue;
            Drop(verts, tris, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)), r, size, Behind(drop, turn, r, radius) - bend * r * r);
        }

        var mesh = new Mesh { name = "WC splat", hideFlags = HideFlags.HideAndDontSave, vertices = verts.ToArray(), triangles = tris.ToArray() };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static float Height(float x, float y, float share, float radius, float thick, float o)
    {
        float coarse = Mathf.PerlinNoise(x * 34f + o, y * 34f + 7f), fine = Mathf.PerlinNoise(x * 105f + 31f, y * 105f + o);
        float r2 = (x * x + y * y) / (radius * radius), heap = Mathf.Exp(-r2 / 0.11f);
        // The crust ends blunt, not in a knife edge.
        float crust = Mathf.Pow(1f - share * share, 0.35f);
        return thick * crust * (0.14f + 0.42f * coarse + 0.34f * fine + heap * (0.35f + 0.85f * coarse));
    }

    // A small dome, drawn out along the way it flew.
    private static void Drop(List<Vector3> verts, List<int> tris, Vector3 way, float r, float size, float z)
    {
        const int n = 8;
        var side = new Vector3(-way.y, way.x);
        float stretch = Random.Range(1f, 1.7f);
        int first = verts.Count;
        verts.Add(way * r + new Vector3(0, 0, z + size * 0.7f));
        for (int ring = 0; ring < 2; ring++)
            for (int k = 0; k < n; k++)
            {
                float a = k * Mathf.PI * 2f / n, w = ring == 0 ? 0.68f : 1f;
                verts.Add(way * (r + Mathf.Cos(a) * size * w * stretch) + side * (Mathf.Sin(a) * size * w) + new Vector3(0, 0, z + (ring == 0 ? size * 0.5f : -0.004f)));
            }
        for (int k = 0; k < n; k++)
        {
            int l = (k + 1) % n, p = first + 1, q = p + n;
            tris.AddRange(new[] { first, p + k, p + l, p + k, q + k, q + l, p + k, q + l, p + l });
        }
    }

    // Feels for the surface in a few directions: how deep it lies there, and where it ends.
    private static void Fit(float radius, Transform? frame, float[,] drop, float[] limit)
    {
        for (int w = 0; w < Ways; w++) limit[w] = radius * 2f;
        if (frame == null) return;
        int mask = ~LayerMask.GetMask("Ignore Raycast", "Player", "NPC", "Viewmodel");
        for (int w = 0; w < Ways; w++)
        {
            float a = w * Mathf.PI * 2f / Ways, last = 0f;
            Vector3 way = frame.right * Mathf.Cos(a) + frame.up * Mathf.Sin(a);
            for (int s = 1; s <= Steps; s++)
            {
                float r = radius * 1.35f * s / Steps;
                bool there = Physics.Raycast(frame.position + way * r + frame.forward * Look, -frame.forward, out RaycastHit hit, Look * 2f, mask, QueryTriggerInteraction.Ignore);
                float depth = there ? Look - hit.distance : 0f;
                if (!there || Mathf.Abs(depth - last) > Jump)
                {
                    limit[w] = radius * 1.35f * (s - 0.75f) / Steps;
                    for (int rest = s; rest <= Steps; rest++) drop[w, rest] = last;
                    break;
                }
                drop[w, s] = last = depth;
            }
        }
    }

    private static float Between(float[] of, float turn)
    {
        float t = turn * Ways;
        int a = (int)t % Ways;
        return Mathf.Lerp(of[a], of[(a + 1) % Ways], t - (int)t);
    }

    private static float Behind(float[,] drop, float turn, float r, float radius)
    {
        float t = turn * Ways, s = Mathf.Min(Steps - 0.001f, r / (radius * 1.35f) * Steps);
        int a = (int)t % Ways, b = (a + 1) % Ways, i = (int)s;
        return Mathf.Lerp(Mathf.Lerp(drop[a, i], drop[a, i + 1], s - i), Mathf.Lerp(drop[b, i], drop[b, i + 1], s - i), t - (int)t);
    }
}
