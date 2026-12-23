"""Wizard's Dragon: a papier-mache dragon that climbs out of a big shell on a crooked staff. Its tail is the fuse.
Built by ../dragon.py.
"""
import math

import kit
import numpy as np
from mathutils import Matrix, Vector

from . import shapes as fw
from .shapes import MIRROR, Field, Paint, around, disc, grid_part, matrix, poly_part, revolve, spline, sweep

YAW = -24  # The head looks at the player and a little to the middle of the screen.
R, LOW, HIGH = 0.043, 0.125, 0.335
UP = 0.045  # The staff ends below zero until everything moves up.

GREEN, DEEP, GOLD, RED = (np.array(fw.linear(c)) for c in ("#3f9b48", "#14512c", "#e3b04a", "#b81d1c"))

skin = Paint("skin", attribute=True, scales=235, bump=0.0005, grain=0.08, blotch=0.12)
tail_skin = Paint("tail", "#2f8a3f", scales=250, bump=0.0005, grain=0.08, blotch=0.15)
paper = Paint("scale paper", image="dragon-scales.png", wear="#cbb68c", grain=0.07, blotch=0.12)
label = Paint("label", image="dragon-label.png", wear="#f4ead0", grain=0.05, blotch=0.06)
card = Paint("card", "#a57a4a", wear="#d8b98a", grain=0.16, stripes=("#8d6539", 90, 0.12, 1))
dark = Paint("dark", "#1d1712", look="matte", grain=0.2)
foil = Paint("foil", "#e0a83c", look="metal", wear="#fff0b8", grain=0.12, blotch=0.22)
wood = Paint("wood", "#7c5531", look="matte", wood=True, wear="#b58c5c", grain=0.1)
bamboo = Paint("bamboo", "#c89a55", wood=True, wear="#ecd2a0", grain=0.1)
twine = Paint("twine", "#c8a568", look="matte", bump=0.0006, stripes=("#7d5c30", 260, 0.35, 1), grain=0.1)
braid = Paint("braid", "#e8dfc6", look="matte", bump=0.0008, stripes=("#b3261d", 170, 0.5, 2), grain=0.1)
bone = Paint("bone", "#efdfb6", grain=0.1, blotch=0.12, wear="#fff8e2")
claw = Paint("claw", "#2b2320", grain=0.1, wear="#8a7866")
membrane = Paint("membrane", attribute=True, grain=0.09, blotch=0.14)
eye = Paint("eye", attribute=True, look="gloss", grain=0.0)
tongue = Paint("tongue", "#d2453a", look="gloss", grain=0.08)
tag = Paint("tag", image="dragon-tag.png", wear="#f6e6bd", grain=0.05)
crystal = Paint("crystal", "#7fd0e8", look="gloss", wear="#f2ffff", grain=0.05, blotch=0.2)

# ---- the shell ----
tall = 2 * math.pi * R * 800 / 2048
L0 = 0.198
L1 = L0 + tall
scaly = lambda u, v, d: (u, 0.02 + d / 0.0845)  # The picture keeps its proportions on both pieces.
revolve("lower paper", [(R, LOW), (R, L0 + 0.004)], 28, paper, src=scaly)
revolve("label", [(R + 0.0012, L0), (R + 0.0012, L1)], 28, label, weight=2.0)
revolve("upper paper", [(R, L1 - 0.004), (R, HIGH)], 28, paper, src=scaly)
revolve("rim", [(R, HIGH), (R + 0.0002, HIGH + 0.0015), (R - 0.0045, HIGH + 0.0015), (R - 0.0045, HIGH - 0.02)], 28, card, smooth=30)
disc("inside", R - 0.0045, HIGH - 0.02, 20, dark, weight=0.3)
revolve("foot", [(0.024, LOW + 0.012), (0.026, LOW), (R - 0.001, LOW - 0.0015), (R, LOW)], 28, card, smooth=30)
disc("clay", 0.0252, LOW + 0.0112, 16, dark, up=False, weight=0.4)
for z in (L0 - 0.001, L1 - 0.003):
    band = [(R - 0.001, z - 0.0032), (R + 0.0030, z - 0.0026), (R + 0.0034, z), (R + 0.0030, z + 0.0030), (R, z + 0.0036)]
    if z < L0:
        first = revolve("band", band, 28, foil, smooth=25)
    else:
        first.twin(matrix((0, 0, z - L0 + 0.001)))

