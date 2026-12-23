using System.Reflection;
using S1API.Utils;
using WhiteChristmas.Gifts;

namespace WhiteChristmas.Tree;

/// <summary>Wraps a gift: box, lid, paper made in code, ribbon and bow or a piece of string.</summary>
internal static class Wrapping
{
    internal readonly record struct Box(float Wide, float High, float Deep, Transform Body, Transform Lid, Vector3 TagAt, float TagWide, float TagTurn);

    private const int TextureSize = 256;
    // Width, height and depth in metres; Roundness is 2 for a hat box and high for a square one.
    private static readonly (Vector3 Size, float Roundness)[] Shapes =
    {
        (new(0.6f, 0.58f, 0.6f), 14f), (new(0.9f, 0.34f, 0.68f), 14f), (new(0.5f, 0.8f, 0.5f), 14f), (new(0.62f, 0.44f, 0.62f), 2f),
        (new(0.78f, 0.52f, 0.7f), 14f), (new(0.46f, 0.7f, 0.46f), 2f),
    };
    private const int Papers = 8, GoldPaper = 5, DealerPaper = 8, KraftPaper = 9;
    private static readonly Material?[] Paper = new Material?[10];
    private static readonly Dictionary<string, Material> Ribbons = new();
    private static Material? _sticker;

    private static readonly Color Red = new(0.66f, 0.05f, 0.07f), Green = new(0.07f, 0.42f, 0.18f), DeepGreen = new(0.03f, 0.25f, 0.14f),
        Blue = new(0.07f, 0.2f, 0.55f), White = new(0.94f, 0.95f, 0.97f), Gold = new(0.95f, 0.72f, 0.24f), Silver = new(0.82f, 0.85f, 0.9f),
        Purple = new(0.28f, 0.08f, 0.38f), Black = new(0.07f, 0.065f, 0.08f), Kraft = new(0.5f, 0.35f, 0.2f), Twine = new(0.3f, 0.2f, 0.1f);

    internal static void End()
    {
        Array.Clear(Paper, 0, Paper.Length);
        Ribbons.Clear();
        _sticker = null;
    }

    /// <summary>The size grows with the value of what is inside.</summary>
    private static float Size(float value) => Mathf.Lerp(0.8f, 1.18f, Mathf.InverseLerp(1f, 3.5f, Mathf.Log10(Mathf.Max(10f, value))));

