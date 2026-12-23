"""Desert Rocket: a mail order rocket to ride on, with saddle, handlebar, stirrups and a little sign for the way down.
Built by ../dragon.py.
"""
import math

import kit
import numpy as np
from mathutils import Matrix, Vector

from . import shapes as fw
from .shapes import MIRROR, Paint, around, disc, grid_part, matrix, poly_part, revolve, spline, sweep

R, LOW, HIGH = 0.050, 0.115, 0.415
SEAT = -78  # Degrees from the front towards the player's left, where the saddle sits.

body = Paint("body", image="desert-body.png", wear="#e9d3a4", grain=0.06, blotch=0.07)
card = Paint("card", "#b48a56", wear="#e2c597", grain=0.16, stripes=("#94693b", 90, 0.12, 1))
nose = Paint("nose", "#f2dfae", look="gloss", grain=0.07, blotch=0.08, wear="#fffbe9")
red = Paint("red", "#c01d16", look="gloss", grain=0.07, blotch=0.1, wear="#f0b9a0")
finface = Paint("fin", image="desert-fin.png", grain=0.07, blotch=0.1)
brass = Paint("brass", "#d9a63e", look="metal", wear="#fff0b8", grain=0.1, blotch=0.2)
steel = Paint("steel", "#b9bec4", look="metal", wear="#ffffff", grain=0.08, blotch=0.15)
burnt = Paint("burnt", "#54483f", look="metal", wear="#b08f6d", grain=0.2, blotch=0.35)
dark = Paint("dark", "#15110f", look="matte", grain=0.2)
leather = Paint("leather", attribute=True, look="paper", grain=0.13, blotch=0.16, wear="#c98b52", wear_width=0.002)
strap = Paint("strap", "#5b3217", grain=0.13, blotch=0.12, wear="#b57c48")
blanket = Paint("blanket", attribute=True, look="matte", grain=0.16, grain_scale=260)
rubber = Paint("rubber", "#23201f", look="matte", bump=0.0005, grain=0.1, stripes=("#3b3634", 420, 0.4, 0))
braid = Paint("braid", "#e8dfc6", look="matte", bump=0.0008, stripes=("#b3261d", 170, 0.5, 2), grain=0.1)
wood = Paint("wood", "#b98a50", look="matte", wood=True, wear="#e8c994", grain=0.1)
sign = Paint("sign", image="desert-sign.png", wear="#fffbe9", grain=0.05)
tape = Paint("tape", "#c9b48c", grain=0.1, wear="#efe2c2", blotch=0.1)


def on(phi, z, r):
    """A point on a circle around the rocket; phi in degrees from the front, positive to the player's right."""
    a = math.radians(phi)
    return (math.sin(a) * r, -math.cos(a) * r, z)


# ---- shell ----
revolve("body", [(R, LOW), (R, HIGH)], 32, body, weight=1.9)
revolve("foot", [(0.034, LOW + 0.004), (R - 0.0045, LOW - 0.0005), (R - 0.0005, LOW - 0.0015), (R, LOW)], 32, card, smooth=30)
disc("bottom", 0.0343, LOW + 0.0039, 32, dark, up=False, weight=0.4)


def ogive(t):
    """From the shoulder (0) to the point (1)."""
    return 0.0535 * math.cos(t * math.pi / 2) ** 0.82 + 0.004 * t, HIGH + 0.010 + 0.112 * t


