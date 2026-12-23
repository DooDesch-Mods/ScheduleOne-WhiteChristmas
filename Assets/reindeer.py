"""Models the reindeer, paints their fur, writes their gallop and packs it all into Assets/reindeer.bin.

usage: blender --background --factory-startup --python-exit-code 1 --python Assets/reindeer.py [-- <picture folder> [only]]
With "only" the packed file is drawn as it is.

Blender's axes while modelling: x right, y forward, z up, the hooves stand on z = 0. The file holds the game's: x right,
y up, z forward. The body is a distance field of muscles and locks of fur, melted together and turned into a mesh; the
harness is laid onto its surface. The pictures are drawn from the packed file, posed the way the game does it.

reindeer.bin, little endian: "WCR1"; length and bytes of a JPEG; bone count, per bone: name, parent (int8), pivot (3 floats);
frame count, bob and surge per frame (2 floats), then per frame and bone the turn around x in degrees (float);
mesh count, per mesh: name, metres per step, middle, vertex count, submesh count with their index counts, vertices
(3 x int16 place, 3 x int8 normal, 2 x uint16 uv, 4 x uint8 bone, 4 x uint8 weight) and indices (uint16).
"""
import math
import pathlib
import struct
import sys

import bpy
import numpy as np
import openvdb
from mathutils import Matrix, Vector, kdtree

HERE = pathlib.Path(__file__).resolve().parent
FILE = HERE / "reindeer.bin"
VOXEL, PIXELS = 0.006, 1024
RANDOM = np.random.default_rng(24)
FUR, ANTLER, CLOTH, LEATHER, COLLAR, HOOF, EYE, GOLD = range(8)
SHINY = {EYE, GOLD}

# ---- skeleton ----

BONES = [("body", -1, (0, -0.05, 1.0)), ("hips", 0, (0, -0.2, 1.04)), ("chest", 0, (0, 0.12, 1.04)), ("neck", 2, (0, 0.48, 1.12)), ("head", 3, (0, 0.77, 1.45)),
         ("ear-right", 4, (0.075, 0.76, 1.55)), ("ear-left", 4, (-0.075, 0.76, 1.55)), ("tail", 1, (0, -0.72, 1.1))]
for side, x in (("right", 1), ("left", -1)):
    first = len(BONES)
    BONES += [(f"fore-{side}-upper", 2, (0.11 * x, 0.41, 0.99)), (f"fore-{side}-lower", first, (0.12 * x, 0.32, 0.77)),
              (f"fore-{side}-cannon", first + 1, (0.11 * x, 0.37, 0.47)), (f"fore-{side}-hoof", first + 2, (0.11 * x, 0.37, 0.15))]
for side, x in (("right", 1), ("left", -1)):
    first = len(BONES)
    BONES += [(f"hind-{side}-upper", 1, (0.11 * x, -0.48, 1.0)), (f"hind-{side}-lower", first, (0.125 * x, -0.37, 0.75)),
              (f"hind-{side}-cannon", first + 1, (0.115 * x, -0.61, 0.52)), (f"hind-{side}-hoof", first + 2, (0.115 * x, -0.575, 0.15))]
BONE = {b[0]: i for i, b in enumerate(BONES)}

# ---- the shape: chains of round cones ----

EYES = np.array([[0.069, 0.885, 1.527], [-0.069, 0.885, 1.527]])
EYE_SIZE = 0.032
# The head is a little large for the body, that reads better from the street.
HEAD_MORE = 0.13


class Shape:
    """A chain of points (x, y, z, radius), squashed by the scale, that belongs to a bone and melts into the rest over k."""

    def __init__(self, bone, points, k=0.05, scale=(1, 1, 1), cut=False):
        self.bone, self.k, self.cut = bone, k, cut
        self.scale = np.array(scale, np.float32)
        self.points = np.array(points, np.float32)

    def distance(self, p):
        best = None
        q = p / self.scale
        for a, b in zip(self.points, self.points[1:] if len(self.points) > 1 else self.points):
            pa, ba = a[:3] / self.scale, (b[:3] - a[:3]) / self.scale
            along = np.clip(((q - pa) @ ba) / max(1e-9, float(ba @ ba)), 0, 1)
            off = q - pa - along[..., None] * ba
            length = np.sqrt((off * off).sum(-1)) + 1e-9
            real = np.sqrt(((off * self.scale) ** 2).sum(-1))
            d = (length - (a[3] + (b[3] - a[3]) * along)) * np.where(real > 1e-6, real / length, self.scale.min())
            best = d if best is None else melt(best, d, 0.015)
        return best

    def bounds(self, pad):
        r = self.points[:, 3:4] * self.scale
        return (self.points[:, :3] - r).min(0) - pad, (self.points[:, :3] + r).max(0) + pad


def melt(a, b, k):
    h = np.maximum(k - np.abs(a - b), 0) / k
    return np.minimum(a, b) - h * h * k * 0.25


def pair(bone, points, **more):
    """The same on both sides; a bone name with * takes right and left."""
    return [Shape(bone.replace("*", s), [(p[0] * x, *p[1:]) for p in points], **more) for s, x in (("right", 1), ("left", -1))]


def muscles():
    s = [Shape("body", [(0, -0.3, 1.0, 0.24), (0, 0.0, 0.985, 0.255), (0, 0.18, 0.985, 0.25)], scale=(0.86, 1, 1)),
         Shape("hips", [(0, -0.3, 1.02, 0.225), (0, -0.52, 1.03, 0.2), (0, -0.62, 1.03, 0.15)], k=0.08, scale=(0.9, 1, 1)),
         Shape("chest", [(0, 0.18, 1.0, 0.245), (0, 0.4, 1.02, 0.215), (0, 0.52, 0.99, 0.14)], k=0.08, scale=(0.86, 1, 1)),
         Shape("chest", [(0, 0.16, 1.16, 0.09), (0, 0.36, 1.2, 0.105)], k=0.1),
         Shape("neck", [(0, 0.44, 1.1, 0.185), (0, 0.6, 1.23, 0.142), (0, 0.74, 1.4, 0.105)], k=0.09, scale=(0.78, 1, 1)),
         # Skull, bridge of the nose, muzzle and jaw.
         Shape("head", [(0, 0.79, 1.485, 0.09), (0, 0.88, 1.495, 0.083)], k=0.05, scale=(0.92, 1, 1)),
         Shape("head", [(0, 0.88, 1.485, 0.068), (0, 1.0, 1.437, 0.052), (0, 1.13, 1.392, 0.05)], k=0.045, scale=(0.95, 1, 1)),
         Shape("head", [(0, 0.82, 1.42, 0.062), (0, 0.96, 1.39, 0.044), (0, 1.115, 1.355, 0.034)], k=0.035),
         Shape("head", [(0, 1.135, 1.39, 0.052), (0, 1.16, 1.385, 0.048)], k=0.03, scale=(1.18, 1, 0.95)),
         Shape("tail", [(0, -0.72, 1.1, 0.05), (0, -0.8, 1.08, 0.056), (0, -0.85, 1.0, 0.046), (0, -0.865, 0.92, 0.014)], k=0.04, scale=(0.9, 1, 1))]
    s += pair("head", [(0.04, 0.85, 1.45, 0.056), (0.034, 0.95, 1.425, 0.035)], k=0.04)
    # Brow above the eye, lids around it.
    s += pair("head", [(0.052, 0.83, 1.564, 0.024), (0.066, 0.885, 1.566, 0.018), (0.058, 0.935, 1.536, 0.014)], k=0.025)
    s += pair("head", [(0.063, 0.885, 1.527, 0.038)], k=0.018)
    # Where the antlers grow.
    s += pair("head", [(0.045, 0.79, 1.55, 0.03), (0.055, 0.775, 1.59, 0.028)], k=0.03)
    s += pair("ear-*", [(0.07, 0.755, 1.535, 0.026), (0.12, 0.74, 1.553, 0.042), (0.18, 0.725, 1.56, 0.045), (0.235, 0.71, 1.558, 0.026), (0.268, 0.7, 1.556, 0.008)], k=0.02, scale=(1, 0.5, 1))
    s += pair("fore-*-upper", [(0.095, 0.43, 1.05, 0.125), (0.115, 0.4, 0.9, 0.11), (0.12, 0.33, 0.77, 0.078)], k=0.07, scale=(0.75, 1, 1))
    s += pair("fore-*-lower", [(0.12, 0.33, 0.78, 0.08), (0.115, 0.355, 0.62, 0.055), (0.11, 0.37, 0.48, 0.045)], k=0.045)
    s += pair("fore-*-cannon", [(0.11, 0.375, 0.47, 0.047), (0.11, 0.37, 0.36, 0.034), (0.11, 0.37, 0.16, 0.036)], k=0.03)
    s += pair("fore-*-hoof", [(0.11, 0.37, 0.15, 0.042), (0.11, 0.39, 0.095, 0.043)], k=0.03)
    s += pair("hind-*-upper", [(0.095, -0.5, 1.03, 0.165), (0.115, -0.46, 0.88, 0.145), (0.125, -0.4, 0.75, 0.098)], k=0.07, scale=(0.72, 1, 1))
    s += pair("hind-*-lower", [(0.125, -0.4, 0.76, 0.098), (0.12, -0.52, 0.62, 0.062), (0.115, -0.61, 0.53, 0.044)], k=0.05, scale=(0.9, 1, 1))
    s += pair("hind-*-lower", [(0.117, -0.5, 0.74, 0.05), (0.115, -0.645, 0.555, 0.027)], k=0.04)
    s += pair("hind-*-cannon", [(0.115, -0.615, 0.52, 0.046), (0.115, -0.6, 0.38, 0.036), (0.115, -0.575, 0.16, 0.037)], k=0.03)
    s += pair("hind-*-hoof", [(0.115, -0.575, 0.15, 0.043), (0.115, -0.555, 0.095, 0.044)], k=0.03)
    # Two broad claws and the small ones behind.
    for bone, x, y in (("fore-*-hoof", 0.11, 0.41), ("hind-*-hoof", 0.115, -0.535)):
        for dx in (-0.026, 0.026):
            s += pair(bone, [(x + dx * 0.8, y - 0.015, 0.072, 0.033), (x + dx, y + 0.035, 0.03, 0.03), (x + dx * 0.8, y + 0.07, 0.014, 0.015)], k=0.006)
            s += pair(bone, [(x + dx * 0.9, y - 0.062, 0.085, 0.015), (x + dx, y - 0.075, 0.06, 0.009)], k=0.008)
    return s


