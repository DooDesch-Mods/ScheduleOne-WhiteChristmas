"""Paints the atlas of boxes.py, which runs this: labels, wood, card and foil of the batteries and the Komodo 3000.

usage: python boxes_labels.py <folder of the fonts> <output folder>
The stickers of the maker come from brand/, see brand.py.
Writes atlas.png, relief.png (normal map, half the size) and spots.txt (family, picture, x, y, width, height).
Everything is drawn at twice its size and scaled down. Same seed, same files.
"""
import math
import pathlib
import sys

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

FONTS, OUT = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
BRAND = pathlib.Path(__file__).resolve().parent / "brand"
S, SIZE = 2, 2048
INK, CREAM = (24, 18, 20), (246, 232, 200)
RED, DEEP, GOLD, AMBER = (200, 26, 28), (120, 10, 20), (246, 190, 52), (240, 120, 24)
NIGHT, BLUE = (20, 22, 62), (38, 60, 150)


def font(name, size):
    return ImageFont.truetype(str(FONTS / {"fat": "archivo-condensed-900.ttf", "tall": "bigshoulders-800.ttf", "text": "librefranklin-700.ttf", "plain": "librefranklin-400.ttf"}.get(name, name)), int(size))


def hand(size):
    return ImageFont.truetype("C:/Windows/Fonts/segoeprb.ttf", int(size))


def canvas(w, h, colour=(0, 0, 0, 0)):
    return Image.new("RGBA", (int(w * S), int(h * S)), colour if len(colour) == 4 else colour + (255,))


def noise(w, h, cx, cy, seed):
    grid = np.random.default_rng(seed).random((max(2, int(cy)), max(2, int(cx)))).astype("float32")
    return np.asarray(Image.fromarray(grid).resize((w, h), Image.BICUBIC))


def shade(im, factor):
    a = np.asarray(im).astype("float32").copy()
    a[..., :3] = np.clip(a[..., :3] * factor[..., None], 0, 255)
    return Image.fromarray(a.astype("uint8"), "RGBA")


def curve(points, per=14, closed=False):
    p = np.array(points, float)
    p = np.vstack([p[-1], p, p[0], p[1]]) if closed else np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for i in range(1, len(p) - 2):
        for k in range(per):
            t = k / per
            out.append(0.5 * (2 * p[i] + (p[i + 1] - p[i - 1]) * t + (2 * p[i - 1] - 5 * p[i] + 4 * p[i + 1] - p[i + 2]) * t * t + (3 * p[i] - p[i - 1] - 3 * p[i + 1] + p[i + 2]) * t ** 3))
    if not closed:
        out.append(p[-2])
    return [tuple(q) for q in out]


def lettering(text, face, width, fill, edge=INK, stroke=5, deep=(0, 0), side=DEEP, arch=0.0, high=None, top=None):
    """A word drawn as wide as asked: body, outline, a thick side that runs down, and optionally a second tone and an arch."""
    f = font(face, 300)
    l, t, r, b = f.getbbox(text)
    pad = 60
    mask = Image.new("L", (r - l + 2 * pad, b - t + 2 * pad), 0)
    ImageDraw.Draw(mask).text((pad - l, pad - t), text, font=f, fill=255)
    scale = width * S / (r - l)
    size = (int(mask.width * scale), int(mask.height * (scale if high is None else high * S / (b - t))))
    mask = mask.resize(size, Image.LANCZOS)
    grow = int(stroke * S) | 1
    room = int(abs(arch) * S + max(abs(deep[0]), abs(deep[1])) * S + grow * 2)
    wide = Image.new("L", (size[0] + 2 * room, size[1] + 2 * room), 0)
    wide.paste(mask, (room, room))
    if arch:
        a = np.asarray(wide)
        x = np.linspace(-1, 1, a.shape[1])
        out = np.zeros_like(a)
        for i, d in enumerate((arch * S * (x * x - 0.5)).round().astype(int)):
            out[:, i] = np.roll(a[:, i], d)
        wide = Image.fromarray(out)
    line = wide.filter(ImageFilter.GaussianBlur(grow / 2)).point(lambda v: min(255, max(0, (v - 12) * 9)))
    im = Image.new("RGBA", wide.size, (0, 0, 0, 0))
    steps = int(max(abs(deep[0]), abs(deep[1])) * S)
    for k in range(steps, 0, -1):
        off = (int(deep[0] * S * k / steps), int(deep[1] * S * k / steps))
        im.paste(edge + (255,), off, ImageChops.offset(line, 0, 0))
    for k in range(steps, 0, -1):
        im.paste(side + (255,), (int(deep[0] * S * k / steps), int(deep[1] * S * k / steps)), wide)
    im.paste(edge + (255,), (0, 0), line)
    body = Image.new("RGBA", wide.size, fill + (255,))
    if top:
        ys = np.where(np.asarray(wide).max(1) > 128)[0]
        g = np.clip((np.arange(wide.height) - ys[0]) / max(1, ys[-1] - ys[0]), 0, 1)[:, None, None]
        rgb = np.array(top) * (1 - g) + np.array(fill) * g
        body = Image.fromarray(np.dstack([np.broadcast_to(rgb, (wide.height, wide.width, 3)), np.full((wide.height, wide.width), 255)]).astype("uint8"), "RGBA")
    im.paste(body, (0, 0), wide)
    return im


def put(im, layer, centre, turn=0):
    if turn:
        layer = layer.rotate(turn, Image.BICUBIC, expand=True)
    im.alpha_composite(layer, (max(0, int(centre[0] * S - layer.width / 2)), max(0, int(centre[1] * S - layer.height / 2))))


def words(im, text, at, size, fill, face="text", anchor="mm", turn=0, f=None):
    f = f or font(face, size * S)
    if turn:
        l, t, r, b = f.getbbox(text)
        layer = Image.new("RGBA", (r - l + 20, b - t + 20), (0, 0, 0, 0))
        ImageDraw.Draw(layer).text((10 - l, 10 - t), text, font=f, fill=fill + (255,))
        put(im, layer, at, turn)
    else:
        ImageDraw.Draw(im).text((at[0] * S, at[1] * S), text, font=f, fill=fill + (255,), anchor=anchor)


def poly(im, points, fill, outline=None, width=0):
    d = ImageDraw.Draw(im)
    q = [(x * S, y * S) for x, y in points]
    d.polygon(q, fill=fill + (255,))
    if outline:
        d.line(q + q[:2], fill=outline + (255,), width=int(width * S), joint="curve")


