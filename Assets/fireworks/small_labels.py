"""Draws the printed paper of the small fireworks into Assets/fireworks/small/*.png; small.py wraps it around the models.
Same seed, same files.
usage: python Assets/fireworks/small_labels.py"""
import math
import pathlib

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

OUT = pathlib.Path(__file__).resolve().parent / "small"
FONTS = pathlib.Path("C:/Windows/Fonts")
CREAM, INK, RED, DEEP = (246, 232, 200), (28, 20, 30), (206, 30, 34), (120, 12, 26)
YELLOW, ORANGE, NIGHT, TEAL = (255, 206, 52), (244, 120, 26), (24, 26, 78), (18, 128, 128)
S = 2  # everything is drawn twice as large and scaled down


def font(name, size):
    return ImageFont.truetype(str(FONTS / name), int(size * S))


class Sheet:
    def __init__(self, w, h, back):
        self.w, self.h = w, h
        self.img = Image.new("RGB", (w * S, h * S), back)
        self.d = ImageDraw.Draw(self.img)

    def poly(self, points, fill, line=None, width=0):
        p = [(x * S, y * S) for x, y in points]
        self.d.polygon(p, fill=fill)
        if line:
            self.d.line(p + p[:2], fill=line, width=int(width * S), joint="curve")

    def rect(self, x0, y0, x1, y1, fill, line=None, width=0, round_=0):
        self.d.rounded_rectangle((x0 * S, y0 * S, x1 * S, y1 * S), round_ * S, fill=fill, outline=line, width=int(width * S))

    def disc(self, x, y, r, fill, line=None, width=0, ry=None):
        ry = ry or r
        self.d.ellipse(((x - r) * S, (y - ry) * S, (x + r) * S, (y + ry) * S), fill=fill, outline=line, width=int(width * S))

    def line(self, points, fill, width):
        p = [(x * S, y * S) for x, y in points]
        self.d.line(p, fill=fill, width=int(width * S), joint="curve")
        for x, y in (p[0], p[-1]):
            r = width * S / 2
            self.d.ellipse((x - r, y - r, x + r, y + r), fill=fill)

    def text(self, x, y, words, face, size, fill, rim=None, rim_width=0, turn=0, wide=None, drop=None):
        """Centred on x, y. wide squeezes or stretches the line to that width."""
        f = font(face, size)
        rw = int(rim_width * S)
        box = f.getbbox(words, stroke_width=rw)
        pad = 8 * S
        lay = Image.new("RGBA", (box[2] - box[0] + pad * 2, box[3] - box[1] + pad * 2), (0, 0, 0, 0))
        d = ImageDraw.Draw(lay)
        at = (pad - box[0], pad - box[1])
        if drop:
            d.text((at[0] + drop[1] * S, at[1] + drop[1] * S), words, font=f, fill=drop[0], stroke_width=rw, stroke_fill=drop[0])
        d.text(at, words, font=f, fill=fill, stroke_width=rw, stroke_fill=rim)
        if wide:
            lay = lay.resize((int(wide * S), lay.height), Image.LANCZOS)
        if turn:
            lay = lay.rotate(turn, expand=True, resample=Image.BICUBIC)
        self.img.paste(lay, (int(x * S - lay.width / 2), int(y * S - lay.height / 2)), lay)

    def star(self, x, y, r, fill, points=5, inner=0.45, turn=0.0, line=None, width=0):
        p = []
        for k in range(points * 2):
            q = r if k % 2 == 0 else r * inner
            a = turn + k * math.pi / points
            p.append((x + math.sin(a) * q, y - math.cos(a) * q))
        self.poly(p, fill, line, width)

    def rays(self, x, y, r, n, fill, turn=0.0):
        for k in range(n):
            a, b = turn + k * 2 * math.pi / n, turn + (k + 0.5) * 2 * math.pi / n
            self.poly([(x, y), (x + math.sin(a) * r, y - math.cos(a) * r), (x + math.sin(b) * r, y - math.cos(b) * r)], fill)

    def bars(self, x, y, w, h, seed):
        """A bar code."""
        rng = np.random.default_rng(seed)
        self.rect(x, y, x + w, y + h, (250, 246, 236))
        at = x + 6
        while at < x + w - 9:
            thick = float(rng.choice([1.5, 2.5, 4]))
            self.rect(at, y + 5, at + thick, y + h - 5, INK)
            at += thick + float(rng.choice([2, 3, 4.5]))

    def save(self, name, wear=1.0, seed=1, roll=0):
        img = ImageChops.offset(self.img.resize((self.w, self.h), Image.LANCZOS), roll, 0)
        a = np.asarray(img).astype("float32")
        a *= grain(self.w, self.h, seed, wear)[..., None]
        Image.fromarray(np.clip(a, 0, 255).astype("uint8")).save(OUT / f"{name}.png", optimize=True)
        print(f"PASS {name}.png {self.w}x{self.h}")