def locks():
    """The mane below the neck, the ruff behind the jaw, tail, belly and the tufts above the hooves."""
    out = []

    def lock(bone, at, way, long, thick, k=0.014):
        at, way = np.array(at, float), np.array(way, float)
        way /= np.linalg.norm(way)
        sag = at + way * long * 0.55 + np.array([0, 0.012, 0])
        out.append(Shape(bone, [(*at, thick), (*sag, thick * 0.8), (*(at + way * long + np.array([0, -0.02, -0.012])), thick * 0.12)], k=k))

    # Down the throat: rows across, each hangs over the next.
    rows = 6
    for r in range(rows):
        t = r / (rows - 1)
        middle = np.array([0, 0.815 - 0.27 * t, 1.36 - 0.4 * t])
        half, across = 0.055 + 0.075 * t, 5 if r % 2 else 4
        for c in range(across):
            u = (c / (across - 1) - 0.5) * 2 + RANDOM.uniform(-0.12, 0.12)
            at = middle + np.array([u * half, -0.1 * abs(u) ** 1.7 - 0.01, 0.03 * abs(u)])
            lock("neck" if t < 0.6 else "chest", at, (0.2 * u + RANDOM.uniform(-0.07, 0.07), 0.05 - 0.3 * abs(u), -1),
                 (0.2 + 0.08 * math.sin(math.pi * t)) * RANDOM.uniform(0.9, 1.12), 0.036 + 0.01 * t, 0.012)
    for x in (1, -1):
        for i in range(5):
            t = i / 4
            lock("neck", (x * (0.085 + 0.03 * t), 0.72 - 0.16 * t, 1.33 - 0.13 * t), (x * 0.25, -0.45 + RANDOM.uniform(-0.15, 0.1), -1), 0.13 + 0.04 * t, 0.026, 0.022)
        for i in range(3):
            lock("head", (x * (0.066 - 0.008 * i), 0.8 - 0.012 * i, 1.445 - 0.03 * i), (x * 0.5, -0.7, -0.75), 0.075, 0.02)
        for bone, px, py, pz in ((f"fore-{'right' if x > 0 else 'left'}-hoof", 0.11, 0.345, 0.15), (f"hind-{'right' if x > 0 else 'left'}-hoof", 0.115, -0.602, 0.15)):
            for dx in (-0.018, 0.018):
                lock(bone, (x * px + dx, py, pz), (dx * 8, -0.35, -1), 0.07, 0.019)
        side = "right" if x > 0 else "left"
        # Feathers behind the elbow and the thigh lie close.
        lock(f"hind-{side}-upper", (x * 0.11, -0.56, 0.86), (0, -0.15, -1), 0.17, 0.036, 0.045)
        lock(f"fore-{side}-upper", (x * 0.125, 0.29, 0.82), (0, -0.12, -1), 0.13, 0.03, 0.04)
    return out


def carved():
    """What is cut out: the slit between the lids, the shells of the ears, nostrils and mouth."""
    s = pair("head", [(0.104, 0.868, 1.521, 0.021), (0.104, 0.903, 1.521, 0.021)], k=0.008, scale=(1.6, 1.0, 0.95), cut=True)
    s += pair("head", [(0.028, 1.198, 1.4, 0.0105), (0.04, 1.183, 1.404, 0.008)], k=0.008, cut=True)
    s += pair("head", [(0.0, 1.21, 1.366, 0.0045), (0.036, 1.186, 1.36, 0.0045), (0.055, 1.12, 1.366, 0.0045), (0.054, 1.06, 1.388, 0.003)], k=0.006, cut=True)
    s += pair("ear-*", [(0.115, 0.768, 1.555, 0.02), (0.175, 0.756, 1.56, 0.03), (0.225, 0.735, 1.558, 0.012)], k=0.012, scale=(1, 0.55, 1), cut=True)
    return s


def antlers():
    s = []

    def tine(*points, k=0.022):
        s.append(Shape("head", points, k=k))

    tine((0.052, 0.782, 1.565, 0.026), (0.06, 0.765, 1.61, 0.0235), (0.095, 0.68, 1.74, 0.0215), (0.19, 0.565, 1.9, 0.0205), (0.3, 0.52, 2.06, 0.019), (0.345, 0.6, 2.22, 0.0165), (0.3, 0.73, 2.34, 0.0125), (0.235, 0.815, 2.42, 0.006))
    # The brow tine ends in a small shovel over the face.
    tine((0.062, 0.76, 1.63, 0.019), (0.062, 0.88, 1.675, 0.016), (0.045, 0.965, 1.73, 0.0145))
    tine((0.045, 0.965, 1.73, 0.0145), (0.035, 1.03, 1.725, 0.006))
    tine((0.045, 0.955, 1.725, 0.0145), (0.032, 1.025, 1.785, 0.006))
    tine((0.047, 0.935, 1.715, 0.014), (0.04, 0.97, 1.825, 0.006))
    # The second tine with a fork of three.
    tine((0.115, 0.655, 1.775, 0.018), (0.18, 0.78, 1.85, 0.016), (0.19, 0.87, 1.93, 0.014))
    tine((0.19, 0.865, 1.925, 0.013), (0.17, 0.965, 1.96, 0.006))
    tine((0.19, 0.865, 1.925, 0.013), (0.205, 0.925, 2.04, 0.006))
    tine((0.185, 0.81, 1.875, 0.013), (0.25, 0.85, 1.975, 0.006))
    # One to the back, and the crown.
    tine((0.29, 0.522, 2.04, 0.016), (0.355, 0.43, 2.1, 0.011), (0.375, 0.4, 2.17, 0.005))
    tine((0.335, 0.575, 2.18, 0.015), (0.41, 0.555, 2.29, 0.011), (0.42, 0.575, 2.38, 0.005))
    tine((0.33, 0.66, 2.285, 0.0135), (0.385, 0.68, 2.39, 0.01), (0.38, 0.72, 2.47, 0.005))
    tine((0.28, 0.76, 2.37, 0.011), (0.295, 0.84, 2.45, 0.005))
    return s


