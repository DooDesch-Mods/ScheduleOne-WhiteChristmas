"""The Hallowed Orb: a papier-mache ball under gold foil, with a printed ribbon, glued-on glass stones, a cross and a tag.
usage: python orb.py <out folder>"""
import math
import sys

import numpy as np
from scipy.ndimage import gaussian_filter

from craft import Atlas, Mesh, Sheet, clouds, noise, outline, save, seen, spline, step
from m320 import star

R, MID, BELT, NECK, FOOT = 0.058, 0.064, 0.0085, 0.0175, 0.026
UPPER, LOWER, BELT_A, BELT_B = (0, 0, 2048, 520), (0, 520, 2048, 520), (0, 1040, 2048, 200), (0, 1240, 2048, 200)
CROSS, TAG, SEAL, GEM, UNDER = (0, 1440, 440, 600), (440, 1440, 500, 300), (940, 1440, 300, 300), (1240, 1440, 160, 160), (1400, 1440, 300, 300)
STRAP, STAND, CORD, COLLAR, EDGE, STRING = (1704, 1440, 160, 300), (440, 1900, 900, 70), (440, 1970, 900, 70), (1340, 1740, 708, 200), (1340, 1940, 708, 60), (1340, 2000, 708, 40)
GOLD, PALE, OLD, RED, KRAFT, INK, PAPER = seen(226, 164, 58), seen(250, 208, 112), seen(116, 72, 26), seen(150, 14, 24), seen(150, 108, 70), seen(38, 24, 20), seen(226, 204, 156)
CHECKED, BRAND = (440, 1740, 266, 160), (720, 1740, 160, 160)
METAL, SHINE = 0.72, 0.66


def ball(a, y, off=0.0):
    """A point on the ball at an angle and at a height above its middle."""
    r = R + off
    f = math.sqrt(max(0.0, 1 - (y / R) ** 2))
    return np.array([r * f * math.sin(a), MID + r * y / R, r * f * math.cos(a)])


def lifted(a, lat, off=0.0):
    r = R + off
    return np.array([r * math.cos(lat) * math.sin(a), MID + r * math.sin(lat), r * math.cos(lat) * math.cos(a)])


def turned(m, profile, around, rect, at=(0, 0), vs=None):
    a = np.linspace(-math.pi, math.pi, around + 1)
    m.grid([[(at[0] + r * math.sin(q), y, at[1] + r * math.cos(q)) for q in a] for r, y in profile], rect, wrap=True, vs=vs)


def cross_outline():
    """One arm flares towards its end; the ends are cut in a shallow curve."""
    def arm(length, narrow, wide):
        side = [(narrow + (wide - narrow) * t ** 2.2, narrow + (length - narrow) * t) for t in (0.0, 0.35, 0.65, 0.88, 1.0)]
        return side + [(wide * 0.5, length + 0.0014), (0.0, length + 0.0020)]
    out = []
    for k, (length, narrow, wide) in enumerate(((0.0230, 0.0036, 0.0088), (0.0205, 0.0036, 0.0088), (0.0300, 0.0036, 0.0076), (0.0205, 0.0036, 0.0088))):
        half = arm(length, narrow, wide)
        whole = [(-x, y) for x, y in half[:-1]] + [half[-1]] + [(x, y) for x, y in half[:-1]][::-1]
        q = -k * math.pi / 2
        points = [(x * math.cos(q) - y * math.sin(q), x * math.sin(q) + y * math.cos(q)) for x, y in whole]
        out += points[1:]          # the inner corner belongs to the arm before
    return np.array(out)           # clockwise from the top