def cloud(w, h, cells, rng):
    small = rng.random((max(2, int(cells * h / w) + 2), cells + 2)).astype("float32")
    return np.asarray(Image.fromarray(small).resize((w, h), Image.BICUBIC))


def grain(w, h, seed, wear):
    """Fibres and soft stains of cheap printed paper."""
    rng = np.random.default_rng(seed)
    g = 1 + (cloud(w, h, 5, rng) - 0.5) * 0.12 * wear + (cloud(w, h, 60, rng) - 0.5) * 0.06 * wear
    return g + (rng.random((h, w)).astype("float32") - 0.5) * 0.015 * wear


def mix(a, b, t):
    return tuple(int(p + (q - p) * t) for p, q in zip(a, b))


# ---- the rocket: an inspector for roofs ----

def rocket():
    # 0.2 m around, 0.17 m high; the middle of the sheet is the front.
    w, h = 1200, 1020
    s = Sheet(w, h, RED)
    for cx in (w / 2, 0, w):
        s.rays(cx, 560, 900, 22, ORANGE if cx == w / 2 else mix(RED, DEEP, 0.55), 0.07)
    s.poly([(330, 0), (330, h), (0, h), (0, 0)], NIGHT)
    s.poly([(870, 0), (870, h), (w, h), (w, 0)], NIGHT)
    for i in range(9):
        for k in range(4):
            for left in (20, 892):
                s.star(left + k * 88 + (44 if i % 2 else 0), 78 + i * 104, 13, (58, 62, 148), 5)
    s.disc(600, 560, 218, YELLOW, INK, 7)
    s.disc(600, 560, 190, mix(YELLOW, (255, 255, 255), 0.55))
    # Roofs along the bottom, with chimneys and lit windows.
    for x, wide, high, tint in ((390, 210, 130, NIGHT), (590, 240, 100, mix(NIGHT, TEAL, 0.35)), (800, 220, 150, NIGHT)):
        top = 900 - high
        s.rect(x + wide * 0.18, top - 26, x + wide * 0.32, top + 60, INK)
        s.poly([(x - wide * 0.62, 905), (x, top - 20), (x + wide * 0.62, 905)], tint, INK, 6)
        s.disc(x, top + 62, 17, YELLOW, INK, 5)
    # The inspector: a rocket with a bowler hat, a moustache and a magnifying glass.
    s.poly([(545, 650), (492, 742), (552, 716)], TEAL, INK, 7)
    s.poly([(655, 650), (708, 742), (648, 716)], TEAL, INK, 7)
    s.poly([(565, 720), (600, 822), (635, 720)], YELLOW, ORANGE, 12)
    s.rect(536, 452, 664, 728, CREAM, INK, 8, 40)
    s.rect(540, 676, 660, 700, RED, INK, 5)
    s.disc(572, 545, 25, (255, 255, 255), INK, 6)
    s.disc(630, 545, 33, (212, 240, 250), INK, 9)
    s.line([(657, 566), (706, 622)], INK, 13)
    s.disc(578, 549, 9, INK)
    s.disc(626, 549, 13, INK)
    s.line([(548, 508), (590, 520)], INK, 9)
    for k in (-1, 1):
        s.poly([(600, 596), (600 + k * 30, 584), (600 + k * 66, 602), (600 + k * 84, 580), (600 + k * 72, 630), (600 + k * 34, 634), (600, 616)], INK)
    s.disc(600, 446, 100, INK, ry=20)
    s.d.pieslice(((600 - 68) * S, 352 * S, (600 + 68) * S, 528 * S), 180, 360, fill=INK)
    s.rect(533, 418, 667, 437, RED)
    # The name, large enough to read from the ground.
    s.text(600, 150, "ROOF", "impact.ttf", 190, CREAM, INK, 9, wide=350, drop=(DEEP, 9))
    s.text(600, 295, "INSPECTOR", "impact.ttf", 112, YELLOW, INK, 8, wide=390, drop=(DEEP, 7))
    # Back: the small print.
    for base in (0, w):
        s.star(base, 170, 104, YELLOW, 14, 0.8, 0, INK, 5)
        s.text(base, 150, "INSPECTS", "impact.ttf", 38, INK)
        s.text(base, 192, "EVERY ROOF", "impact.ttf", 38, RED)
    s.rect(36, 320, 296, 760, CREAM, INK, 5, 14)
    s.text(166, 362, "WARNING", "impact.ttf", 50, RED)
    for i, line in enumerate(("Light fuse.", "Walk away.", "Walk faster.", "Do not hold.", "Do not aim.", "Do not call us.")):
        s.text(166, 420 + i * 46, line, "Rubik-Bold.ttf", 30, INK)
    s.bars(66, 690, 200, 54, 3)
    s.rect(904, 320, 1164, 760, CREAM, INK, 5, 14)
    s.text(1034, 372, "INSPECTION", "impact.ttf", 40, INK)
    for i, (line, ok) in enumerate((("Tiles", True), ("Gutter", True), ("Chimney", True), ("Roof", False))):
        y = 440 + i * 62
        s.rect(934, y - 18, 970, y + 18, (255, 255, 255), INK, 4)
        s.line([(940, y), (951, y + 12), (972, y - 18)] if ok else [(938, y - 14), (966, y + 14)], (20, 130, 50) if ok else RED, 7)
        if not ok:
            s.line([(966, y - 14), (938, y + 14)], RED, 7)
        s.text(1066, y, line, "Rubik-Bold.ttf", 34, INK)
    s.text(1034, 712, "NO ROOF, NO FEE", "impact.ttf", 30, RED, turn=5)
    band(s, 0, 40, w)
    band(s, h - 74, 74, w)
    s.text(600, h - 36, "WHISTLES  *  CLIMBS  *  REPORTS", "impact.ttf", 40, YELLOW, wide=560)
    for x in (150, 1050):
        s.text(x, h - 36, "CLASS B-ISH", "impact.ttf", 36, CREAM)
    s.save("rocket", seed=2)


