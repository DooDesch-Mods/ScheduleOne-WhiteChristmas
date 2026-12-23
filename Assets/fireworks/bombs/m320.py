"""The M-320: a stubby red cardboard tube with a waxed green fuse, a printed label and a strip of evidence tape.
usage: python m320.py <out folder>"""
import math
import sys

import numpy as np
from scipy.ndimage import gaussian_filter

from craft import Atlas, Mesh, Sheet, clouds, noise, save, seen, spline, step

R, H, INNER, SINK = 0.024, 0.082, 0.0200, 0.0055
SIDE, RIM, TOP, BOTTOM = (0, 0, 2048, 1112), (0, 1112, 2048, 120), (0, 1240, 640, 640), (660, 1240, 640, 640)
TAPE, FUSE, WALL, BACK = (1320, 1240, 470, 150), (1320, 1400, 728, 100), (1320, 1510, 728, 80), (1320, 1600, 728, 150)
RED, DEEP, KRAFT, CREAM, INK, YELLOW = seen(204, 22, 24), seen(110, 8, 14), seen(168, 124, 80), seen(248, 236, 206), seen(26, 20, 20), seen(255, 200, 34)


def radius(a, y):
    """The tube is a little oval and has been dropped once."""
    a = (a + math.pi) % (2 * math.pi) - math.pi
    r = 1 + 0.010 * np.cos(2 * a + 0.6)
    r = r - 0.075 * np.exp(-((a - 1.75) / 0.42) ** 2 - ((y - 0.060) / 0.012) ** 2)
    r = r - 0.040 * np.exp(-((a + 1.5) / 0.35) ** 2 - ((y - 0.012) / 0.009) ** 2)
    return r


def on_tube(a, y, off=0.0, base=R):
    r = base * radius(a, y) + off
    return np.array([r * math.sin(a), y, r * math.cos(a)])


def build():
    m = Mesh()
    around = np.linspace(-math.pi, math.pi, 37)

    def ring(r, y):
        return [on_tube(a, y, 0.0, r) for a in around]
    ys = [0.0012, 0.006, 0.012, 0.019, 0.034, 0.048, 0.054, 0.060, 0.066, 0.073, 0.0808]
    m.grid([ring(R, y) for y in ys], SIDE, wrap=True, vs=[y / H for y in ys])
    m.look = 'matte'
    # The cut edge of the cardboard, top and bottom, then the wall inside.
    m.grid([ring(R, 0.0808), ring(R - 0.0009, H), ring(INNER + 0.0006, H), ring(INNER, H - 0.0008)], RIM, wrap=True, vs=[0, 0.25, 0.85, 1])
    m.grid([ring(INNER, H - 0.0008), ring(INNER, H - SINK)], WALL, wrap=True)
    m.grid([ring(INNER, 0.0026), ring(INNER, 0.0006), ring(R - 0.0009, 0.0), ring(R, 0.0012)], RIM, wrap=True, vs=[1, 0.85, 0.25, 0])
    m.disc(ring(INNER, H - SINK), np.array([0, H - SINK, 0]), TOP, up=True, dome=0.0018)
    m.disc(ring(INNER, 0.0026), np.array([0, 0.0026, 0]), BOTTOM, up=False)

    m.look = 'paper'
    # The fuse leaves the plug off centre, leans over the edge and comes back; its tip is over the middle.
    path = spline([(-0.005, 0.0765, 0.002), (-0.0058, 0.0865, 0.003), (0.001, 0.0975, 0.005), (0.0088, 0.1065, 0.0035), (0.0082, 0.1170, 0.0), (0.0020, 0.1245, -0.0005), (0.0, 0.1300, 0.0)], 22)
    thick = np.full(22, 0.00175)
    thick[0], thick[-2], thick[-1] = 0.0023, 0.0016, 0.0002
    m.tube(path, thick, 7, FUSE)

    # The tape climbs around the right side; its last piece has come loose.
    long_, wide, slope = 0.0426, 0.0136, math.radians(17)
    front = []
    for t in (0.0, 0.5, 1.0):
        row = []
        for s in np.linspace(0, 1, 12):
            along = s * long_
            a = 0.86 + along * math.cos(slope) / R - (t - 0.5) * wide * math.sin(slope) / R
            y = 0.012 + along * math.sin(slope) + (t - 0.5) * wide * math.cos(slope)
            lift = 0.00035 + 0.0048 * max(0.0, (s - 0.72) / 0.28) ** 2 * (0.45 + 0.55 * t)
            row.append(on_tube(a, y, lift))
        front.append(row)
    m.grid(front, TAPE)
    m.grid([r[::-1] for r in np.asarray(front)[:, -4:]], BACK)
    return m