def cross(m, at, lean):
    line = cross_outline()[::-1]   # counter-clockwise, seen from the front
    k = len(line)
    size = np.linalg.norm(line, axis=1, keepdims=True)
    inner = line * (1 - 0.0013 / size)
    c, s = math.cos(lean), math.sin(lean)

    def place(q, z):
        return np.array([at[0] + q[0] * c - q[1] * s, at[1] + q[0] * s + q[1] * c, z])

    def flat(q):
        x, y, w, h = CROSS
        return ((x + w * (0.5 + q[0] / 0.0480)) / 2048, 1 - (y + h * (0.46 - q[1] / 0.0655)) / 2048)
    for face in (1, -1):
        pts = [place(q, face * 0.0030) for q in inner] + [place((0, 0), face * 0.0042)]
        nor = [np.array([0, 0, face])] * k + [np.array([0, 0, face])]
        uv = [flat((q[0] * face, q[1])) for q in inner] + [flat((0, 0))]
        t = [(i, (i + 1) % k, k) for i in range(k)]
        m.add(pts, nor, uv, t if face > 0 else [q[::-1] for q in t])
    # Bevel, edge, bevel: every piece flat, so the edges stay crisp.
    levels = [(inner, 0.0030), (line, 0.0018), (line, -0.0018), (inner, -0.0030)]
    x, y, w, h = EDGE
    for (q0, z0), (q1, z1) in zip(levels, levels[1:]):
        for i in range(k):
            j = (i + 1) % k
            p = [place(q0[i], z0), place(q1[i], z1), place(q1[j], z1), place(q0[j], z0)]
            n = np.cross(p[1] - p[0], p[3] - p[0])
            n /= np.linalg.norm(n)
            u0, u1 = (x + 2 + (w - 4) * i / k) / 2048, (x + 2 + (w - 4) * (i + 1) / k) / 2048
            v = [1 - (y + 2 + (h - 4) * f) / 2048 for f in ((0.0, 1.0) if z0 * z1 > 0 else (0.2, 0.8))]
            m.add(p, [n] * 4, [(u0, v[0]), (u0, v[1]), (u1, v[1]), (u1, v[0])], [(0, 1, 2), (0, 2, 3)])