def rays(im, centre, a, b, count):
    y, x = np.mgrid[0:im.height, 0:im.width]
    t = np.arctan2(y - centre[1] * S, x - centre[0] * S) / (2 * math.pi) * count
    edge = np.clip((np.abs((t % 1) - 0.5) - 0.25) * 40 * np.hypot(x - centre[0] * S, y - centre[1] * S) / (count * 14) + 0.5, 0, 1)[..., None]
    return Image.fromarray(np.dstack([np.array(a) * edge + np.array(b) * (1 - edge), np.full(t.shape, 255)]).astype("uint8"), "RGBA")


def glow(im, centre, radius, colour, power=1.0):
    y, x = np.mgrid[0:im.height, 0:im.width]
    g = np.clip(1 - np.hypot(x - centre[0] * S, y - centre[1] * S) / (radius * S), 0, 1) ** 1.6 * power
    a = np.asarray(im).astype("float32").copy()
    a[..., :3] += (np.array(colour) - a[..., :3]) * np.clip(g, 0, 1)[..., None]
    return Image.fromarray(a.astype("uint8"), "RGBA")


def burst(im, at, r, colour, core=CREAM, arms=16, seed=0):
    rng = np.random.default_rng(seed)
    d = ImageDraw.Draw(im)
    for ring, (share, w) in enumerate(((1.0, 0.045), (0.62, 0.05))):
        for i in range(arms):
            a = (i + ring * 0.5) / arms * 2 * math.pi
            far = r * share * rng.uniform(0.88, 1.05)
            c, s = math.cos(a), math.sin(a)
            tone = colour if ring == 0 else core
            tip, near = (at[0] + c * far, at[1] + s * far), (at[0] + c * far * 0.28, at[1] + s * far * 0.28)
            n = (-s * r * w * 0.55, c * r * w * 0.55)
            d.polygon([(near[0] * S, near[1] * S), ((tip[0] + n[0]) * S, (tip[1] + n[1]) * S), ((tip[0] - n[0]) * S, (tip[1] - n[1]) * S)], fill=tone + (255,))
            q = r * w
            d.ellipse([(tip[0] - q) * S, (tip[1] - q) * S, (tip[0] + q) * S, (tip[1] + q) * S], fill=tone + (255,))


def star(at, r, points=5, inner=0.42, spin=0.0):
    return [(at[0] + math.sin(i * math.pi / points + spin) * r * (1 if i % 2 == 0 else inner), at[1] - math.cos(i * math.pi / points + spin) * r * (1 if i % 2 == 0 else inner)) for i in range(points * 2)]


def seal(im, at, r, lines, fill=RED, ink=CREAM, turn=-10, edge=INK):
    """A jagged badge with a few short lines on it."""
    layer = canvas(r * 2.4, r * 2.4)
    m = (r * 1.2, r * 1.2)
    poly(layer, star(m, r * 1.1, 16, 0.86), edge)
    poly(layer, star(m, r * 1.02, 16, 0.86), fill)
    d = ImageDraw.Draw(layer)
    q = r * 0.78
    d.ellipse([(m[0] - q) * S, (m[1] - q) * S, (m[0] + q) * S, (m[1] + q) * S], outline=ink + (255,), width=max(2, int(r * 0.03 * S)))
    for text, size, dy in lines:
        words(layer, text, (m[0], m[1] + dy * r), size * r, ink, "fat")
    put(im, layer, at, turn)


def frame(im, colours, widths, inset=0):
    d, at = ImageDraw.Draw(im), inset * S
    for c, w in zip(colours, widths):
        d.rectangle([at, at, im.width - 1 - at, im.height - 1 - at], outline=c + (255,), width=int(w * S))
        at += w * S


def sticker(im, name, at, width, turn=0):
    """Sticks a picture of brand/ on, with the thin shadow of its edge."""
    s = Image.open(BRAND / f"{name}.png").convert("RGBA")
    s = s.resize((int(width * S), int(s.height * width * S / s.width)), Image.LANCZOS)
    room = Image.new("RGBA", (s.width + 12 * S, s.height + 12 * S), (0, 0, 0, 0))
    room.alpha_composite(s, (6 * S, 6 * S))
    room = room.rotate(turn, Image.BICUBIC, expand=True)
    dark = Image.new("RGBA", room.size, (0, 0, 0, 0))
    dark.putalpha(ImageChops.offset(room.getchannel("A"), S, 2 * S).filter(ImageFilter.GaussianBlur(1.5 * S)).point(lambda v: int(v * 0.55)))
    put(im, dark, at)
    put(im, room, at)


def worn(im, seed, grain=0.05, edges=0.5, folds=()):
    """Printed paper that has been carried around: grain, faded print at the edges, creases."""
    w, h = im.size
    n = 1 + (noise(w, h, w / 5, h / 5, seed) - 0.5) * grain * 2 + (noise(w, h, 7, 5, seed + 1) - 0.5) * 0.12
    y, x = np.mgrid[0:h, 0:w]
    d = np.minimum(np.minimum(x, w - 1 - x), np.minimum(y, h - 1 - y)) / S
    im = shade(im, n * (0.86 + 0.14 * np.clip(d / 26, 0, 1)))
    a = np.asarray(im).astype("float32").copy()
    rough = noise(w, h, w / 7, h / 7, seed + 2) * 0.7 + noise(w, h, w / 40, h / 40, seed + 3) * 0.6
    bare = np.clip((rough - 0.72 - d / 9) * 7, 0, 1) * edges
    for x0, y0, x1, y1 in folds:
        far = np.abs((y1 - y0) * (x / S - x0) - (x1 - x0) * (y / S - y0)) / math.hypot(x1 - x0, y1 - y0)
        bare = np.maximum(bare, np.clip(1.2 - far, 0, 1) * np.clip((rough - 0.45) * 4, 0, 1) * 0.6)
    a[..., :3] += (np.array((222, 204, 172)) - a[..., :3]) * bare[..., None]
    return Image.fromarray(a.astype("uint8"), "RGBA")


def kraft(w, h, seed, tone=(176, 134, 88), lines=0):
    im = canvas(w, h, tone)
    W, H = im.size
    n = 1 + (noise(W, H, W / 3, H / 3, seed) - 0.5) * 0.16 + (noise(W, H, 6, 6, seed + 1) - 0.5) * 0.18 + (noise(W, H, W / 30, H / 3, seed + 2) - 0.5) * 0.10
    if lines:
        n = n * (0.95 + 0.05 * np.sin(np.arange(W) / S * 2 * math.pi / lines))[None, :]
    return shade(im, n)