def band(s, y, high, w):
    s.rect(0, y, w, y + high, INK)
    s.rect(0, y + 4, w, y + 9, YELLOW)
    s.rect(0, y + high - 9, w, y + high - 4, YELLOW)


# ---- the fountain: a volcano that might ----

def fountain():
    # 0.5 m around the foot, 0.23 m up the slope; the sheet gets narrow towards the top.
    w, h = 1800, 830
    rng = np.random.default_rng(11)
    ROCK, SHADE, LIT = (66, 40, 74), (40, 22, 52), (112, 68, 104)
    s = Sheet(w, h, ROCK)
    # Ridges that run down the slope, lit from one side.
    for k in range(18):
        x = k * 100 + rng.uniform(-14, 14)
        s.poly([(x, 0), (x + 52, 0), (x + 74 + rng.uniform(-20, 20), h), (x - 26 + rng.uniform(-20, 20), h)], LIT if k % 2 else mix(ROCK, LIT, 0.4))
        s.poly([(x + 52, 0), (x + 70, 0), (x + 104, h), (x + 66, h)], SHADE)
    # Lava: wide at the crater, thinner and longer towards the foot.
    for k in range(9):
        x, end = 100 + k * 200 + rng.uniform(-22, 22), rng.uniform(290, 560)
        left, right = [], []
        phase = rng.uniform(0, 6)
        for i in range(25):
            q = i / 24
            mid, half = x + math.sin(q * 6 + phase) * 26 * q, (82 * (1 - q) ** 1.7 + 17) * (1 if q < 0.96 else 0.6)
            left.append((mid - half, q * end - 4))
            right.append((mid + half, q * end - 4))
        for grow, tint in ((15, DEEP), (3, (232, 62, 14)), (-13, (255, 142, 22)), (-26, (255, 226, 96))):
            p = [(a - grow, b) for a, b in left if a - grow < x + 90] + [(a + grow, b + max(0, grow)) for a, b in reversed(right)]
            keep = [(a, b) for (a, b), (c, _) in zip([(a - grow, b) for a, b in left], [(a + grow, b) for a, b in right]) if c - a > 3]
            keep2 = [(c, d) for (a, _), (c, d) in zip([(a - grow, b) for a, b in left], [(a + grow, b) for a, b in right]) if c - a > 3]
            if len(keep) > 2:
                s.poly(keep + keep2[::-1], tint)
                bx, by = (keep[-1][0] + keep2[-1][0]) / 2, keep[-1][1]
                s.disc(bx, by, (keep2[-1][0] - keep[-1][0]) / 2, tint)
    # Jungle around the foot.
    for layer, (tint, high) in enumerate((((12, 84, 62), 96), ((20, 124, 70), 66), ((74, 172, 62), 38))):
        for k in range(46):
            x = k * 40 + layer * 13 + rng.uniform(-9, 9)
            s.disc(x, h - high * 0.62 + rng.uniform(-6, 6), 34, tint, ry=high * 0.55)
        s.rect(0, h - high * 0.62, w, h, tint)
    for x in (330, 420, 1385, 1470):
        s.line([(x, h - 50), (x + 6, h - 120), (x + 20, h - 176)], (96, 56, 30), 13)
        for a in range(-150, 151, 50):
            r = math.radians(a)
            tip = (x + 20 + math.sin(r) * 74, h - 176 - math.cos(r) * 34 + 26)
            s.poly([(x + 20, h - 184), ((x + 20 + tip[0]) / 2, tip[1] - 34), tip, ((x + 20 + tip[0]) / 2, tip[1] - 12)], (36, 156, 70), (8, 62, 44), 4)
    # The sign on the slope, twice: front and back say different things.
    def sign(cx, big, small, tint):
        s.poly([(cx - 262, 520), (cx - 330, 540), (cx - 296, 584), (cx - 330, 640), (cx - 250, 632)], mix(tint, INK, 0.45), INK, 6)
        s.poly([(cx + 262, 520), (cx + 330, 540), (cx + 296, 584), (cx + 330, 640), (cx + 250, 632)], mix(tint, INK, 0.45), INK, 6)
        s.poly([(cx - 268, 494), (cx, 470), (cx + 268, 494), (cx + 268, 612), (cx, 592), (cx - 268, 612)], tint, INK, 8)
        s.text(cx, 540, big, "impact.ttf", 92, CREAM, INK, 6, wide=500, drop=(DEEP, 5))
        half = font("Rubik-Bold.ttf", 33).getlength(small) / S / 2 + 22
        s.rect(cx - half, 624, cx + half, 678, CREAM, INK, 6, 10)
        s.text(cx, 650, small, "Rubik-Bold.ttf", 33, INK)
    sign(900, "MOUNT MAYBE", "Dormant since lunch", RED)
    for cx in (0, w):
        sign(cx, "IT IS FINE", "20 seconds of not fine", (196, 104, 10))
    # Two locals with an opinion.
    for x, words in ((560, "Run?"), (1240, "Nah.")):
        s.disc(x, 700, 23, (232, 178, 130), INK, 5)
        s.rect(x - 24, 722, x + 24, 776, TEAL if x < 900 else ORANGE, INK, 5, 12)
        s.disc(x - 7, 698, 4, INK)
        s.disc(x + 9, 698, 4, INK)
        s.disc(x + 1, 711, 6 if x < 900 else 3, INK)
        s.rect(x - 56, 610, x + 56, 660, (255, 255, 255), INK, 5, 18)
        s.poly([(x - 8, 657), (x + 14, 657), (x + 2, 674)], (255, 255, 255))
        s.text(x, 634, words, "Rubik-Bold.ttf", 34, INK)
    s.save("fountain", seed=4)


