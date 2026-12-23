"""Models what makes one of the game's people Santa: beard, fur trimmings, belt and pompom. Packs them into Assets/suit.bin.

usage: blender --background --factory-startup --python-exit-code 1 --python Assets/suit.py -- <figure.obj> [<picture folder>]

figure.obj comes from the running game: "wc santa park", then "wc santa dump <file>" (Debug build). It holds the posed body
and clothes and is only measured here, nothing of it goes into suit.bin.

Everything is in the game's axes and metres, seen from the cushion: x right, y up, z forward.
suit.bin: "WCF1", 64 RGB colours, number of bones, then per bone its name and 3 x 4 floats (the way from the cushion into the
bone), vertex count, index count, vertices (3 x int16 place in 0.1 mm, 3 x int8 normal, uint8 colour, 4 x uint8 bone,
4 x uint8 weight) and indices (uint16). Numbers are little endian.
"""
import math
import pathlib
import random
import struct
import sys

import bpy
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

HERE = pathlib.Path(__file__).resolve().parent
ARGS = sys.argv[sys.argv.index("--") + 1:]
random.seed(24)
UP = Vector((0, 1, 0))

# Colours 0 to 39 run from the shade between the hairs to their tips.
SHADE, TIP = (0.55, 0.6, 0.7), (0.97, 0.97, 0.98)
PALETTE = [tuple(a + (b - a) * (i / 39) ** 0.8 for a, b in zip(SHADE, TIP)) for i in range(40)]
FLAT = {"leather": (0.075, 0.062, 0.058), "edge": (0.16, 0.13, 0.115), "gold": (0.93, 0.69, 0.27), "red": (0.62, 0.05, 0.06)}
LOOK = {}
for name, colour in FLAT.items():
    LOOK[name] = len(PALETTE) + 2
    PALETTE += [colour] * 5
PALETTE += [(1, 1, 1)] * (64 - len(PALETTE))

BONES, SCALES, PARTS = {}, {}, {}
VERTS, FACES = [], []


# ---- the figure ----

def read(path):
    parts, total = [], 0
    for line in open(path):
        w = line.split()
        if not w:
            continue
        if w[0] == "#bone":
            n = [float(x) for x in w[2:]]
            bone = w[1].split(":")[1]
            # The bones of the game's people are far smaller or larger than a metre.
            SCALES[bone] = n.pop(0)
            BONES[bone] = [Vector(n[i:i + 3]) for i in (0, 3, 6, 9)]
        elif w[0] == "o":
            parts.append((w[1].split("_LOD")[0], [], [], total))
        elif w[0] == "v":
            parts[-1][1].append(Vector(map(float, w[1:4])))
            total += 1
        elif w[0] == "f":
            parts[-1][2].append([int(i) - 1 - parts[-1][3] for i in w[1:4]])
    for name, verts, faces, _ in parts:
        if name not in PARTS:
            PARTS[name] = (verts, faces)


def tree(*names):
    verts, faces = [], []
    for n in names:
        v, f = PARTS[n]
        faces += [[i + len(verts) for i in t] for t in f]
        verts += v
    return BVHTree.FromPolygons(verts, faces)


def outermost(bvh, start, way, limit):
    """The last surface on the way out from the inside."""
    far, at = None, 0.0
    while True:
        hit = bvh.ray_cast(start + way * at, way, limit - at)
        if hit[0] is None:
            return far
        far = (hit[0] - start).dot(way)
        at = far + 0.002
        if at >= limit:
            return far