split = 0.62
revolve("cone", [ogive(t) for t in np.linspace(0, split, 7)], 32, nose, smooth=50)
revolve("cone tip", [ogive(t) for t in np.linspace(split, 1, 7)], 32, red, smooth=50)
tz = HIGH + 0.010 + 0.112
revolve("knob", [(0.0035, tz - 0.001)] + [(max(1e-5, 0.0095 * math.sin(a)), tz + 0.0085 - 0.0095 * math.cos(a)) for a in np.linspace(0.45, math.pi, 8)], 16, brass, smooth=60)
revolve("ring", [(R, HIGH - 0.006), (0.0550, HIGH - 0.005), (0.0562, HIGH), (0.0562, HIGH + 0.008), (0.0550, HIGH + 0.0125), (0.0525, HIGH + 0.0132)], 32, brass, smooth=35)
rivet = revolve("rivet", [(0.0034, 0), (0.0028, 0.0014), (0.0014, 0.0022), (1e-5, 0.0024)], 7, brass, weight=0.8)
place = [matrix(on(p, HIGH + 0.0015, 0.0560), (90, 0, p)) for p in range(15, 375, 30)]
rivet.move(place[0])
rivet.twin(*[m @ place[0].inverted() for m in place[1:]])
nozzle = [(0.0235, LOW + 0.004), (0.0200, LOW - 0.010), (0.0215, LOW - 0.020), (0.0290, LOW - 0.036), (0.0365, LOW - 0.047), (0.0380, LOW - 0.047), (0.0375, LOW - 0.050), (0.0345, LOW - 0.050), (0.0265, LOW - 0.036), (0.017, LOW - 0.018)]
revolve("nozzle", nozzle[::-1], 24, burnt, smooth=40)
disc("throat", 0.017, LOW - 0.018, 16, dark, up=False, weight=0.4)
revolve("clamp", [(0.0208, LOW - 0.017), (0.0232, LOW - 0.0165), (0.0232, LOW - 0.0115), (0.0208, LOW - 0.011)], 24, brass, smooth=30)

# A sticking plaster over the dent of the last flight.
for tilt, z0 in ((38, 0.462), (-42, 0.462)):
    rows = []
    for a in np.linspace(-1, 1, 7):
        row = []
        for b in (-1, 0, 1):
            du, dz = a * 0.023, b * 0.0052
            c, s = math.cos(math.radians(tilt)), math.sin(math.radians(tilt))
            u, w = du * c - dz * s, du * s + dz * c
            t = (z0 + w - HIGH - 0.010) / 0.112
            rr, z = ogive(t)
            row.append(on(47 + math.degrees(u / rr), z, rr + (0.0010 if tilt > 0 else 0.0017)))
        rows.append(row)
    grid_part(f"plaster{tilt}", rows, tape, thick=0.0008, smooth=50, flip=True)

# ---- fins: two pressed boards, glued at the rim ----
OUTER = [(0.0485, 0.232), (0.066, 0.214), (0.088, 0.176), (0.106, 0.128), (0.116, 0.074), (0.118, 0.022), (0.114, 0.002), (0.106, 0.000), (0.098, 0.010), (0.086, 0.052), (0.068, 0.090), (0.0485, 0.112)]
mid = np.array(OUTER).mean(axis=0)
INNER = []
for i, p in enumerate(OUTER):
    p = np.array(p)
    a, b = np.array(OUTER[i - 1]), np.array(OUTER[(i + 1) % len(OUTER)])
    t = (b - a) / np.linalg.norm(b - a)
    inward = np.array((t[1], -t[0]))
    q = p + inward * 0.0068
    INNER.append((0.0485, float(p[1] + (-0.008 if i == 0 else 0.006))) if i in (0, len(OUTER) - 1) else tuple(map(float, q)))