# Torn paper around the hole the dragon made.
rng = np.random.default_rng(7)
n = 34
low, high = [], []
for k in range(n):
    a = math.pi / 2 + 2 * math.pi * k / n
    long = (0.017 if k % 2 else 0.004) * rng.uniform(0.7, 1.25)
    low.append((math.cos(a) * (R + 0.0012), math.sin(a) * (R + 0.0012), HIGH - 0.007))
    high.append((math.cos(a) * (R + 0.0022 + long * 0.75), math.sin(a) * (R + 0.0022 + long * 0.75), HIGH + 0.001 + long * 0.55))
grid_part("torn", [low, high], paper, close=True, src=lambda u, v, d: (u, 0.3 + v * 0.2), thick=0.0007, smooth=20)

# ---- the dragon: neck, chest, arms and head in one skin ----
head = Matrix.Translation((0, -0.004, 0.452)) @ Matrix.Rotation(math.radians(-9), 4, "X")


def H(x, y, z):
    return tuple(head @ Vector((x, y, z)))


NECK = [(0, 0.004, 0.318, 0.031), (0, 0.010, 0.352, 0.029), (0, 0.020, 0.385, 0.0235), (0, 0.021, 0.416, 0.0205), (0, 0.010, 0.442, 0.020), (0, -0.002, 0.452, 0.020)]
neck = spline(NECK, 26)
f = Field((-0.056, -0.108, 0.316), (0.056, 0.062, 0.505), 0.00105)
for a, b in zip(neck[:-1], neck[1:]):
    f.add(f.cone(a[:3], b[:3], a[3], b[3]), 0.004)
# Belly plates: rolls across the front of the neck.
for k in range(2, 21):
    p, q = neck[k], neck[k + 1]
    t = (q - p)[:3] / np.linalg.norm((q - p)[:3])
    front = np.cross(t, (1, 0, 0))
    front = -front if front[1] > 0 else front
    c = p[:3] + front * p[3] * 0.62
    if k % 2 == 0:
        f.add(f.cone(c - np.array((0.5 * p[3], 0, 0)), c + np.array((0.5 * p[3], 0, 0)), 0.0095 * p[3] / 0.022, 0.0095 * p[3] / 0.022), 0.0025)
for s in (-1, 1):
    f.add(f.cone((s * 0.016, 0.0, 0.345), (s * 0.034, -0.014, 0.352), 0.013, 0.0095), 0.008)
    f.add(f.cone((s * 0.034, -0.014, 0.352), (s * 0.033, -0.027, 0.343), 0.0095, 0.008), 0.004)
f.add(f.ball(H(0, 0.002, 0.002), (0.025, 0.029, 0.0235)), 0.008)
f.add(f.cone(H(0, -0.016, 0.002), H(0, -0.064, -0.001), 0.0185, 0.0120, (1.15, 1, 1)), 0.008)
f.add(f.ball(H(0, -0.070, 0.0035), (0.0125, 0.010, 0.0095)), 0.006)
jaw = [H(0, 0.002, -0.017), H(0, -0.030, -0.033), H(0, -0.056, -0.038)]
f.add(f.cone(jaw[0], jaw[1], 0.0135, 0.0105, (1.2, 1, 1)), 0.0035)
f.add(f.cone(jaw[1], jaw[2], 0.0105, 0.0080, (1.2, 1, 1)), 0.0035)
f.add(f.ball(H(0, -0.058, -0.043), 0.0062), 0.004)
for s in (-1, 1):
    f.add(f.ball(H(s * 0.0085, -0.074, 0.0095), 0.0055), 0.004)
    f.cut(f.ball(H(s * 0.0105, -0.0795, 0.0105), 0.0026), 0.0015)
    f.add(f.cone(H(s * 0.010, -0.040, 0.014), H(s * 0.0205, -0.012, 0.0205), 0.0045, 0.0068), 0.004)
    f.add(f.ball(H(s * 0.021, 0.006, -0.010), (0.010, 0.015, 0.012)), 0.006)
    f.cut(f.ball(H(s * 0.0245, -0.0235, 0.0085), 0.0082), 0.002)