def around(bvh, centre, axis, front, limit, count=44, smooth=2):
    """Points of a ring on the surface around an axis, starting in front, with the ways that lead outwards."""
    front = (front - axis * front.dot(axis)).normalized()
    side = axis.cross(front)
    ways = [(front * math.cos(a) + side * math.sin(a)) for a in (2 * math.pi * i / count for i in range(count))]
    far = [outermost(bvh, centre, w, limit) for w in ways]
    known = [f for f in far if f is not None]
    assert known, "nothing around " + str(centre)
    for i, f in enumerate(far):
        if f is None:
            k = next(k for k in range(1, count) if far[(i + k) % count] is not None or far[i - k] is not None)
            far[i] = far[(i + k) % count] if far[(i + k) % count] is not None else far[i - k]
    for _ in range(smooth):
        far = [max(far[i], (far[i - 1] + far[(i + 1) % count]) / 2) * 0.5 + (far[i - 1] + 2 * far[i] + far[(i + 1) % count]) / 8 for i in range(count)]
    return [centre + w * f for w, f in zip(ways, far)], ways


# ---- weights ----

def on(bone):
    return lambda p: [(bone, 1.0)]


def torso(p):
    """Between the bones of the back by height."""
    line = [("Hips", BONES["Hips"][0].y), ("Spine", BONES["Spine"][0].y + 0.03), ("Spine1", BONES["Spine1"][0].y + 0.05), ("Spine2", BONES["Spine2"][0].y + 0.06)]
    if p.y <= line[0][1]:
        return [("Hips", 1.0)]
    for (a, low), (b, high) in zip(line, line[1:]):
        if p.y < high:
            k = (p.y - low) / (high - low)
            return [(a, 1 - k), (b, k)]
    return [("Spine2", 1.0)]


# ---- shapes: every face is given so that (b - a) x (c - a) points outwards ----

def vertex(p, n, colour, weight):
    VERTS.append((Vector(p), Vector(n).normalized(), colour, weight(p)))
    return len(VERTS) - 1


def face(a, b, c):
    if len({a, b, c}) < 3:
        return
    pa, pb, pc = (VERTS[i][0] for i in (a, b, c))
    n = VERTS[a][1] + VERTS[b][1] + VERTS[c][1]
    FACES.append((a, b, c) if (pb - pa).cross(pc - pa).dot(n) >= 0 else (a, c, b))


def loft(rows, closed_row=True, closed_way=False):
    """Joins rows of vertices with as many each."""
    count = len(rows[0])
    for i in range(len(rows) if closed_way else len(rows) - 1):
        a, b = rows[i], rows[(i + 1) % len(rows)]
        for k in range(count if closed_row else count - 1):
            m = (k + 1) % count
            face(a[k], a[m], b[k])
            face(a[m], b[m], b[k])


def lock(points, wide, thick, out, weight, sides=6, dark=0.1, light=1.0, soft=0.0, middle=None):
    """A strand of hair that ends in a tip. soft bends its normals away from a middle, so that many read as one mass."""
    rows = []
    last = len(points) - 1
    for i, p in enumerate(points):
        t = i / last
        way = (points[min(i + 1, last)] - points[max(i - 1, 0)]).normalized()
        o = (out - way * out.dot(way)).normalized()
        s = way.cross(o)
        full = math.sin(math.pi * min(1.0, 0.32 + 0.68 * t) ** 1.15) ** 0.8 if t < 1 else 0.0
        shade = dark + (light - dark) * min(1.0, t * 1.35)
        row = []
        for k in range(sides):
            a = 2 * math.pi * k / sides
            n = s * math.cos(a) / wide + o * math.sin(a) / thick
            q = p + s * (math.cos(a) * wide * full) + o * (math.sin(a) * thick * full)
            n = n.normalized()
            if middle is not None:
                n = n * (1 - soft) + (q - middle).normalized() * soft
            # The groove between two strands is darker than the back of one.
            c = shade * (0.72 + 0.28 * max(0.0, math.sin(a)))
            row.append(vertex(q, n, round(39 * max(0.0, min(1.0, c))), weight))
        rows.append(row)
    loft(rows)


def bend(a, b, c, steps):
    return [a * (1 - t) ** 2 + b * (2 * t * (1 - t)) + c * t ** 2 for t in (i / steps for i in range(steps + 1))]