def build():
    m = Mesh()
    m.look = 'metal'
    around = np.linspace(-math.pi, math.pi, 41)
    low, high = math.asin(BELT / R), math.acos(NECK / R)
    down = -math.acos(FOOT / R)
    lat = np.linspace(low, high, 9)
    m.grid([[lifted(a, q) for a in around] for q in lat], UPPER, wrap=True, tile=2)
    lat = np.linspace(down, -low, 8)
    m.grid([[lifted(a, q) for a in around] for q in lat], LOWER, wrap=True, tile=2)

    m.look = 'paper'
    # The ribbon stands out a little; the front and the back have a print of their own.
    rows = [(-BELT - 0.0006, 0.0), (-BELT, 0.0011), (-BELT * 0.5, 0.0015), (BELT * 0.5, 0.0015), (BELT, 0.0011), (BELT + 0.0006, 0.0)]
    for rect, turn in ((BELT_A, 0.0), (BELT_B, math.pi)):
        a = np.linspace(-math.pi / 2, math.pi / 2, 21) + turn
        m.grid([[ball(q, y, off) for q in a] for y, off in rows], rect, vs=[0, 0.05, 0.27, 0.73, 0.95, 1])

    # Four straps of pressed gold paper from the ribbon to the neck, each with a glass stone.
    for k in range(4):
        a0 = math.radians(45 + k * 90)
        m.look = 'metal'
        lat = np.linspace(math.asin((BELT + 0.0004) / R), high + 0.03, 9)
        half = 0.0062
        cols = [(-1.0, 0.0), (-0.86, 0.0010), (0.86, 0.0010), (1.0, 0.0)]
        m.grid([[lifted(a0 + c * half * (1 - 0.25 * i / 8) / (R * math.cos(q)), q, off) for c, off in cols] for i, q in enumerate(lat)], STRAP, us=[0, 0.07, 0.93, 1])
        m.look = 'gloss'
        gem(m, a0, math.radians(30), 0.0050, 0.0010)

    m.look = 'metal'
    # Neck, a bead around it, and the cross.
    y0 = MID + R * math.sin(high)
    turned(m, [(NECK + 0.0022, y0 - 0.0022), (NECK + 0.0026, y0 + 0.0008), (NECK + 0.0008, y0 + 0.0028), (NECK - 0.0035, y0 + 0.0040), (0.0098, y0 + 0.0060), (0.0082, y0 + 0.0092), (0.0100, y0 + 0.0112), (0.0100, y0 + 0.0132), (0.0074, y0 + 0.0150), (0.0004, y0 + 0.0156)], 24, COLLAR)
    cross(m, (0.0, y0 + 0.0156 + 0.0290), math.radians(-3.5))

    m.look = 'paper'
    turned(m, [(FOOT + 0.0035, 0.0), (FOOT + 0.0045, 0.0012), (FOOT + 0.0040, 0.0060), (FOOT + 0.0012, 0.0128)], 28, STAND)
    ring = [((FOOT + 0.0035) * math.sin(a), 0.0, (FOOT + 0.0035) * math.cos(a)) for a in np.linspace(-math.pi, math.pi, 29)]
    m.disc(ring, np.zeros(3), UNDER, up=False)

    m.look = 'matte'
    # The cord comes out of the neck at the right, falls over the shoulder and curls up again.
    path = spline([(0.0085, y0 + 0.007, 0.004), (0.0170, y0 + 0.0090, 0.0085), (0.0265, y0 + 0.0035, 0.0125), (0.0360, y0 - 0.0035, 0.0150), (0.0440, y0 - 0.0040, 0.0170), (0.0490, y0 + 0.0030, 0.0165), (0.0485, y0 + 0.0110, 0.0140)], 18)
    thick = np.full(18, 0.0017)
    thick[-1] = 0.0011
    m.tube(path, thick, 6, CORD)

    # The tag hangs from the neck by a string and lies on the ball at the front left.
    a0, tilt = math.radians(-24), math.radians(-13)
    rows = []
    for v in np.linspace(0, 1, 6):
        row = []
        for u in np.linspace(-1, 1, 6):
            x, y = u * 0.0150, (v - 0.5) * 0.0180
            x, y = x * math.cos(tilt) - y * math.sin(tilt), x * math.sin(tilt) + y * math.cos(tilt)
            q = math.radians(33) + y / R
            curl = 0.0013 + 0.0030 * max(0.0, 0.5 - v) * 2 * max(0.0, u + 0.4)
            row.append(lifted(a0 + x / (R * math.cos(q)), q, curl))
        rows.append(row)
    m.grid(rows, TAG)
    hole = np.asarray(rows[4][0]) * 0.75 + np.asarray(rows[4][1]) * 0.25
    out = (hole - (0, MID, 0)) / np.linalg.norm(hole - (0, MID, 0))
    neck = np.array([-0.0085, y0 + 0.0085, 0.0045])
    m.tube(spline([hole - out * 0.0005, hole + out * 0.0016, lifted(math.radians(-40), math.radians(56), 0.0016), (-0.0165, y0 + 0.0045, 0.0085), neck], 11), 0.00065, 4, STRING)
    turned(m, [(0.0082, y0 + 0.0084), (0.0094, y0 + 0.0092), (0.0082, y0 + 0.0100)], 12, STRING)

    m.look = 'paper'
    stickers(m)

    m.look = 'gloss'
    # A wax seal holds the ribbon together.
    seal(m, math.radians(90), 0.0125)
    return m


def stickers(m):
    """Two stickers of the house brand: the round one at the front, the quality check at the back."""
    a0, lat0, r, tilt = math.radians(14), math.radians(30), 0.0105, math.radians(12)
    turn, reach = outline('seal')
    k = len(turn)
    x, y, w, h = BRAND
    pts, nor, uv = [], [], []
    for f, off in ((1.0, 0.0004), (0.62, 0.0007), (0.3, 0.0007)):
        for a, q in zip(turn, reach):
            u, v = math.cos(a) * q * f, math.sin(a) * q * f
            q = lat0 + (u * math.sin(tilt) + v * math.cos(tilt)) * r / R
            p = lifted(a0 + (u * math.cos(tilt) - v * math.sin(tilt)) * r / (R * math.cos(q)), q, off)
            pts.append(p), nor.append(p - (0, MID, 0)), uv.append(((x + w * (0.5 + u * 0.49)) / 2048, 1 - (y + h * (0.5 - v * 0.49)) / 2048))
    p = lifted(a0, lat0, 0.0007)
    pts.append(p), nor.append(p - (0, MID, 0)), uv.append(((x + w / 2) / 2048, 1 - (y + h / 2) / 2048))
    t = []
    for i in range(k):
        j = (i + 1) % k
        for ring in (0, k):
            t += [(ring + i, ring + j, ring + k + j), (ring + i, ring + k + j, ring + k + i)]
        t.append((2 * k + i, 2 * k + j, 3 * k))
    m.add(pts, np.array(nor) / R, uv, t)

    a0, lat0, tilt = math.radians(183), math.radians(29), math.radians(7)
    rows = []
    for v in np.linspace(-0.5, 0.5, 5):
        row = []
        for u in np.linspace(-0.5, 0.5, 8):
            x, y = u * 0.0290 * math.cos(tilt) - v * 0.0174 * math.sin(tilt), u * 0.0290 * math.sin(tilt) + v * 0.0174 * math.cos(tilt)
            q = lat0 + y / R
            loose = 0.0005 + 0.0026 * max(0.0, u + v - 0.55) / 0.45
            row.append(lifted(a0 + x / (R * math.cos(q)), q, loose))
        rows.append(row)
    m.grid(rows, CHECKED)