def paint_skin(p):
    """Green on the back, gold on the belly, throat and jaw, red lips and gums, dark around the eyes."""
    d = np.linalg.norm(p[:, None] - neck[None, :, :3], axis=2)
    i = np.clip(d.argmin(axis=1), 1, len(neck) - 2)
    t = neck[i + 1, :3] - neck[i - 1, :3]
    t /= np.linalg.norm(t, axis=1, keepdims=True)
    front = np.stack([np.zeros(len(t)), -t[:, 2], t[:, 1]], axis=1)
    out = p - neck[i, :3]
    side = (out * front).sum(axis=1) / np.maximum(neck[i, 3], 1e-6)
    belly = np.clip((side - 0.42 - np.abs(p[:, 0]) * 6) / 0.14, 0, 1)
    inv = np.array(head.inverted())
    q = p @ inv[:3, :3].T + inv[:3, 3]
    in_head = (q[:, 2] > -0.055) & (q[:, 1] < 0.012) & (p[:, 2] > 0.41)
    under = np.clip((-0.034 - 0.10 * (q[:, 1] + 0.03) - q[:, 2]) / 0.004, 0, 1)
    belly = np.where(in_head, np.maximum(under, belly * (q[:, 1] > -0.02)), belly)
    belly = belly * (np.abs(p[:, 0]) < 0.026)
    # Dark lines between the plates of the belly.
    along = i + ((p - neck[i, :3]) * t).sum(axis=1) / np.linalg.norm(neck[2, :3] - neck[1, :3])
    line = np.abs((along / 2 + 0.5) % 1 - 0.5) * 2
    plate = np.array(GOLD)[None, :] * (0.38 + 0.72 * np.clip(line / 0.45, 0, 1) ** 0.7)[:, None]
    shade = np.clip((p[:, 2:3] - 0.33) / 0.12, 0, 1)
    c = DEEP * (1 - shade * 0.75) + GREEN * (0.25 + 0.75 * shade)
    c = np.where(in_head[:, None], GREEN * 1.05, c)
    c = c * (1 - belly[:, None]) + np.where(in_head[:, None] & (q[:, 1:2] < -0.012), GOLD[None, :], plate) * belly[:, None]
    # The mouth: between the upper jaw and the lower one.
    upper = -0.0095 + 0.06 * (q[:, 1] + 0.02)
    mouth = in_head & (q[:, 1] < -0.012) & (q[:, 1] > -0.072) & (np.abs(q[:, 0]) < 0.0125) & (q[:, 2] < upper) & (q[:, 2] > np.interp(-q[:, 1], (0.002, 0.030, 0.056, 0.070), (-0.017, -0.0295, -0.0340, -0.0345)))
    c = np.where(mouth[:, None], np.array(fw.linear("#7a1418")), c)
    socket = np.minimum(*[np.linalg.norm(q - np.array((s * 0.0235, -0.0235, 0.0085)), axis=1) for s in (-1, 1)])
    c = c * (1 - 0.75 * np.clip((0.0125 - socket) / 0.004, 0, 1))[:, None]
    # A warm snout.
    k = np.clip((-0.052 - q[:, 1]) / 0.03, 0, 1) * in_head * (1 - belly)
    c = c * (1 - 0.5 * k[:, None]) + np.array(fw.linear("#9bdc4a")) * 0.5 * k[:, None]
    return c