def star(cx, cy, points, outer, inner, turn=0.0):
    return [(cx + math.sin(turn + k * math.pi / points) * (outer if k % 2 == 0 else inner), cy - math.cos(turn + k * math.pi / points) * (outer if k % 2 == 0 else inner)) for k in range(points * 2)]


def side(rng):
    s = Sheet(SIDE[2], SIDE[3], 13.6, RED, 0.46)
    x, y, w, h = s.x, s.y, s.w, s.h
    s.shade(0.90 + 0.2 * clouds(h, w, 160, rng))
    s.z += (clouds(h, w, 14, rng) - 0.5) * 0.05 + (noise(h, w, 2.4, rng) - 0.5) * 0.02
    # The paper is wound in a spiral: one seam climbs around the tube.
    turn = (y * 1.0 + x * h / w * 1.0) % h
    for at in (h * 0.36,):
        d = turn - at
        s.z += np.where((d > 0) & (d < 200), 0.09 * (1 - d / 200), 0)
        s.shade(1 - 0.45 * np.exp(-(d / 3.0) ** 2) - 0.12 * np.exp(-np.clip(d + 8, 0, None) / 18) * (d > -8))
        s.ink(np.exp(-((d - 5) / 2.2) ** 2) * (noise(h, w, 9, rng) > 0.5), seen(222, 130, 110))

    # Black bands with yellow lines at both ends.
    for top, bottom in ((0, 92), (h - 92, h)):
        s.ink((y >= top) & (y < bottom), INK, 0.42)
    for line in (100, h - 108):
        s.ink(s.warp(((y >= line) & (y < line + 12)).astype(float), 1.2, rng), YELLOW, 0.4)

    # ---- the label at the front ----
    cx, cy = 1024, 556
    left, right, up, down = cx - 318, cx + 318, 142, h - 142
    paper = s.warp(s.draw(lambda d: d.rounded_rectangle((left, up, right, down), 20, fill=255)), 3.2, rng, 5)
    halo = gaussian_filter(paper, 9)
    s.shade(1 - 0.35 * np.clip(halo - paper, 0, 1))
    s.ink(paper, CREAM, 0.26, dz=0.12)
    frame = s.draw(lambda d: (d.rounded_rectangle((left + 16, up + 16, right - 16, down - 16), 12, outline=255, width=9)))
    s.ink(s.warp(frame, 1.2, rng), INK)
    burst = s.draw(lambda d: d.polygon(star(cx, 420, 22, 296, 218), fill=255))
    edge = s.draw(lambda d: d.polygon(star(cx, 420, 22, 312, 231), fill=255)) * paper
    inside = s.draw(lambda d: d.rectangle((left + 25, up + 25, right - 25, down - 25), fill=255))
    s.ink(s.warp(edge * inside, 1.2, rng), INK)
    s.ink(s.warp(burst * inside, 1.2, rng), RED * 1.08)
    s.ink(s.warp(s.draw(lambda d: d.polygon(star(cx, 420, 22, 236, 172, 0.07), fill=255)) * inside, 1.2, rng), YELLOW)
    s.ink(s.warp(s.write('M-320', 'impact.ttf', 212, (cx + 9, 433), squeeze=1.0), 1.1, rng), INK)
    s.ink(s.warp(s.write('M-320', 'impact.ttf', 212, (cx, 423)), 1.1, rng), CREAM)
    s.ink(s.warp(s.write('M-320', 'impact.ttf', 212, (cx, 423)) - s.write('M-320', 'impact.ttf', 212, (cx + 5, 429)), 1.1, rng) * 0.9, RED)
    strip = s.draw(lambda d: d.polygon([(left + 25, 628), (right - 25, 604), (right - 25, 706), (left + 25, 730)], fill=255))
    s.ink(s.warp(strip, 1.2, rng), INK)
    s.ink(s.warp(s.write('MUCH TOO LOUD', 'ariblk.ttf', 58, (cx, 667), angle=2.2, squeeze=0.98), 1.0, rng), YELLOW)
    s.ink(s.warp(s.write('LIGHT FUSE. RUN.', 'LiberationSansNarrow-Bold.ttf', 66, (cx, 790)), 1.0, rng), INK)
    s.ink(s.warp(s.write('KEEP RUNNING.', 'LiberationSansNarrow-Bold.ttf', 66, (cx, 860)), 1.0, rng), RED)
    s.ink(s.warp(s.write('1 PIECE. ONE IS PLENTY.', 'LiberationSansNarrow-Bold.ttf', 36, (cx, 916)), 0.8, rng), INK)

    # ---- the warning at the back; the seam of the sheet is there, so everything is drawn twice ----
    def behind(make):
        return np.maximum(make(0), make(w))
    box = behind(lambda o: s.draw(lambda d: d.rectangle((o - 300, 190, o + 300, 640), fill=255)))
    s.ink(s.warp(box, 2.0, rng), YELLOW * 0.96, 0.36)
    s.ink(s.warp(behind(lambda o: s.draw(lambda d: d.rectangle((o - 286, 204, o + 286, 626), outline=255, width=8))), 1.0, rng), INK)
    s.ink(s.warp(behind(lambda o: s.write('DO NOT FLUSH', 'impact.ttf', 88, (o, 268))), 1.0, rng), INK)

    def bowl(d, o):
        d.rounded_rectangle((o - 92, 352, o - 40, 470), 8, fill=255)                        # tank
        d.rounded_rectangle((o - 100, 340, o - 32, 356), 6, fill=255)                       # its lid
        d.rounded_rectangle((o - 44, 432, o + 92, 454), 10, fill=255)                       # seat
        d.pieslice((o - 60, 378, o + 88, 544), 0, 180, fill=255)
        d.polygon([(o - 34, 500), (o + 34, 500), (o + 48, 566), (o - 48, 566)], fill=255)   # foot
        d.rounded_rectangle((o + 6, 360, o + 38, 412), 4, fill=255)                         # what falls in
        d.line([(o + 22, 360), (o + 32, 340), (o + 24, 326)], fill=255, width=6)
    s.ink(s.warp(behind(lambda o: s.draw(lambda d: bowl(d, o))), 0.8, rng), INK)
    s.ink(s.warp(behind(lambda o: s.draw(lambda d: (d.ellipse((o - 142, 316, o + 142, 600), outline=255, width=24), d.line((o - 92, 366, o + 92, 550), fill=255, width=22)))), 0.8, rng), RED)
    for i, text in enumerate(('NOT A TOY. NOT A CANDLE.', 'NOT A GOOD IDEA.', 'DO NOT HOLD IN HAND,', 'POCKET OR MOUTH.')):
        s.ink(s.warp(behind(lambda o: s.write(text, 'LiberationSansNarrow-Bold.ttf', 56, (o, 704 + i * 62))), 0.9, rng), CREAM)

    # ---- use: scuffs, creases, rubbed edges, soot ----
    rub = clouds(h, w, 26, rng)
    ends = np.minimum(y, h - 1 - y)
    bare = step(0.52, 0.60, rub + 0.34 * np.exp(-ends / 13.0) - 0.04)
    s.ink(bare * step(70, 20, ends), KRAFT * (0.85 + 0.3 * noise(h, w, 3, rng))[..., None], 0.12, dz=-0.08)
    s.ink((step(0.46, 0.52, rub + 0.34 * np.exp(-ends / 13.0) - 0.04) - bare).clip(0) * step(80, 30, ends), seen(214, 150, 126), 0.2)
    scratch = np.zeros((h, w))
    for _ in range(46):
        x0, y0, a, n = rng.uniform(0, w), rng.uniform(90, h - 90), rng.uniform(-0.7, 0.7) + rng.choice([0, 1.57]), rng.uniform(20, 170)
        scratch = np.maximum(scratch, s.draw(lambda d: d.line((x0, y0, x0 + math.cos(a) * n, y0 + math.sin(a) * n), fill=int(rng.uniform(70, 230)), width=int(rng.integers(1, 4)))))
    scratch = s.warp(scratch, 2, rng, 8) * step(0.35, 0.6, noise(h, w, 8, rng))
    s.ink(scratch * 0.75, seen(226, 176, 150), 0.18, dz=-0.05)
    # Creases of the dent at the right.
    for a0, y0, turn_, n in ((1.75, 0.0655, 0.25, 250), (1.68, 0.0545, -0.15, 210), (-1.5, 0.017, 0.1, 190)):
        px, py = (a0 / (2 * math.pi) + 0.5) * w, (1 - y0 / H) * h
        along = (x - px) * math.cos(turn_) + (y - py) * math.sin(turn_)
        off = -(x - px) * math.sin(turn_) + (y - py) * math.cos(turn_) + 9 * np.sin(along / 38)
        fold = np.exp(-(off / 2.6) ** 2) * np.exp(-(along / n * 2) ** 4)
        s.ink(fold * 0.8 * step(0.3, 0.6, noise(h, w, 6, rng)), seen(232, 176, 150), 0.15)
        s.z -= 0.16 * np.exp(-(off / 7) ** 2) * np.exp(-(along / n * 2) ** 4)
    grime = clouds(h, w, 70, rng)
    s.shade(1 - 0.18 * step(0.55, 0.8, grime) * (0.4 + 0.6 * noise(h, w, 5.0, rng)))
    s.shade(1 - 0.34 * np.exp(-(h - y) / 60) - 0.12 * np.exp(-y / 40))
    s.s -= 0.16 * step(0.45, 0.7, clouds(h, w, 40, rng))
    return s