def onto(a, lat):
    """Right, up and out on the ball."""
    out = np.array([math.cos(lat) * math.sin(a), math.sin(lat), math.cos(lat) * math.cos(a)])
    right = np.array([math.cos(a), 0, -math.sin(a)])
    return right, np.cross(out, right), out


def dome(m, middle, axes, rect, rings, around, wobble=None):
    """A round piece drawn flat into its rectangle: rings of (radius, height), from the rim to the middle."""
    right, up, out = axes
    x, y, w, h = rect
    big = rings[0][0]
    pts, uv = [], []
    for r, z in rings:
        for i in range(around):
            a = i * 2 * math.pi / around
            f = 1 + (wobble(a) * (r / big) ** 2 if wobble else 0)
            q = (math.cos(a) * r * f, math.sin(a) * r * f)
            pts.append(middle + right * q[0] + up * q[1] + out * z)
            uv.append(((x + w * (0.5 + math.cos(a) * r / big * 0.485)) / 2048, 1 - (y + h * (0.5 - math.sin(a) * r / big * 0.485)) / 2048))
    t = []
    for k in range(len(rings) - 1):
        for i in range(around):
            j = (i + 1) % around
            a, b, c, d = k * around + i, k * around + j, (k + 1) * around + i, (k + 1) * around + j
            t += [(a, b, d), (a, d, c)] if rings[k + 1][0] > 1e-6 else [(a, b, d)]
    pts = np.array(pts)
    n = np.zeros_like(pts)
    for q in t:
        f = np.cross(pts[q[1]] - pts[q[0]], pts[q[2]] - pts[q[0]])
        for i in q:
            n[i] += f
    top = slice((len(rings) - 1) * around, None)
    if rings[-1][0] <= 1e-6:
        n[top] = out
    m.add(pts, n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12), uv, t)


def gem(m, a, lat, r, base):
    axes = onto(a, lat)
    middle = lifted(a, lat, base - 0.0003)
    dome(m, middle, axes, GEM, [(r * 1.28, 0.0), (r * 1.18, 0.0010), (r, 0.0011), (r * 0.72, 0.0030), (0.0, 0.0040)], 10)


def seal(m, a, r):
    def wobble(q):
        return 0.09 * math.sin(3 * q + 0.7) + 0.06 * math.sin(5 * q + 2.0)
    dome(m, lifted(a, 0.0, 0.0012), onto(a, 0.0), SEAL, [(r, -0.0012), (r * 0.96, 0.0012), (r * 0.80, 0.0019), (r * 0.72, 0.0012), (0.0, 0.0010)], 18, wobble)


# ---- texture ----

def foil(rect, px, rng, wrinkle=1.0):
    """Gold foil pressed onto rough paper."""
    s = Sheet(rect[2], rect[3], px, GOLD, SHINE, METAL)
    h, w = s.h, s.w
    big = clouds(h, w, 90, rng)
    s.c = s.c * (0.84 + 0.3 * big)[..., None]
    ridges = sum((1 - np.abs(noise(h, w, size, rng) * 2 - 1)) ** 6 * f for size, f in ((34, 0.10), (17, 0.07), (8, 0.035)))
    s.z += ridges * wrinkle + (noise(h, w, 3.0, rng) - 0.5) * 0.02
    s.ink(step(0.10, 0.20, ridges) * 0.25, PALE)
    s.s -= 0.16 * step(0.4, 0.7, clouds(h, w, 40, rng))
    return s