class Field:
    """Distances on a lattice."""

    def __init__(self, shapes, low, high, step):
        self.low, self.step = np.array(low, np.float32), step
        self.size = np.ceil((np.array(high) - self.low) / step).astype(int) + 1
        self.d = np.full(self.size, 0.2, np.float32)
        for s in shapes:
            a, b = s.bounds(0.02 if s.cut else 0.11)
            i = np.clip(np.floor((a - self.low) / step).astype(int), 0, self.size - 1)
            j = np.clip(np.ceil((b - self.low) / step).astype(int) + 1, 1, self.size)
            box = tuple(slice(p, q) for p, q in zip(i, j))
            axes = [self.low[n] + step * np.arange(i[n], j[n], dtype=np.float32) for n in range(3)]
            p = np.stack(np.meshgrid(*axes, indexing="ij"), -1)
            d = s.distance(p)
            self.d[box] = -melt(-self.d[box], d, s.k) if s.cut else melt(self.d[box], d, s.k)

    def at(self, p):
        q = np.clip((p - self.low) / self.step, 0, self.size - 1.001)
        i = q.astype(int)
        f = q - i
        out = np.zeros(len(p), np.float32)
        for c in range(8):
            o = np.array([c & 1, c >> 1 & 1, c >> 2])
            w = np.prod(np.where(o, f, 1 - f), -1)
            n = np.minimum(i + o, self.size - 1)
            out += w * self.d[n[:, 0], n[:, 1], n[:, 2]]
        return out

    def normal(self, p, h=0.006):
        g = np.stack([self.at(p + h * e) - self.at(p - h * e) for e in np.eye(3)], -1)
        return g / (np.linalg.norm(g, axis=-1, keepdims=True) + 1e-9)

    def mesh(self, name, triangles, keep=None):
        grid = openvdb.FloatGrid(0.2)
        grid.copyFromArray(self.d)
        points, quads = grid.convertToQuads(0.0)
        points = points * self.step + self.low
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(points.tolist(), [], quads[:, ::-1].tolist())
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        # OpenVDB may hand out either winding.
        f = quads[: 2000]
        n = np.cross(points[f[:, 1]] - points[f[:, 0]], points[f[:, 2]] - points[f[:, 0]])
        if (n * self.normal(points[f[:, 0]])).sum() > 0:
            mesh.flip_normals()
        dec = obj.modifiers.new("fewer", "DECIMATE")
        dec.ratio, dec.use_collapse_triangulate = triangles / (2 * len(quads)), True
        if keep is not None:
            group = obj.vertex_groups.new(name="keep")
            level = np.round(keep(points), 1)
            for w in np.unique(level):
                if w > 0:
                    group.add(np.nonzero(level == w)[0].tolist(), float(w), "REPLACE")
            dec.vertex_group, dec.invert_vertex_group, dec.vertex_group_factor = "keep", True, 1.0
        bpy.context.view_layer.update()
        done = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        bpy.data.objects.remove(obj)
        done.calc_loop_triangles()
        v = np.array([p.co for p in done.vertices], np.float32)
        t = np.array([p.vertices for p in done.loop_triangles], np.int32)
        print(f"FIELD {name}: {len(quads)} quads to {len(t)} triangles")
        return v, t


# ---- pieces: vertices, triangles, look, a place on the piece for the paint, normals or None ----

PIECES = []


def piece(v, t, look, place=None, n=None):
    PIECES.append((np.array(v, np.float32), np.array(t, np.int32), look, np.zeros((len(v), 2), np.float32) if place is None else np.array(place, np.float32), n))


def sheet(rows, look, place, closed=False):
    """Quads through rows of points; closed joins the last row to the first."""
    r, c = len(rows), len(rows[0])
    v = np.array(rows, np.float32).reshape(-1, 3)
    t = []
    for i in range(r if closed else r - 1):
        for k in range(c - 1):
            a, b = i * c + k, (i + 1) % r * c + k
            t += [(a, a + 1, b + 1), (a, b + 1, b)]
    piece(v, t, look, np.array(place, np.float32).reshape(-1, 2))
    return v


def outward(body, centre, ways):
    """How far the skin is from a point inside, in each direction."""
    s = np.arange(0.02, 0.5, 0.004, dtype=np.float32)
    p = centre + ways[:, None, :] * s[None, :, None]
    d = body.at(p.reshape(-1, 3)).reshape(len(ways), -1)
    first = np.argmax(d > 0, axis=1)
    return s[first]


def loosen(r, closed=True):
    """A strap spans the hollows."""
    for _ in range(3):
        around = np.stack([np.roll(r, 1), np.roll(r, -1)]).mean(0)
        if not closed:
            around[0], around[-1] = r[0], r[-1]
        r = np.maximum(r, around)
    return r


def strap(body, centre, up, side, width, thick, look, count=36, lift=0.004, span=None):
    """A band on the skin around a point; up and side span its plane. Returns the middle line and the ways outward."""
    centre, up, side = (np.array(v, np.float32) for v in (centre, up, side))
    up /= np.linalg.norm(up)
    side /= np.linalg.norm(side)
    across = np.cross(side, up)
    a = np.linspace(0, 2 * math.pi, count, endpoint=False) if span is None else np.radians(np.linspace(span[0], span[1], count))
    ways = np.cos(a)[:, None] * up + np.sin(a)[:, None] * side
    ways = ways.astype(np.float32)
    lines = [centre + across * width * o + ways * loosen(outward(body, centre + across * width * o, ways), span is None)[:, None] for o in (-0.5, 0, 0.5)]
    low, high = lines[0], lines[2]
    middle = np.where((np.linalg.norm(lines[1] - centre, axis=1) > np.linalg.norm((low + high) / 2 - centre, axis=1))[:, None], lines[1], (low + high) / 2)
    profile = [(low, -0.012), (low, lift + thick * 0.6), (low * 0.72 + high * 0.28, lift + thick), (low * 0.28 + high * 0.72, lift + thick), (high, lift + thick * 0.6), (high, -0.012)]
    rows = np.stack([base + ways * up_ for base, up_ in profile], 1)
    place = [[(i / count, k) for k in (0, 0.02, 0.28, 0.72, 0.98, 1)] for i in range(count)]
    sheet(rows, look, place, span is None)
    return middle + ways * (lift + thick), ways


def globe(centre, size, look, around=12, rings=8, axis=(0, 0, 1)):
    turn = np.array(Vector((0, 0, 1)).rotation_difference(Vector(axis)).to_matrix())
    v = [[0, 0, 1]] + [[math.sin(math.pi * i / rings) * math.cos(2 * math.pi * k / around), math.sin(math.pi * i / rings) * math.sin(2 * math.pi * k / around), math.cos(math.pi * i / rings)]
                       for i in range(1, rings) for k in range(around)] + [[0, 0, -1]]
    t = [(0, 1 + k, 1 + (k + 1) % around) for k in range(around)]
    for i in range(rings - 2):
        for k in range(around):
            a, b = 1 + i * around + k, 1 + i * around + (k + 1) % around
            t += [(a, a + around, b + around), (a, b + around, b)]
    last = len(v) - 1
    t += [(last, last - around + (k + 1) % around, last - around + k) for k in range(around)]
    v = np.array(v)
    piece(v @ turn.T * size + np.array(centre), t, look, v[:, [2, 0]], (v @ turn.T).astype(np.float32))


BELLS = []
POINTS = {}