def planks(w, h, rows, seed, tone=(170, 126, 78), gap=3.0):
    """Boards lying across, each with grain, knots, dark ends and nails."""
    im = canvas(w, h, tone)
    W, H = im.size
    rng = np.random.default_rng(seed)
    f = np.ones((H, W), "float32")
    each = H / rows
    x = np.arange(W) / S
    for r in range(rows):
        a, b = int(r * each), int((r + 1) * each)
        n = b - a
        y = np.arange(n)[:, None] / S
        warp = noise(W, n, 9, 3, seed + r * 7) * 16 + noise(W, n, 40, 6, seed + r * 7 + 1) * 3
        for _ in range(rng.integers(1, 3)):
            kx, ky = rng.uniform(0.12, 0.88) * w, rng.uniform(0.25, 0.75) * n / S
            q = np.hypot((x[None] - kx) / 2.6, y - ky)
            warp = warp + 14 * np.exp(-(q / 7) ** 2)
            f[a:b] *= 1 - 0.55 * np.exp(-(q / 3.2) ** 2)
        g = np.sin((y + warp) * 1.5 + rng.uniform(0, 9))
        fine = noise(W, n, W / 60, n / 1.6, seed + r * 7 + 2)
        f[a:b] *= rng.uniform(0.84, 1.1) * (1 + 0.09 * g) * (0.86 + 0.28 * fine)
        side = np.minimum(y, n / S - 1 / S - y)
        f[a:b] *= np.clip(0.25 + side / gap, 0.25, 1) if rows > 1 else 1
        f[a:b] *= 1 + 0.18 * np.exp(-((side - gap * 1.2) / 1.2) ** 2)
    return shade(im, f)


def stencil(im, text, at, width, high=None, tone=(38, 28, 24), seed=0, turn=0, face="tall", strength=0.85):
    """Spray paint through a stencil: soft, uneven, with the grain of the wood in it."""
    layer = lettering(text, face, width, tone, tone, 0.01, high=high)
    a = np.asarray(layer).astype("float32").copy()
    h, w = a.shape[:2]
    a[..., 3] *= np.clip(0.35 + noise(w, h, w / 8, h / 4, seed) * 1.1, 0, 1) * strength
    a[..., :3] = tone
    put(im, Image.fromarray(a.astype("uint8"), "RGBA").filter(ImageFilter.GaussianBlur(0.7)), at, turn)


def foil(w, h, seed, tone=(226, 172, 74)):
    """Crinkled metal paper: flat facets that catch the light differently, with bright folds between them."""
    im = canvas(w, h, tone)
    W, H = im.size
    rng = np.random.default_rng(seed)
    count = int(w * h / 34)
    px, py, tone = rng.uniform(0, W, count), rng.uniform(0, H, count), rng.uniform(0.88, 1.12, count)
    y, x = np.mgrid[0:H, 0:W].astype("float32")
    best, second, which = np.full((H, W), 1e9, "float32"), np.full((H, W), 1e9, "float32"), np.zeros((H, W), int)
    for i in range(count):
        d = np.hypot((x - px[i]) * 0.55, y - py[i])
        near = d < best
        second = np.where(near, best, np.minimum(second, d))
        which[near], best = i, np.minimum(best, d)
    fold = np.exp(-((second - best) / (0.8 * S)) ** 2)
    return shade(im, (tone[which] + 0.18 * fold).astype("float32"))


def twist(w, h, a, b, turns):
    """A cord: strands that run around it, dark in the grooves."""
    im = canvas(w, h)
    y, x = np.mgrid[0:im.height, 0:im.width]
    t = (x / im.width * turns + y / im.height * 1.0) % 1
    groove = np.clip(np.sin(t * math.pi) * 1.5, 0.25, 1)[..., None]
    rgb = np.where((t < 0.5)[..., None], np.array(a), np.array(b)) * groove
    return Image.fromarray(np.dstack([rgb, np.full(t.shape, 255)]).astype("uint8"), "RGBA")


def mouths(w, h, tones, seed):
    """Card tube seen from inside: light at the rim, black further down."""
    im = canvas(w, h, tones)
    g = np.linspace(1, 0, im.height)[:, None] ** 3
    return shade(im, np.broadcast_to(0.04 + 0.70 * g, (im.height, im.width)) * (0.9 + 0.2 * noise(im.width, im.height, 30, 8, seed)))


def deck(w, count, wide, seed, tones):
    """The sheet between the tubes with the shadow that each tube throws on it. wide: share of a cell that the tube fills."""
    n = int(w * S)
    im = canvas(w, w)
    y, x = np.mgrid[0:n, 0:n] / n * count
    d = np.hypot(x % 1 - 0.5, y % 1 - 0.5)
    side = len(tones)
    k = np.minimum((x / count * side).astype(int), side - 1), np.minimum((y / count * side).astype(int), side - 1)
    rgb = np.array(tones, float)[k[1], k[0]]
    f = (0.30 + 0.70 * np.clip((d - wide / 2) / 0.24, 0, 1)) * (0.9 + 0.2 * noise(n, n, n / 5, n / 5, seed))
    return shade(Image.fromarray(np.dstack([rgb, np.full(d.shape, 255)]).astype("uint8"), "RGBA"), f.astype("float32"))


# ---- pictures ----

HEAD = [(1240, 150), (1080, 126), (900, 96), (800, 84), (720, 70), (668, 44), (610, 36), (556, 60), (490, 92), (400, 118), (300, 134), (225, 142), (170, 166), (146, 206), (152, 246), (186, 268)]
UPPER = [(186, 268), (260, 276), (350, 282), (440, 300), (530, 338), (604, 400)]
LOWER = [(604, 400), (520, 446), (420, 486), (330, 510), (262, 520)]
CHIN = [(262, 520), (218, 536), (208, 566), (240, 596), (330, 610), (450, 616), (560, 634), (660, 676), (740, 716), (800, 760), (1000, 800), (1240, 830)]


def scales(u, v):
    """Rows of round scales that overlap downward, as a brightness. u and v count scales."""
    out = np.zeros(u.shape)
    done = np.zeros(u.shape, bool)
    # The scale of the row above lies on top of the one below.
    for up in (1, 0):
        row = np.floor(v) - up
        x, y = (u + row * 0.5) % 1 - 0.5, (v - row) / 2
        r = np.hypot(x * 2, np.maximum(0, y - 0.38) / 0.52 * 1.0)
        inside = (r < 1) & ~done
        out[inside] = (0.74 + 0.36 * (1 - y) + 0.10 * (x < 0) - 0.34 * np.clip((r - 0.72) / 0.28, 0, 1))[inside]
        done |= inside
    out[~done] = 0.5
    return out