def wear(s, rng, where, amount=1.0):
    """Where hands and boxes rubbed, the foil is gone: first dull, then brown paper."""
    rub = clouds(s.h, s.w, 22, rng) + where
    s.ink(step(0.62, 0.70, rub) * 0.65 * amount, OLD * 1.5, 0.35)
    s.ink(step(0.70, 0.74, rub) * amount, seen(122, 80, 42) * (0.8 + 0.4 * noise(s.h, s.w, 2.5, rng))[..., None], 0.08, 0.0, dz=-0.10)


def tarnish(s, rng, size=60, strength=0.45):
    s.ink(step(0.52, 0.80, clouds(s.h, s.w, size, rng)) * strength, OLD, s.s.mean() * 0.7)


def half(rng, upper):
    """Half a turn of the ball: four gores of foil, a sun of rays at the pole and small stars pressed into it."""
    rect = UPPER if upper else LOWER
    s = foil(rect, 9.0, rng)
    x, y, w, h = s.x, s.y, s.w, s.h
    gore = w / 4
    d = np.abs((x + gore / 2) % gore - gore / 2) + (noise(h, w, 10, rng) - 0.5) * 5
    s.z += 0.12 * step(9, 5, d)
    s.shade(1 - 0.38 * np.exp(-((d - 8) / 2.5) ** 2))
    pole = y if upper else h - 1 - y      # distance from the neck or the foot
    # Rays pressed into the foil, long and short in turn.
    ray = gore / 4
    q = np.abs((x + ray / 2) % ray - ray / 2) / ray * 2
    index = np.floor((x + ray / 2) / ray) % 2
    reach = np.where(index == 0, 250, 170) if upper else np.where(index == 0, 190, 130)
    inside = step(0.0, 0.10, (1 - pole / reach) * 0.62 - q)
    s.z += 0.42 * gaussian_filter(inside, 3)
    s.ink(gaussian_filter(inside, 1.5) * 0.35, PALE)
    s.shade(1 - 0.40 * np.clip(gaussian_filter(inside, 6) - inside, 0, 1))
    # A row of stars above the ribbon and dots between them.
    far = h - 74 if upper else 74
    stars = np.maximum.reduce([s.draw(lambda p: p.polygon(star((k + 0.5) * gore / 2, far, 6, 40, 15), fill=255)) for k in range(8)])
    dots = np.maximum.reduce([s.draw(lambda p: p.ellipse(((k * gore / 2) - 10, far - 10, (k * gore / 2) + 10, far + 10), fill=255)) for k in range(9)])
    for mask in (stars, dots):
        s.z += 0.45 * gaussian_filter(mask, 3)
        s.ink(gaussian_filter(mask, 1.5) * 0.4, PALE)
        s.shade(1 - 0.45 * np.clip(gaussian_filter(mask, 7) - mask, 0, 1))
    line = np.exp(-((y - (h - 132 if upper else 132)) / 4) ** 2)
    s.z += 0.25 * line
    tarnish(s, rng, 80, 0.55)
    wear(s, rng, 0.13 * np.exp(-(d / 14) ** 2) - 0.03)
    # Shade where the ribbon, the neck and the stand touch.
    edge = h - 1 - y if upper else y
    s.shade(1 - 0.55 * np.exp(-edge / 16) - 0.45 * np.exp(-pole / 22))
    if not upper:
        s.shade(0.80 + 0.2 * step(420, 60, y))
    return s