# ---- the roman candle: ten planets in a bad mood ----

def candle():
    # 0.145 m around, 0.33 m high.
    w, h = 620, 1420
    s = Sheet(w, h, (16, 18, 66))
    rng = np.random.default_rng(21)
    a = np.asarray(s.img).astype("float32")
    big = cloud(w * S, h * S, 4, rng)[..., None]
    a = a * (0.75 + 0.5 * big) + np.array([88, 20, 110], "float32") * np.clip(cloud(w * S, h * S, 5, rng)[..., None] - 0.45, 0, 1) * 1.7
    s.img = Image.fromarray(np.clip(a, 0, 255).astype("uint8"))
    s.d = ImageDraw.Draw(s.img)
    for _ in range(210):
        s.star(rng.uniform(0, w), rng.uniform(0, h), rng.uniform(2, 7), mix((255, 246, 210), YELLOW, rng.uniform(0, 1)), 4, 0.3)
    tints = ((236, 52, 44), (255, 140, 28), (255, 208, 48), (120, 206, 52), (22, 172, 120), (40, 190, 226), (60, 104, 240), (142, 74, 232), (236, 66, 172), (238, 232, 220))
    for side in (0, 1):
        # Half a turn holds the name beside the planets, so either side shows both.
        cx = 155 + side * 310
        s.text(cx - 72, h / 2, "TEN ANGRY PLANETS", "impact.ttf", 104, YELLOW, INK, 7, turn=90, drop=(DEEP, 5))
        for i, tint in enumerate(tints):
            x, y, r = cx + 60 + (13 if i % 2 else -13), 92 + i * 137, 50 + (i * 7) % 11
            if i in (2, 6):
                s.d.arc(((x - r * 1.5) * S, (y - r * 0.45) * S, (x + r * 1.5) * S, (y + r * 0.45) * S), 180, 360, fill=CREAM, width=9 * S)
            s.disc(x, y, r, mix(tint, INK, 0.42), INK, 6)
            s.disc(x - r * 0.1, y - r * 0.1, r * 0.8, tint)
            s.disc(x - r * 0.42, y - r * 0.46, r * 0.17, mix(tint, (255, 255, 255), 0.65))
            if i in (2, 6):
                s.d.arc(((x - r * 1.5) * S, (y - r * 0.45) * S, (x + r * 1.5) * S, (y + r * 0.45) * S), 0, 180, fill=CREAM, width=9 * S)
            for k in (-1, 1):
                s.disc(x + k * r * 0.32, y - r * 0.02, r * 0.2, (255, 255, 255), INK, 3)
                s.disc(x + k * r * 0.26, y + r * 0.03, r * 0.09, INK)
                s.line([(x + k * r * 0.6, y - r * 0.42), (x + k * r * 0.1, y - r * 0.17)], INK, 7)
            s.d.arc(((x - r * 0.3) * S, (y + r * 0.3) * S, (x + r * 0.3) * S, (y + r * 0.72) * S), 190, 350, fill=INK, width=6 * S)
            s.disc(x + r * 0.78, y + r * 0.72, 18, CREAM, INK, 4)
            s.text(x + r * 0.78, y + r * 0.72, str(10 - i), "impact.ttf", 25, INK)
    for y in (0, h - 14):
        s.rect(0, y, w, y + 14, YELLOW)
    s.save("candle", seed=6, roll=155)