def fur(points, ways, wide, thick, weight, closed=True, gap=0.02, along=None):
    """A strip of fur: a round body with short tufts that lie across each other."""
    count = len(points)
    pairs = range(count) if closed else range(count - 1)
    sides, rows, frames = 10, [], []
    for i in range(count):
        before, after = (points[i - 1], points[(i + 1) % count]) if closed else (points[max(i - 1, 0)], points[min(i + 1, count - 1)])
        way = (after - before).normalized()
        o = (ways[i] - way * ways[i].dot(way)).normalized()
        frames.append((points[i], way, o, way.cross(o)))
        size = 1.0 + 0.1 * noise.noise(points[i] * 31)
        if not closed and i in (0, count - 1):
            size *= 0.55
        row = []
        for k in range(sides):
            a = 2 * math.pi * k / sides
            n = frames[-1][3] * math.cos(a) + o * math.sin(a)
            row.append(vertex(points[i] + frames[-1][3] * (math.cos(a) * wide * size) + o * (math.sin(a) * thick * size), n, 20, weight))
        rows.append(row)
    loft(rows, True, closed)
    for i in pairs:
        p, way, o, s = frames[i]
        q, way2, o2, s2 = frames[(i + 1) % count]
        length = (q - p).length
        for n in range(max(1, round(length / gap))):
            for ring in range(6):
                t = (n + random.random()) / max(1, round(length / gap))
                a = math.pi * (ring + random.uniform(0.15, 0.85)) / 6
                m, oo, ss, ww = p.lerp(q, t), o.lerp(o2, t).normalized(), s.lerp(s2, t).normalized(), way.lerp(way2, t).normalized()
                n0 = (ss * math.cos(a) + oo * math.sin(a)).normalized()
                root = m + ss * (math.cos(a) * wide * 0.8) + oo * (math.sin(a) * thick * 0.8)
                lean = (ww * random.uniform(-1, 1) + ss * math.cos(a) * 0.7 - UP * 0.35 + n0 * 0.75).normalized()
                size = min(wide, thick) * random.uniform(0.7, 1.1)
                tip = root + lean * size + n0 * size * 0.3
                lock([root, root.lerp(tip, 0.5) + n0 * size * 0.18, tip], size * 0.34, size * 0.22, n0, weight, 4, 0.55, random.uniform(0.86, 1.0), 0.8, root - n0 * size * 2)


def ball(at, size, weight, tufts):
    rows = []
    for i in range(9):
        a = math.pi * i / 8
        rows.append([])
        for k in range(12):
            b = 2 * math.pi * k / 12
            n = Vector((math.sin(a) * math.cos(b), math.cos(a), math.sin(a) * math.sin(b)))
            rows[-1].append(vertex(at + n * size, n, 22, weight))
    loft(rows)
    for i in range(tufts):
        y = 1 - 2 * (i + 0.5) / tufts
        b = i * 2.39996
        n = Vector((math.sqrt(1 - y * y) * math.cos(b), y, math.sqrt(1 - y * y) * math.sin(b)))
        root = at + n * size * 0.85
        tip = at + (n + Vector([random.uniform(-0.35, 0.35) for _ in range(3)]) - UP * 0.15).normalized() * size * random.uniform(1.3, 1.5)
        lock([root, root.lerp(tip, 0.5) + n * size * 0.08, tip], size * 0.26, size * 0.17, n, weight, 4, 0.55, random.uniform(0.88, 1.0), 0.8, at)


def band(points, ways, high, thick, look, edge, weight):
    """A flat belt around a closed ring."""
    rows = []
    for p, w in zip(points, ways):
        row = []
        for up, out, n, c in ((-1, -0.3, -UP, edge), (-1, 0.75, w - UP, edge), (-0.78, 1, w, look), (0.78, 1, w, look), (1, 0.75, w + UP, edge), (1, -0.3, UP, edge)):
            row.append(vertex(p + UP * (up * high / 2) + w * (out * thick), n, LOOK[c], weight))
        rows.append(row)
    loft(rows, False, True)