def harness(body):
    # The collar leans forward from the withers to the chest.
    lean = np.array([0, -0.36, 1.0])
    line, ways = strap(body, (0, 0.475, 1.06), lean, (1, 0, 0), 0.075, 0.034, COLLAR, 40)
    for i in (12, 14, 16, 18, 20, 22, 24, 26, 28):
        size = 0.031 if i % 4 else 0.037
        at = line[i] + ways[i] * (size * 0.45) + np.array([0, 0.014, -0.014])
        BELLS.append((at, size))
        globe(at, size, GOLD, 10, 7)
    # A ring on each side holds the trace.
    for x, i in ((1, 11), (-1, 29)):
        at = line[i] + ways[i] * 0.006 + np.array([0, -0.02, 0])
        POINTS[(x, "front")] = at
        globe(at, 0.02, GOLD, 8, 5)
    line, ways = strap(body, (0, 0.09, 0.985), (0, 0, 1), (1, 0, 0), 0.05, 0.009, LEATHER, 32, lift=0.018)
    for i in (7, 25):
        globe(line[i], 0.019, GOLD, 8, 5)
    # The cloth over the back.
    rows, place = [], []
    lengths = np.linspace(-0.36, 0.2, 6)
    degrees = np.linspace(-84, 84, 17)
    a = np.radians(degrees)
    ways = np.stack([np.sin(a), 0 * a, np.cos(a)], 1).astype(np.float32)
    for y in lengths:
        centre = np.array([0, y, 0.985], np.float32)
        r = loosen(outward(body, centre, ways), False) + 0.013
        # The hem stands off the coat and waves a little.
        r = r + 0.012 * (np.abs(degrees) / 84) ** 6 * (1 + 0.6 * math.sin(y * 34))
        rows.append(centre + ways * r[:, None])
        place.append([(d / 84, (y + 0.08) / 0.28) for d in degrees])
    rows = np.array(rows)
    inner = rows - ways[None] * 0.02
    rows = np.concatenate([inner[:1], rows, inner[-1:]])
    place = [[(p[0], -1.02) for p in place[0]]] + place + [[(p[0], 1.02) for p in place[0]]]
    rows = np.concatenate([(rows[:, :1] - ways[0] * 0.02), rows, (rows[:, -1:] - ways[-1] * 0.02)], 1)
    place = [[(-1.02, r[0][1])] + r + [(1.02, r[0][1])] for r in place]
    sheet(rows, CLOTH, place)
    # Straps from the collar along the flanks to a ring by the thigh.
    for x in (1, -1):
        along = np.linspace(0, 1, 14)
        middle = POINTS[(x, "front")] * (1 - along[:, None]) + np.array([x * 0.2, -0.62, 0.985]) * along[:, None]
        out = []
        for m in middle:
            way = np.array([[x, 0, 0]], np.float32)
            inside = np.array([0, m[1], m[2]], np.float32)
            out.append(outward(body, inside, way)[0])
        out = loosen(loosen(np.array(out), False), False) + 0.026
        out[0] = abs(middle[0][0]) + 0.002
        line = np.stack([x * out, middle[:, 1], middle[:, 2]], 1)
        up = np.array([0, 0, 1.0])
        off = np.array([x * 1.0, 0, 0])
        rows = [[p - up * 0.017 - off * 0.012, p - up * 0.017 + off * 0.003, p + off * 0.007, p + up * 0.017 + off * 0.003, p + up * 0.017 - off * 0.012] for p in line]
        place = [[(i / 13, k) for k in (0, 0.02, 0.5, 0.98, 1)] for i in range(14)]
        if x < 0:
            rows = rows[::-1]
        sheet(rows, LEATHER, place)
        POINTS[(x, "back")] = line[-1]
        globe(line[-1], 0.022, GOLD, 8, 5)
    # Bridle: noseband, brow band and cheek straps.
    nose = np.array([0, 1.02, 1.41])
    line, ways = strap(body, nose, (0, 0.38, 1), (1, 0, 0), 0.022, 0.006, LEATHER, 16, lift=0.002)
    strap(body, (0, 0.83, 1.47), (0, 0.2, 1), (1, 0, 0), 0.022, 0.006, LEATHER, 18, lift=0.002, span=(-118, 118))
    for x, i in ((1, 5), (-1, 11)):
        start = line[i]
        POINTS[(x, "bit")] = start
        globe(start, 0.014, GOLD, 8, 5)
        rows = []
        for f in np.linspace(0, 1, 8):
            p = start * (1 - f) + np.array([x * 0.08, 0.85, 1.435]) * f
            inside = np.array([0, p[1], p[2]], np.float32)
            r = outward(body, inside, np.array([[x, 0, 0]], np.float32))[0]
            p = np.array([x * (r + 0.004), p[1], p[2]])
            up, off = np.array([0, 0.25, 0.97]), np.array([x, 0, 0])
            rows.append([p - up * 0.01 - off * 0.01, p - up * 0.01 + off * 0.003, p + up * 0.01 + off * 0.003, p + up * 0.01 - off * 0.01])
        if x < 0:
            rows = rows[::-1]
        sheet(rows, LEATHER, [[(i / 7, k) for k in (0, 0.02, 0.98, 1)] for i in range(8)])


# ---- paint ----

def noise(p):
    """Smooth noise from 0 to 1 on a lattice of whole numbers."""
    i = np.floor(p).astype(np.int64)
    f = (p - i).astype(np.float32)
    f = f * f * (3 - 2 * f)
    out = np.zeros(len(p), np.float32)
    for c in range(8):
        o = np.array([c & 1, c >> 1 & 1, c >> 2])
        n = i + o
        h = (n[:, 0] * 73856093 ^ n[:, 1] * 19349663 ^ n[:, 2] * 83492791) & 0xFFFFFFFF
        h = (h ^ h >> 13) * 1274126177 & 0xFFFFFFFF
        h = ((h ^ h >> 16) & 0xFFFF) / 65535
        out += np.prod(np.where(o, f, 1 - f), -1) * h.astype(np.float32)
    return out