# The bare paper below the planets, where the hand would go.
def candle_grip():
    w, h = 620, 230
    s = Sheet(w, h, (196, 150, 98))
    for k in range(-4, 12):
        s.line([(k * 78, h), (k * 78 + 150, 0)], (168, 122, 76), 3)
    for cx in (155, 465):
        s.text(cx, 62, "HOLD HERE", "impact.ttf", 58, INK)
        s.line([(cx - 118, 66), (cx + 118, 56)], RED, 11)
        s.text(cx, 128, "NOT LIKE THIS", "impact.ttf", 40, RED)
        for k in (-1, 0, 1):
            s.poly([(cx + k * 60 - 18, 170), (cx + k * 60 + 18, 170), (cx + k * 60, 206)], INK)
    s.save("candle-grip", seed=7, roll=155)


# ---- the ground spinner ----

def spinner():
    n = 900
    s = Sheet(n, n, (248, 226, 60))
    y, x = np.mgrid[0:n * S, 0:n * S].astype("float32") / (n * S / 2) - 1
    r, a = np.sqrt(x * x + y * y), np.arctan2(y, x)
    swirl = (a / (2 * math.pi) * 5 + r ** 0.75 * 2.6) % 1
    img = np.where((swirl < 0.5)[..., None], np.array([236, 28, 116], "float32"), np.array([255, 214, 40], "float32"))
    edge = np.minimum(np.abs(swirl - 0.5), np.minimum(swirl, 1 - swirl)) * r
    img = np.where((edge < 0.012)[..., None], np.array(INK, "float32"), img)
    s.img = Image.fromarray(img.astype("uint8"))
    s.d = ImageDraw.Draw(s.img)
    c = n / 2
    s.d.ellipse((12 * S, 12 * S, (n - 12) * S, (n - 12) * S), outline=INK, width=112 * S)
    s.d.ellipse((22 * S, 22 * S, (n - 22) * S, (n - 22) * S), outline=(20, 150, 160), width=92 * S)
    # Words on the ring, letter by letter.
    words = "DIZZY SPELL  *  IT SPINS SO YOU DO NOT HAVE TO  *  "
    f = font("impact.ttf", 66)
    widths = [f.getlength(ch) for ch in words]
    at, whole = 0.0, sum(widths)
    for ch, wide in zip(words, widths):
        t = (at + wide / 2) / whole * 2 * math.pi - 0.62
        at += wide
        s.text(c + math.sin(t) * 382, c - math.cos(t) * 382, ch, "impact.ttf", 66, CREAM, INK, 3, turn=-math.degrees(t))
    # A face that has had enough turns.
    s.disc(c, c, 150, CREAM, INK, 10)
    for k in (-1, 1):
        p = [(c + k * 56 + math.cos(t * 0.55) * t * 2.2, c - 28 + math.sin(t * 0.55) * t * 2.2) for t in np.linspace(0, 19, 60)]
        s.line(p, INK, 7)
    s.line([(c - 62 + i * 6.2, c + 66 + math.sin(i * 0.95) * 13) for i in range(21)], INK, 9)
    s.poly([(c + 20, c + 74), (c + 56, c + 70), (c + 50, c + 118), (c + 30, c + 120)], (236, 28, 116), INK, 6)
    s.save("spinner", seed=8)