def ribbon(rng, front):
    s = Sheet(2048, 200, 11.0, RED, 0.34)
    x, y = s.x, s.y
    s.shade(0.84 + 0.28 * clouds(200, 2048, 60, rng))
    weave = 0.5 + 0.25 * np.sin(y * 1.6) + 0.25 * np.sin(x * 1.6)
    s.z += weave * 0.03
    s.shade(0.93 + 0.1 * weave)
    # A gold cord along both edges.
    for at in (17, 183):
        off = np.abs(y - at)
        cord = step(15, 12, off)
        twist = 0.5 + 0.5 * np.sin((x + (y - at) * 1.2) / 16 * 2 * math.pi)
        s.ink(cord, GOLD, 0.6, METAL)
        s.shade(1 - cord * 0.5 * (1 - twist))
        s.z += cord * (0.35 * np.sqrt(np.clip(1 - (off / 15) ** 2, 0, 1)) + 0.22 * twist)
    print_ = lambda mask: s.ink(s.warp(mask, 1.0, rng), PALE * 0.98, 0.6, 0.55, dz=0.05)
    text = 'COUNT TO THREE' if front else 'NOT TO FIVE'
    print_(s.write(text, 'LinLibertine_RB_G.ttf', 122, (1024, 101), spread=5))
    wide = 640 if front else 500
    for side in (-1, 1):
        cx = 1024 + side * wide
        print_(s.draw(lambda d: d.polygon(star(cx, 100, 4, 44, 13), fill=255)))
        for k in (1, 2, 3):
            print_(s.draw(lambda d: d.ellipse((cx + side * (40 + k * 34) - 8, 92, cx + side * (40 + k * 34) + 8, 108), fill=255)))
        if not front:
            print_(s.draw(lambda d: d.polygon(star(cx + side * 200, 100, 4, 44, 13), fill=255)))
    s.ink(step(0.60, 0.72, clouds(200, 2048, 18, rng)) * 0.55, seen(206, 118, 96), 0.15)
    s.shade(1 - 0.3 * step(0.5, 0.75, clouds(200, 2048, 50, rng)))
    return s


def strap(rng):
    """Pressed gold paper with a rope along both edges and a vine of lozenges."""
    s = foil((0, 0, 160, 300), 7.5, rng, 0.4)
    x, y = s.x, s.y
    off = np.abs(x - 79.5)
    rope = step(16, 10, np.abs(off - 62))
    s.z += rope * (0.35 + 0.25 * np.sin((y + np.sign(x - 80) * off) / 13 * 2 * math.pi))
    lozenge = step(0.05, -0.12, off / 40 + np.abs((y + 25) % 50 - 25) / 25 - 0.85)
    s.z += lozenge * 0.5
    s.ink(lozenge * 0.55, PALE)
    s.shade(1 - 0.45 * step(0.6, 0, rope + lozenge) * step(70, 55, off))
    wear(s, rng, 0.10 * step(60, 78, off) - 0.02)
    s.shade(1 - 0.4 * np.exp(-(300 - y) / 14))
    return s


def cross_face(rng):
    s = foil((0, 0, 440, 600), 9.2, rng, 0.25)
    line = cross_outline()
    at = lambda q: (440 * (0.5 + q[0] / 0.0480), 600 * (0.46 - q[1] / 0.0655))
    from scipy.ndimage import distance_transform_edt
    deep = distance_transform_edt(s.draw(lambda d: d.polygon([at(q) for q in line], fill=255)) > 0.5)
    groove = np.exp(-((deep - 23) / 3.2) ** 2)
    s.z -= groove * 0.55
    s.ink(groove * 0.85, OLD * 0.75, 0.3)
    s.ink(step(20, 14, deep) * 0.35, PALE)
    # A stone in the middle, painted glass.
    cx, cy = at((0, 0))
    r = np.hypot(s.x - cx, s.y - cy)
    s.ink(step(39, 36, r), PALE, 0.7, METAL, dz=0.35)
    s.ink(step(29, 26, r), seen(150, 6, 22), 0.95, 0.0)
    s.z += 0.9 * np.sqrt(np.clip(1 - (r / 28) ** 2, 0, 1))
    s.ink(step(14, 4, np.hypot(s.x - cx + 9, s.y - cy + 11)) * 0.7, seen(255, 150, 150))
    tarnish(s, rng, 40, 0.5)
    wear(s, rng, 0.12 * np.exp(-deep / 9) - 0.07)
    return s