    internal static Box Wrap(Gift gift, uint hash, Transform parent)
    {
        var (shape, round) = Shapes[(int)((hash >> 8) % (uint)Shapes.Length)];
        shape *= Size(gift.Value);
        float w = shape.x, h = shape.y, d = shape.z;
        bool junk = gift.Junk, dealer = gift.Kind == GiftKind.Dealer;
        if (junk) round = 7f;
        int paper = junk ? KraftPaper : dealer ? DealerPaper : gift.Friend == Friends.Maker || gift.ItemId == Fireworks.Wares.Bell ? GoldPaper : (int)((hash >> 16) % Papers);
        float dents = junk ? 0.035f : 0f;

        var body = Make.Node("body", parent, Vector3.zero).transform;
        var lid = Make.Node("lid", body, new Vector3(0f, h, 0f)).transform;
        var wrap = PaperMaterial(paper);
        var ribbon = junk ? Ribbon("string", Twine, 0f, 0.1f) : dealer ? Ribbon("gold", Gold, 0.15f, 0.6f) : RibbonFor(paper);
        float lidHigh = Mathf.Clamp(h * 0.24f, 0.08f, 0.15f), over = junk ? 0.012f : 0.022f, bevel = Mathf.Min(w, d) * 0.045f;
        float band = junk ? 0.02f : Mathf.Min(w, d) * 0.17f, thick = junk ? 0.02f : 0.012f;

        // The lid overlaps the body, so no two faces share a plane.
        var box = new Shell(w, d, round, 0f, h - 0.012f, bevel, dents, hash);
        var cap = new Shell(w + over * 2f, d + over * 2f, round, -lidHigh, 0.012f, bevel, dents, hash);
        Make.Show("box", body, Vector3.zero, box.Build(false), wrap);
        var card = Ribbon(junk ? "bare card" : "lining", junk ? Kraft * 0.8f : new Color(0.86f, 0.83f, 0.76f), 0f, 0.1f);
        Make.Show("inside", body, Vector3.zero, box.Lining(false), card, false);
        Make.Show("inside", lid, Vector3.zero, cap.Lining(true), card, false);
        Make.Show("tissue", body, Vector3.zero, box.Tissue(0.68f), junk ? card : Ribbon("tissue " + ribbon.name, Color.Lerp(ribbon.GetColor("_BaseColor"), White, 0.35f), 0f, 0.25f), false);
        Make.Show("top", lid, Vector3.zero, cap.Build(), wrap);
        foreach (bool across in new[] { false, true })
        {
            Make.Show("ribbon", body, Vector3.zero, box.Strap(across, band, thick, h - 0.012f - bevel, false), ribbon, false);
            Make.Show("ribbon", lid, Vector3.zero, cap.Strap(across, band, across ? thick : thick * 1.25f, 0f, true), ribbon, false);
        }
        Make.Show("bow", lid, new Vector3(0f, 0.012f + thick, 0f), Bow(Mathf.Min(w, d) * (junk ? 0.24f : 0.46f), junk ? 0.35f : 1f, junk ? 1 : 3), ribbon).transform.localRotation =
            Quaternion.Euler(0f, 20f + hash % 50u, 0f);

        // The tag hangs beside the ribbon, below the lid.
        float free = w / 2f - band / 2f, tag = Mathf.Min(0.24f, free * 0.86f), x = band / 2f + free * 0.5f;
        // On a drum the card stands out like a tangent, half its bulge away from the wall.
        float turn = Mathf.Atan2(box.Edge(x - 0.02f, d, w) - box.Edge(x + 0.02f, d, w), 0.04f), gap = 0.012f + (round < 3f ? tag * tag / (4f * w) : 0f);
        if (gift.Friend.Length > 0 && gift.Friend != Friends.Maker) Stickers(box, body, hash, band, h - lidHigh);
        var tagAt = new Vector3(x + Mathf.Sin(turn) * gap, (h - lidHigh) * 0.55f, box.Edge(x, d, w) + Mathf.Cos(turn) * gap);
        return new Box(w, h, d, body, lid, tagAt, tag, turn * Mathf.Rad2Deg);
    }

    // Gifts from people of the Discord carry its sticker: beside the tag on the front and on both sides.
    private static void Stickers(Shell box, Transform body, uint hash, float band, float high)
    {
        var look = StickerMaterial();
        if (look == null) return;
        for (int k = 0; k < 3; k++)
        {
            bool across = k > 0;
            float side = k == 2 ? -1f : 1f, free = (across ? box.Deep : box.Wide) / 2f - band / 2f;
            float radius = Mathf.Min(0.1f, free * 0.42f, high * 0.38f), turn = (int)((hash >> (k * 5)) % 41u) - 20;
            // The tag hangs on the other half of the front. On a drum the halves of two sides meet, so there the
            // stickers of the sides keep to the back.
            float half = across && box.Roundness >= 3f && (hash >> (k + 3) & 1u) == 0u ? 1f : -1f;
            Make.Show("sticker", body, Vector3.zero, box.Sticker(across, side, half * (band / 2f + free * 0.48f), high * 0.58f, radius, turn), look, false);
        }
    }

    private static Material? StickerMaterial()
    {
        if (_sticker != null) return _sticker;
        var picture = ImageUtils.LoadImageFromResource(Assembly.GetExecutingAssembly(), "WhiteChristmas.sticker-discord.png");
        if (picture == null)
        {
            Core.Log.Error("tree: the Discord sticker did not load, gifts go without it");
            return null;
        }
        // Copied into a texture with smaller steps, which keeps the mark calm from far away.
        var from = picture.texture;
        var texture = Make.Own(new Texture2D(from.width, from.height, TextureFormat.RGBA32, true), "sticker");
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.anisoLevel = 8;
        texture.SetPixels32(from.GetPixels32());
        texture.Apply(true);
        return _sticker = Make.Lit("sticker", Color.white, 0f, 0.6f, texture);
    }