body = f.part("dragon", skin, 3000, colour=paint_skin, weight=1.35)


def paint_eye(p):
    c = np.array(H(0.0195, -0.0235, 0.0085))
    d = p - c
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    look = np.array(head.to_3x3() @ Vector((0.72, -0.68, 0.10)).normalized())
    up = np.array(head.to_3x3() @ Vector((0, 0, 1)))
    k = d @ look
    v = np.abs(d @ up)
    w = np.linalg.norm(d - np.outer(k, look) - np.outer(d @ up, up), axis=1)
    rim = np.clip((0.75 - k) / 0.9, 0, 1)[:, None]
    col = np.array(fw.linear("#ffd02a")) * (1 - rim) + np.array(fw.linear("#e8741c")) * rim
    slit = (k > 0) & (w < 0.17 * np.sqrt(np.clip(1 - (v / 0.72) ** 2, 0, 1)))
    col = np.where(slit[:, None], 0.004, col)
    glint = np.linalg.norm(d - (look + up * 0.42 - np.array(head.to_3x3() @ Vector((0.3, 0.2, 0)))) / np.linalg.norm(look + up * 0.42 - np.array(head.to_3x3() @ Vector((0.3, 0.2, 0)))), axis=1) < 0.24
    return np.where(glint[:, None], 1.0, col)


ex, ey, ez = H(0.0195, -0.0235, 0.0085)
r = 0.0086
revolve("eye", [(max(1e-5, r * math.sin(a)), -r * math.cos(a)) for a in np.linspace(0, math.pi, 9)], 14, eye, at=(ex, ey, ez), colour=paint_eye, weight=1.6).twin(MIRROR)

# Horns, small horns, ears, teeth, tongue.
sweep("horn", [(*H(0.0115, 0.0005, 0.0125), 0.0068), (*H(0.017, 0.026, 0.032), 0.0056), (*H(0.022, 0.046, 0.036), 0.0038), (*H(0.024, 0.062, 0.030), 0.0003)], bone, 8, 9, cap=False).twin(MIRROR)
sweep("horn small", [(*H(0.0175, 0.005, 0.0035), 0.0042), (*H(0.029, 0.022, 0.011), 0.003), (*H(0.034, 0.036, 0.009), 0.0002)], bone, 6, 5, cap=False).twin(MIRROR)
E = [H(0.023, 0.010, -0.004), H(0.043, 0.030, 0.012), H(0.036, 0.029, -0.001), H(0.042, 0.036, -0.012), H(0.031, 0.026, -0.012), H(0.026, 0.024, -0.022)]
Paint_ear = Paint("ear", "#b8261f", grain=0.08, wear="#f0b050", wear_width=0.002)
poly_part("ear", E, [[0, 2, 1], [0, 3, 2], [0, 4, 3], [0, 5, 4]], lambda v: (v[1], v[2]), Paint_ear, thick=0.0012, smooth=20).twin(MIRROR)
tooth = sweep("tooth", [(0, 0, 0.0032, 0.0021), (0, 0, -0.0035, 0.0014), (0, -0.0006, -0.0078, 0.0001)], bone, 5, 3, cap=False, smooth_path=False)
spots = []
for s in (-1, 1):
    for y, size in ((-0.070, 1.25), (-0.058, 0.8), (-0.046, 0.95), (-0.034, 0.7)):
        w = 0.0122 - 0.02 * (y + 0.070) * -1 if y < -0.06 else 0.0125
        spots.append(head @ matrix((s * (0.0085 if y < -0.066 else 0.0122), y, -0.0098 + (0.002 if y < -0.066 else 0)), size=size))
    for u, size in ((0.94, 1.0), (0.62, 0.7), (0.30, 0.75)):
        y, z = -0.030 - 0.026 * u, -0.033 - 0.005 * u
        spots.append(head @ matrix((s * (0.0072 if u > 0.9 else 0.0098), y, z + 0.0075), (180, 0, 0), size))