def lizard(size, skin=(52, 128, 66), dark=(14, 58, 40), pale=(196, 206, 104)):
    """The head of a Komodo dragon from the side, its mouth wide open. Drawn on a field 1000 wide and 800 high."""
    k = size / 1000
    im = canvas(size * 1.2, 800 * k)
    f = lambda pts: [(x * k, y * k) for x, y in pts]
    line = max(2.0, 13 * k)
    # The mouth lies behind the jaws.
    gape = curve(UPPER) + curve(LOWER)
    poly(im, f(gape), (112, 8, 22))
    poly(im, f(curve([(604, 400), (520, 398), (420, 424), (330, 470), (290, 512), (420, 486), (520, 446)], closed=True)), (206, 58, 70))
    for pts, way in ((curve(UPPER)[4:-12:8], 1), (curve(LOWER)[14:-3:8], -1)):
        for i, (x, y) in enumerate(pts):
            long = (46 if i % 2 == 0 else 34) * (1.25 if i in (1, 2) and way > 0 else 1)
            poly(im, f([(x - 15, y - 6 * way), (x + 15, y - 4 * way), (x + 12, y + long * way)]), (252, 244, 214), INK, 4 * k)
    body = curve(HEAD) + curve(UPPER) + curve(LOWER) + curve(CHIN)
    mask = Image.new("L", im.size, 0)
    ImageDraw.Draw(mask).polygon([(x * k * S, y * k * S) for x, y in body], fill=255)
    y, x = np.mgrid[0:im.height, 0:im.width] / (k * S)
    # Belly pale, back dark, and rows of scales that bend with the neck.
    level = np.clip((y - 60 - np.clip(x - 600, 0, 400) * 0.25) / 470, 0, 1)
    low = np.clip((y - 520) / 60, 0, 1) * np.clip((760 - x) / 200 + 0.6, 0, 1)
    rgb = np.array(dark) * (1 - level)[..., None] + np.array(skin) * level[..., None]
    rgb = rgb + (np.array(pale) - rgb) * low[..., None]
    rgb *= scales(x / 34 + 0.22 * np.sin(y / 60), (y + 0.10 * (x - 500)) / 17)[..., None]
    skinned = Image.fromarray(np.dstack([np.clip(rgb, 0, 255), np.full(x.shape, 255)]).astype("uint8"), "RGBA")
    im.paste(skinned, (0, 0), mask)
    d = ImageDraw.Draw(im)
    for part in (HEAD, UPPER, LOWER, CHIN):
        d.line([(a * k * S, b * k * S) for a, b in curve(part)], fill=INK + (255,), width=int(line * S), joint="curve")
    # Folds of the neck, the ear, the lip and the nostril.
    for pts in ([(735, 330), (700, 420), (720, 520), (690, 620)], [(822, 270), (796, 400), (820, 540), (792, 690)], [(910, 240), (890, 400), (916, 560), (894, 730)]):
        d.line([(a * k * S, b * k * S) for a, b in curve(pts)], fill=INK + (255,), width=int(line * 0.62 * S), joint="curve")
        d.line([((a + 13) * k * S, b * k * S) for a, b in curve(pts)], fill=(108, 176, 92, 255), width=int(line * 0.4 * S), joint="curve")
    poly(im, f(curve([(690, 236), (726, 214), (750, 246), (722, 282), (694, 270)], closed=True)), (10, 30, 22))
    poly(im, f(curve([(196, 192), (226, 178), (240, 196), (214, 210)], closed=True)), INK)
    d.line([(a * k * S, b * k * S) for a, b in curve([(196, 244), (300, 252), (420, 270), (530, 306), (590, 350)])], fill=(120, 190, 96, 255), width=int(line * 0.5 * S))
    # An eye that looks for trouble.
    poly(im, f(curve([(540, 150), (580, 122), (636, 124), (668, 152), (626, 178), (574, 176)], closed=True)), (255, 206, 40), INK, 7 * k)
    poly(im, f([(600, 122), (612, 150), (600, 178), (588, 150)]), INK)
    poly(im, f([(520, 116), (560, 92), (650, 110), (690, 146), (676, 158), (630, 132), (560, 124), (530, 138)]), dark, INK, 7 * k)
    # The tongue is a fuse in all but name.
    tongue = curve([(560, 420), (470, 412), (380, 424), (290, 420), (200, 396), (120, 404)], 10)
    d.line([(a * k * S, b * k * S) for a, b in tongue], fill=INK + (255,), width=int(38 * k * S), joint="curve")
    for tip in ([(130, 403), (76, 380), (24, 340)], [(130, 403), (74, 424), (20, 468)]):
        d.line([(a * k * S, b * k * S) for a, b in curve(tip)], fill=INK + (255,), width=int(27 * k * S), joint="curve")
    d.line([(a * k * S, b * k * S) for a, b in tongue], fill=(226, 44, 60, 255), width=int(22 * k * S), joint="curve")
    for tip in ([(130, 403), (76, 380), (30, 344)], [(130, 403), (74, 424), (26, 463)]):
        d.line([(a * k * S, b * k * S) for a, b in curve(tip)], fill=(226, 44, 60, 255), width=int(13 * k * S), joint="curve")
    return im


def skyline(im, base, seed, tone, lit, low, high, wide=(26, 60)):
    rng = np.random.default_rng(seed)
    x, w = -5, im.width / S
    d = ImageDraw.Draw(im)
    while x < w:
        a, h = rng.uniform(*wide), rng.uniform(low, high)
        d.rectangle([x * S, (base - h) * S, (x + a) * S, base * S], fill=tone + (255,))
        kind = rng.integers(4)
        if kind == 0:
            d.polygon([(x * S, (base - h) * S), ((x + a / 2) * S, (base - h - a * 0.35) * S), ((x + a) * S, (base - h) * S)], fill=tone + (255,))
        elif kind == 1:
            d.rectangle([(x + a * 0.6) * S, (base - h - 12) * S, (x + a * 0.78) * S, (base - h) * S], fill=tone + (255,))
        elif kind == 2:
            d.line([((x + a / 2) * S, (base - h) * S), ((x + a / 2) * S, (base - h - 18) * S)], fill=tone + (255,), width=2 * S)
        if lit:
            for yy in np.arange(base - h + 7, base - 8, 13):
                for xx in np.arange(x + 6, x + a - 8, 11):
                    if rng.random() < 0.55:
                        d.rectangle([xx * S, yy * S, (xx + 5) * S, (yy + 7) * S], fill=lit + (255,))
        x += a + rng.uniform(-3, 3)


DOG = [(26, 254), (26, 242), (42, 232), (50, 190), (44, 152), (40, 120), (52, 94), (52, 74), (38, 54), (20, 34), (26, 27), (44, 38), (38, 18), (28, -6), (40, -14), (60, 8), (76, 18), (94, 22), (122, 24), (118, 40), (102, 54), (104, 84), (122, 118), (142, 160), (154, 200), (160, 236), (190, 238), (212, 222), (222, 194), (236, 196), (234, 226), (212, 248), (180, 254)]