def ramp(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def grow(p, n):
    """Where the hair lies: back along the body, down the legs and the mane, from the nose over the face."""
    way = np.tile(np.array([0, -1, -0.45], np.float32), (len(p), 1))
    legs = ramp(0.86, 0.68, p[:, 2])[:, None]
    way = way * (1 - legs) + np.array([0, -0.12, -1]) * legs
    neck = (ramp(0.42, 0.56, p[:, 1]) * ramp(0.7, 0.9, p[:, 2]))[:, None]
    way = way * (1 - neck) + np.array([0, -0.45, -0.9]) * neck
    head = (ramp(0.8, 0.88, p[:, 1]) * ramp(1.3, 1.36, p[:, 2]))[:, None]
    way = way * (1 - head) + np.array([0, -1, 0.35]) * head
    ear = (ramp(0.1, 0.13, np.abs(p[:, 0])) * ramp(1.45, 1.5, p[:, 2]))[:, None]
    way = way * (1 - ear) + np.stack([np.sign(p[:, 0]), 0 * p[:, 0], 0 * p[:, 0]], 1) * ear
    way = way - (way * n).sum(-1, keepdims=True) * n
    return way / (np.linalg.norm(way, axis=-1, keepdims=True) + 1e-6)


def strands(p, way, cell, long, steps):
    total = np.zeros(len(p), np.float32)
    for s in np.linspace(-0.5, 0.5, steps):
        total += noise((p + way * (s * long)) / cell)
    total -= total.mean()
    return total / (total.std() + 1e-6)


def mix(a, b, t):
    return a + (np.array(b, np.float32) - a) * t[:, None]


def paint_fur(p, n, body, mane):
    back, flank, pale, cream, dark = (0.125, 0.058, 0.028), (0.29, 0.142, 0.066), (0.55, 0.38, 0.24), (0.76, 0.66, 0.53), (0.085, 0.045, 0.027)
    way = grow(p, n)
    patch = noise(p / 0.07) - 0.5
    c = np.tile(np.array(flank, np.float32), (len(p), 1))
    c = mix(c, back, ramp(1.05, 1.24, p[:, 2] + patch * 0.09))
    c = mix(c, pale, 0.85 * ramp(0.86, 0.74, p[:, 2] + patch * 0.06) * ramp(0.1, -0.6, n[:, 2]))
    c = mix(c, dark, 0.8 * ramp(0.72, 0.5, p[:, 2] + patch * 0.08))
    c = mix(c, cream, ramp(0.2, 0.155, p[:, 2] + patch * 0.03) * 0.9)
    # Pale rump around the tail, and the tail itself.
    rump = np.linalg.norm((p - np.array([0, -0.74, 0.97])) / np.array([0.13, 0.13, 0.2]), axis=1)
    c = mix(c, cream, ramp(1.25, 0.8, rump + patch * 0.4) * ramp(0.3, -0.5, n[:, 1]))
    c = mix(c, back, 0.7 * ramp(-0.72, -0.76, p[:, 1]) * ramp(1.1, 1.14, p[:, 2]))
    # The neck is pale, darker along the crest; the mane is the palest.
    along = np.clip(((p[:, 1] - 0.44) * 0.3 + (p[:, 2] - 1.1) * 0.3) / 0.18, 0, 1)
    below = (p[:, 1] - (0.44 + 0.3 * along)) * 0.72 - (p[:, 2] - (1.1 + 0.3 * along)) * 0.69
    neck = ramp(0.4, 0.56, p[:, 1] + patch * 0.1) * ramp(0.72, 0.8, p[:, 2]) * ramp(0.95, 0.85, p[:, 1])
    c = mix(c, pale, neck * ramp(-0.13, -0.02, below + patch * 0.06) * 0.95)
    c = mix(c, cream, neck * ramp(-0.02, 0.07, below + patch * 0.05))
    c = mix(c, cream, ramp(0.018, 0.002, mane) * ramp(0.35, 0.5, p[:, 1]))
    # Face: a dark mask, pale around the eyes and at the muzzle.
    head = ramp(0.76, 0.83, p[:, 1]) * ramp(1.33, 1.38, p[:, 2])
    c = mix(c, (0.2, 0.1, 0.052), head * ramp(1.41, 1.45, p[:, 2] + 0.35 * (p[:, 1] - 0.9)))
    c = mix(c, back, head * ramp(0.045, 0.01, np.abs(p[:, 0])) * ramp(0.2, 0.7, n[:, 2]) * 0.75)
    eye = np.linalg.norm(np.stack([np.abs(p[:, 0]), p[:, 1], p[:, 2]], 1) - EYES[0], axis=1)
    c = mix(c, pale, head * ramp(0.07, 0.05, eye) * 0.75)
    muzzle = ramp(1.03, 1.1, p[:, 1] + patch * 0.05)
    c = mix(c, cream, muzzle * 0.8)
    # Ears: dark rims, pale and rosy inside.
    ear = ramp(0.1, 0.12, np.abs(p[:, 0])) * ramp(1.46, 1.5, p[:, 2]) * (p[:, 1] < 0.85)
    c = mix(c, back, ear * 0.7)
    c = mix(c, (0.62, 0.42, 0.33), ear * ramp(0.35, 0.75, n[:, 1]) * ramp(0.245, 0.2, np.abs(p[:, 0])))
    # Hair: fine strands over broader locks, longer and stronger in the mane.
    soft = 1 - 0.55 * head
    fine, broad = strands(p, way, 0.0042, 0.05, 11), strands(p, way, 0.013, 0.12, 9)
    c *= np.clip(1 + soft * (0.16 * fine + 0.13 * broad), 0.45, 1.6)[:, None]
    # Lids and mouth are bare and dark.
    c = mix(c, (0.02, 0.012, 0.01), ramp(0.0395, 0.0355, eye) * (eye > 0.001))
    mouth = np.minimum.reduce([s.distance(p) for s in carved()[4:6]])
    c = mix(c, (0.03, 0.015, 0.013), ramp(0.0045, 0.0005, mouth))
    # The bare nose.
    nose = np.linalg.norm((p - np.array([0, 1.192, 1.403])) / np.array([0.054, 0.034, 0.03]), axis=1)
    c = mix(c, (0.022, 0.016, 0.016), ramp(1.1, 0.9, nose))
    return c


def paint(look, p, n, place, body, mane):
    if look == FUR:
        return paint_fur(p, n, body, mane)
    if look == ANTLER:
        c = np.tile(np.array((0.36, 0.225, 0.125), np.float32), (len(p), 1))
        c = mix(c, (0.13, 0.07, 0.04), ramp(1.78, 1.58, p[:, 2]) * 0.85)
        tips = antlers()
        far = np.min([np.linalg.norm(np.stack([np.abs(p[:, 0]), p[:, 1], p[:, 2]], 1) - s.points[-1][:3], axis=1) for s in tips], 0)
        c = mix(c, (0.68, 0.55, 0.4), ramp(0.1, 0.015, far))
        way = np.tile(np.array([0.25, -0.2, 0.9], np.float32), (len(p), 1))
        grain = strands(p, way / np.linalg.norm(way[0]), 0.004, 0.06, 9)
        return c * np.clip(1 + 0.17 * grain + 0.25 * (noise(p / 0.03) - 0.5), 0.5, 1.5)[:, None]
    if look == CLOTH:
        c = np.tile(np.array((0.47, 0.016, 0.022), np.float32), (len(p), 1))
        # Metres on the cloth: across from the ridge and along.
        u, v = place[:, 0] * 0.385, place[:, 1] * 0.28
        edge = np.minimum(0.385 - np.abs(u), 0.28 - np.abs(v))
        gold = (0.8, 0.47, 0.1)
        for side in (-1, 1):
            q = np.stack([u - side * 0.2, v], 1)
            r, a = np.linalg.norm(q, axis=1), np.arctan2(q[:, 1], q[:, 0])
            a = np.abs((a + math.pi / 6) % (math.pi / 3) - math.pi / 6)
            x, y = r * np.cos(a), r * np.sin(a)
            arm = np.where(x < 0.105, y, 1)
            for at, long in ((0.045, 0.026), (0.075, 0.026)):
                t = np.clip(((x - at) * 0.5 + y * 0.866), 0, long)
                arm = np.minimum(arm, np.hypot(x - at - t * 0.5, y - t * 0.866))
            c = mix(c, (0.86, 0.82, 0.74), ramp(0.0065, 0.004, arm))
        c = mix(c, gold, ramp(0.032, 0.029, edge) * ramp(-0.02, 0.004, edge))
        c = mix(c, (0.16, 0.006, 0.01), ramp(0.0045, 0.002, np.abs(edge - 0.037)))
        weave = np.sin(u * 900) * np.sin(v * 900)
        return c * (1 + 0.07 * weave + 0.12 * (noise(p / 0.05) - 0.5))[:, None]
    if look == LEATHER:
        c = np.tile(np.array((0.075, 0.034, 0.018), np.float32), (len(p), 1))
        c = mix(c, (0.34, 0.2, 0.09), ramp(0.05, 0.02, np.abs(np.abs(place[:, 1] - 0.5) - 0.34)) * (np.sin(place[:, 0] * 260) > -0.2))
        return c * (0.85 + 0.3 * noise(p / 0.012))[:, None]
    if look == COLLAR:
        c = np.tile(np.array((0.5, 0.018, 0.024), np.float32), (len(p), 1))
        c = mix(c, (0.8, 0.47, 0.1), ramp(0.3, 0.33, np.abs(place[:, 1] - 0.5)) * ramp(0.47, 0.44, np.abs(place[:, 1] - 0.5)))
        c = mix(c, (0.06, 0.028, 0.016), ramp(0.45, 0.48, np.abs(place[:, 1] - 0.5)))
        return c * (0.88 + 0.24 * noise(p / 0.014))[:, None]
    if look == HOOF:
        c = np.tile(np.array((0.03, 0.021, 0.018), np.float32), (len(p), 1))
        c = mix(c, (0.1, 0.065, 0.045), ramp(0.05, 0.085, p[:, 2]))
        return c * (0.75 + 0.5 * noise(p * np.array([1, 1, 5]) / 0.02))[:, None]
    if look == EYE:
        side = np.where(p[:, :1] > 0, EYES[:1], EYES[1:])
        d = (p - side) / EYE_SIZE
        out = np.stack([np.sign(p[:, 0]) * 0.86, 0 * p[:, 0] + 0.5, 0 * p[:, 0] + 0.08], 1)
        out /= np.linalg.norm(out, axis=1, keepdims=True)
        away = np.degrees(np.arccos(np.clip((d * out).sum(1), -1, 1)))
        c = np.tile(np.array((0.35, 0.3, 0.27), np.float32), (len(p), 1))
        c = mix(c, (0.1, 0.038, 0.012), ramp(56, 50, away))
        c = mix(c, (0.006, 0.004, 0.004), ramp(34, 26, away))
        for lift, back, size in ((0.62, 0.05, 13), (-0.35, 0.3, 6)):
            spark = out + np.array([0, back, lift])
            spark /= np.linalg.norm(spark, axis=1, keepdims=True)
            c = mix(c, (0.95, 0.95, 1.0), ramp(size, size * 0.7, np.degrees(np.arccos(np.clip((d * spark).sum(1), -1, 1)))))
        return c
    if look == GOLD:
        c = np.tile(np.array((0.84, 0.5, 0.11), np.float32), (len(p), 1))
        z = place[:, 0]
        c = mix(c, (1.0, 0.8, 0.38), ramp(0.35, 0.95, z) * 0.7)
        c = mix(c, (0.42, 0.2, 0.04), ramp(-0.1, -0.9, z) * 0.7)
        c = mix(c, (0.3, 0.14, 0.03), ramp(0.1, 0.06, np.abs(np.abs(z) - 0.12)) * 0.7)
        # The slit of a bell.
        c = mix(c, (0.03, 0.015, 0.008), (ramp(0.16, 0.1, np.abs(place[:, 1])) * (z < -0.2)).astype(np.float32))
        return c
    raise ValueError(look)


# ---- putting it together ----

def weigh(p, shapes):
    """Every bone pulls by how close its muscles are."""
    d = np.full((len(p), len(BONES)), 9.0, np.float32)
    for s in shapes:
        b = BONE[s.bone]
        away = s.distance(p)
        x = BONES[b][2][0]
        if abs(x) > 0.01:
            away = away + np.maximum(0, -p[:, 0] * np.sign(x)) * 4
        d[:, b] = np.minimum(d[:, b], away)
    d -= d.min(1, keepdims=True)
    w = np.exp(-d / 0.028)
    order = np.argsort(-w, 1)[:, :4]
    top = np.take_along_axis(w, order, 1)
    top[top < 0.02] = 0
    top /= top.sum(1, keepdims=True)
    whole = np.round(top * 255).astype(int)
    whole[:, 0] += 255 - whole.sum(1)
    return order, whole


def turns():
    """The gallop: what every bone turns around x, in degrees; a leg swings forward with plus."""
    fore = [(0.0, 40, 24, -6, 0), (0.2, 8, 8, 0, 8), (0.4, -32, -4, 0, -20), (0.55, -36, 14, -52, -40), (0.74, -4, 40, -98, -45), (0.9, 30, 44, -55, -25)]
    hind = [(0.0, 40, -4, 6, 0), (0.2, 8, -4, 0, 10), (0.42, -36, 20, -20, -34), (0.6, -32, -10, 26, -46), (0.78, 6, -42, 58, -32), (0.92, 36, -30, 34, -10)]
    count = 24
    f = np.arange(count) / count
    many = np.arange(480) / 480

    def curve(keys, column, shift):
        at, value = [k[0] for k in keys], [k[column] for k in keys]
        v = np.interp(many, [at[-1] - 1] + at + [at[0] + 1], [value[-1]] + value + [value[0]])
        bell = np.exp(-0.5 * ((np.arange(480) - 240) / 480 / 0.032) ** 2)
        v = np.real(np.fft.ifft(np.fft.fft(v) * np.fft.fft(np.roll(bell / bell.sum(), 240))))
        return np.interp((f + shift) % 1, np.append(many, 1), np.append(v, v[0]))

    out = np.zeros((count, len(BONES)), np.float32)
    wave = lambda size, shift, times=1: size * np.cos(2 * math.pi * (times * f - shift))
    for name, keys, shift in (("fore-right", fore, 0.5), ("fore-left", fore, 0.36), ("hind-right", hind, 0.0), ("hind-left", hind, 0.88)):
        for c, bone in enumerate(("upper", "lower", "cannon", "hoof")):
            out[:, BONE[f"{name}-{bone}"]] = curve(keys, c + 1, shift)
    # The back bends when the hind legs reach forward and stretches when they push.
    out[:, BONE["body"]] = wave(5, 0.3)
    out[:, BONE["hips"]] = wave(11, 0.05) + 2
    out[:, BONE["chest"]] = -wave(5, 0.05)
    out[:, BONE["neck"]] = wave(7, 0.12) - 9
    out[:, BONE["head"]] = -wave(5, 0.2) + 5
    out[:, BONE["tail"]] = wave(16, 0.3) - 22
    for ear in ("ear-right", "ear-left"):
        out[:, BONE[ear]] = wave(8, 0.45)
    return np.stack([wave(0.06, 0.42), wave(0.03, 0.2)], 1).astype(np.float32), out


def build():
    print("muscles")
    skin, hair = muscles(), locks()
    low, high = (-0.32, -0.98, -0.02), (0.32, 1.26, 1.66)
    smooth = Field(skin, low, high, VOXEL)
    body = Field(skin + hair + carved(), low, high, VOXEL)
    # Flat soles.
    floor = body.low[2] + VOXEL * np.arange(body.size[2]) - 0.004
    body.d = np.maximum(body.d, -floor[None, None, :].astype(np.float32))

    def keep(p):
        head = ramp(0.74, 0.84, p[:, 1]) * ramp(1.28, 1.36, p[:, 2])
        eye = ramp(0.07, 0.04, np.linalg.norm(np.stack([np.abs(p[:, 0]), p[:, 1], p[:, 2]], 1) - EYES[0], axis=1))
        ear = ramp(0.09, 0.12, np.abs(p[:, 0])) * ramp(1.44, 1.48, p[:, 2])
        mane = ramp(0.52, 0.6, p[:, 1]) * ramp(0.72, 0.8, p[:, 2])
        return np.clip(0.1 + 0.25 * np.maximum(head, mane) + 0.1 * head + 0.5 * eye + 0.4 * ear, 0, 1)

    v, t = body.mesh("body", 5300, keep)
    centre = v[t].mean(1)
    hooves = centre[:, 2] < 0.078
    for look, some in ((FUR, ~hooves), (HOOF, hooves)):
        used, index = np.unique(t[some], return_inverse=True)
        # The locks shade softly, their edges are in the paint.
        n = body.normal(v[used], 0.012) + smooth.normal(v[used], 0.012) * 0.8
        piece(v[used], index.reshape(-1, 3), look, n=n / np.linalg.norm(n, axis=1, keepdims=True))
    crown = Field(antlers(), (0.0, 0.36, 1.53), (0.46, 1.06, 2.5), 0.005)
    v, t = crown.mesh("antler", 640)
    n = crown.normal(v)
    flip = np.array([-1, 1, 1], np.float32)
    piece(v, t, ANTLER, n=n)
    piece(v * flip, t[:, ::-1], ANTLER, n=n * flip)
    for e in EYES:
        globe(e, EYE_SIZE, EYE, 14, 10, axis=(np.sign(e[0]) * 0.86, 0.5, 0.08))
    harness(smooth)

    # One mesh, unwrapped as a whole.
    start, verts, tris, looks, places, given = 0, [], [], [], [], []
    for pv, pt, look, place, n in PIECES:
        verts.append(pv); tris.append(pt + start); looks += [look] * len(pt); places.append(place)
        given.append(np.full((len(pv), 3), np.nan, np.float32) if n is None else n)
        start += len(pv)
    verts, tris, looks, places, given = np.concatenate(verts), np.concatenate(tris), np.array(looks), np.concatenate(places), np.concatenate(given)
    mesh = bpy.data.meshes.new("reindeer")
    mesh.from_pydata(verts.tolist(), [], tris.tolist())
    obj = bpy.data.objects.new("reindeer", mesh)
    bpy.context.collection.objects.link(obj)
    mesh.shade_smooth()
    mesh.set_sharp_from_angle(angle=math.radians(60))
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.003, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    # The eyes get more of the picture than their size would give them.
    layer = mesh.uv_layers.active.data
    for q, look in zip(mesh.polygons, looks):
        if look == EYE:
            for i in q.loop_indices:
                layer[i].uv *= 3.5
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, margin=0.0025, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    assert len(mesh.polygons) == len(tris)
    corners = np.array([l.vertex_index for l in mesh.loops]).reshape(-1, 3)
    uv = np.array([d.uv for d in mesh.uv_layers.active.data], np.float32).reshape(-1, 3, 2)
    normals = np.array([c.vector for c in mesh.corner_normals], np.float32).reshape(-1, 3, 3)
    own = given[corners]
    normals = np.where(np.isnan(own), normals, own)
    order, whole = weigh(verts, skin)
    # Harness and eyes ride on the bones the skin below them follows; what sits on the head stays stiff.
    stiff = np.zeros(len(verts), bool)
    begin = 0
    for pv, pt, look, place, n in PIECES:
        if look in (ANTLER, EYE):
            stiff[begin:begin + len(pv)] = True
        begin += len(pv)
    order[stiff], whole[stiff] = (BONE["head"], 0, 0, 0), (255, 0, 0, 0)
    begin = 0
    for pv, pt, look, place, n in PIECES:
        # A bell or a ring does not bend.
        if look == GOLD:
            o, w = weigh(pv.mean(0, keepdims=True), skin)
            order[begin:begin + len(pv)], whole[begin:begin + len(pv)] = o, w
        begin += len(pv)

    print("paint")
    image = texture(verts, corners, uv, normals, looks, places, body, crown, hair)
    meshes = [("near", verts, corners, uv, normals, looks, order, whole)]
    meshes.append(farther(obj, verts, corners, uv, normals, looks, order, whole, 2600))
    pack(image, meshes)


def texture(verts, corners, uv, normals, looks, places, body, crown, hair):
    size = PIXELS
    owner = np.full((size, size), -1, np.int32)
    bary = np.zeros((size, size, 3), np.float32)
    for i, q in enumerate(uv * size - 0.5):
        a, b = np.floor(q.min(0)).astype(int) - 1, np.ceil(q.max(0)).astype(int) + 2
        a, b = np.maximum(a, 0), np.minimum(b, size)
        if (b <= a).any():
            continue
        gy, gx = np.mgrid[a[1]:b[1], a[0]:b[0]]
        e1, e2 = q[1] - q[0], q[2] - q[0]
        det = e1[0] * e2[1] - e1[1] * e2[0]
        if abs(det) < 1e-9:
            continue
        dx, dy = gx - q[0][0], gy - q[0][1]
        w1, w2 = (dx * e2[1] - dy * e2[0]) / det, (dy * e1[0] - dx * e1[1]) / det
        w0 = 1 - w1 - w2
        # Half a texel over the edge counts too, but never over what is inside another triangle.
        reach = 0.75 * max(np.linalg.norm(e1), np.linalg.norm(e2)) / abs(det)
        inside = np.minimum(np.minimum(w0, w1), w2)
        sel = (inside >= 0) | ((inside >= -reach) & (owner[a[1]:b[1], a[0]:b[0]] < 0))
        owner[a[1]:b[1], a[0]:b[0]][sel] = i
        bary[a[1]:b[1], a[0]:b[0]][sel] = np.stack([w0, w1, w2], -1)[sel]
    ys, xs = np.nonzero(owner >= 0)
    tri, w = owner[ys, xs], bary[ys, xs][..., None]
    p = (verts[corners[tri]] * w).sum(1)
    n = (normals[tri] * w).sum(1)
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
    place = (places[corners[tri]] * w).sum(1)
    print(f"TEXTURE {len(ys) / size / size:.0%} used, {math.sqrt((np.linalg.norm(np.cross(verts[corners[:, 1]] - verts[corners[:, 0]], verts[corners[:, 2]] - verts[corners[:, 0]]), axis=1).sum() / 2) / len(ys)) * 1000:.1f} mm per texel")
    # The painted skin is the fine one, not the triangles.
    fur = looks[tri] == FUR
    for _ in range(2):
        p[fur] -= (np.clip(body.at(p[fur]), -0.012, 0.012))[:, None] * n[fur]
    fine = n.copy()
    fine[fur] = body.normal(p[fur])
    mane = np.full(len(p), 1.0, np.float32)
    mane[fur] = np.min([s.distance(p[fur]) for s in hair if s.bone in ("neck", "chest", "head")], 0)
    c = np.zeros((len(p), 3), np.float32)
    for look in np.unique(looks):
        some = looks[tri] == look
        c[some] = paint(look, p[some], fine[some], place[some], body, mane[some])
    # Shade in the hollows, light on the ridges.
    dark = np.zeros(len(p), np.float32)
    for h, much in ((0.012, 0.35), (0.035, 0.4), (0.09, 0.4)):
        q = p + fine * h
        d = np.minimum(body.at(q), 0.2)
        dark += much * np.clip((h - d) / h, 0, 1) ** 1.2
    on = np.isin(looks[tri], (FUR, HOOF))
    dark[~on] *= 0.35
    # The harness throws a soft shadow onto the coat.
    gear = np.isin(looks[corners[:, 0] * 0 + np.arange(len(corners))], (CLOTH, LEATHER, COLLAR, GOLD))
    spots = verts[corners[gear]].reshape(-1, 3)
    spots = np.concatenate([spots, verts[corners[gear]].mean(1)])
    tree = kdtree.KDTree(len(spots))
    for i, s in enumerate(spots):
        tree.insert(s, i)
    tree.balance()
    near = np.array([tree.find(q)[2] if f else 1.0 for q, f in zip(p.tolist(), fur)], np.float32)
    shade = np.exp(-1.15 * dark) * (1 - 0.4 * ramp(0.045, 0.008, near))
    # Shadows in fur are warm.
    c *= np.stack([shade ** 0.88, shade, shade ** 1.08], 1)
    c = np.clip(c, 0, 1)
    full = np.zeros((size, size, 3), np.float32)
    full[ys, xs] = c
    have = owner >= 0
    for _ in range(6):
        total, count = np.zeros_like(full), np.zeros((size, size), np.float32)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                m = np.roll(have, (dy, dx), (0, 1))
                total += np.roll(full, (dy, dx), (0, 1)) * m[..., None]
                count += m
        new = ~have & (count > 0)
        full[new] = total[new] / count[new][:, None]
        have |= new
    full[~have] = (0.2, 0.11, 0.06)
    srgb = np.where(full < 0.0031308, full * 12.92, 1.055 * np.maximum(full, 1e-6) ** (1 / 2.4) - 0.055)
    image = bpy.data.images.new("reindeer", size, size)
    image.pixels.foreach_set(np.concatenate([srgb, np.ones((size, size, 1), np.float32)], -1).astype(np.float32).ravel())
    path = pathlib.Path(bpy.app.tempdir) / "reindeer.jpg"
    image.filepath_raw, image.file_format = str(path), "JPEG"
    image.save(quality=90)
    return path.read_bytes()


def farther(obj, verts, corners, uv, normals, looks, order, whole, triangles):
    """The same animal with fewer triangles for when it is high up."""
    dec = obj.modifiers.new("fewer", "DECIMATE")
    dec.ratio, dec.use_collapse_triangulate = triangles / len(corners), True
    mesh = obj.data
    for look in range(8):
        mesh.materials.append(bpy.data.materials.new(str(look)))
    mesh.polygons.foreach_set("material_index", looks.astype(np.int32))
    mesh.update()
    bpy.context.view_layer.update()
    done = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    obj.modifiers.clear()
    v = np.array([q.co for q in done.vertices], np.float32)
    c = np.array([l.vertex_index for l in done.loops]).reshape(-1, 3)
    u = np.array([d.uv for d in done.uv_layers.active.data], np.float32).reshape(-1, 3, 2)
    k = np.array([q.material_index for q in done.polygons])
    tree = kdtree.KDTree(len(verts))
    for i, s in enumerate(verts):
        tree.insert(s, i)
    tree.balance()
    nearest = np.array([tree.find(q)[1] for q in v.tolist()])
    n = np.array([q.vector for q in done.corner_normals], np.float32).reshape(-1, 3, 3)
    return "far", v, c, u, n, k, order[nearest], whole[nearest]


def pack(image, meshes):
    game = lambda p: (p[0], p[2], p[1])
    out = bytearray(b"WCR1" + struct.pack("<I", len(image)) + image)
    POINTS[(0, "nose")] = np.array([0, 1.192, 1.405])
    # Each mark hangs on the bone that moves the skin under it.
    marks = [(f"{part}{'-right' if x > 0 else '-left' if x < 0 else ''}", at) for (x, part), at in POINTS.items()]
    out += struct.pack("<B", len(BONES))
    for name, parent, pivot in BONES:
        if name.startswith("ear"):
            pivot = [c + (c - h) * HEAD_MORE for c, h in zip(pivot, BONES[BONE["head"]][2])]
        out += struct.pack("<B", len(name)) + name.encode() + struct.pack("<b3f", parent, *game(pivot))
    out += struct.pack("<B", len(marks))
    def larger(at, share):
        centre = np.array(BONES[BONE["head"]][2], np.float32)
        return at + (at - centre) * HEAD_MORE * np.asarray(share)[..., None]

    of_head = [BONE["head"], BONE["ear-right"], BONE["ear-left"]]
    for name, at in marks:
        at = larger(np.array(at), float(name.startswith(("bit", "nose"))))
        bone = BONE["head"] if name.startswith(("bit", "nose")) else BONE["chest"] if name.startswith("front") else BONE["hips"]
        out += struct.pack("<B", len(name)) + name.encode() + struct.pack("<b3f", bone, *game([float(c) for c in at]))
        print("POINT", name, [round(float(c), 3) for c in at])
    bob, turn = turns()
    out += struct.pack("<B", len(bob)) + bob.astype("<f4").tobytes() + turn.astype("<f4").tobytes()
    out += struct.pack("<B", len(meshes))
    for name, verts, corners, uv, normals, looks, order, whole in meshes:
        verts = larger(verts, (whole * np.isin(order, of_head)).sum(1) / 255)
        known, rows, subs = {}, [], ([], [])
        for i, corner in enumerate(corners):
            sub = subs[1 if looks[i] in SHINY else 0]
            three = []
            for k, v in enumerate(corner):
                n, t = normals[i, k], uv[i, k]
                key = (int(v), *np.round(n, 1).tolist(), *np.round(t, 4).tolist())
                if key not in known:
                    known[key] = len(rows)
                    rows.append((v, n, t))
                three.append(known[key])
            sub += three
        assert len(rows) < 65536
        low, high = verts.min(0), verts.max(0)
        middle, step = (low + high) / 2, float((high - low).max()) / 2 / 32000
        out += struct.pack("<B", len(name)) + name.encode() + struct.pack("<4fHB2I", step, *[float(c) for c in game(middle)], len(rows), 2, len(subs[0]), len(subs[1]))
        for v, n, t in rows:
            q = np.round((verts[v] - middle) / step).astype(int)
            m = np.clip(np.round(n * 127), -127, 127).astype(int)
            s = np.clip(np.round(t * 65535), 0, 65535).astype(int)
            out += struct.pack("<3h3b2H4B4B", *game(q.tolist()), *game(m.tolist()), *s.tolist(), *order[v].tolist(), *whole[v].tolist())
        # Swapping two axes turns the winding, and the front faces of the game are clockwise: both cancel out.
        out += struct.pack(f"<{len(subs[0]) + len(subs[1])}H", *subs[0], *subs[1])
        print(f"MESH {name}: {len(rows)} vertices, {len(corners)} triangles, {len(subs[1]) // 3} of them shiny")
    FILE.write_bytes(out)
    print(f"PACKED {FILE} {len(out) // 1024} KB, picture {len(image) // 1024} KB")


# ---- pictures from the packed file ----

class Packed:
    def __init__(self):
        data, at = FILE.read_bytes(), 8

        def take(form):
            nonlocal at
            got = struct.unpack_from("<" + form, data, at)
            at += struct.calcsize("<" + form)
            return got

        def name():
            return take(f"{take('B')[0]}s")[0].decode()

        length = struct.unpack_from("<I", data, 4)[0]
        self.image, at = data[8:8 + length], 8 + length
        self.bones = [(name(), *take("b3f")) for _ in range(take("B")[0])]
        self.points = [(name(), *take("b3f")) for _ in range(take("B")[0])]
        frames = take("B")[0]
        self.bob = np.array(take(f"{frames * 2}f")).reshape(frames, 2)
        self.turn = np.array(take(f"{frames * len(self.bones)}f")).reshape(frames, -1)
        self.meshes = {}
        for _ in range(take("B")[0]):
            title = name()
            step, mx, my, mz, count, _, dull, shiny = take("4fHB2I")
            v = np.frombuffer(data, np.dtype([("p", "<i2", 3), ("n", "i1", 3), ("t", "<u2", 2), ("b", "u1", 4), ("w", "u1", 4)]), count, at)
            at += count * v.dtype.itemsize
            index = np.array(take(f"{dull + shiny}H")).reshape(-1, 3)
            self.meshes[title] = (v["p"] * step + np.array([mx, my, mz]), v["n"] / 127, v["t"] / 65535, v["b"], v["w"] / 255, index, dull // 3)

    def posed(self, title, phase):
        """The same sums as the game, in the game's axes: x right, y up, z forward."""
        p, n, uv, bone, weight, index, dull = self.meshes[title]
        spots = []
        if phase is None:
            bob, turn = np.zeros(2), np.zeros(len(self.bones))
        else:
            f = phase % 1 * len(self.bob)
            a, b, k = int(f), (int(f) + 1) % len(self.bob), f % 1
            bob, turn = (d[a] * (1 - k) + d[b] * k for d in (self.bob, self.turn))
        for i, (_, parent, *pivot) in enumerate(self.bones):
            local = Vector(pivot) - (Vector(self.bones[parent][2:]) if parent >= 0 else Vector())
            if parent < 0:
                local += Vector((0, bob[0], bob[1]))
            m = Matrix.Translation(local) @ Matrix.Rotation(math.radians(-turn[i]), 4, "X")
            spots.append(spots[parent] @ m if parent >= 0 else m)
        self.frames = spots
        skin = np.array([m @ Matrix.Translation(-Vector(b[2:])) for m, b in zip(spots, self.bones)])
        m = (skin[bone] * weight[..., None, None]).sum(1)
        return np.einsum("nij,nj->ni", m[:, :3, :3], p) + m[:, :3, 3], np.einsum("nij,nj->ni", m[:, :3, :3], n), uv, index, dull


def pictures(folder):
    folder.mkdir(parents=True, exist_ok=True)
    deer = Packed()
    path = folder / "texture.jpg"
    path.write_bytes(deer.image)
    scene = bpy.context.scene
    engines = {e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items}
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("sky")
    scene.world = world
    world.use_nodes = True
    sky = world.node_tree.nodes["Background"].inputs
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    coat, shiny, red = (bpy.data.materials.new(n) for n in ("coat", "shiny", "red"))
    for m, rough in ((coat, 0.88), (shiny, 0.3)):
        m.use_nodes = True
        node = m.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = bpy.data.images.load(str(path), check_existing=True)
        b = m.node_tree.nodes["Principled BSDF"]
        m.node_tree.links.new(node.outputs[0], b.inputs["Base Color"])
        b.inputs["Roughness"].default_value = rough
    red.use_nodes = True
    b = red.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value, b.inputs["Roughness"].default_value = (1, 0.03, 0.015, 1), 0.2
    b.inputs["Emission Color"].default_value, b.inputs["Emission Strength"].default_value = (1, 0.02, 0.01, 1), 0.7

    def put(at_, phase, rudolf=False, title="near"):
        p, n, uv, index, dull = deer.posed(title, phase)
        p, n = p[:, [0, 2, 1]], n[:, [0, 2, 1]]
        mesh = bpy.data.meshes.new("deer")
        mesh.from_pydata(p.tolist(), [], index.tolist())
        layer = mesh.uv_layers.new()
        layer.data.foreach_set("uv", uv[index].astype(np.float32).ravel())
        mesh.materials.append(coat)
        mesh.materials.append(shiny)
        mesh.polygons.foreach_set("material_index", (np.arange(len(index)) >= dull).astype(np.int32))
        mesh.shade_smooth()
        mesh.normals_split_custom_set_from_vertices(n.tolist())
        obj = bpy.data.objects.new("deer", mesh)
        obj.location = at_
        scene.collection.objects.link(obj)
        made.append(obj)

        if rudolf:
            spots = {n: (b, Vector(at)) for n, b, *at in deer.points}
            bone, at = spots["nose"]
            bpy.ops.mesh.primitive_uv_sphere_add(segments=20, ring_count=14, radius=1)
            ball = bpy.context.object
            ball.data.materials.append(red)
            ball.data.shade_smooth()
            ball.scale = (0.058, 0.05, 0.05)
            m = deer.frames[bone] @ Matrix.Translation(-Vector(deer.bones[bone][2:]))
            q = m @ at
            ball.location = Vector((q.x, q.z, q.y)) + Vector(at_)
            made.append(ball)

    def shot(name, eye, target, lens, wide=1280, high=720):
        scene.render.resolution_x, scene.render.resolution_y = wide, high
        cam.location, cam.data.lens = eye, lens
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / (name + ".png"))
        bpy.ops.render.render(write_still=True)

    def light(colour, strength, power, turn):
        sky[0].default_value, sky[1].default_value = (*colour, 1), strength
        sun.data.energy, sun.rotation_euler = power, [math.radians(a) for a in turn]

    made = []

    def clear():
        while made:
            bpy.data.objects.remove(made.pop())

    light((0.4, 0.48, 0.6), 0.9, 3, (50, 0, 35))
    put((0, 0, 0), None)
    shot("side", (6.2, 0.15, 1.35), (0, 0.15, 1.3), 42)
    shot("front", (2.3, 5.0, 1.6), (0, 0.2, 1.33), 42)
    shot("back", (-3.7, -4.3, 2.3), (0, 0.1, 1.3), 42)
    clear()
    put((0, 0, 0), None, True)
    shot("face", (0.95, 2.35, 1.6), (0, 0.95, 1.52), 60)
    clear()
    for i in range(8):
        put((0, (i % 4) * 2.7, -(i // 4) * 2.7), i / 8)
    shot("gallop", (16, 4.05, 0.1), (0, 4.05, 0.1), 50, 1600, 800)
    clear()
    for i in range(24):
        put((0, 0, 0), i / 24, True)
        shot(f"loop/{i:02}", (4.6, 4.2, 0.1), (0, 0.15, 1.25), 42, 960, 720)
        clear()
    put((0, 0, 0), 0.3, title="near")
    put((0, 2.8, 0), 0.3, title="far")
    shot("levels", (8, 1.4, 1.2), (0, 1.4, 1.2), 50)
    clear()
    # The team at night, from the street, lit from below like in the game.
    light((0.035, 0.05, 0.11), 1, 0.5, (40, 0, 60))
    for i, (x, y) in enumerate(((-0.62, 0), (0.62, 0), (-0.62, 2.6), (0.62, 2.6), (0, 5.1))):
        put((x, y, 0), 0.62 + i * 0.27, i == 4)
    for at, colour, power in (((0.4, 1.2, -1.6), (1, 0.75, 0.45), 160), ((1.5, 5.8, -0.8), (1, 0.8, 0.6), 90), ((0, 6.9, 1.6), (1, 0.12, 0.08), 25), ((3.5, 2, 2.5), (1, 0.8, 0.6), 160)):
        lamp = bpy.data.objects.new("lamp", bpy.data.lights.new("lamp", "POINT"))
        lamp.data.color, lamp.data.energy, lamp.location, lamp.data.shadow_soft_size = colour, power, at, 0.3
        scene.collection.objects.link(lamp)
    shot("team", (7.5, 9.5, -4.6), (0, 2.75, 1.15), 50, 1600, 900)
    shot("below", (2.6, 8.6, -2.0), (0, 5.2, 1.25), 45)


bpy.ops.wm.read_factory_settings(use_empty=True)
if "only" not in sys.argv:
    build()
if "--" in sys.argv:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    pictures(pathlib.Path(sys.argv[sys.argv.index("--") + 1]))