def rim(rng):
    """The cut cardboard: layers of brown paper, the outermost red."""
    s = Sheet(RIM[2], RIM[3], 13.6, KRAFT, 0.1)
    layers = 0.5 + 0.5 * np.sin((s.y + (noise(s.h, s.w, 18, rng) - 0.5) * 22 + s.x * 14 / s.w) / 14 * 2 * math.pi)
    s.shade(0.62 + 0.42 * layers * (0.7 + 0.5 * noise(s.h, s.w, 1.5, rng)))
    s.z += layers * 0.10 + noise(s.h, s.w, 1.6, rng) * 0.08
    outer = step(86, 98, s.y + (noise(s.h, s.w, 7, rng) - 0.5) * 46)
    s.ink(outer, INK * 1.6, 0.3)
    s.shade(1 - 0.45 * step(30, 0, s.y))
    return s


def plug(rng, top):
    """Pressed clay with cracks; at the top a ring of wax around the fuse and some powder."""
    s = Sheet(640, 640, 16.0, seen(196, 182, 158) if top else seen(150, 116, 80), 0.08)
    s.shade(0.78 + 0.34 * clouds(640, 640, 40, rng))
    s.z += clouds(640, 640, 16, rng) * 0.45 + noise(640, 640, 1.5, rng) * 0.10
    cells = np.minimum.reduce([np.abs(noise(640, 640, 34, rng) - 0.5) for _ in range(2)])
    crack = np.exp(-(cells / 0.006) ** 2) * step(0.45, 0.6, noise(640, 640, 50, rng))
    s.ink(crack * 0.75, seen(64, 48, 40), dz=-0.3)
    r = np.hypot(s.x - 320, s.y - 320)
    s.shade(1 - 0.55 * step(250, 318, r))
    if top:
        fx, fy = 320 + 0.005 / INNER * 314 * -1, 320 + 0.002 / INNER * 314
        q = np.hypot(s.x - fx, s.y - fy) + (noise(640, 640, 14, rng) - 0.5) * 60
        s.ink(step(150, 40, q) * 0.72 * noise(640, 640, 3, rng) * 1.6, seen(40, 34, 32))
        s.ink(step(82, 74, q), seen(44, 92, 40), 0.55, dz=0.5)
    else:
        s.ink(s.warp(s.write('THIS SIDE DOWN', 'cour.ttf', 60, (320, 300), squeeze=0.95), 1.5, rng), INK * 1.8)
        s.ink(s.warp(s.write('(MOSTLY)', 'cour.ttf', 54, (320, 366)), 1.5, rng), INK * 1.8)
    return s