    /// <summary>A box or a drum with rounded edges: one outline, drawn up from the ground and closed on top.</summary>
    private readonly record struct Shell(float Wide, float Deep, float Roundness, float From, float To, float Bevel, float Dents, uint Seed)
    {
        private const int Around = 72, Curve = 4;

        /// <summary>How far the side is from the middle at an offset along the other axis.</summary>
        internal float Edge(float offset, float along, float other) =>
            along / 2f * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(offset) / (other / 2f), Roundness)), 1f / Roundness);

        private Vector3 Dent(Vector3 p)
        {
            if (Dents <= 0f) return p;
            float n = Seed % 97u;
            return p + new Vector3(Mathf.PerlinNoise(p.y * 6f + n, p.z * 6f + 3f) - 0.5f, Mathf.PerlinNoise(p.z * 6f + n, p.x * 6f + 7f) - 0.5f,
                Mathf.PerlinNoise(p.x * 6f + n, p.y * 6f + 13f) - 0.5f) * Dents;
        }

        // Height, distance from the full outline, and how far the surface faces up.
        private List<(float Y, float In, float Up)> Profile(bool below)
        {
            var rows = new List<(float, float, float)>();
            if (below) for (int k = 0; k < Curve; k++) { float a = Mathf.PI / 2f * (1f - (float)k / Curve); rows.Add((From + Bevel * (1f - Mathf.Sin(a)), Bevel * (1f - Mathf.Cos(a)), -Mathf.Sin(a))); }
            else rows.Add((From, 0f, 0f));
            rows.Add((From + Bevel, 0f, 0f));
            rows.Add(((From + To) / 2f, 0f, 0f));
            for (int k = 0; k <= Curve; k++) { float a = Mathf.PI / 2f * k / Curve; rows.Add((To - Bevel * (1f - Mathf.Sin(a)), Bevel * (1f - Mathf.Cos(a)), Mathf.Sin(a))); }
            return rows;
        }

        private List<(float X, float Z, float Nx, float Nz, float Way)> Outline(out float way)
        {
            var outline = new List<(float X, float Z, float Nx, float Nz, float Way)>();
            way = 0f;
            Vector2 last = default;
            for (int i = 0; i <= Around; i++)
            {
                // The seam sits in a corner at the back.
                float a = Mathf.PI * 2f * i / Around - Mathf.PI * 0.75f, c = Mathf.Cos(a), s = Mathf.Sin(a), e = 2f / Roundness;
                float x = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e), z = Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), e);
                var at = new Vector2(x * Wide / 2f, z * Deep / 2f);
                if (i > 0) way += (at - last).magnitude;
                last = at;
                var n = new Vector2(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(x), Roundness - 1f) / Wide, Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(z), Roundness - 1f) / Deep).normalized;
                outline.Add((x, z, n.x, n.y, way));
            }
            return outline;
        }

        internal Mesh Build(bool closed = true)
        {
            var g = new Grid();
            var outline = Outline(out float way);
            // A whole number of tiles goes around, so the pattern meets itself.
            float tiles = Mathf.Max(1f, Mathf.Round(way * Tiles)) / way;
            var rows = Profile(From >= 0f);
            Shell self = this;
            g.Add(rows.Count, outline.Count, (r, k) =>
            {
                var (y, inset, up) = rows[r];
                var o = outline[k];
                float flat = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                var p = new Vector3(o.X * (self.Wide / 2f - inset), y, o.Z * (self.Deep / 2f - inset));
                return (self.Dent(p), new Vector3(o.Nx * flat, up, o.Nz * flat), new Vector2(o.Way * tiles, y * Tiles));
            });
            if (closed) self.Disc(g, outline, self.Bevel, _ => self.To, Vector3.up);
            return g.Mesh("parcel");
        }

        // Closes an outline with rings that get smaller towards the middle.
        private void Disc(Grid g, List<(float X, float Z, float Nx, float Nz, float Way)> outline, float inset, Func<Vector2, float> height, Vector3 facing, int rings = 5)
        {
            Shell self = this;
            g.Add(rings, outline.Count, (r, k) =>
            {
                var o = outline[k];
                float part = 1f - (float)r / (rings - 1);
                var at = new Vector2(o.X * (self.Wide / 2f - inset) * part, o.Z * (self.Deep / 2f - inset) * part);
                float y = height(at);
                var slope = new Vector3(height(at - Vector2.right * 0.01f) - height(at + Vector2.right * 0.01f), 0.02f, height(at - Vector2.up * 0.01f) - height(at + Vector2.up * 0.01f)).normalized;
                return (self.Dent(new Vector3(at.x, y, at.y)), facing.y > 0f ? slope : facing, at * Tiles);
            });
        }

        /// <summary>The inside: of a box open at the top, or of a lid open at the bottom.</summary>
        internal Mesh Lining(bool lid)
        {
            const float card = 0.006f;
            var g = new Grid();
            var outline = Outline(out _);
            float inset = lid ? card : Bevel + card, open = lid ? From : To, end = lid ? To - card : From + card * 2f;
            var rows = new[] { (Y: open, In: lid ? 0f : Bevel, Up: lid ? -1f : 1f), (Y: open, In: inset, Up: lid ? -0.7f : 0.7f), (Y: Mathf.Lerp(open, end, 0.08f), In: inset, Up: 0f), (Y: end, In: inset, Up: 0f) };
            Shell self = this;
            g.Add(rows.Length, outline.Count, (r, k) =>
            {
                var (y, inside, up) = rows[r];
                var o = outline[k];
                float flat = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                return (self.Dent(new Vector3(o.X * (self.Wide / 2f - inside), y, o.Z * (self.Deep / 2f - inside))), new Vector3(-o.Nx * flat, up, -o.Nz * flat), new Vector2(o.Way, y) * Tiles);
            });
            Disc(g, outline, inset, _ => end, lid ? Vector3.down : Vector3.up);
            return g.Mesh("lining");
        }

        /// <summary>Crumpled tissue paper that fills the box to a height.</summary>
        internal Mesh Tissue(float level)
        {
            var g = new Grid();
            float n = Seed % 89u, high = To - From, foot = From;
            float dip = Mathf.Min(Wide, Deep) * 0.5f;
            Disc(g, Outline(out _), Bevel + 0.008f, at => foot + high * level + high * 0.22f * (Mathf.PerlinNoise(at.x * 9f + n, at.y * 9f + 3f) - 0.5f)
                + 0.05f * (Mathf.PerlinNoise(at.x * 31f + n, at.y * 31f + 7f) - 0.5f) - 0.12f * high * (1f - Mathf.Clamp01(at.magnitude / dip)), Vector3.up, 16);
            return g.Mesh("tissue");
        }

        /// <summary>A round sticker that follows the side, its picture upright as seen from outside.</summary>
        internal Mesh Sticker(bool across, float side, float offset, float height, float radius, float turn)
        {
            const float lift = 0.003f;
            var g = new Grid();
            float along = across ? Wide : Deep, other = across ? Deep : Wide;
            Shell self = this;
            Vector3 Out(float at)
            {
                float slope = (self.Edge(at - 0.01f, along, other) - self.Edge(at + 0.01f, along, other)) / 0.02f;
                var n = new Vector3(slope, 0f, side).normalized;
                return across ? new Vector3(n.z, 0f, n.x) : n;
            }
            var facing = Out(offset);
            // On a drum the side runs away from the viewer, so the same length covers less of the offset.
            float narrow = Mathf.Abs(across ? facing.x : facing.z);
            var right = Vector3.Cross(Vector3.up, -(across ? Vector3.right : Vector3.forward) * side);
            float way = across ? right.z : right.x;
            var spin = Quaternion.Euler(0f, 0f, turn);
            // The last ring closes the border down to the paper.
            var rings = new (float Part, float Lift)[] { (0f, 1f), (0.35f, 1f), (0.7f, 1f), (0.97f, 1f), (1f, 0.6f), (1.01f, -0.5f) };
            g.Add(rings.Length, 41, (r, k) =>
            {
                float a = Mathf.PI * 2f * k / 40f;
                var on = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * rings[r].Part;
                var seen = spin * on * radius;
                float at = offset + seen.x * narrow * way, far = self.Edge(at, along, other) * side;
                var n = Out(at);
                var p = self.Dent(across ? new Vector3(far, height + seen.y, at) : new Vector3(at, height + seen.y, far));
                return (p + n * (lift * rings[r].Lift), n, new Vector2(0.5f + on.x * 0.5f, 0.5f + on.y * 0.5f));
            });
            return g.Mesh("sticker");
        }

        /// <summary>A ribbon that lies on the shell: up one side and, on a lid, over the top and down the other.</summary>
        internal Mesh Strap(bool across, float band, float thick, float upTo, bool over)
        {
            var g = new Grid();
            float along = across ? Wide : Deep, other = across ? Deep : Wide;
            // Offset over the width, lift, and tilt of the rounded border.
            var columns = new (float At, float Lift, float Tilt)[] { (-0.5f, 0f, -1f), (-0.49f, 0.6f, -0.8f), (-0.44f, 1f, -0.25f), (0f, 1.12f, 0f), (0.44f, 1f, 0.25f), (0.49f, 0.6f, 0.8f), (0.5f, 0f, 1f) };
            var side = Profile(false).Where(p => over || p.Y < upTo).ToList();
            if (!over) side.Add((upTo, 0f, 0f));
            Shell self = this;
            for (int half = -1; half <= 1; half += 2)
            {
                float to = half;
                var rows = new List<(float Y, float In, float Up, float Part)>();
                foreach (var (y, inset, up) in side) rows.Add((y, inset, up, 1f));
                if (over) for (int k = 3; k >= 0; k--) rows.Add((self.To, self.Bevel, 1f, k / 4f));
                g.Add(rows.Count, columns.Length, (r, k) =>
                {
                    var (y, inset, up, part) = rows[r];
                    var (at, lift, tilt) = columns[k];
                    float offset = at * band, flat = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                    float far = (self.Edge(offset, along, other) - inset) * part;
                    var n = new Vector3(0f, up, to * flat);
                    var p = self.Dent(across ? new Vector3(far * to, y, offset) : new Vector3(offset, y, far * to));
                    if (across) n = new Vector3(n.z, n.y, 0f);
                    var sideways = across ? Vector3.forward : Vector3.right;
                    return (p + n * (thick * lift - 0.002f), (n + sideways * tilt).normalized, new Vector2(at, y));
                });
            }
            return g.Mesh("ribbon");
        }
    }

    // Repeats of a paper's design per metre.
    private const float Tiles = 2.4f;

    /// <summary>Collects curved sheets; each triangle is turned to the side its normals point to.</summary>
    private sealed class Grid
    {
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Vector2> _uv = new();
        private readonly List<int> _t = new();

        internal void Add(int rows, int columns, Func<int, int, (Vector3 P, Vector3 N, Vector2 Uv)> at)
        {
            int start = _v.Count;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    var (p, n, uv) = at(r, c);
                    _v.Add(p); _n.Add(n); _uv.Add(uv);
                }
            for (int r = 0; r + 1 < rows; r++)
                for (int c = 0; c + 1 < columns; c++)
                {
                    int i = start + r * columns + c, j = i + columns;
                    Face(i, j, j + 1);
                    Face(i, j + 1, i + 1);
                }
        }

        private void Face(int a, int b, int c)
        {
            var up = Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]);
            if (up.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(up, _n[a] + _n[b] + _n[c]) < 0f) (b, c) = (c, b);
            _t.Add(a); _t.Add(b); _t.Add(c);
        }

        internal Mesh Mesh(string name) => Make.Mesh(name, _v, _t, _uv, _n);
    }

    internal static Material Card => Ribbon("card", new Color(0.93f, 0.9f, 0.82f), 0f, 0.15f);
    internal static Mesh CardMesh(float wide, float high) => new Shell(wide, 0.006f, 14f, -high / 2f, high / 2f, 0.0015f, 0f, 0).Build();

    private static Material Ribbon(string name, Color colour, float metallic, float smoothness)
    {
        if (Ribbons.TryGetValue(name, out var m) && m != null) return m;
        return Ribbons[name] = Make.Lit("ribbon " + name, colour, metallic, smoothness);
    }

    private static Material RibbonFor(int paper) => paper switch
    {
        0 => Ribbon("white", White, 0f, 0.55f),
        1 or 3 or 5 => Ribbon("red", Red, 0f, 0.6f),
        2 => Ribbon("silver", Silver, 0.15f, 0.6f),
        6 => Ribbon("green", Green, 0f, 0.6f),
        _ => Ribbon("gold", Gold, 0.15f, 0.6f),
    };

    // A full bow: rings of loops that get smaller and steeper towards the middle, two tails and a knot.
    private static Mesh Bow(float size, float width, int layers)
    {
        var g = new Grid();
        for (int layer = 0; layer < layers; layer++)
        {
            float long_ = size * (1f - 0.24f * layer), steep = 14f + 24f * layer;
            int loops = layers == 1 ? 2 : 4;
            for (int k = 0; k < loops; k++)
                Loop(long_, size * 0.2f * width, Quaternion.Euler(0f, 360f * k / loops + 45f * layer, 0f) * Quaternion.Euler(0f, 0f, steep), size * 0.05f * layer);
        }
        foreach (float turn in new[] { 28f, 205f }) Tail(size * 1.02f, size * 0.17f * width, Quaternion.Euler(0f, turn, 0f));
        // Knot
        float knot = size * 0.15f * Mathf.Max(0.6f, width);
        g.Add(9, 17, (r, c) =>
        {
            float a = Mathf.PI * r / 8f, b = Mathf.PI * 2f * c / 16f;
            var n = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
            return (new Vector3(n.x * knot, n.y * knot * 0.8f + size * (0.1f + 0.07f * layers), n.z * knot), n, Vector2.zero);
        });
        return g.Mesh("bow");

        // Drawn once for each side, because the game's material hides back faces.
        void Sheet(int steps, Func<float, Vector3> centre, Func<float, float> half, Func<float, float, float> notch, Quaternion turn, float up)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float s = side;
                g.Add(steps + 1, 7, (r, c) =>
                {
                    float u = (float)r / steps, across = c / 3f - 1f, at = Mathf.Clamp01(u - notch(u, across));
                    Vector3 p = centre(at), along = (centre(Mathf.Min(1f, at + 0.01f)) - centre(Mathf.Max(0f, at - 0.01f))).normalized;
                    var normal = Vector3.Cross(Vector3.forward, along).normalized;
                    // Satin bulges in the middle and has a fine crease beside its border.
                    float bulge = (1f - across * across) * half(at) * 0.28f;
                    p += Vector3.forward * (across * half(at)) + normal * (bulge + s * 0.0015f);
                    var n = (normal + Vector3.forward * (across * 0.5f)).normalized * s;
                    return (turn * p + Vector3.up * up, turn * n, new Vector2(across, u));
                });
            }
        }

        void Loop(float reach, float half, Quaternion turn, float up) => Sheet(18,
            u => new Vector3(reach * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * u)), 0.8f), reach * (0.02f + 0.36f * Mathf.Max(0f, Mathf.Sin(Mathf.PI * u)) * (u < 0.5f ? 0.12f + 0.4f * u : 1f - (u - 0.5f) * 0.9f)), 0f),
            u => half * (0.4f + 0.6f * Mathf.Sin(Mathf.PI * u)), (_, _) => 0f, turn, up);

        void Tail(float reach, float half, Quaternion turn) => Sheet(14,
            u => new Vector3(reach * u, 0.012f + reach * 0.07f * Mathf.Abs(Mathf.Sin(u * 5.4f)) * (1f - u * 0.4f), 0f),
            u => half * (0.55f + 0.45f * u), (u, across) => u * 0.16f * (1f - Mathf.Abs(across)), turn, 0f);
    }

    private static Material PaperMaterial(int which)
    {
        var known = Paper[which];
        if (known != null) return known;
        var pixels = new Color32[TextureSize * TextureSize];
        for (int y = 0; y < TextureSize; y++)
            for (int x = 0; x < TextureSize; x++)
            {
                // Four samples per pixel keep the borders of dots and stripes smooth.
                Color sum = default;
                for (int k = 0; k < 4; k++) sum += Pixel(which, (x + 0.25f + 0.5f * (k & 1)) / TextureSize, (y + 0.25f + 0.5f * (k >> 1)) / TextureSize);
                pixels[y * TextureSize + x] = sum / 4f;
            }
        var texture = Make.Own(new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true), "paper " + which);
        texture.wrapMode = TextureWrapMode.Repeat;
        texture.anisoLevel = 8;
        texture.SetPixels32(pixels);
        texture.Apply(true);
        float metallic = which == 5 ? 0.2f : 0f;
        return Paper[which] = Make.Lit("paper " + which, Color.white, metallic, which == KraftPaper ? 0.08f : 0.4f, texture);
    }

    // One tile of each design; u and v run from 0 to 1 and every design repeats without a seam.
    private static Color Pixel(int which, float u, float v)
    {
        switch (which)
        {
            case 0: return Mathf.Repeat((u + v) * 4f, 1f) < 0.3f ? White : Red;
            case 1: return Dot(u, v, 4, 0.2f) ? Gold : Green;
            case 2: return Flake(u, v, 3) ? White : Blue;
            case 3: return Dot(u, v, 5, 0.22f) ? Red : White;
            case 4: return Mathf.Repeat(u * 4f, 1f) < 0.06f || Mathf.Repeat(v * 4f, 1f) < 0.06f ? Gold : DeepGreen;
            case 5: return Gold * (0.88f + 0.24f * Mathf.PerlinNoise(u * 40f, v * 40f));
            case 6:
                float s = Mathf.Repeat(u * 4f, 1f);
                return s < 0.25f ? Red : s is > 0.5f and < 0.6f ? Green : White;
            case 7: return Flake(u, v, 4) ? Gold : Purple;
            case DealerPaper: return Mathf.Abs(Mathf.Repeat(u * 5f, 1f) - 0.5f) + Mathf.Abs(Mathf.Repeat(v * 5f, 1f) - 0.5f) < 0.3f ? Black * 1.9f : Black;
            default: return Kraft * (0.75f + 0.5f * Mathf.PerlinNoise(u * 14f, v * 14f));
        }
    }

    // Every other row is shifted by half a cell.
    private static Vector2 Cell(float u, float v, int count)
    {
        float row = v * (count + count % 2);
        float column = u * count + ((int)row % 2) * 0.5f;
        return new Vector2(Mathf.Repeat(column, 1f) - 0.5f, Mathf.Repeat(row, 1f) - 0.5f);
    }

    private static bool Dot(float u, float v, int count, float radius) => Cell(u, v, count).magnitude < radius;

    // Six thin arms with a dot in the middle.
    private static bool Flake(float u, float v, int count)
    {
        var p = Cell(u, v, count);
        float r = p.magnitude;
        if (r > 0.34f) return false;
        float arm = Mathf.Abs(Mathf.Repeat(Mathf.Atan2(p.y, p.x), Mathf.PI / 3f) - Mathf.PI / 6f);
        return r < 0.08f || r * Mathf.Sin(Mathf.PI / 6f - arm) < 0.035f;
    }
}