def block(at, x, y, z, half, look, weight, soft=0.3):
    """A box with rounded shading."""
    for axis in range(3):
        for sign in (-1, 1):
            ways = [x, y, z]
            n = ways[axis] * sign
            a, b = ways[(axis + 1) % 3] * half[(axis + 1) % 3], ways[(axis + 2) % 3] * half[(axis + 2) % 3]
            corners = [vertex(at + n * half[axis] + a * i + b * k, n + (a.normalized() * i + b.normalized() * k) * soft, LOOK[look], weight) for i, k in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            face(*corners[:3])
            face(corners[0], corners[2], corners[3])


# ---- Santa ----

def coat():
    body = tree("Jacket", "Body")
    jacket = PARTS["Jacket"][0]
    hem = min(v.y for v in jacket)
    front = Vector((0, 0, 1))
    hips = BONES["Hips"][0]

    points, ways = around(body, Vector((0, hem + 0.03, hips.z + 0.01)), UP, front, 0.42, 48)
    fur(points, ways, 0.04, 0.034, torso)

    # Up the middle, where the coat is open.
    top = BONES["Neck"][0].y - 0.015
    points, ways, y = [], [], hem + 0.05
    while y < top:
        far = max(filter(None, [outermost(body, Vector((x, y, 0.02)), front, 0.45) for x in (-0.03, 0, 0.03)]), default=None)
        if far:
            points.append(Vector((0, y, 0.02 + far + 0.004)))
        y += 0.022
    for _ in range(2):
        points = [points[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(points, points[1:], points[2:])] + [points[-1]]
    for i, p in enumerate(points):
        way = points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]
        ways.append(Vector((0, -way.z, way.y)).normalized())
    fur(points, ways, 0.036, 0.02, torso, False)

    # The belt lies over the strip, on the widest part of the belly.
    height = hem + (BONES["Spine2"][0].y - hem) * 0.4
    ring, out = around(body, Vector((0, height, hips.z + 0.01)), UP, front, 0.42, 64, 3)
    ring = [p + w * (0.004 + 0.024 * max(0.0, 1 - (abs(p.x) / 0.085) ** 2) * (w.z > 0)) for p, w in zip(ring, out)]
    band(ring, out, 0.066, 0.009, "leather", "edge", torso)
    p, z = ring[0], out[0]
    x, at = UP.cross(z), p + z * 0.014
    for side in (-1, 1):
        block(at + x * (0.044 * side), x, UP, z, (0.009, 0.05, 0.008), "gold", torso)
        block(at + UP * (0.041 * side), x, UP, z, (0.05, 0.009, 0.008), "gold", torso)
    block(at + x * 0.012 + z * 0.003, x, UP, z, (0.034, 0.006, 0.006), "gold", torso)

    neck = BONES["Neck"]
    axis = (neck[2] * 0.4 + UP * 0.6).normalized()
    points, ways = around(body, neck[0] + axis * 0.0 + Vector((0, 0, 0.01)), axis, front, 0.15, 30, 4)
    points = [p + w * 0.004 - UP * (0.03 * max(0.0, w.z)) for p, w in zip(points, ways)]
    fur(points, ways, 0.036, 0.03, on("Spine2"))


def cuffs():
    jacket = PARTS["Jacket"][0]
    sleeves, boots = tree("Jacket", "Body"), tree("Boots", "Body")
    for side in ("Left", "Right"):
        start, hand = BONES[side + "ForeArm"][0], BONES[side + "Hand"][0]
        axis = (hand - start).normalized()
        near = [(v - start).dot(axis) for v in jacket if (v - start - axis * (v - start).dot(axis)).length < 0.09]
        end = max(d for d in near if d < (hand - start).length + 0.06)
        points, ways = around(sleeves, start + axis * (end - 0.022), axis, UP, 0.11, 22)
        fur(points, ways, 0.03, 0.022, on(side + "ForeArm"))

        knee, foot = BONES[side + "Leg"][0], BONES[side + "Foot"][0]
        axis = (foot - knee).normalized()
        near = [(v - knee).dot(axis) for v in PARTS["Boots"][0] if (v - knee - axis * (v - knee).dot(axis)).length < 0.12]
        points, ways = around(boots, knee + axis * (min(near) + 0.01), axis, Vector((0, 0, 1)), 0.13, 24)
        fur(points, ways, 0.032, 0.024, on(side + "Leg"))


def head():
    at, right, up, ahead = BONES["Head"]
    frame = Matrix((right, up, ahead)).transposed()
    local = lambda p: Vector(((p - at).dot(right), (p - at).dot(up), (p - at).dot(ahead)))
    world = lambda p: at + frame @ Vector(p)
    skull = tree("Body", "Face")
    weight = on("Head")

    # The rim of the hat, as the lowest point in every direction.
    hat = [local(v) for v in PARTS["Hat"][0]]
    # The ball at the end of the hat hangs lower than its rim is high.
    rim = {}
    for v in hat:
        a = round(math.atan2(v.x, v.z) / (2 * math.pi) * 28) % 28
        if math.hypot(v.x, v.z) > 0.09 and (a not in rim or v.y < rim[a].y):
            rim[a] = v
    keys = sorted(rim)
    points = [rim[k] for k in keys]
    for _ in range(3):
        points = [(points[i - 1] + points[i] * 2 + points[(i + 1) % len(points)]) / 4 for i in range(len(points))]
    ways = [Vector((p.x, 0, p.z)).normalized() for p in points]
    # Low at the sides, where the rim would show below it, and high in front, where it would cover the eyebrows.
    points = [p + w * 0.012 + Vector((0, 0.006 + 0.012 * max(0.0, w.z), 0)) for p, w in zip(points, ways)]
    fur([world(p) for p in points], [frame @ w for w in ways], 0.036, 0.024, weight, gap=0.018)

    end = max(hat, key=lambda v: abs(v.x) + v.y * 0.2 if v.x * TIPSIDE > 0.09 and v.y > 0.22 else -1)
    lump = [v for v in hat if (v - end).length < 0.06]
    middle = sum(lump, Vector()) / len(lump)
    ball(world(middle), 0.036, weight, 60)

    # ---- beard ----
    def skin(a, y):
        """A place on the face: a is the way round from the nose, y the height."""
        way = frame @ Vector((math.sin(a), 0, math.cos(a)))
        far = outermost(skull, world((0, max(y, 0.012), 0.015)), way, 0.2) or 0.1
        return Vector((math.sin(a) * far, y, 0.015 + math.cos(a) * far))

    inside = world((0, -0.03, 0.03))
    rows = 4
    for row in range(rows):
        k = row / (rows - 1)
        count = 15 - row % 2
        for i in range(count):
            s = (i / (count - 1) * 2 - 1) * (1.0 - 0.1 * k)
            a = s * math.radians(84)
            edge = abs(s) ** 2.2
            # The lowest row starts under the chin, the top one along mouth and cheeks.
            root = skin(a, -0.012 + 0.03 * k + (0.05 + 0.045 * k) * edge)
            fall = (0.215 - 0.09 * k) * (1 - 0.62 * abs(s) ** 1.6) * random.uniform(0.88, 1.1)
            out = Vector((math.sin(a), 0, math.cos(a)))
            tip = Vector((root.x * (0.66 + 0.2 * k), root.y - fall, root.z * 0.8 + 0.02 + 0.03 * k))
            push = root + out * (0.035 + 0.022 * k) - Vector((0, fall * 0.42, 0))
            path = bend(root - out * 0.006, push, tip, 8)
            wave, turn = random.uniform(0.004, 0.009), random.uniform(0, 6)
            side = Vector((math.cos(a), 0, -math.sin(a)))
            path = [p + side * (wave * math.sin(turn + 5 * j / 7) * j / 7) for j, p in enumerate(path)]
            lock([world(p) for p in path], random.uniform(0.019, 0.025), 0.015, frame @ out, weight, 6, 0.12 + 0.2 * k, random.uniform(0.86, 1.0), 0.45, inside)

    # ---- hair: from under the hat down the back of the head ----
    for row in range(3):
        k = row / 2
        count = 13 - row % 2
        for i in range(count):
            a = math.radians(92 + 176 * i / (count - 1))
            root = skin(a, 0.155 - 0.06 * k)
            out = Vector((math.sin(a), 0, math.cos(a)))
            fall = (0.2 - 0.045 * k) * random.uniform(0.85, 1.1)
            path = bend(root - out * 0.004, root + out * (0.03 - 0.006 * k) - Vector((0, fall * 0.5, 0)), root - out * 0.012 - Vector((0, fall, 0)), 6)
            lock([world(p) for p in path], random.uniform(0.021, 0.027), 0.013, frame @ out, weight, 6, 0.25, random.uniform(0.84, 0.98), 0.4, inside)

    # ---- moustache: from under the nose out to the cheeks, the ends turned up ----
    for side in (-1, 1):
        for n, (rise, reach, wide) in enumerate(((0.0, 1.0, 0.017), (0.012, 0.86, 0.015), (-0.01, 0.8, 0.014))):
            path = []
            for j in range(9):
                t = j / 8
                a = side * (0.03 + 0.86 * reach * t)
                y = 0.064 + rise * (1 - t) - 0.034 * math.sin(math.pi * min(1, t * 0.8)) + 0.03 * max(0, t - 0.62) / 0.38
                p = skin(a, y)
                path.append(p + Vector((math.sin(a), 0, math.cos(a))) * (0.012 + 0.012 * math.sin(math.pi * t) + 0.004 * (2 - n)))
            lock([world(p) for p in path], wide, 0.014, frame @ Vector((side * 0.35, 0.1, 1)).normalized(), weight, 7, 0.55, 1.0, 0.25, inside)


    # ---- eyebrows: high arches whose outer ends hang down, for a kind face ----
    for side in (-1, 1):
        for i in range(9):
            t = i / 8
            a = side * (0.1 + 0.5 * t)
            out = Vector((math.sin(a), 0, math.cos(a)))
            p = skin(a, 0.142 + 0.012 * math.sin(math.pi * min(1, t * 1.25)) - 0.014 * t)
            side_way = Vector((math.cos(a), 0, -math.sin(a))) * side
            length = random.uniform(0.024, 0.03)
            path = bend(p, p + out * 0.014 + side_way * length * 0.5 + Vector((0, 0.008, 0)), p + out * 0.008 + side_way * length - Vector((0, 0.006 + 0.008 * t, 0)), 4)
            lock([world(q) for q in path], 0.0085, 0.008, frame @ out, weight, 5, 0.6, 1.0, 0.3, inside)


# ---- file and pictures ----

def pack(path):
    names = sorted({b for v in VERTS for b, _ in v[3]})
    out = bytearray(b"WCF1")
    for c in PALETTE:
        out += struct.pack("<3B", *[round(255 * v) for v in c])
    out += struct.pack("<B", len(names))
    for n in names:
        at, *axes = BONES[n]
        out += struct.pack("<B", len(n)) + n.encode()
        for x in axes:
            out += struct.pack("<4f", *(x / SCALES[n]), -x.dot(at) / SCALES[n])
    assert len(VERTS) < 65536
    out += struct.pack("<HI", len(VERTS), len(FACES) * 3)
    for p, n, c, w in VERTS:
        w = sorted(w, key=lambda x: -x[1])[:4]
        shares = [round(255 * s) for _, s in w]
        shares[0] += 255 - sum(shares)
        w = [names.index(b) for b, _ in w]
        w += [0] * (4 - len(w))
        shares += [0] * (4 - len(shares))
        out += struct.pack("<3h3b9B", *[round(x * 10000) for x in p], *[round(x * 127) for x in n], c, *w, *shares)
    for f in FACES:
        out += struct.pack("<3H", *f)
    path.write_bytes(out)
    print(f"PACKED {path.name} {len(out) // 1024} KB, {len(VERTS)} vertices, {len(FACES)} triangles, bones {names}")


def pictures(folder):
    folder.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = scene.render.resolution_y = 1000
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("sky")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.3, 0.36, 0.48, 1)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.rotation_euler = 2.4, (math.radians(48), 0, math.radians(150))
    scene.collection.objects.link(sun)
    linear = lambda c: tuple(v / 12.92 if v < 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)

    def show(name, verts, faces, colours, normals=None):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([(p.x, p.z, p.y) for p in verts], [], [f[::-1] for f in faces])
        mesh.update()
        for p in mesh.polygons:
            p.use_smooth = True
        layer = mesh.color_attributes.new("c", "FLOAT_COLOR", "POINT")
        for i in range(len(verts)):
            layer.data[i].color = (*linear(colours if isinstance(colours, tuple) else colours[i]), 1)
        if normals:
            mesh.normals_split_custom_set_from_vertices([(n.x, n.z, n.y) for n in normals])
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        node = m.node_tree.nodes.new("ShaderNodeVertexColor")
        node.layer_name = "c"
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Roughness"].default_value = 0.8
        m.node_tree.links.new(node.outputs[0], b.inputs["Base Color"])
        mesh.materials.append(m)
        scene.collection.objects.link(bpy.data.objects.new(name, mesh))

    tint = {"Hat": (0.7, 0.06, 0.07), "Jacket": (0.7, 0.06, 0.07), "Body": (0.68, 0.07, 0.08), "Boots": (0.09, 0.08, 0.08), "Face": (0.9, 0.68, 0.58), "Glasses": (0.9, 0.7, 0.3), "Pupil": (0, 0, 0)}
    for name, (verts, faces) in PARTS.items():
        if name in tint:
            show(name, verts, faces, tint[name])
    show("suit", [v[0] for v in VERTS], FACES, [PALETTE[v[2]] for v in VERTS], [v[1] for v in VERTS])
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    h = BONES["Head"]
    face = h[0] + h[2] * 0.08
    look = lambda right, up, ahead: face + h[1] * right + h[2] * up + h[3] * ahead
    for name, eye, target, lens in (("face", look(0.25, 0.05, 1.1), face, 62), ("profile", look(1.1, 0.05, 0.3), face, 62),
                                    ("front", Vector((0.5, 0.75, 2.3)), Vector((0, 0.3, 0.1)), 50), ("side", Vector((2.3, 0.7, 0.5)), Vector((0, 0.25, 0.15)), 50), ("back", Vector((-1.2, 0.9, -2)), Vector((0, 0.35, 0.05)), 50)):
        eye, target = Vector((eye.x, eye.z, eye.y)), Vector((target.x, target.z, target.y))
        cam.location, cam.data.lens = eye, lens
        cam.rotation_euler = (target - eye).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / (name + ".png"))
        bpy.ops.render.render(write_still=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
read(ARGS[0])
hat_x = [(v - BONES["Head"][0]).dot(BONES["Head"][1]) for v in PARTS["Hat"][0] if (v - BONES["Head"][0]).dot(BONES["Head"][2]) > 0.24]
# The hat falls to one side, its ball is there.
TIPSIDE = 1 if max(hat_x) > -min(hat_x) else -1
coat()
cuffs()
head()
pack(HERE / "suit.bin")
if len(ARGS) > 1:
    pictures(pathlib.Path(ARGS[1]))