def tag(rng):
    s = Sheet(500, 300, 16.0, PAPER, 0.12)
    s.shade(0.78 + 0.34 * clouds(300, 500, 60, rng))
    s.z += clouds(300, 500, 12, rng) * 0.16
    ink = INK * 1.1
    s.ink(s.warp(s.draw(lambda d: d.rectangle((16, 16, 483, 283), outline=255, width=5)), 1.4, rng), seen(142, 24, 24))
    for text, x in (('I', 104), ('II', 184), ('III', 300)):
        s.ink(s.warp(s.write(text, 'LinLibertine_RB_G.ttf', 92, (x, 122)), 1.2, rng), ink)
    s.ink(s.warp(s.write('V', 'LinLibertine_RB_G.ttf', 100, (424, 122)), 1.2, rng), ink * 1.9)
    s.ink(s.warp(s.draw(lambda d: (d.line((372, 66, 478, 182), fill=255, width=14), d.line((474, 60, 380, 186), fill=255, width=14))), 2.2, rng, 6), seen(178, 20, 22))
    s.ink(s.warp(s.write('then throw', 'segoescb.ttf', 62, (270, 228), angle=2), 1.0, rng), ink)
    r = np.hypot(s.x - 50, s.y - 56)
    s.ink(step(27, 24, r), seen(166, 120, 60), 0.5, 0.5, dz=0.3)
    s.ink(step(13, 11, r), INK * 0.5, dz=-0.4)
    edge = np.minimum.reduce([s.x, s.y, 499 - s.x, 299 - s.y])
    s.shade(1 - 0.5 * np.exp(-edge / 9) * (0.4 + noise(300, 500, 8, rng)))
    s.ink(step(0.62, 0.7, clouds(300, 500, 34, rng)) * 0.35, seen(124, 78, 40))
    return s


def wax(rng):
    """Red wax with a pressed rabbit. Beware of it."""
    s = Sheet(300, 300, 14.0, seen(140, 10, 20), 0.72)
    s.shade(0.8 + 0.35 * clouds(300, 300, 40, rng) * 0.8)
    r = np.hypot(s.x - 150, s.y - 150)
    s.shade(1 - 0.4 * np.exp(-((r - 112) / 7) ** 2))

    def rabbit(d):
        d.ellipse((108, 128, 188, 214), fill=255)                    # body
        d.ellipse((154, 96, 206, 144), fill=255)                     # head
        d.polygon([(164, 108), (134, 52), (150, 46), (182, 100)], fill=255)
        d.polygon([(180, 102), (170, 42), (188, 42), (198, 104)], fill=255)
        d.ellipse((92, 176, 122, 206), fill=255)                     # tail
        d.ellipse((108, 188, 172, 222), fill=255)
        d.ellipse((160, 184, 192, 222), fill=255)
    form = s.draw(rabbit)
    s.z += 0.9 * gaussian_filter(form, 5)
    s.ink(gaussian_filter(form, 2) * 0.8, seen(214, 52, 54))
    s.shade(1 - 0.55 * np.clip(gaussian_filter(form, 7) - form, 0, 1) * 1.6)
    eye = s.draw(lambda d: (d.ellipse((184, 110, 194, 120), fill=255), d.polygon([(194, 132), (206, 130), (199, 148)], fill=255)))   # an eye and a tooth
    s.ink(eye, seen(50, 2, 8), dz=-0.5)
    s.z += noise(300, 300, 5, rng) * 0.10
    return s


def glass(rng):
    s = Sheet(160, 160, 12.0, GOLD, 0.6, METAL)
    r, a = np.hypot(s.x - 79.5, s.y - 79.5), np.arctan2(s.y - 79.5, s.x - 79.5)
    beads = 0.5 + 0.5 * np.cos(a * 20)
    s.shade(0.55 + 0.5 * beads)
    s.z += beads * 0.4 * step(60, 64, r)
    stone = step(62, 59, r)
    facet = 0.5 + 0.5 * np.cos(a * 8 + 0.4)
    s.ink(stone, seen(168, 4, 26), 0.94, 0.05)
    s.shade(1 - stone * (0.55 - 0.55 * step(5, 58, r) * (0.55 + 0.45 * facet)))
    s.ink(step(26, 4, np.hypot(s.x - 58, s.y - 54)) * 0.7, seen(255, 170, 176))
    s.shade(1 - 0.5 * np.exp(-((r - 61) / 3) ** 2))
    return s