def dog(im, at, size):
    k = size / 254
    poly(im, [(at[0] + x * k, at[1] + y * k) for x, y in curve(DOG, 8, closed=True)], (10, 9, 24))


def howler(w, h):
    im = canvas(w, h, NIGHT)
    im = glow(im, (w * 0.5, h * 1.02), h * 1.15, (196, 44, 74), 0.95)
    im = glow(im, (w * 0.5, h * 1.08), h * 0.7, (252, 150, 50), 0.95)
    rng = np.random.default_rng(3)
    for _ in range(60):
        p, r = (rng.uniform(0, w), rng.uniform(0, h * 0.6)), rng.uniform(0.5, 1.4)
        poly(im, star(p, r * 1.8, 4, 0.35), CREAM)
    moon = (w * 0.80, h * 0.43)
    im = glow(im, moon, h * 0.46, (255, 226, 150), 0.75)
    ImageDraw.Draw(im).ellipse([(moon[0] - h * 0.255) * S, (moon[1] - h * 0.255) * S, (moon[0] + h * 0.255) * S, (moon[1] + h * 0.255) * S], fill=(255, 238, 186, 255))
    for x, y, r in ((0.09, -0.08, 0.05), (-0.1, 0.05, 0.036), (0.05, 0.13, 0.03), (-0.04, -0.14, 0.024)):
        ImageDraw.Draw(im).ellipse([(moon[0] + (x - r) * h) * S, (moon[1] + (y - r) * h) * S, (moon[0] + (x + r) * h) * S, (moon[1] + (y + r) * h) * S], fill=(238, 212, 150, 255))
    burst(im, (w * 0.40, h * 0.125), h * 0.10, (255, 92, 70), seed=1)
    burst(im, (w * 0.60, h * 0.15), h * 0.11, (110, 214, 255), seed=3)
    burst(im, (w * 0.955, h * 0.20), h * 0.12, (120, 236, 140), seed=4)
    skyline(im, h * 0.92, 8, (58, 22, 60), None, h * 0.14, h * 0.30)
    skyline(im, h * 0.95, 11, (22, 14, 40), (255, 204, 92), h * 0.08, h * 0.20)
    ridge = (10, 9, 24)
    poly(im, [(w * 0.60, h), (w * 0.72, h * 0.80), (w * 0.95, h * 0.80), (w * 1.06, h)], ridge)
    poly(im, [(w * 0.905, h * 0.82), (w * 0.905, h * 0.70), (w * 0.935, h * 0.70), (w * 0.935, h * 0.82)], ridge)
    dog(im, (w * 0.735, h * 0.335), h * 0.47)
    put(im, lettering("HYLAND", "fat", w * 0.40, GOLD, stroke=5, deep=(4, 7), top=(255, 240, 160), arch=16), (w * 0.345, h * 0.32), 3)
    put(im, lettering("HOWLER", "fat", w * 0.57, (255, 90, 40), stroke=6, deep=(5, 9), top=(255, 226, 90), arch=-14), (w * 0.345, h * 0.60), 3)
    d = ImageDraw.Draw(im)
    d.rectangle([0, h * 0.875 * S, im.width, im.height], fill=DEEP + (255,))
    d.rectangle([0, h * 0.875 * S, im.width, h * 0.89 * S], fill=GOLD + (255,))
    words(im, "25 SHOTS  ★  25 COMPLAINTS".replace("★", "-"), (w * 0.5, h * 0.942), h * 0.062, CREAM, "fat")
    seal(im, (w * 0.092, h * 0.21), h * 0.135, (("25", 0.95, -0.14), ("SHOTS", 0.36, 0.44)), RED, CREAM, 12)
    frame(im, (GOLD, INK), (6, 2))
    sticker(im, "logo", (w * 0.118, h * 0.862), w * 0.185, 5)
    return worn(im, 21, folds=((w * 0.02, h * 0.2, w * 0.18, 0), (w * 0.9, h, w, h * 0.74)))


def notes(w, h):
    """The side with the small print, which nobody reads."""
    im = canvas(w, h, CREAM)
    d = ImageDraw.Draw(im)
    d.rectangle([0, 0, im.width, h * 0.21 * S], fill=RED + (255,))
    words(im, "HOW TO USE", (w * 0.5, h * 0.115), h * 0.15, CREAM, "fat")
    for i, line in enumerate(("Put it down outside.", "Light the green string.", "Leave. Quickly.", "Say it was the neighbour.")):
        y = h * (0.32 + i * 0.125)
        d.ellipse([w * 0.055 * S, (y - h * 0.047) * S, (w * 0.055 + h * 0.094) * S, (y + h * 0.047) * S], fill=INK + (255,))
        words(im, str(i + 1), (w * 0.055 + h * 0.047, y), h * 0.075, CREAM, "fat")
        words(im, line, (w * 0.135, y), h * 0.082, INK, "text", "lm")
    # Warning sign.
    m, r = (w * 0.86, h * 0.45), h * 0.17
    poly(im, [(m[0], m[1] - r), (m[0] + r * 1.08, m[1] + r * 0.82), (m[0] - r * 1.08, m[1] + r * 0.82)], INK)
    poly(im, [(m[0], m[1] - r * 0.74), (m[0] + r * 0.84, m[1] + r * 0.69), (m[0] - r * 0.84, m[1] + r * 0.69)], GOLD)
    words(im, "!", (m[0], m[1] + r * 0.2), r * 1.15, INK, "fat")
    rng = np.random.default_rng(5)
    x = w * 0.06
    d.rectangle([(w * 0.045) * S, h * 0.80 * S, w * 0.36 * S, h * 0.95 * S], fill=(255, 255, 255, 255))
    while x < w * 0.345:
        a = rng.choice((1, 1.5, 2.5))
        d.rectangle([x * S, h * 0.815 * S, (x + a) * S, h * 0.935 * S], fill=INK + (255,))
        x += a + rng.choice((1.2, 2, 3))
    words(im, "NOT A CANDLE", (w * 0.68, h * 0.845), h * 0.088, RED, "fat")
    words(im, "Dogs disagree with this product.", (w * 0.68, h * 0.925), h * 0.048, INK, "text")
    frame(im, (RED, CREAM, RED), (5, 2, 2))
    sticker(im, "warning-curled", (w * 0.86, h * 0.455), w * 0.225, -10)
    return worn(im, 31, folds=((0, h * 0.8, w * 0.12, h),))