def tape(rng):
    s = Sheet(TAPE[2], TAPE[3], 11.0, seen(236, 232, 220), 0.52)
    for y0, y1 in ((0, 18), (132, 150)):
        s.ink((s.y >= y0) & (s.y < y1), seen(186, 30, 28))
    s.ink(s.warp(s.write('EVIDENCE', 'impact.ttf', 92, (235, 75)), 1.0, rng), seen(186, 30, 28))
    s.shade(0.86 + 0.2 * clouds(s.h, s.w, 30, rng))
    s.z += (clouds(s.h, s.w, 20, rng, (1, 0.4)) - 0.5) * 0.35
    s.ink(step(0.55, 0.68, clouds(s.h, s.w, 14, rng)) * 0.5, seen(140, 118, 92))
    s.shade(1 - 0.35 * np.exp(-np.minimum(s.x, s.w - s.x) / 9))
    return s


def fuse(rng):
    """Green waxed cord with a thread wound around it; it leaves the wax and ends in black powder."""
    s = Sheet(FUSE[2], FUSE[3], 11.0, seen(40, 112, 44), 0.42)
    twist = 0.5 + 0.5 * np.sin((s.x / 13.0 + s.y / 100.0 * 1.0) * 2 * math.pi)
    cross = 0.5 + 0.5 * np.sin((s.x / 26.0 - s.y / 100.0) * 2 * math.pi)
    s.shade(0.55 + 0.55 * twist)
    s.ink(step(0.86, 0.98, cross) * 0.8, seen(206, 214, 170))
    s.z += twist * 0.22 + step(0.8, 1, cross) * 0.12
    s.shade(0.8 + 0.35 * clouds(s.h, s.w, 16, rng))
    s.ink(step(654, 690, s.x + (noise(s.h, s.w, 6, rng) - 0.5) * 60), seen(26, 22, 22), 0.1)
    s.ink(step(700, 722, s.x), seen(150, 130, 100), 0.05)
    return s


def plain(rect, colour, rng, smooth=0.1):
    s = Sheet(rect[2], rect[3], 11.0, colour, smooth)
    s.shade(0.8 + 0.35 * clouds(s.h, s.w, 18, rng))
    s.z += noise(s.h, s.w, 2, rng) * 0.12
    return s


if __name__ == '__main__':
    rng = np.random.default_rng(320)
    a = Atlas()
    a.put(side(rng), SIDE, wrap=True)
    a.put(rim(rng), RIM, wrap=True)
    a.put(plug(rng, True), TOP)
    a.put(plug(rng, False), BOTTOM)
    a.put(tape(rng), TAPE)
    a.put(fuse(rng), FUSE)
    wall = plain(WALL, KRAFT * 0.6, rng)
    wall.shade(1 - 0.5 * wall.y / wall.h)
    a.put(wall, WALL)
    a.put(plain(BACK, seen(214, 196, 150), rng, 0.35), BACK)
    save(sys.argv[1], 'm320', build(), a, fuse=(0, 0.13, 0), muzzle=(0, 0.06, 0))