tooth.move(spots[0])
tooth.twin(*[m @ spots[0].inverted() for m in spots[1:]])
sweep("tongue", [(*H(0, -0.012, -0.0215), 0.0065), (*H(0, -0.034, -0.0215), 0.0062), (*H(0.001, -0.056, -0.0215), 0.0050), (*H(0.004, -0.074, -0.0155), 0.0034), (*H(0.0075, -0.084, -0.0065), 0.0006)], tongue, 7, 9, flat=0.42)

# Fins down the neck, the biggest in the middle.
fin = poly_part("fin", [(0, 0, -0.006), (0, 0.017, 0.008), (0, 0, 0.008), (-0.0022, 0, 0.001), (0.0022, 0, 0.001)], [[3, 1, 0], [2, 1, 3], [4, 0, 1], [2, 4, 1]], lambda v: (v[1] + v[0], v[2]), Paint_ear, smooth=20, weight=1.0)
places = []
for i, size in ((4, 0.7), (8, 0.95), (12, 1.15), (16, 1.05), (20, 0.9)):
    p, q = neck[i], neck[i + 1]
    t = (q - p)[:3] / np.linalg.norm((q - p)[:3])
    back = np.array((0, t[2], -t[1]))
    at = p[:3] + back * (p[3] - 0.002)
    places.append(matrix(at, (math.degrees(math.atan2(back[2], back[1])), 0, 0), size))
places.append(head @ matrix((0, 0.014, 0.0165), (34, 0, 0), 0.95))
places.append(head @ matrix((0, -0.004, 0.0200), (52, 0, 0), 0.7))
fin.move(places[0])
fin.twin(*[m @ places[0].inverted() for m in places[1:]])

# Fingers over the rim, three to a hand.
RR = R + 0.0035
finger = sweep("finger", [(0, -0.030, HIGH + 0.0085, 0.0062), (0, -RR + 0.004, HIGH + 0.0095, 0.0060), (0, -RR - 0.0042, HIGH + 0.003, 0.0055), (0, -RR - 0.0030, HIGH - 0.0095, 0.0044)], tail_skin, 7, 7)
nail = sweep("nail", [(0, -RR - 0.0034, HIGH - 0.0065, 0.0036), (0, -RR - 0.0052, HIGH - 0.0140, 0.0026), (0, -RR - 0.0030, HIGH - 0.0215, 0.0001)], claw, 6, 4, cap=False)
turns = [around(a) for a in (38, 53, 68, -38, -53, -68)]
for p in (finger, nail):
    p.move(turns[0])
    p.twin(*[m @ turns[0].inverted() for m in turns[1:]])

for p in list(fw.PARTS):
    if p.name in ("dragon", "eye", "horn", "horn small", "ear", "tooth", "tongue", "fin", "finger", "nail"):
        spin = around(YAW)
        p.twins = [spin @ m @ spin.inverted() for m in p.twins]
        p.move(spin)
        if p.colour:
            p.colour = (lambda c, m: lambda q: c(q @ m.T))(p.colour, np.array(spin.inverted())[:3, :3])

# ---- wings: paper on bamboo ----
S, W = np.array((0.0, 0.0)), np.array((0.046, 0.074))
TIPS = [np.array(t) for t in ((0.128, 0.128), (0.163, 0.052), (0.137, -0.014), (0.078, -0.046), (0.0, -0.052))]
wing_at = Matrix.Rotation(math.radians(11), 4, "Z") @ Matrix.Translation((R - 0.001, 0.006, 0.292)) @ Matrix.Rotation(math.radians(20), 4, "Z") @ Matrix.Rotation(math.radians(-6), 4, "X") @ Matrix.Scale(0.84, 4)


def sheet(u, w, depth):
    d = math.hypot(u, w - 0.03)
    return Vector((u, 0.55 * d * d + depth, w))