def party(w, h):
    im = rays(canvas(w, h), (w * 0.5, h * 0.62), (34, 40, 112), (24, 26, 78), 22)
    im = glow(im, (w * 0.5, h * 0.98), h * 0.95, (238, 58, 104), 0.95)
    im = glow(im, (w * 0.5, h * 1.0), h * 0.55, (255, 186, 70), 1)
    for x, y, r, c, s in ((0.13, 0.26, 0.21, (255, 84, 60), 1), (0.87, 0.24, 0.20, (96, 220, 255), 2), (0.36, 0.13, 0.11, (130, 240, 130), 3), (0.65, 0.12, 0.12, (255, 206, 70), 4), (0.05, 0.62, 0.10, (232, 120, 255), 5), (0.95, 0.60, 0.11, (255, 140, 60), 6)):
        burst(im, (w * x, h * y), h * r, c, seed=s, arms=18)
    skyline(im, h * 0.90, 14, (92, 26, 84), None, h * 0.16, h * 0.32, (30, 70))
    skyline(im, h * 0.90, 19, (26, 14, 48), (255, 214, 100), h * 0.08, h * 0.20, (34, 66))
    put(im, lettering("BLOCK", "fat", w * 0.52, GOLD, stroke=6, deep=(0, 11), top=(255, 246, 180), arch=24), (w * 0.5, h * 0.31))
    put(im, lettering("PARTY", "fat", w * 0.60, (255, 70, 60), stroke=7, deep=(0, 12), top=(255, 200, 80), arch=-22), (w * 0.5, h * 0.60))
    d = ImageDraw.Draw(im)
    d.rectangle([0, h * 0.865 * S, im.width, im.height], fill=DEEP + (255,))
    d.rectangle([0, h * 0.865 * S, im.width, h * 0.882 * S], fill=GOLD + (255,))
    words(im, "ONE FUSE. THE WHOLE STREET IS INVITED.", (w * 0.5, h * 0.935), h * 0.062, CREAM, "fat")
    seal(im, (w * 0.12, h * 0.745), h * 0.155, (("100", 0.82, -0.12), ("SHOTS", 0.36, 0.42)), RED, CREAM, 10)
    seal(im, (w * 0.88, h * 0.745), h * 0.135, (("NO", 0.5, -0.34), ("SLEEP", 0.44, 0.06), ("TONIGHT", 0.28, 0.42)), GOLD, INK, -10)
    frame(im, (GOLD, INK, GOLD), (6, 2, 2))
    return worn(im, 41, folds=((w * 0.33, 0, w * 0.33, h), (w * 0.67, 0, w * 0.67, h), (0, h * 0.5, w, h * 0.5)))


def komodo(w, h):
    """The sheet around the mortar. The front sits in the middle, the seam at both ends."""
    im = rays(canvas(w, h), (w * 0.5, h * 0.60), (250, 168, 34), (232, 84, 22), 36)
    im = glow(im, (w * 0.5, h * 0.58), h * 0.62, (255, 232, 130), 0.85)
    d = ImageDraw.Draw(im)
    put(im, lizard(h * 0.80), (w * 0.563, h * 0.615))
    put(im, lettering("KOMODO", "fat", w * 0.345, RED, stroke=7, deep=(0, 11), top=(255, 96, 40), side=(92, 6, 16), arch=20), (w * 0.5, h * 0.165))
    put(im, lettering("3000", "fat", w * 0.18, GOLD, stroke=7, deep=(0, 9), top=(255, 248, 190), side=(150, 70, 10)), (w * 0.565, h * 0.845), 5)
    seal(im, (w * 0.375, h * 0.86), h * 0.105, (("1", 0.95, -0.16), ("SHOT", 0.42, 0.42)), (30, 96, 52), CREAM, 10)
    # Right of the picture: warnings. Left: what is in it.
    def panel(x0, x1, y0, y1, fill, edge):
        d.rounded_rectangle([x0 * w * S, y0 * h * S, x1 * w * S, y1 * h * S], 9 * S, fill=fill + (255,), outline=edge + (255,), width=4 * S)
    panel(0.735, 0.965, 0.10, 0.90, GOLD, INK)
    words(im, "DO NOT", (w * 0.85, h * 0.195), h * 0.125, INK, "fat")
    words(im, "LOOK AT IT", (w * 0.85, h * 0.305), h * 0.086, INK, "fat")
    m, r = (w * 0.85, h * 0.525), h * 0.135
    ImageDraw.Draw(im).ellipse([(m[0] - r) * S, (m[1] - r) * S, (m[0] + r) * S, (m[1] + r) * S], fill=CREAM + (255,), outline=RED + (255,), width=int(r * 0.17 * S))
    poly(im, curve([(m[0] - r * 0.66, m[1]), (m[0], m[1] - r * 0.40), (m[0] + r * 0.66, m[1]), (m[0], m[1] + r * 0.40)], closed=True), INK)
    d.ellipse([(m[0] - r * 0.27) * S, (m[1] - r * 0.27) * S, (m[0] + r * 0.27) * S, (m[1] + r * 0.27) * S], fill=CREAM + (255,))
    d.ellipse([(m[0] - r * 0.14) * S, (m[1] - r * 0.14) * S, (m[0] + r * 0.14) * S, (m[1] + r * 0.14) * S], fill=INK + (255,))
    d.line([(m[0] - r * 0.62) * S, (m[1] - r * 0.62) * S, (m[0] + r * 0.62) * S, (m[1] + r * 0.62) * S], fill=RED + (255,), width=int(r * 0.17 * S))
    words(im, "SAFE DISTANCE:", (w * 0.85, h * 0.755), h * 0.046, INK, "text")
    words(im, "THE NEXT TOWN", (w * 0.85, h * 0.825), h * 0.060, RED, "fat")
    panel(0.035, 0.265, 0.10, 0.90, (30, 70, 46), GOLD)
    words(im, "CONTENTS", (w * 0.15, h * 0.185), h * 0.085, GOLD, "fat")
    for i, (a, b) in enumerate((("Shots", "1"), ("Regrets", "0"), ("Sunrises", "1"), ("Refunds", "none"))):
        y = h * (0.30 + i * 0.095)
        words(im, a, (w * 0.052, y), h * 0.060, CREAM, "text", "lm")
        words(im, b, (w * 0.248, y), h * 0.060, CREAM, "text", "rm")
        d.line([w * 0.052 * S, (y + h * 0.045) * S, w * 0.248 * S, (y + h * 0.045) * S], fill=(110, 150, 90, 255), width=S)
    words(im, "You were the kid", (w * 0.15, h * 0.725), h * 0.040, GOLD, "text")
    words(im, "who wanted this one.", (w * 0.15, h * 0.785), h * 0.040, GOLD, "text")
    for y in (0.0, 0.955):
        d.rectangle([0, y * h * S, im.width, (y + 0.045) * h * S], fill=INK + (255,))
        for x in np.arange(-20, w + 20, 24):
            d.polygon([(x * S, (y + 0.045) * h * S), ((x + 12) * S, (y + 0.045) * h * S), ((x + 24) * S, y * h * S), ((x + 12) * S, y * h * S)], fill=GOLD + (255,))
    sticker(im, "logo", (w * 0.668, h * 0.60), w * 0.135, -7)
    sticker(im, "slogan", (w * 0.322, h * 0.43), w * 0.125, 12)
    sticker(im, "checked", (w * 0.212, h * 0.897), w * 0.118, -5)
    return worn(im, 51, folds=((w * 0.30, 0, w * 0.28, h),))