# The tip is too narrow for an even hem.
INNER[5:9] = [(0.1105, 0.0270), (0.1088, 0.0130), (0.1060, 0.0112), (0.1034, 0.0165)]
k = len(OUTER)
finparts = []
for s in (-1, 1):
    plane = (lambda s: lambda v: (v[0] * -s, v[2]))(s)
    face = [(x, s * 0.0052, z) for x, z in INNER]
    order = list(range(k))
    normal_y = 1 if s > 0 else -1
    area = sum(INNER[i - 1][0] * INNER[i][1] - INNER[i][0] * INNER[i - 1][1] for i in range(k))
    order = order if (area < 0) == (s > 0) else order[::-1]
    # The picture stands in the wide lower half of the fin.
    box = (0.036, 0.040, 0.106, 0.190) if s < 0 else (-0.106, 0.040, -0.036, 0.190)
    finparts.append(poly_part(f"fin face {s}", face, [order], plane, finface, src_box=box, smooth=20, weight=1.3))
    rim_v = [(x, 0.0, z) for x, z in OUTER] + face
    rim_f = []
    for i in range(k - 1):
        q = [i, i + 1, k + i + 1, k + i]
        rim_f.append(q if (area < 0) == (s > 0) else q[::-1])
    finparts.append(poly_part(f"fin rim {s}", rim_v, rim_f, plane, red, smooth=50))
for p in finparts:
    turn0 = around(45 - 90)  # x axis to the front right
    p.move(turn0)
    p.twin(*[turn0 @ around(a) @ turn0.inverted() for a in (90, 180, 270)])

# ---- blanket and saddle ----
CREAM, TEAL, BRICK, OCHRE, NIGHT = (np.array(fw.linear(c)) for c in ("#efe0bb", "#1f7f86", "#b23a1e", "#e4a22f", "#2a1b28"))
Z0, Z1 = 0.158, 0.374


def paint_blanket(p):
    phi = np.degrees(np.arctan2(p[:, 0], -p[:, 1])) - SEAT
    z = (p[:, 2] - Z0) / (Z1 - Z0)
    m = np.abs(z - 0.5) * 2
    zig = np.abs(((phi / 12.5) % 1) - 0.5) * 2
    c = np.tile(BRICK, (len(p), 1))
    for lo, hi, col in ((0.93, 1.01, CREAM), (0.86, 0.93, TEAL), (0.60, 0.80, CREAM), (0.36, 0.42, OCHRE)):
        c[(m >= lo) & (m < hi)] = col
    row = (m >= 0.60) & (m < 0.80)
    c[row & ((m - 0.60) / 0.20 < zig)] = NIGHT
    c[(m < 0.36) & (np.abs(m * 1.0 - 0.18) * 5.2 + zig < 1.0)] = OCHRE
    weave = 0.90 + 0.10 * np.sign(np.sin(p[:, 2] * 2 * np.pi / 0.0022))
    return c * weave[:, None]


rows = [[on(SEAT + a, z, R + 0.0022 + 0.0008 * math.sin(a * 0.3 + z * 90)) for a in np.linspace(-48, 48, 11)] for z in np.linspace(Z0, Z1, 9)]
grid_part("blanket", rows, blanket, thick=0.0018, smooth=60, colour=paint_blanket)
fringe_f, fringe_v = [], []
for end, sign_ in ((Z0, -1), (Z1, 1)):
    for i in range(24):
        a0 = -48 + i * 4
        b = len(fringe_v)
        w = 0.0085 + 0.003 * math.sin(i * 2.3)
        fringe_v += [on(SEAT + a0 + 0.4, end, R + 0.0022), on(SEAT + a0 + 3.6, end, R + 0.0022), on(SEAT + a0 + 2 + math.sin(i * 1.7), end + sign_ * w, R + 0.0034)]
        fringe_f.append([b, b + 1, b + 2] if sign_ > 0 else [b + 1, b, b + 2])
wool = Paint("wool", "#efe0bb", look="matte", grain=0.15)
poly_part("fringe", fringe_v, fringe_f, lambda v: (math.atan2(v[0], -v[1]) * R, v[2]), wool, smooth=20, weight=0.7, thick=0.0005)