# ---- the jumping cracker ----

def cracker():
    # The paper it is folded from, and the slip around its middle.
    w, h = 512, 256
    s = Sheet(w, h, (198, 24, 32))
    for i in range(5):
        for k in range(9):
            x, y = k * 64 + (32 if i % 2 else 0), 26 + i * 52
            s.star(x, y, 17, YELLOW if (k + i) % 3 else CREAM, 5)
    s.save("cracker-paper", wear=1.5, seed=9)

    w, h = 560, 900
    s = Sheet(w, h, (250, 214, 60))
    s.rays(w / 2, 470, 760, 18, (255, 236, 130), 0.05)
    s.text(w / 2, 104, "HOP", "impact.ttf", 170, (28, 140, 60), INK, 9, wide=440, drop=(INK, 7))
    s.text(w / 2, 246, "HAZARD", "impact.ttf", 120, RED, INK, 8, wide=490, drop=(INK, 6))
    # The frog did not expect the bang either.
    G, DG = (72, 186, 70), (24, 104, 50)
    cx, cy = w / 2, 560
    for k in (-1, 1):
        s.line([(cx + k * 110, cy + 80), (cx + k * 196, cy + 6), (cx + k * 214, cy + 142)], INK, 62)
        s.line([(cx + k * 110, cy + 80), (cx + k * 196, cy + 6), (cx + k * 214, cy + 142)], DG, 44)
        for t in (-24, 0, 24):
            s.line([(cx + k * 214, cy + 142), (cx + k * 218 + t, cy + 188)], INK, 20)
    s.disc(cx, cy + 40, 150, G, INK, 10, ry=132)
    s.disc(cx, cy + 90, 96, (206, 236, 150), ry=72)
    for k in (-1, 1):
        s.disc(cx + k * 76, cy - 92, 66, G, INK, 10)
        s.disc(cx + k * 76, cy - 96, 47, (255, 255, 255), INK, 6)
        s.disc(cx + k * 76 + (10 if k < 0 else -14), cy - 90 + k * 12, 13, INK)
    s.disc(cx, cy + 34, 62, INK, ry=42)
    s.disc(cx, cy + 54, 38, (226, 70, 90), ry=20)
    s.rect(24, 780, w - 24, 876, INK, round_=16)
    s.text(w / 2, 812, "Nobody knows", "Rubik-Bold.ttf", 44, CREAM)
    s.text(w / 2, 854, "where to", "Rubik-Bold.ttf", 34, YELLOW)
    s.save("cracker", seed=10)