def face(w, h):
    """The nose of the shell: the dragon's face, straight ahead in the middle. The tip is at the top of the picture."""
    im = canvas(w, h, (40, 112, 58))
    W, H = im.size
    y, x = np.mgrid[0:H, 0:W] / S
    v = y / h
    top, low = np.array((20, 78, 48)), np.array((66, 150, 70))
    rgb = (top * (1 - v)[..., None] + low * v[..., None]) * scales(x / (w / 40), y / (h / 24))[..., None]
    im = Image.fromarray(np.dstack([np.clip(rgb, 0, 255), np.full(v.shape, 255)]).astype("uint8"), "RGBA")
    d = ImageDraw.Draw(im)
    c = w / 2
    # A wide grin around the front.
    top_lip = [(c - w * 0.30, h * 0.60), (c - w * 0.2, h * 0.70), (c - w * 0.08, h * 0.715), (c, h * 0.70), (c + w * 0.08, h * 0.715), (c + w * 0.2, h * 0.70), (c + w * 0.30, h * 0.60)]
    low_lip = [(c + w * 0.30, h * 0.60), (c + w * 0.22, h * 0.84), (c + w * 0.10, h * 0.95), (c, h * 0.965), (c - w * 0.10, h * 0.95), (c - w * 0.22, h * 0.84), (c - w * 0.30, h * 0.60)]
    a, b = curve(top_lip), curve(low_lip)
    poly(im, a + b, (118, 8, 24), INK, 7)
    for pts, way, step in ((a, 1, 7), (b, -1, 7)):
        for i in range(3, len(pts) - step, step):
            (x0, y0), (x1, y1) = pts[i], pts[i + step - 1]
            size = h * 0.125 * (1 - abs(x0 - c) / (w * 0.36))
            if size > 3:
                poly(im, [(x0, y0), (x1, y1), ((x0 + x1) / 2, (y0 + y1) / 2 + way * size)], (252, 244, 214), INK, 1.6)
    d.line([(p * S, q * S) for p, q in a], fill=INK + (255,), width=6 * S, joint="curve")
    d.line([(p * S, q * S) for p, q in b], fill=INK + (255,), width=6 * S, joint="curve")
    for s in (-1, 1):
        e = lambda px, py: (c + s * w * px, h * py)
        poly(im, curve([e(0.075, 0.44), e(0.115, 0.33), e(0.175, 0.31), e(0.215, 0.41), e(0.17, 0.52), e(0.11, 0.53)], closed=True), (255, 208, 44), INK, 5)
        poly(im, curve([e(0.135, 0.34), e(0.150, 0.43), e(0.135, 0.525), e(0.121, 0.43)], closed=True), INK)
        poly(im, [e(0.143, 0.37), e(0.156, 0.37), e(0.150, 0.41)], (255, 255, 240))
        poly(im, curve([e(0.045, 0.43), e(0.10, 0.335), e(0.17, 0.27), e(0.245, 0.29), e(0.18, 0.325), e(0.11, 0.39)], closed=True), (12, 54, 36), INK, 4)
        poly(im, curve([e(0.022, 0.615), e(0.040, 0.585), e(0.050, 0.62), e(0.032, 0.645)], closed=True), INK)
    return worn(im, 61, grain=0.04, edges=0.35)


# ---- the atlas ----

PLACED, SPOTS, HEIGHTS = [], [], []


def lay(name, corner, parts, reliefs):
    """parts: name -> (x, y, picture) in pixels from the upper left of the family. reliefs: how strongly light and dark stand out."""
    for part, (x, y, picture) in parts.items():
        x, y = x + corner[0], y + corner[1]
        PLACED.append((x, y, picture))
        SPOTS.append(f"{name} {part} {x} {y} {picture.width / S:g} {picture.height / S:g}")
        HEIGHTS.append((x, y, picture.width / S, picture.height / S, reliefs.get(part, 0.25)))