def collar(rng):
    s = foil((0, 0, 708, 200), 9.0, rng, 0.35)
    v = 1 - s.y / 200
    for at in (0.11, 0.33, 0.55, 0.78):
        s.shade(1 - 0.5 * np.exp(-((v - at) / 0.022) ** 2))
    flute = 0.5 + 0.5 * np.cos(s.x / 708 * 2 * math.pi * 30)
    band = step(0.34, 0.38, v) * step(0.54, 0.50, v)
    s.z += flute * band * 0.6
    s.shade(1 - 0.35 * band * (1 - flute))
    tarnish(s, rng, 24, 0.6)
    return s


def stand(rng):
    s = Sheet(900, 70, 5.0, RED * 0.9, 0.35)
    s.shade(0.8 + 0.35 * clouds(70, 900, 26, rng))
    s.ink(step(26, 23, s.y) * step(8, 11, s.y), GOLD, 0.6, METAL)
    edge = np.minimum(s.y, 69 - s.y)
    s.ink(step(0.62, 0.70, clouds(70, 900, 10, rng) + 0.26 * np.exp(-edge / 7)), KRAFT, 0.08)
    s.shade(1 - 0.4 * np.exp(-s.y / 9))
    return s


def cord(rect, rng, first, second, turns, burnt=0.0):
    s = Sheet(rect[2], rect[3], 8.0, first, 0.25)
    q = (s.x / s.w * turns + s.y / s.h) % 1
    s.ink(step(0.46, 0.5, q) * step(1.0, 0.96, q), second)
    bulge = np.abs(np.sin(q * 2 * math.pi))
    s.shade(0.55 + 0.5 * bulge)
    s.z += bulge * 0.35
    s.shade(0.85 + 0.25 * noise(s.h, s.w, 3, rng))
    if burnt:
        s.ink(step(1 - burnt, 1 - burnt * 0.5, s.x / s.w), seen(30, 24, 22), 0.05)
    return s


def under(rng):
    s = Sheet(300, 300, 5.0, KRAFT, 0.08)
    s.shade(0.8 + 0.35 * clouds(300, 300, 30, rng))
    s.z += noise(300, 300, 2, rng) * 0.2
    s.ink(s.warp(s.write('HANDLE WITH', 'cour.ttf', 38, (150, 124)), 1, rng), INK)
    s.ink(s.warp(s.write('REVERENCE', 'cour.ttf', 38, (150, 168)), 1, rng), INK)
    return s


if __name__ == '__main__':
    rng = np.random.default_rng(7)
    a = Atlas()
    a.put(half(rng, True), UPPER, wrap=True)
    a.put(half(rng, False), LOWER, wrap=True)
    a.put(ribbon(rng, True), BELT_A)
    a.put(ribbon(rng, False), BELT_B)
    a.put(strap(rng), STRAP)
    a.put(cross_face(rng), CROSS)
    edge = foil(EDGE, 9.0, rng, 0.3)
    wear(edge, rng, -0.02)
    edge.ink(np.ones((60, 708)) * 0.25, PALE)
    a.put(edge, EDGE)
    a.put(tag(rng), TAG)
    a.put(wax(rng), SEAL)
    a.put(glass(rng), GEM)
    a.put(collar(rng), COLLAR, wrap=True)
    a.put(stand(rng), STAND, wrap=True)
    a.put(cord(CORD, rng, seen(206, 190, 158), RED, 16, 0.16), CORD)
    a.put(cord(STRING, rng, seen(188, 160, 112), seen(150, 120, 76), 22), STRING)
    a.put(under(rng), UNDER)
    for name, rect, back in (('checked', CHECKED, seen(240, 236, 224)), ('seal', BRAND, seen(18, 14, 18))):
        paper = Sheet(rect[2], rect[3], 9.0, back, 0.5)
        paper.stick(name, (rect[2] / 2, rect[3] / 2), rect[2], dz=0.0)
        a.put(paper, rect)
    save(sys.argv[1], 'orb', build(), a, fuse=(0.0485, MID + R * math.sin(math.acos(NECK / R)) + 0.011, 0.014), muzzle=(0, 0.06, 0))