verts, faces, index = [], [], {}


def point(u, w, depth):
    key = (round(u, 5), round(w, 5))
    if key not in index:
        index[key] = len(verts)
        verts.append(tuple(sheet(u, w, depth)))
    return index[key]


sectors = [(TIPS[i], TIPS[i + 1]) for i in range(4)]
rows, cols = 4, 5
for a, b in sectors:
    ids = []
    for i in range(rows + 1):
        s = i / rows
        line = []
        for j in range(cols + 1):
            t = j / cols
            q = W + (a * (1 - t) + b * t - W) * s * (1 - 0.20 * s * math.sin(math.pi * t) ** 0.8)
            line.append(point(q[0], q[1], 0.011 * math.sin(math.pi * t) * s))
        ids.append(line)
    for i in range(rows):
        for j in range(cols):
            q = [ids[i][j], ids[i + 1][j], ids[i + 1][j + 1], ids[i][j + 1]]
            q = [v for k, v in enumerate(q) if v not in q[:k]]
            faces.append(q)
# The piece between the arm and the shell.
faces.append([index[tuple(np.round(W, 5))], index[tuple(np.round(TIPS[4], 5))], point(S[0], S[1] + 0.02, 0)])
last = [index[(round(float((W + (TIPS[4] - W) * i / rows)[0]), 5), round(float((W + (TIPS[4] - W) * i / rows)[1]), 5))] for i in range(rows + 1)]
faces[-1:] = [[last[i], last[i + 1], point(S[0], S[1] + 0.02, 0)] for i in range(rows)]


def paint_wing(p):
    back = np.array(wing_at.inverted())
    q = p @ back[:3, :3].T + back[:3, 3]
    q = q[:, [0, 2]]
    vein = np.full(len(q), 1.0)
    for t in TIPS[:4]:
        d = t - W
        k = np.clip(((q - W) @ d) / (d @ d), 0, 1)
        vein = np.minimum(vein, np.linalg.norm(q - W - k[:, None] * d, axis=1))
    far = np.clip(np.linalg.norm(q - W, axis=1) / 0.11, 0, 1)[:, None]
    c = np.array(fw.linear("#8f1218")) * (1 - far) + np.array(fw.linear("#d8431f")) * far
    c = c * (0.62 + 0.38 * np.clip(vein / 0.012, 0, 1))[:, None]
    # Folds that run out from the wrist, and a gold hem.
    a = np.arctan2(q[:, 1] - W[1], q[:, 0] - W[0])
    c = c * (0.93 + 0.07 * np.sign(np.sin(a * 34)))[:, None]
    hem = np.zeros(len(q), bool)
    for (u, v) in sectors:
        m = np.stack([u - W, v - W], axis=1)
        s = np.linalg.solve(m, (q - W).T).T
        total = s.sum(axis=1)
        t = np.clip(s[:, 1] / np.maximum(total, 1e-6), 0, 1)
        edge = 1 - 0.20 * np.sin(np.pi * t) ** 0.8
        hem |= (s.min(axis=1) >= -1e-3) & (total > edge - 0.055)
    return np.where(hem[:, None], np.array(fw.linear("#e9b13c")), c)


wing = poly_part("wing", verts, faces, lambda v: (v[0], v[2]), membrane, thick=0.001, smooth=60, colour=paint_wing, weight=1.0)
wing.move(wing_at)
struts = []
for i, t in enumerate(TIPS[:4]):
    pts = [(*sheet(*(W + (t - W) * s), 0), r_) for s, r_ in ((0, 0.0028), (0.5, 0.0023), (1.03, 0.0012))]
    struts.append(sweep(f"strut{i}", pts, bamboo, 5, 5))