A0, A1 = 0.184, 0.350
rows = []
na, nc = 21, 15
for i in range(na):
    a = -1 + 2 * i / (na - 1)
    z = (A0 + A1) / 2 + a * (A1 - A0) / 2
    wide = 41 * max(0.0, 1 - abs(a) ** 4.5) ** 0.45 * (1 - 0.20 * math.exp(-((a - 0.45) / 0.3) ** 2)) + 5
    row = []
    for j in range(nc):
        c = -1 + 2 * j / (nc - 1)
        rim = min(1.0, (1 - abs(c)) / 0.14) ** 0.5 if abs(c) < 1 else 0.0
        end = min(1.0, (1 - abs(a)) / 0.10) ** 0.5 if abs(a) < 1 else 0.0
        h = 0.0042 * min(rim, end)
        across = max(0.0, 1 - (c / 0.72) ** 2)
        h += 0.0085 * across ** 0.8 * end
        h += 0.030 * math.exp(-((a + 0.74) / 0.17) ** 2) * max(0.0, 1 - (c / 0.86) ** 2) ** 0.6 * end
        h += 0.027 * math.exp(-((a - 0.72) / 0.15) ** 2) * max(0.0, 1 - (c / 0.52) ** 2) ** 0.7 * end
        row.append(on(SEAT + c * wide, z - 0.010 * math.exp(-((a + 0.74) / 0.17) ** 2) * across, R + (0.0036 if 0 < i < na - 1 and 0 < j < nc - 1 else 0.0004) + h))
    rows.append(row)


def paint_leather(p):
    phi = np.degrees(np.arctan2(p[:, 0], -p[:, 1])) - SEAT
    a = (p[:, 2] - (A0 + A1) / 2) / ((A1 - A0) / 2)
    wide = 41 * np.clip(1 - np.abs(a) ** 4.5, 0, 1) ** 0.45 * (1 - 0.20 * np.exp(-((a - 0.45) / 0.3) ** 2)) + 5
    c = phi / wide
    rad = np.hypot(p[:, 0], p[:, 1]) - R
    seat = (np.abs(c) < 0.62)
    col = np.where(seat[:, None], np.array(fw.linear("#a5602c")), np.array(fw.linear("#7a421d")))
    worn = np.exp(-((a + 0.05) / 0.45) ** 2 - (c / 0.42) ** 2)[:, None] * 0.5
    col = col * (1 - worn) + np.array(fw.linear("#cf8f52")) * worn
    dash = (np.sin(p[:, 2] * 2 * np.pi / 0.0052) > -0.2)
    seam = (np.abs(np.abs(c) - 0.84) < 0.020) & (np.abs(a) < 0.88)
    dash2 = (np.sin(phi * 2 * np.pi / 6.0) > -0.2)
    seam2 = (np.abs(np.abs(a) - 0.90) < 0.012) & (np.abs(c) < 0.84)
    groove = (np.abs(np.abs(c) - 0.63) < 0.018)
    col = np.where(groove[:, None], col * 0.45, col)
    col = np.where(((seam & dash) | (seam2 & dash2))[:, None], np.array(fw.linear("#f0dca8")), col)
    return col


grid_part("saddle", rows, leather, smooth=65, colour=paint_leather, weight=1.3)

# The horn of the saddle, a brass cap on it.
seat_out = Vector(on(SEAT, 0, 1))
tilt = Matrix.Translation(on(SEAT, 0.327, R + 0.0365)) @ seat_out.to_track_quat("Z", "Y").to_matrix().to_4x4() @ Matrix.Rotation(math.radians(0), 4, "X")
revolve("horn", [(0.0078, -0.010), (0.0062, 0.002), (0.0060, 0.009), (0.0098, 0.0125), (0.0108, 0.0155), (0.0095, 0.0180), (0.0060, 0.0192)], 12, strap, smooth=50).move(tilt)
disc("horn cap", 0.0062, 0.0191, 12, brass, dish=0.0012).move(tilt)