def save():
    big = Image.new("RGB", (SIZE * S, SIZE * S), (90, 70, 50))
    # The rim of every picture is repeated around it so that mipmaps do not bleed.
    for dx, dy in ((-3, 0), (3, 0), (0, -3), (0, 3), (0, 0)):
        for x, y, picture in PLACED:
            big.paste(picture.convert("RGB"), (int((x + dx) * S), int((y + dy) * S)))
    atlas = big.resize((SIZE, SIZE), Image.LANCZOS)
    atlas.save(OUT / "atlas.png")
    small = np.asarray(atlas.convert("L").filter(ImageFilter.GaussianBlur(0.8)).resize((SIZE // 2, SIZE // 2), Image.BOX)).astype("float32") / 255
    power = np.zeros_like(small)
    for x, y, w, h, much in HEIGHTS:
        power[int(y) // 2:int(y + h) // 2, int(x) // 2:int(x + w) // 2] = much
    gy, gx = np.gradient(small)
    n = np.dstack([-gx * power * 5, gy * power * 5, np.ones_like(small)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    Image.fromarray(((n * 0.5 + 0.5) * 255).round().astype("uint8"), "RGB").save(OUT / "relief.png")
    (OUT / "spots.txt").write_text("\n".join(SPOTS) + "\n")


def tape(w, h, tone, seed, text=None):
    im = canvas(w, h, tone)
    im = shade(im, 0.85 + 0.3 * noise(im.width, im.height, 20, 4, seed))
    if text:
        words(im, text, (w * 0.5, h * 0.5), h * 0.54, INK, "fat")
    return im


def rust(w, h, seed):
    im = canvas(w, h, (92, 94, 100))
    im = shade(im, 0.75 + 0.45 * noise(im.width, im.height, 30, 18, seed))
    a = np.asarray(im).astype("float32").copy()
    r = np.clip((noise(im.width, im.height, 9, 7, seed + 1) * 0.6 + noise(im.width, im.height, 50, 40, seed + 2) * 0.5 - 0.62) * 5, 0, 1)[..., None]
    a[..., :3] += (np.array((128, 62, 30)) - a[..., :3]) * r * 0.8
    return Image.fromarray(a.astype("uint8"), "RGBA")


def letter(w, h):
    im = canvas(w, h, (244, 240, 226))
    for i, (t, s) in enumerate((("Dear neighbours,", 0.15), ("sorry in advance.", 0.15), ("Sorry about last year, too.", 0.115))):
        words(im, t, (w * 0.5, h * (0.24 + i * 0.235)), 0, (30, 44, 120), f=hand(h * s * S), turn=2)
    ImageDraw.Draw(im).line([(w * 0.2 * S, h * 0.90 * S), (w * 0.8 * S, h * 0.87 * S)], fill=(30, 44, 120, 255), width=2 * S)
    return worn(im, 71, edges=0.2)


def strip(w, h):
    s = Image.open(BRAND / "slogan.png").convert("RGBA").resize((int(w * S), int(h * S)), Image.LANCZOS)
    im = canvas(w, h, CREAM)
    im.alpha_composite(s)
    return im


def side_boards(w, h):
    im = planks(w, h, 4, 80)
    stencil(im, "100 SHOTS", (w * 0.5, h * 0.62), w * 0.44, h * 0.16, seed=1)
    stencil(im, "THIS SIDE UP", (w * 0.5, h * 0.87), w * 0.42, h * 0.12, (150, 24, 24), seed=2)
    for x in (0.17, 0.83):
        a = canvas(w * 0.12, h * 0.4)
        poly(a, [(w * 0.06, 2), (w * 0.115, h * 0.15), (w * 0.08, h * 0.15), (w * 0.08, h * 0.36), (w * 0.04, h * 0.36), (w * 0.04, h * 0.15), (w * 0.005, h * 0.15)], (150, 24, 24))
        # Whoever sprayed the second arrow was in a hurry.
        put(im, Image.blend(a, Image.new("RGBA", a.size, (0, 0, 0, 0)), 0.2), (w * x, h * 0.70), 0 if x < 0.5 else 180)
    sticker(im, "logo-torn", (w * 0.80, h * 0.215), w * 0.185, 7)
    sticker(im, "seal", (w * 0.19, h * 0.375), w * 0.086, -14)
    return im


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    fuse = twist(256, 16, (70, 150, 62), (34, 96, 44), 40)
    lay("battery", (0, 0), {
        "front": (4, 4, howler(1016, 573)),
        "notes": (4, 584, notes(508, 286)),
        "deck": (520, 584, deck(286, 5, 0.80, 7, [[(168, 26, 30)]])),
        "foil": (814, 584, foil(204, 40, 8)),
        "tube": (814, 632, kraft(204, 40, 9, (196, 40, 44))),
        "tube2": (814, 680, kraft(204, 40, 10, (238, 184, 60))),
        "tube3": (814, 728, kraft(204, 40, 11, (44, 78, 166))),
        "rim": (814, 776, kraft(204, 16, 12, (206, 168, 118))),
        "mouth": (814, 800, mouths(204, 64, (196, 150, 100), 13)),
        "fuse": (4, 880, fuse),
        "tape": (268, 880, tape(240, 32, (240, 200, 44), 14, "LIGHT, DO NOT PULL")),
        "card": (4, 920, kraft(400, 96, 15, lines=4)),
        "cap": (412, 920, tape(96, 24, (240, 96, 24), 16)),
    }, {"foil": 1.0, "fuse": 1.0, "front": 0.12, "notes": 0.12, "mouth": 0, "deck": 0})
    lay("crate", (1024, 0), {
        "poster": (4, 4, party(760, 428)),
        "tube": (772, 4, kraft(248, 32, 9, (196, 40, 44))),
        "tube2": (772, 44, kraft(248, 32, 10, (238, 184, 60))),
        "tube3": (772, 84, kraft(248, 32, 11, (44, 78, 166))),
        "tube4": (772, 124, kraft(248, 32, 17, (52, 140, 74))),
        "rim": (772, 164, kraft(248, 16, 12, (206, 168, 118))),
        "mouth": (772, 188, mouths(248, 64, (196, 150, 100), 13)),
        "fuse": (764, 260, fuse),
        "rope": (764, 284, twist(256, 20, (206, 168, 108), (164, 122, 70), 22)),
        "tape": (764, 312, tape(256, 24, (176, 178, 184), 18)),
        "steel": (772, 344, rust(248, 92, 19)),
        "deck": (4, 440, deck(300, 10, 0.80, 20, [[(168, 26, 30), (38, 66, 150)], [(214, 150, 40), (40, 116, 62)]])),
        "side": (312, 444, side_boards(708, 296)),
        "letter": (4, 748, letter(300, 190)),
        "slogan": (4, 946, strip(300, 49)),
        "boards": (312, 748, planks(708, 216, 4, 90)),
        "post": (312, 972, planks(708, 44, 1, 93)),
    }, {"fuse": 1.0, "rope": 1.0, "poster": 0.12, "mouth": 0, "deck": 0, "boards": 0.8, "side": 0.6, "post": 0.8, "steel": 0.6, "letter": 0.1, "slogan": 0.1})
    lay("komodo", (0, 1024), {
        "label": (4, 4, komodo(1300, 640)),
        "face": (4, 652, face(900, 364)),
        "board0": (1312, 4, planks(732, 88, 1, 100)),
        "board1": (1312, 100, planks(732, 88, 1, 101, (160, 116, 70))),
        "board2": (1312, 760, planks(732, 84, 1, 102, (178, 134, 84))),
        "board3": (1312, 850, planks(732, 84, 1, 103, (158, 118, 74))),
        "board4": (1312, 940, planks(732, 80, 1, 104, (172, 126, 76))),
        "skid": (912, 940, planks(390, 80, 1, 105, (146, 106, 66))),
        "wedge": (912, 788, planks(390, 144, 2, 106, (166, 122, 74), 0.6)),
        "end": (1312, 196, kraft(88, 88, 103, (150, 104, 60))),
        "card": (1408, 196, kraft(636, 88, 104, lines=0)),
        "rim": (1312, 292, kraft(500, 40, 105, (212, 174, 122))),
        "mouth": (1312, 340, mouths(500, 90, (190, 146, 98), 106)),
        "foil": (1312, 438, foil(732, 48, 107)),
        "steel": (1312, 494, rust(500, 90, 108)),
        "fuse": (1312, 592, fuse),
        "rope": (1312, 616, twist(256, 24, (206, 168, 108), (164, 122, 70), 22)),
        "tongue": (1820, 292, kraft(200, 90, 109, (214, 36, 52))),
        "red": (1820, 390, kraft(200, 40, 110, (190, 24, 28))),
    }, {"foil": 1.0, "fuse": 1.0, "label": 0.10, "face": 0.45, "mouth": 0, "steel": 0.6, **{f"board{i}": 0.8 for i in range(5)}, "skid": 0.8, "wedge": 0.8})
    save()