struts.append(sweep("arm", [(-0.006, 0, -0.012, 0.0044), (*sheet(*(W * 0.5 + np.array((-0.006, 0.004))), 0), 0.0038), (*sheet(*(W + np.array((0.002, 0.004))), 0), 0.0034)], bamboo, 6, 5))
struts.append(sweep("knot", [(*sheet(*(W + np.array((math.cos(a) * 0.0036, math.sin(a) * 0.0036))), 0), 0.0024) for a in np.linspace(0, 2 * math.pi, 9)], twine, 5, 9, close=True))
struts.append(sweep("spur", [(*sheet(*W, 0), 0.003), (*sheet(*(W + np.array((-0.004, 0.012))), -0.003), 0.0022), (*sheet(*(W + np.array((0.003, 0.022))), -0.006), 0.0002)], claw, 5, 4, cap=False))
for p in struts:
    p.move(wing_at)
for p in struts + [wing]:
    p.twin(MIRROR)
# ---- tail and fuse ----
coil = []
start, turns_ = 100, 1.18
for k in range(26):
    t = k / 25
    a = math.radians(start + 360 * turns_ * t)
    out = R + 0.0105 * (1 - 0.35 * t) - (0.016 * max(0, 1 - t / 0.10))
    coil.append((math.cos(a) * out, math.sin(a) * out, 0.180 - 0.046 * t ** 0.9, 0.0125 * (1 - 0.62 * t)))
ax, ay, az, _ = coil[-1]
a = math.radians(start + 360 * turns_)
tx, ty = -math.sin(a), math.cos(a)
rx, ry = math.cos(a), math.sin(a)
coil += [(ax + tx * 0.018 + rx * 0.006, ay + ty * 0.018 + ry * 0.006, az - 0.004, 0.0042), (ax + tx * 0.034 + rx * 0.019, ay + ty * 0.034 + ry * 0.019, az + 0.002, 0.0036)]
sweep("tail", coil, tail_skin, 8, 44)
e = np.array(coil[-1][:3])
d = np.array((tx * 0.62 + rx * 0.62, ty * 0.62 + ry * 0.62, 0.42))
d /= np.linalg.norm(d)
side = np.cross(d, (0, 0, 1))
side /= np.linalg.norm(side)
top = np.cross(side, d)
spade = [e - d * 0.003, e + d * 0.004 + side * 0.013, e + d * 0.028, e + d * 0.004 - side * 0.013, e + d * 0.008 + top * 0.004, e + d * 0.008 - top * 0.004]
poly_part("spade", spade, [[0, 1, 4], [1, 2, 4], [2, 3, 4], [3, 0, 4], [1, 0, 5], [2, 1, 5], [3, 2, 5], [0, 3, 5]], lambda v: (float(np.dot(np.array(v) - e, side)), float(np.dot(np.array(v) - e, d)) + (0.05 if np.dot(np.array(v) - e, top) < -0.001 else 0)), Paint_ear, smooth=20)
g = e + d * 0.022
fuse = [(*g, 0.0024), (*(g + d * 0.012), 0.0024), (*(g + d * 0.022 + np.array((0.004, -0.004, 0.004))), 0.0024), (*(g + d * 0.026 + np.array((0.012, -0.004, 0.014))), 0.0024), (*(g + d * 0.022 + np.array((0.010, 0.002, 0.025))), 0.0023), (*(g + d * 0.026 + np.array((0.004, -0.002, 0.036))), 0.0021)]
sweep("fuse", fuse, braid, 6, 18)
tip = Vector(fuse[-1][:3])

# ---- staff, twine and tag ----
sy = R + 0.0095
staff = [(0.003, sy + 0.002, -0.045, 0.0052), (-0.002, sy + 0.003, 0.03, 0.0066), (0.003, sy, 0.10, 0.0064), (0.0, sy, 0.18, 0.0072), (-0.002, sy, 0.27, 0.0070), (0.001, sy, 0.335, 0.0078),
         (0.004, sy + 0.008, 0.385, 0.0082), (0.018, sy + 0.012, 0.418, 0.0076), (0.040, sy + 0.012, 0.424, 0.0066), (0.050, sy + 0.010, 0.402, 0.0056), (0.036, sy + 0.009, 0.388, 0.0045), (0.024, sy + 0.009, 0.396, 0.0026)]