# ---- straps with buckles ----
for i, z in enumerate((0.1665, 0.3655)):
    w = 0.0060
    rows = [[on(a, z + dz, R + (0.0058 if abs(((a - SEAT + 180) % 360) - 180) < 52 else 0.0014) + 0.0002) for a in np.linspace(-180, 180, 37)[:-1]] for dz in (-w, w)]
    part = grid_part("strap", rows, strap, close=True, thick=0.0014, smooth=60) if i == 0 else None
    if i == 0:
        first = part
    else:
        first.twin(matrix((0, 0, z - 0.1665)))
BZ = 0.1665
bphi = 58
rect = [(-1, -1), (0, -1.12), (1, -1), (1.1, 0), (1, 1), (0, 1.12), (-1, 1), (-1.1, 0), (-1, -1)]
buckle = sweep("buckle", [(*on(bphi + u * 8.5, BZ + v * 0.0086, R + 0.0030), 0.0013) for u, v in rect], brass, 5, 17, close=True)
pin = sweep("pin", [(*on(bphi - 9, BZ, R + 0.0030), 0.0011), (*on(bphi, BZ, R + 0.0044), 0.0011), (*on(bphi + 10, BZ, R + 0.0030), 0.0010)], brass, 5, 4)
for p in (buckle, pin):
    p.twin(matrix((0, 0, 0.3655 - BZ)))

# ---- stirrups ----
SP = SEAT + 33
hang = [on(SP, 0.262, R + 0.0095), on(SP, 0.240, R + 0.0125), on(SP, 0.214, R + 0.0110)]
rows = []
for q in hang[::-1]:
    a = math.radians(SP)
    t = np.array((math.cos(a), math.sin(a), 0)) * 0.0042
    rows.append([np.array(q) - t, np.array(q) + t])
leath = grid_part("stirrup leather", rows, strap, thick=0.0014, smooth=50)
a = math.radians(SP)
c0 = np.array(on(SP, 0.200, R + 0.0110))
tan = np.array((math.cos(a), math.sin(a), 0))
D = [(0, 0.016), (0.0075, 0.013), (0.0125, 0.002), (0.0135, -0.010), (0.0, -0.0115), (-0.0135, -0.010), (-0.0125, 0.002), (-0.0075, 0.013), (0, 0.016)]
iron = sweep("stirrup", [(*(c0 + tan * u + np.array((0, 0, v))), 0.0018) for u, v in D], steel, 6, 25, close=True)
concho = revolve("concho", [(1e-5, 0), (0.0052, 0), (0.0046, 0.0016), (0.0018, 0.0028), (1e-5, 0.0030)], 10, brass)
concho.move(matrix(on(SP, 0.262, R + 0.0092), (90, 0, SP)))
other = around(0) @ Matrix.Rotation(math.radians(SEAT), 4, "Z") @ MIRROR @ Matrix.Rotation(math.radians(-SEAT), 4, "Z")
for p in (leath, iron, concho):
    p.twin(other)

# ---- handlebar ----
HZ = 0.392
a = math.radians(SEAT)
out, tan, up = np.array((math.sin(a), -math.cos(a), 0)), np.array((math.cos(a), math.sin(a), 0)), np.array((0, 0, 1))


def bar(t, o, z):
    return tan * t + out * o + up * z