# ---- the paper flag of the sparkler ----

def flag():
    w, h = 900, 420
    s = Sheet(w, h, (24, 28, 90))
    s.rays(110, 210, 1200, 26, (40, 50, 140), 0.1)
    s.star(128, 206, 122, YELLOW, 14, 0.8, 0.1, INK, 8)
    s.text(128, 206, "25", "impact.ttf", 138, RED, INK, 5)
    s.text(555, 96, "SECONDS OF", "impact.ttf", 92, CREAM, INK, 6, wide=520)
    s.text(555, 226, "FAME", "impact.ttf", 178, YELLOW, INK, 9, wide=520, drop=(RED, 8))
    s.text(500, 362, "Autographs afterwards", "Rubik-Bold.ttf", 42, CREAM)
    s.rect(0, 0, w, 12, YELLOW)
    s.rect(0, h - 12, w, h, YELLOW)
    s.save("flag", seed=12)


# ---- the bottle that the rocket stands in ----

def bottle():
    w, h = 1100, 400
    GOLD = (222, 170, 62)
    s = Sheet(w, h, (236, 222, 184))
    for cx in (w / 2, 0, w):
        s.rays(cx, 210, 340, 28, (224, 204, 158), 0.0)
        s.disc(cx, 206, 158, (22, 78, 50), GOLD, 11)
        s.text(cx, 122, "SLOPPY'S", "impact.ttf", 58, CREAM)
        s.text(cx, 200, "EMPTY", "impact.ttf", 104, GOLD, INK, 5, wide=250)
        s.text(cx, 276, "ON PURPOSE", "impact.ttf", 44, CREAM)
        s.star(cx, 324, 20, GOLD)
    for x in (275, 825):
        s.text(x, 130, "LAGER", "impact.ttf", 70, (22, 78, 50))
        s.text(x, 200, "Best before", "Rubik-Bold.ttf", 34, INK)
        s.text(x, 240, "the rocket", "Rubik-Bold.ttf", 34, INK)
        s.bars(x - 80, 276, 160, 50, x)
    for y in (0, h - 22):
        s.rect(0, y, w, y + 22, GOLD)
        s.rect(0, y + 8, w, y + 13, INK)
    s.save("bottle", wear=1.6, seed=14)


# ---- plain stuff ----

def stripes():
    w, h = 768, 256
    s = Sheet(w, h, CREAM)
    for k in range(-3, 8):
        x = k * 128
        s.poly([(x, h), (x + 64, h), (x + 64 + 256, 0), (x + 256, 0)], RED)
        s.line([(x + 78, h), (x + 78 + 256, 0)], YELLOW, 8)
    s.save("stripes", seed=15)


def fuse():
    """Braided cord: runs along the height."""
    w, h = 64, 512
    s = Sheet(w, h, (24, 120, 60))
    for k in range(-2, 34):
        s.line([(-4, k * 16), (w + 4, k * 16 + 26)], (92, 196, 104), 5)
        s.line([(-4, k * 16 + 26), (w + 4, k * 16)], (10, 72, 40), 3)
    s.save("fuse", seed=16)


def wood():
    w, h = 128, 1024
    rng = np.random.default_rng(17)
    lines = cloud(w, h, 26, rng) * 0
    stretch = np.asarray(Image.fromarray(rng.random((10, 30)).astype("float32")).resize((w, h), Image.BICUBIC))
    fine = np.asarray(Image.fromarray(rng.random((40, 64)).astype("float32")).resize((w, h), Image.BICUBIC))
    t = np.clip(lines + stretch * 0.65 + fine * 0.4, 0, 1)[..., None]
    a = np.array([206, 158, 98], "float32") * t + np.array([134, 88, 46], "float32") * (1 - t)
    Image.fromarray(a.astype("uint8")).save(OUT / "wood.png", optimize=True)
    print("PASS wood.png")


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    for draw in (rocket, fountain, candle, candle_grip, spinner, cracker, flag, bottle, stripes, fuse, wood):
        draw()