sweep("staff", staff, wood, 9, 64, weight=0.7)
sweep("branch", [(0.0, sy, 0.055, 0.0045), (-0.014, sy + 0.004, 0.070, 0.0036), (-0.018, sy + 0.005, 0.082, 0.0026)], wood, 6, 5, weight=0.7)
oct_ = [(0, 0, 0.0095), (0.0062, 0, 0), (0, 0.0062, 0), (-0.0062, 0, 0), (0, -0.0062, 0), (0, 0, -0.0095)]
cr = [(0.031 + x, sy + 0.009 + y, 0.4065 + z) for x, y, z in oct_]
poly_part("crystal", cr, [[1, 2, 0], [2, 3, 0], [3, 4, 0], [4, 1, 0], [2, 1, 5], [3, 2, 5], [4, 3, 5], [1, 4, 5]], lambda v: (v[0] * 1.0 + (v[1] - sy) * 0.9 + (0.04 if v[1] > sy + 0.009 else 0), v[2]), crystal, smooth=10)


def lashing(z, rad):
    """A cord around the shell and the staff."""
    pts = []
    for k in range(29):
        a = math.radians(125 + 290 * k / 28)
        pts.append((math.cos(a) * (R + rad), math.sin(a) * (R + rad), z, rad))
    pts += [(0.0098, sy + 0.0035, z, rad), (0.0, sy + 0.0098, z, rad), (-0.0098, sy + 0.0035, z, rad), pts[0]]
    return pts


cord = sweep("cord", lashing(0.3220, 0.0024), twine, 6, 44, close=True)
cord.twin(matrix((0, 0, 0.0045)))
sweep("loop", [(0.004, -R + 0.006, LOW + 0.004, 0.0010), (0.0, -R - 0.004, LOW - 0.006, 0.0010), (-0.006, -R - 0.003, LOW - 0.020, 0.0010)], twine, 5, 6)
tw, th = 0.036, 0.054
corner = 110 / 512 * tw
T = [(corner, 0), (tw - corner, 0), (tw, -120 / 768 * th), (tw, -th), (0, -th), (0, -120 / 768 * th)]
tagged = poly_part("tag", [(x - tw / 2, 0.0, y) for x, y in T], [[5, 4, 3, 2, 1, 0]], lambda v: (v[0], v[2]), tag, blank=(0.12, 0.5), thick=0.0008, smooth=20, weight=2.0)
tagged.move(matrix((-0.006, -R - 0.003, LOW - 0.0135), (-5, 7, -12)))

# ---- stickers ----
def on_wing(u0, w0):
    """place for a sticker on the front of the wing at the player's left. It lies on the paper and goes over the struts."""
    def place(u, w):
        x, z = u0 - u / 0.84, w0 + w / 0.84
        deep = 0.0
        for a, b in sectors:
            s = np.linalg.solve(np.stack([a - W, b - W], axis=1), np.array((x, z)) - W)
            if s.min() >= 0:
                deep = 0.011 * math.sin(math.pi * s[1] / max(s.sum(), 1e-6)) * min(1.0, s.sum())
        m = MIRROR @ wing_at
        return m @ (sheet(x, z, 0.95 * deep) + Vector((0, -0.0026, 0))), (m.to_3x3() @ Vector((0, -1, 0))).normalized()
    return place


fw.sticker("logo", 0.056, on_wing(0.090, 0.041), tilt=9)
fw.sticker("seal", 0.032, fw.on_tube(54, 0.1785, R), tilt=-14, shrink=2)

model = kit.Model(fw.collect((0, 0, UP)), detail=1.3, icon="dragon", view=(-8, 10, 14), fuse=(tip.x, tip.y, tip.z + UP), muzzle=(0, 0, LOW + UP))