sweep("stem", [(*bar(0, R - 0.002, HZ), 0.0048), (*bar(0, R + 0.020, HZ + 0.006), 0.0042), (*bar(0, R + 0.040, HZ + 0.002), 0.0042)], steel, 8, 6)
revolve("stem foot", [(1e-5, -0.0030), (0.0100, -0.0030), (0.0100, 0.0020), (0.0040, 0.0046), (1e-5, 0.0048)], 14, brass, smooth=30).move(matrix(on(SEAT, HZ, R - 0.0004), (90, 0, SEAT)))
half = [(*bar(0, R + 0.040, HZ + 0.002), 0.0030), (*bar(0.018, R + 0.041, HZ + 0.004), 0.0030), (*bar(0.034, R + 0.044, HZ + 0.012), 0.0030), (*bar(0.050, R + 0.046, HZ + 0.006), 0.0030), (*bar(0.057, R + 0.046, HZ - 0.014), 0.0030)]
sweep("bar", half, steel, 7, 14).twin(other)
grip = [(*bar(0.0555, R + 0.046, HZ - 0.008), 0.0046), (*bar(0.0592, R + 0.046, HZ - 0.020), 0.0050), (*bar(0.0610, R + 0.045, HZ - 0.034), 0.0050)]
sweep("grip", grip, rubber, 8, 5, smooth=60).twin(other)
# Paper streamers from the grips.
stream = Paint("streamers", "#e4a22f", grain=0.08)
rib_v, rib_f = [], []
for i, (dx, dy, l) in enumerate(((-0.006, 0.004, 0.030), (0.001, 0.009, 0.037), (0.007, 0.002, 0.028))):
    prev = None
    for t in np.linspace(0, 1, 5):
        c = bar(0.0612 + dx * t + 0.0025 * math.sin(t * 7 + i), R + 0.045 + dy * t, HZ - 0.034 - l * t)
        w = 0.0017 * (1 - 0.3 * t)
        b = len(rib_v)
        turn = 0.6 * math.sin(t * 5 + i * 2)
        side = tan * math.cos(turn) + out * math.sin(turn)
        rib_v += [tuple(c - side * w), tuple(c + side * w)]
        if prev is not None:
            rib_f.append([b, b + 1, prev + 1, prev])
        prev = b
poly_part("streamers", rib_v, rib_f, lambda v: (float(np.dot(v, tan)), v[2]), stream, thick=0.0004, smooth=60).twin(other)

# ---- the sign for the way down ----
SX = 97
sweep("sign stick", [(*on(SX, 0.349, R - 0.0004), 0.0024), (*on(SX, 0.374, R + 0.0006), 0.0024), (*on(SX, 0.425, R + 0.019), 0.0024), (*on(SX, 0.462, R + 0.028), 0.0024)], wood, 5, 6)
bw, bh = 0.060, 0.0375
board = [(-bw / 2, 0, -bh / 2), (bw / 2, 0, -bh / 2), (bw / 2, 0, bh / 2), (-bw / 2, 0, bh / 2)]
poly_part("sign", board, [[0, 1, 2, 3]], lambda v: (v[0], v[2]), sign, blank=(0.5, 0.12), thick=0.0026, smooth=20, weight=2.0).move(matrix((0.0830, -0.0005, 0.455), (0, 14, 6)))

# ---- fuse ----
fuse = [(0.0, 0.0, LOW - 0.020, 0.0026), (0.004, -0.010, LOW - 0.052, 0.0026), (0.012, -0.034, LOW - 0.072, 0.0026), (0.022, -0.058, LOW - 0.066, 0.0026), (0.024, -0.072, LOW - 0.044, 0.0026), (0.012, -0.075, LOW - 0.030, 0.0026), (0.004, -0.068, LOW - 0.038, 0.0026), (0.010, -0.064, LOW - 0.052, 0.0026), (0.026, -0.076, LOW - 0.038, 0.0025), (0.036, -0.086, LOW - 0.014, 0.0023)]
sweep("fuse", fuse, braid, 6, 40)

# ---- stickers ----
def cone(z):
    return float(np.interp(z, [ogive(t)[1] for t in np.linspace(0, split, 7)], [ogive(t)[0] for t in np.linspace(0, split, 7)]))


fw.sticker("logo", 0.064, fw.on_tube(-16, 0.460, cone), tilt=8, peel=0.006, peel_at=165)
fw.sticker("slogan", 0.094, fw.on_tube(-137.5, 0.299, R), tilt=87.5, peel=0.007, peel_at=0, shrink=2)

model = kit.Model(fw.collect(), detail=1.2, icon="desert", view=(20, 10, 35), fuse=fuse[-1][:3], muzzle=(0, 0, LOW - 0.050))
