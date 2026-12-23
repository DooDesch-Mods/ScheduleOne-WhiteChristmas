"""Models Santa's sled, his sack and the harness strap, paints them into one atlas and packs all of it into Assets/sled.bin.

usage: blender --background --factory-startup --python-exit-code 1 --python Assets/sled.py [-- <picture folder> [draft]]

"draft" paints a small atlas quickly and leaves sled.bin alone.
Blender's axes while modelling: x right, y forward, z up. The file holds the game's: x right, y up, z forward.
sled.bin: "WCD1", then the atlas and its normal map (uint32 length, JPEG each), number of points (name, 3 x float),
number of parts, then per part: name, metres per step, middle, vertex count, vertices (3 x int16 place, 3 x int8 normal,
2 x uint16 uv) and one list of indices per look in LOOKS (uint32 length, uint16 each). Numbers are little endian.
"""
import math
import pathlib
import random
import struct
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

HERE = pathlib.Path(__file__).resolve().parent
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DRAFT = "draft" in ARGS
ATLAS = 1024 if DRAFT else 2048
LOOKS = ["paint", "gold", "cloth", "glow"]
# The lowest part of the atlas holds plain strips: needles, bulbs, glass and the strap need no surface of their own.
STRIP = 0.0625
ROWS = 8
SWATCH = {"fir": 0, "fir2": 1, "strap": 2, "warm": 3, "bulb-red": 4, "bulb-green": 5, "bulb-blue": 6, "bulb-gold": 7}
# Two tones, how the grain runs, how strongly edges are worn, relief, and the room it gets in the atlas.
PAINTS = {
    "red": dict(look="paint", a=(0.46, 0.008, 0.014), b=(0.36, 0.004, 0.010), grain="cloud", wear=0.10, room=1.0),
    "wine": dict(look="paint", a=(0.13, 0.004, 0.010), b=(0.085, 0.003, 0.007), grain="cloud", wear=0.12, room=0.7),
    "wood": dict(look="paint", a=(0.15, 0.058, 0.022), b=(0.065, 0.022, 0.009), grain="wood", wear=0.15, room=0.7),
    "gold": dict(look="gold", a=(0.86, 0.50, 0.11), b=(0.70, 0.35, 0.06), grain="cloud", wear=0.35, room=0.45),
    "velvet": dict(look="cloth", a=(0.020, 0.135, 0.060), b=(0.014, 0.105, 0.046), grain="velvet", wear=0.25, room=0.8),
    "burlap": dict(look="cloth", a=(0.50, 0.32, 0.155), b=(0.33, 0.195, 0.088), grain="weave", wear=0.22, room=1.1),
    "inside": dict(look="cloth", a=(0.085, 0.045, 0.020), b=(0.05, 0.025, 0.010), grain="weave", wear=0.0, room=0.3),
    "rope": dict(look="cloth", a=(0.62, 0.45, 0.22), b=(0.36, 0.23, 0.10), grain="rope", wear=0.2, room=0.7),
    "ribbon": dict(look="paint", a=(0.88, 0.56, 0.10), b=(0.70, 0.38, 0.05), grain="cloud", wear=0.2, room=0.6),
    "ribbon-red": dict(look="paint", a=(0.62, 0.015, 0.025), b=(0.46, 0.008, 0.014), grain="cloud", wear=0.2, room=0.6),
    "ribbon-white": dict(look="paint", a=(0.86, 0.86, 0.90), b=(0.72, 0.73, 0.80), grain="cloud", wear=0.1, room=0.6),
    "paper-red": dict(look="paint", a=(0.60, 0.015, 0.025), b=(0.86, 0.80, 0.72), grain="stripes", wear=0.1, room=1.0),
    "paper-green": dict(look="paint", a=(0.015, 0.24, 0.085), b=(0.80, 0.62, 0.20), grain="dots", wear=0.1, room=1.0),
    "paper-blue": dict(look="paint", a=(0.030, 0.130, 0.480), b=(0.82, 0.86, 0.95), grain="dots", wear=0.1, room=1.0),
    "paper-white": dict(look="paint", a=(0.84, 0.82, 0.80), b=(0.62, 0.02, 0.03), grain="check", wear=0.0, room=1.0),
    "candy": dict(look="paint", a=(0.90, 0.88, 0.88), b=(0.66, 0.010, 0.020), grain="candy", wear=0.0, room=1.0),
}
MATERIALS = {}
POINTS = {}


# ---- shapes ----

def smooth(points, per):
    """A Catmull-Rom line through the points, any number of values per point."""
    p = np.array(points, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for i in range(1, len(p) - 2):
        for k in range(per):
            t = k / per
            out.append(0.5 * (2 * p[i] + (p[i + 1] - p[i - 1]) * t + (2 * p[i - 1] - 5 * p[i] + 4 * p[i + 1] - p[i + 2]) * t * t
                              + (3 * p[i] - p[i - 1] - 3 * p[i + 1] + p[i + 2]) * t ** 3))
    out.append(p[-2])
    return np.array(out)


def mesh(paint, verts, faces, loc=None, angle=None, swatch=None, flat=False, corners=None):
    """corners: a uv in metres for every corner of every face; without it the face is unwrapped later. swatch: per vertex the place along a plain strip of the atlas, with paint as the name of the strip."""
    m = bpy.data.meshes.new(paint)
    m.from_pydata([tuple(map(float, v)) for v in verts], [], [tuple(map(int, f)) for f in faces])
    m.validate()
    a = m.attributes.new("loc", "FLOAT_VECTOR", "POINT")
    loc = np.array(verts if loc is None else loc, np.float32)
    a.data.foreach_set("vector", loc.reshape(-1))
    m.uv_layers.new(name="uv")
    own = m.attributes.new("own", "INT", "FACE")
    if corners is not None:
        assert len(corners) == len(m.loops), paint
        m.uv_layers[0].data.foreach_set("uv", np.array(corners, np.float32).reshape(-1))
        own.data.foreach_set("value", [1] * len(m.polygons))
    m.materials.append(material(paint))
    if swatch is not None:
        row = (SWATCH[paint] + 0.5) / ROWS * STRIP
        for l in m.loops:
            m.uv_layers[0].data[l.index].uv = (0.004 + 0.992 * float(swatch[l.vertex_index]), row)
    m.polygons.foreach_set("use_smooth", [not flat] * len(m.polygons))
    if angle and not flat:
        m.set_sharp_from_angle(angle=math.radians(angle))
    o = bpy.data.objects.new(paint, m)
    bpy.context.collection.objects.link(o)
    return o


def turned(obj):
    """Makes the faces of a closed shape point outward."""
    b = bmesh.new()
    b.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    b.to_mesh(obj.data)
    b.free()
    return obj


def moved(obj, at=(0, 0, 0), turn=(0, 0, 0), size=1.0):
    m = Matrix.Translation(at) @ Matrix.Rotation(math.radians(turn[2]), 4, "Z") @ Matrix.Rotation(math.radians(turn[1]), 4, "Y") @ Matrix.Rotation(math.radians(turn[0]), 4, "X") @ Matrix.Scale(size, 4)
    obj.data.transform(m)
    return obj


def sheet(paint, rows, closed=False, flip=False, **more):
    rows = np.array(rows, float)
    n, k = rows.shape[:2]
    far = lambda d: np.concatenate([[0], np.cumsum(np.linalg.norm(d, axis=2).mean(1))])
    u, v = far(np.diff(rows, axis=0)), far(np.diff(rows, axis=1).swapaxes(0, 1))
    v = np.append(v, 2 * v[-1] - v[-2])
    faces, corners = [], []
    for i in range(n - 1):
        for j in range(k if closed else k - 1):
            q = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
            q = q[::-1] if flip else q
            faces.append([a * k + b % k for a, b in q])
            corners += [(u[a], v[b]) for a, b in q]
    return mesh(paint, rows.reshape(-1, 3), faces, corners=corners, **more)


def frames(line, up):
    way = np.gradient(line, axis=0)
    way /= np.linalg.norm(way, axis=1, keepdims=True) + 1e-9
    ups = np.broadcast_to(np.array(up, float), line.shape).copy()
    side = np.cross(way, ups)
    side /= np.linalg.norm(side, axis=1, keepdims=True) + 1e-9
    return way, side, np.cross(side, way)


def bar(paint, points, size, up=(0, 0, 1), sides=8, per=5, closed=False, profile=None, raw=False, angle=None, swatch=None, open_=False):
    """Sweeps a profile along a smooth line. size: one radius, (wide, high), or one of these per point."""
    pts = [tuple(p) for p in points]
    size = np.array(size, float)
    if size.ndim == 0:
        size = np.full((len(pts), 2), float(size))
    elif size.ndim == 1 and len(size) == len(pts) and len(pts) != 2:
        size = np.stack([size, size], 1)
    elif size.ndim == 1:
        size = np.tile(size, (len(pts), 1))
    both = np.hstack([np.array(pts, float), size])
    if closed:
        both = np.vstack([both[-1], both, both[0], both[1]])
        line = both if raw else smooth(both, per)[per:-per - 1]
    else:
        line = both if raw else smooth(both, per)
    pos, size = line[:, :3], line[:, 3:]
    ups = np.array(up, float)
    if closed:
        wide = np.vstack([pos[-1], pos, pos[0]])
        way = wide[2:] - wide[:-2]
        way /= np.linalg.norm(way, axis=1, keepdims=True)
        side = np.cross(way, np.broadcast_to(ups, way.shape))
        side /= np.linalg.norm(side, axis=1, keepdims=True) + 1e-9
        high = np.cross(side, way)
    else:
        way, side, high = frames(pos, ups)
    if profile is None:
        profile = [(math.cos(2 * math.pi * k / sides), math.sin(2 * math.pi * k / sides)) for k in range(sides)]
    profile = np.array(profile, float)
    k, n = len(profile), len(pos)
    verts = (pos[:, None] + side[:, None] * (profile[None, :, 0] * size[:, None, 0])[..., None] + high[:, None] * (profile[None, :, 1] * size[:, None, 1])[..., None]).reshape(-1, 3)
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pos, axis=0), axis=1))])
    loc = np.array([(along[i], 0.05 * j / k, 0.02 * j / k) for i in range(n) for j in range(k)])
    faces = [(i * k + j, i * k + (j + 1) % k, ((i + 1) % n) * k + (j + 1) % k, ((i + 1) % n) * k + j) for i in range(n if closed else n - 1) for j in range(k - 1 if open_ else k)]
    round_ = 2 * math.pi * float(size.mean()) / k * (0.6 if open_ else 1.0)
    along = np.append(along, along[-1] + np.linalg.norm(pos[0] - pos[-1]))
    corners = [(along[a], b * round_) for i in range(n if closed else n - 1) for j in range(k - 1 if open_ else k) for a, b in ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))]
    if not closed and not open_:
        faces += [tuple(range(k))[::-1], tuple((n - 1) * k + j for j in range(k))]
        corners += [(along[0], j * round_) for j in range(k)][::-1] + [(along[n - 1], j * round_) for j in range(k)]
    sw = None if swatch is None else np.full(len(verts), swatch)
    o = mesh(paint, verts, faces, loc, angle, sw, corners=corners)
    if not open_:
        if not closed:
            # The ends are flat, the bar is round.
            for e in o.data.edges:
                a, b = e.vertices
                e.use_edge_sharp = e.use_edge_sharp or (a < k and b < k) or (a >= (n - 1) * k and b >= (n - 1) * k)
        return turned(o)
    if sum(np.dot(p.normal, high[p.index // (k - 1)]) for p in o.data.polygons) < 0:
        o.data.flip_normals()
    return o


CHAMFER = [(1, 0.55), (0.6, 1), (-0.6, 1), (-1, 0.55), (-1, -0.55), (-0.6, -1), (0.6, -1), (1, -0.55)]


def lathe(paint, outline, at=(0, 0, 0), sides=12, turn=(0, 0, 0), size=1.0, flat=False, swatch=None, angle=40, spin=0.0):
    """Turns an outline of (radius, height) around z."""
    verts, faces, k = [], [], sides
    for r, z in outline:
        verts += [(r * math.cos(2 * math.pi * (j + spin) / k), r * math.sin(2 * math.pi * (j + spin) / k), z) for j in range(k)]
    for i in range(len(outline) - 1):
        faces += [(i * k + j, i * k + (j + 1) % k, (i + 1) * k + (j + 1) % k, (i + 1) * k + j) for j in range(k)]
    faces += [tuple(range(k))[::-1], tuple((len(outline) - 1) * k + j for j in range(k))]
    up_ = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.array(outline, float), axis=0), axis=1))])
    wide = 2 * math.pi * max(q[0] for q in outline) / k
    corners = [(up_[a], b * wide) for i in range(len(outline) - 1) for j in range(k) for a, b in ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))]
    corners += [(0, j * wide) for j in range(k)][::-1] + [(up_[-1], j * wide) for j in range(k)]
    o = mesh(paint, verts, faces, None, angle, None if swatch is None else np.full(len(verts), swatch), flat, corners)
    b = bmesh.new()
    b.from_mesh(o.data)
    bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    b.to_mesh(o.data)
    b.free()
    return moved(o, at, turn, size)


def ball(paint, at, r, sides=10, rings=6, swatch=None):
    size = r if hasattr(r, "__len__") else (r, r, r)
    o = lathe(paint, [(max(1e-7, math.sin(math.pi * i / rings)), -math.cos(math.pi * i / rings)) for i in range(rings + 1)], sides=sides, swatch=swatch, angle=None)
    o.data.transform(Matrix.Translation(at) @ Matrix.Diagonal((*size, 1)))
    return o


def box(paint, at, size, bevel=0.01, turn=(0, 0, 0), segments=2):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o = bpy.context.object
    o.data.transform(Matrix.Diagonal((*size, 1)))
    mod = o.modifiers.new("bevel", "BEVEL")
    mod.width, mod.segments = bevel, segments
    done = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    verts, faces = [v.co[:] for v in done.vertices], [p.vertices[:] for p in done.polygons]
    bpy.data.objects.remove(o)
    return moved(mesh(paint, verts, faces, None, 50), at, turn)


def bow(paint, size, loops=2, tails=True, per=2):
    """A tied bow in the plane y = 0 that looks toward -y."""
    out = []
    flat = [(1, 0.5), (1, -0.5), (-1, -0.5), (-1, 0.5)]
    for s in (-1, 1):
        for tilt in ([0.0] if loops == 2 else [0.35, -0.35]):
            pts = []
            for a in np.linspace(0, 2 * math.pi, 9):
                r = math.sin(a / 2)
                pts.append((s * r * 1.0, -0.12 * math.sin(a) - 0.16 * r, 0.44 * math.sin(a) * r + tilt * r + 0.1 * r))
            out.append(bar(paint, pts, (0.17, 0.05), up=(0, 0, 1), per=per, profile=flat, angle=50))
        if tails:
            out.append(bar(paint, [(0, -0.05, 0), (s * 0.28, -0.14, -0.35), (s * 0.42, -0.08, -0.8), (s * 0.62, -0.12, -1.15)], (0.15, 0.04), up=(0, 1, 0), per=2, profile=flat, angle=50))
    out.append(ball(paint, (0, -0.1, 0.0), (0.17, 0.14, 0.17), 8, 5))
    for o in out:
        o.data.transform(Matrix.Scale(size, 4))
    return out


def gift(paper, ribbon, at, size, turn=(0, 0, 0), knot=True):
    x, y, z = size
    out = [box(paper, (0, 0, 0), size, 0.012), box(ribbon, (0, 0, 0), (x * 0.17, y + 0.010, z + 0.010), 0.003, segments=1), box(ribbon, (0, 0, 0), (x + 0.010, y * 0.17, z + 0.012), 0.003, segments=1)]
    if knot:
        for o in bow(ribbon, min(x, y) * 0.42, loops=4, tails=False, per=1):
            o.data.transform(Matrix.Translation((0, 0, z / 2 + 0.012)) @ Matrix.Rotation(math.radians(-90), 4, "X"))
            out.append(o)
    return [moved(o, at, turn) for o in out]


def cane(at, turn, size=1.0):
    pts = [(0, 0, -0.35), (0, 0, 0.0), (0, 0, 0.2), (0.03, 0, 0.29), (0.1, 0, 0.32), (0.165, 0, 0.28), (0.18, 0, 0.2)]
    return moved(bar("candy", pts, 0.026, up=(0, 1, 0), sides=7, per=2), at, turn, size)


def fir(line, thick, rng, every=0.028, needles=9, up=(0, 0, 1)):
    """A garland of fir along a line of points; the needles are spikes, so it is dense from every side."""
    line = np.array(line, float)
    gone = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))])
    many = int(gone[-1] / every)
    at = np.linspace(0, gone[-1], many)
    pos = np.stack([np.interp(at, gone, line[:, i]) for i in range(3)], 1)
    way, side, high = frames(pos, up)
    out = [bar("fir", pos[::3], thick * 0.42, up=up, sides=5, raw=True, swatch=0.12)]
    for name in ("fir", "fir2"):
        v, f, s = [], [], []
        for i in range(many):
            for k in range(needles):
                if (rng.random() < 0.36) != (name == "fir2"):
                    continue
                a = 2 * math.pi * (k + 0.5 * (i % 2) + rng.uniform(-0.3, 0.3)) / needles
                out_ = side[i] * math.cos(a) + high[i] * math.sin(a)
                long = thick * rng.uniform(0.95, 1.55)
                d = out_ * 0.86 + way[i] * rng.uniform(0.2, 0.75) * (1 if rng.random() < 0.85 else -1)
                d /= np.linalg.norm(d)
                root = pos[i] + out_ * thick * 0.2
                b = np.cross(d, way[i])
                b /= np.linalg.norm(b)
                c = np.cross(d, b)
                w = thick * 0.15
                turn_ = rng.uniform(0, math.pi)
                w = (b * math.cos(turn_) + c * math.sin(turn_)) * w
                n = len(v)
                v += [root + w, root - w, root + d * long] * 2
                s += [0.1, 0.1, 1.0] * 2
                f += [(n, n + 1, n + 2), (n + 4, n + 3, n + 5)]
        out.append(mesh(name, v, f, None, None, s))
    return out


# ---- the body: stations of the keel line and the upper edge, from the curl of the dash to the stern ----

STATIONS = [  # keel y, z; edge y, z; half width
    (1.70, 1.31, 1.70, 1.31, 0.40), (1.655, 1.40, 1.65, 1.395, 0.42), (1.56, 1.42, 1.545, 1.405, 0.435), (1.47, 1.31, 1.40, 1.35, 0.46), (1.40, 1.09, 1.19, 1.20, 0.52),
    (1.29, 0.84, 0.95, 1.045, 0.595), (1.08, 0.62, 0.66, 0.945, 0.655), (0.74, 0.475, 0.36, 0.90, 0.69), (0.28, 0.42, 0.05, 0.89, 0.70), (-0.22, 0.41, -0.26, 0.915, 0.70),
    (-0.70, 0.435, -0.60, 1.01, 0.685), (-1.08, 0.53, -0.93, 1.17, 0.655), (-1.30, 0.75, -1.20, 1.36, 0.62), (-1.40, 1.04, -1.38, 1.49, 0.585), (-1.445, 1.30, -1.48, 1.545, 0.56), (-1.49, 1.47, -1.535, 1.555, 0.55), (-1.57, 1.545, -1.575, 1.55, 0.545)]
FINE = smooth(STATIONS, 4)
LAST = len(FINE) - 1


def hull(i, v, off=0.0):
    """The point at station i (0..LAST, broken numbers too); v runs from the keel (0) over the turn to the edge (1)."""
    i = min(max(i, 0), LAST - 1e-6)
    k = int(i)
    by, bz, gy, gz, w = FINE[k] + (FINE[k + 1] - FINE[k]) * (i - k)
    a, n = v * math.pi / 2, 2 / 3.8
    x = math.sin(a) ** n
    h = 1 - max(0.0, math.cos(a)) ** n
    x *= 1 + 0.05 * math.sin(math.pi * min(1, h)) - 0.0 * h
    crown = 0.07 * max(0, (i - LAST * 0.80) / (LAST * 0.20)) ** 1.5 + 0.035 * max(0, 1 - i / (LAST * 0.2)) ** 1.2
    p = np.array([w * x, by + (gy - by) * h, bz + (gz - bz) * h + crown * (1 - min(1, x) ** 2)])
    if off:
        e = 0.02
        du = hull(min(i + e, LAST), v) - hull(max(i - e, 0), v)
        dv = hull(i, min(v + e, 1)) - hull(i, max(v - e, 0))
        nrm = np.cross(dv, du)
        nrm /= np.linalg.norm(nrm) + 1e-9
        p = p + nrm * off
    return p


# Even steps along the profile: the superellipse bunches its points otherwise.
TURN = [0, 0.012, 0.05, 0.12, 0.22, 0.33, 0.43, 0.52, 0.62, 0.73, 0.84, 0.93, 0.98, 1.0]
BELLY = 0.33


class Skin:
    """Finds the outside of the body from the side or from behind."""
    def __init__(self):
        rows = [[hull(i, v) for v in np.linspace(0, 1, 40)] for i in range(LAST + 1)]
        n, k = len(rows), len(rows[0])
        self.tree = BVHTree.FromPolygons([Vector(p) for r in rows for p in r], [(i * k + j, i * k + j + 1, (i + 1) * k + j + 1, (i + 1) * k + j) for i in range(n - 1) for j in range(k - 1)])

    def side(self, y, z, off=0.0):
        hit, nrm, _, _ = self.tree.ray_cast(Vector((2, y, z)), Vector((-1, 0, 0)))
        assert hit, f"nothing at y {y}, z {z}"
        return np.array(hit) + np.array(nrm if nrm.x > 0 else -nrm) * off

    def inner(self, y, z):
        hit, _, _, _ = self.tree.ray_cast(Vector((0.0, y, z)), Vector((1, 0, 0)))
        return hit.x if hit else None


def spiral(at, r, turns, start, way=1, steps=9, tail=()):
    """A volute that ends in its middle, in (y, z)."""
    pts = list(tail)
    if tail:
        # Leaves the stem where it touches the circle, so the line has no corner.
        away = (tail[-1][0] - at[0], tail[-1][1] - at[1])
        far = math.hypot(*away)
        if far > r:
            start = math.degrees(math.atan2(away[1], away[0]) + way * math.acos(r / far))
    many = int(steps * turns)
    for k in range(many + 1):
        a = math.radians(start) + way * 2 * math.pi * turns * k / many
        q = r * (1 - 0.80 * k / many)
        pts.append((at[0] + q * math.cos(a), at[1] + q * math.sin(a)))
    return pts


# Half a bar: what lies on the body has no underside.
CARVED = [(1, -0.3), (0, 0.9), (-1, -0.3)]


def scroll(skin, pts, thick=0.015, thin=0.007, eye=True):
    """Lays a carved scroll onto the side: thick in its middle, thin at the start, with a bead in the eye."""
    n = len(pts)
    line = [skin.side(y, z, 0.003) for y, z in pts]
    size = [(thin + (thick - thin) * math.sin(math.pi * min(1, 0.12 + 0.9 * k / (n - 1))) ** 0.8, 0.011) for k in range(n)]
    out = [bar("gold", line, size, up=(1, 0, 0), per=2, profile=CARVED, open_=True)]
    if eye:
        out.append(ball("gold", line[-1], (0.012, 0.021, 0.021), 6, 4))
    return out


def leaf(skin, at, angle, long, wide):
    a = math.radians(angle)
    line, size = [], []
    for k in range(6):
        t = k / 5
        b = a + 0.5 * (t - 0.2)
        line.append(skin.side(at[0] + long * t * math.cos(b), at[1] + long * t * math.sin(b), 0.003))
        size.append((max(0.002, wide * math.sin(math.pi * (0.12 + 0.86 * t)) ** 1.1), 0.013))
    return bar("gold", line, size, up=(1, 0, 0), per=1, profile=[(1, -0.3), (0, 0.9), (-1, -0.3)], open_=True, angle=30)


def pillow(place, wide, high, pitch, deep, thick, nu, nv):
    """A buttoned cushion. place(a, b, out) puts it into the world; gives its rows and the places of the buttons."""
    e = lambda t: math.copysign(1 - (1 - abs(t)) ** 1.8, t)
    rows = []
    for j in range(nv + 1):
        b = e(2 * j / nv - 1)
        row = []
        for i in range(nu + 1):
            a = e(2 * i / nu - 1)
            x, y = a * wide, b * high
            p = abs(math.sin(math.pi * (x / pitch + y / pitch)) * math.sin(math.pi * (x / pitch - y / pitch))) ** 0.55
            edge = ((1 - abs(a) ** 7) * (1 - abs(b) ** 7)) ** 0.42
            row.append(place(x, y, thick * edge - deep * (1 - p) * edge))
        rows.append(row)
    dots = []
    for m in range(-20, 21):
        for n in range(-20, 21):
            x, y = (m + n) * pitch / 2, (m - n) * pitch / 2
            if abs(x) < wide * 0.93 and abs(y) < high * 0.88:
                dots.append(place(x, y, thick - deep + 0.004))
    return rows, dots


def sled():
    """Gives the right half, which is mirrored, and what stands in the middle."""
    half, mid = [], []
    skin = Skin()
    steps = range(0, LAST + 1)
    rows = [[hull(i, v) for v in TURN] for i in steps]
    cut = next(k for k, v in enumerate(TURN) if v >= BELLY)
    inner = [[hull(i, v, -0.030) for v in TURN[::2] + [1.0]] for i in range(0, LAST + 1, 2)]
    for r in inner:
        r[0][0] = 0
    half.append(sheet("red", [r[cut:] for r in rows]))
    half.append(sheet("wine", [r[:cut + 1] for r in rows]))
    half.append(sheet("velvet", [r[2:] for r in inner[1:-1]], flip=True))
    half.append(sheet("velvet", [r[:3] for r in inner[1:15]], flip=True))
    half.append(sheet("velvet", [r[:3] for r in inner[21:-1]], flip=True))
    edge = lambda i, off=0.0: hull(i, 1.0) + np.array([-0.012, 0, off])
    ends = lambda i, lift: [np.array([x * hull(i, 1.0)[0], hull(i, 0.0)[1], hull(i, 1.0)[2] + (hull(i, 0.0)[2] - hull(i, 1.0)[2]) * (1 - x * x) + lift]) for x in (0.0, 0.08, 0.4, 0.75, 0.93)]
    rim = ends(0, 0) + [edge(i) for i in range(0, LAST + 1, 2)] + ends(LAST, 0)[::-1]
    half.append(bar("gold", rim, 0.027, up=(0.3, 0.2, 1), sides=7, per=1))
    # A second line below the edge, and one where the side turns into the belly.
    half.append(bar("gold", [hull(i, 0.80, 0.002) for i in range(9, LAST - 5, 2)], 0.0085, up=(1, 0, 0), sides=4, per=1))
    half.append(bar("gold", [hull(i, BELLY, 0.003) for i in range(8, LAST - 3, 2)], (0.017, 0.012), up=(1, 0, 0), sides=5, per=1))
    # Bands around the belly, seen from the street.
    for i in (24, 33, 42):
        half.append(bar("gold", [hull(i, v, 0.007) for v in np.linspace(0, BELLY, 8)], (0.028, 0.014), up=(0, 0, -1), per=1, profile=[(1, -0.5), (0.8, 0.8), (-0.8, 0.8), (-1, -0.5)], open_=True, angle=40))
    for v in (0.028, 0.10, 0.20):
        half.append(bar("wood", [hull(i, v, 0.004) for i in range(15, LAST - 17, 3)], (0.017, 0.010), up=(0, 0, -1), per=1, profile=[(1, -0.5), (0.8, 0.8), (-0.8, 0.8), (-1, -0.5)], open_=True, angle=40))

    # Carving on the side: a star in the middle, vines that roll out of it to both ends.
    star = (0.10, 0.675)
    for k in range(8):
        a = 45 * k
        half.append(leaf_star(skin, star, a, 0.092 if k % 2 == 0 else 0.062))
    half.append(ball("gold", skin.side(*star, 0.006), (0.016, 0.026, 0.026), 10, 6))
    vines = [
        ([(0.21, 0.665), (0.31, 0.72)], (0.43, 0.70), 0.088, 1.45, 130, -1), ([(0.30, 0.625), (0.45, 0.595), (0.62, 0.63)], (0.75, 0.735), 0.105, 1.5, 225, 1),
        ([(0.66, 0.655), (0.86, 0.735), (0.95, 0.83)], (1.045, 0.905), 0.080, 1.35, 200, -1),
        ([(-0.01, 0.665), (-0.10, 0.72)], (-0.225, 0.70), 0.092, 1.45, 50, 1), ([(-0.09, 0.62), (-0.24, 0.59), (-0.42, 0.625)], (-0.575, 0.745), 0.118, 1.55, 315, -1),
        ([(-0.46, 0.65), (-0.70, 0.735), (-0.79, 0.85)], (-0.905, 0.955), 0.112, 1.5, 335, 1), ([(-0.80, 0.80), (-0.97, 0.82), (-1.08, 0.93)], (-1.13, 1.09), 0.098, 1.5, 285, -1)]
    for tail, at, r, turns, start, way in vines:
        half += scroll(skin, spiral(at, r, turns, start, way, tail=tail))
    for at, a, long, wide in (((0.33, 0.62), -35, 0.10, 0.014), ((0.60, 0.63), 100, 0.12, 0.015), ((0.86, 0.74), -10, 0.12, 0.015), ((0.93, 0.83), 130, 0.10, 0.013),
                              ((-0.12, 0.615), 200, 0.10, 0.014), ((-0.42, 0.625), 60, 0.13, 0.016), ((-0.71, 0.745), 185, 0.13, 0.016), ((-0.80, 0.86), 45, 0.11, 0.015), ((-1.01, 0.85), 200, 0.11, 0.015)):
        half.append(leaf(skin, at, a, long, wide))

    # Runners: a wooden beam with a golden shoe, rolled up in front.
    X = 0.70
    way = [(-1.60, 0.115), (-1.50, 0.075), (-1.32, 0.055), (-0.9, 0.05), (-0.3, 0.05), (0.3, 0.05), (0.9, 0.055), (1.28, 0.115), (1.58, 0.29), (1.79, 0.57), (1.86, 0.86), (1.775, 1.085), (1.60, 1.14), (1.475, 1.03), (1.49, 0.88), (1.60, 0.845), (1.655, 0.93)]
    high = [0.024] + [0.032] * 7 + [0.031, 0.029, 0.026, 0.024, 0.022, 0.019, 0.016, 0.013, 0.012]
    fine = smooth(way, 3)
    d = np.gradient(fine, axis=0)
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    normal = np.stack([-d[:, 1], d[:, 0]], 1)
    h = smooth([[v] for v in high], 3)[:, 0]

    def runner(off, size, paint, cut):
        pos = fine + normal * off[:, None]
        verts, k = [], len(cut)
        for p, n, s in zip(pos, normal, size):
            verts += [(X + a * s[0], p[0] + n[0] * b * s[1], p[1] + n[1] * b * s[1]) for a, b in cut]
        n = len(pos)
        faces = [(i * k + j, i * k + (j + 1) % k, (i + 1) * k + (j + 1) % k, (i + 1) * k + j) for i in range(n - 1) for j in range(k)] + [tuple(range(k)), tuple((n - 1) * k + j for j in range(k))]
        along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pos, axis=0), axis=1))])
        side = [0.0] + list(np.cumsum([math.dist(cut[j], cut[(j + 1) % k]) * 0.03 for j in range(k)]))
        corners = [(along[a], side[b]) for i in range(n - 1) for j in range(k) for a, b in ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j))] + [(0, side[j]) for j in range(k)] + [(along[-1], side[j]) for j in range(k)]
        return turned(mesh(paint, verts, faces, [(along[i], 0.05 * j / k, 0) for i in range(n) for j in range(k)], 35, corners=corners))
    half.append(runner(np.zeros(len(h)), np.stack([0.021 + h * 0.15, h], 1), "wood", CHAMFER))
    half.append(runner(-h - 0.007, np.stack([0.026 + h * 0.15, np.full(len(h), 0.011)], 1), "gold", [(1, 1), (-1, 1), (-0.8, -1), (0.8, -1)]))
    half.append(ball("gold", (X, 1.655, 0.945), 0.040, 12, 8))
    half.append(ball("gold", (X, -1.61, 0.12), 0.034, 10, 6))
    # Turned legs with a scroll on either side, and a beam from left to right.
    for y in (-0.92, -0.16, 0.60):
        foot, top = 0.085, skin_low(skin, 0.56, y)
        line = [(X, y, foot), (X - 0.004, y, foot + 0.05), (X - 0.02, y, foot + 0.13), (X - 0.05, y, foot + 0.21), (X - 0.09, y, foot + 0.28), (X - 0.145, y, top + 0.022)]
        half.append(bar("gold", line, [0.034, 0.020, 0.031, 0.018, 0.027, 0.036], up=(0, 1, 0), sides=7, per=2))
        for s in (-1, 1):
            c = [(X, y + s * 0.30, foot), (X - 0.008, y + s * 0.19, foot + 0.045), (X - 0.03, y + s * 0.085, foot + 0.13), (X - 0.05, y + s * 0.085, foot + 0.215), (X - 0.05, y + s * 0.15, foot + 0.245), (X - 0.045, y + s * 0.185, foot + 0.20), (X - 0.04, y + s * 0.155, foot + 0.165)]
            half.append(bar("gold", c, [0.012, 0.017, 0.018, 0.016, 0.014, 0.012, 0.010], up=(1, 0, 0), sides=5, per=2))
            half.append(ball("gold", c[-1], 0.018, 6, 4))
        mid.append(bar("wood", [(-0.665, y, 0.245), (-0.35, y, 0.29), (0, y, 0.305), (0.35, y, 0.29), (0.665, y, 0.245)], (0.026, 0.024), up=(0, 0, 1), per=2, profile=CHAMFER, angle=35))
        mid.append(ball("gold", (0, y, 0.300), (0.045, 0.040, 0.036), 10, 6))
    y = 1.30
    half.append(bar("gold", [(X, 1.40, 0.20), (0.67, 1.335, 0.32), (0.60, 1.25, 0.45), (0.52, 1.16, 0.60), (0.465, 1.105, 0.69)], [0.022, 0.018, 0.026, 0.017, 0.028], up=(1, 0, 0), sides=8, per=3))
    half.append(bar("gold", [(X, 1.475, 0.98), (0.58, 1.40, 0.995), (0.44, 1.325, 1.02)], [0.016, 0.013, 0.022], up=(0, 0, 1), sides=6, per=3))

    # Lanterns on brackets at the shoulders of the dash.
    lx, ly, lz = 0.715, 1.27, 1.345
    start = hull(14.6, 0.97)
    half.append(bar("gold", [start, start + (0.05, 0.01, 0.10), (lx - 0.10, ly, lz + 0.26), (lx - 0.02, ly, lz + 0.285), (lx + 0.035, ly, lz + 0.235), (lx, ly, lz + 0.205)], [0.022, 0.016, 0.015, 0.014, 0.011, 0.010], up=(0, 1, 0), sides=7, per=4))
    half += [moved(o, (lx, ly, lz)) for o in lantern()]
    POINTS["lantern"] = (lx, ly, lz)

    # Fir along the edge with bulbs and bows.
    rng = random.Random(24)
    line = []
    for i in np.linspace(14.5 + 6.5, LAST - 1.5, 90):
        k = (i - 21) / (LAST - 22.5)
        p = hull(i, 1.0)
        line.append(p + np.array([0.022, 0, 0.004 - 0.030 * abs(math.sin(math.pi * k * 4))]))
    half += fir(line, 0.052, rng)
    gone = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))])
    colours = ["warm", "bulb-red", "warm", "bulb-green", "warm", "bulb-blue"]
    for k, s in enumerate(np.arange(0.09, gone[-1] - 0.05, 0.135)):
        p = np.array([np.interp(s, gone, np.array(line)[:, i]) for i in range(3)])
        half.append(ball(colours[k % 6], p + np.array([0.047, 0, (-0.02, 0.018)[k % 2]]), (0.021, 0.021, 0.027), 7, 4, swatch=0.5))
    for p, big in ((line[0], 0.105), (line[-1], 0.12)):
        for o in bow("ribbon", big):
            o.data.transform(Matrix.Translation(Vector(p) + Vector((0.055, 0, 0))) @ Matrix.Rotation(math.radians(90), 4, "Z"))
            half.append(o)

    # A wreath on the stern.
    ring = [(0.185 * math.cos(a), -1.475 - 0.02 * math.sin(a), 1.10 + 0.185 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 40)]
    mid += fir(ring, 0.060, rng, needles=12, up=(0, 1, 0))
    for k in range(9):
        a = 2 * math.pi * (k + 0.5) / 9
        mid.append(ball(colours[(2 * k + 1) % 6 if k % 2 else 0], (0.185 * math.cos(a), -1.535, 1.10 + 0.185 * math.sin(a)), 0.023, 7, 4, swatch=0.5))
    mid += [moved(o, (0, -1.53, 0.93)) for o in bow("ribbon", 0.17)]

    # Floor, bench, cushion and back.
    fy = np.linspace(-1.22, 1.08, 14)
    keel = lambda y: max(0.50, float(np.interp(y, FINE[::-1, 0][:-12], FINE[::-1, 1][:-12])) + 0.07)
    floor = [[(s * (skin.inner(y, keel(y)) - 0.02), y, keel(y)) for s in (-1, 1)] for y in fy]
    mid.append(sheet("wood", floor, loc=[(p[1], p[0], 0) for r in floor for p in r]))
    wide = lambda z: skin.inner(0.38, z) - 0.028
    mid.append(sheet("red", [[(s * wide(z), 0.38, z) for s in (-1, 1)] for z in (0.50, 0.55, 0.62, 0.72, 0.86)], flip=True))
    for s in (-1, 1):
        for a, b in ((0.05, 0.55), (0.63, 0.95)):
            c = [(s * a, 0.55), (s * min(a + (b - a), wide(0.55) / wide(0.80) * b), 0.55), (s * b, 0.80), (s * a, 0.80)]
            c = [(x * wide(0.80), 0.385, z) for x, z in c]
            for p, q in zip(c, c[1:] + c[:1]):
                mid.append(bar("gold", [p, q], 0.008, up=(0, 1, 0), sides=4, per=1))
    rows, dots = pillow(lambda x, y, o: (x, 0.065 + y, 0.855 + o), 0.635, 0.355, 0.25, 0.050, 0.140, 36, 20)
    mid.append(sheet("velvet", rows))
    top = lambda x: 0.955 + 0.44 + 0.115 * math.cos(x / 0.62 * math.pi / 2)
    lean = lambda z: -0.355 - 0.10 * (z - 0.95)

    def back(x, y, o):
        z = 0.86 + (y / 0.28 + 1) / 2 * (top(x) - 0.86)
        return (x, lean(z) + o, z)
    rows, more = pillow(back, 0.60, 0.28, 0.25, 0.050, 0.105, 36, 18)
    mid.append(sheet("velvet", rows, flip=True))
    mid += [ball("gold", p, 0.014, 5, 3) for p in dots + more]
    arch = [(x, lean(top(x)) - 0.02, top(x) + 0.004) for x in np.linspace(-0.625, 0.625, 13)]
    plank = [[(x, lean(z) - 0.004 - t, z) for z in (0.60, 0.9, top(x))] for x in np.linspace(-0.625, 0.625, 13) for t in (0.0,)]
    behind = [[(x, y - 0.045, z) for x, y, z in r] for r in plank]
    mid += [sheet("red", plank, flip=False), sheet("red", behind, flip=True)]
    mid.append(bar("gold", [(-0.625, lean(0.8) - 0.02, 0.86)] + arch + [(0.625, lean(0.8) - 0.02, 0.86)], 0.031, up=(0, 1, 0), sides=8, per=2))
    for s in (-1, 1):
        mid.append(ball("gold", (s * 0.625, arch[0][1], arch[0][2] + 0.035), 0.043, 10, 7))
    crest = arch[6]
    for s in (-1, 1):
        c = [(s * 0.02, crest[1], crest[2] + 0.02), (s * 0.12, crest[1], crest[2] + 0.055), (s * 0.20, crest[1], crest[2] + 0.030), (s * 0.19, crest[1], crest[2] - 0.0), (s * 0.15, crest[1], crest[2] + 0.018)]
        mid.append(bar("gold", c, [0.020, 0.018, 0.014, 0.011, 0.010], up=(0, 1, 0), sides=6, per=3))
    mid.append(lathe("gold", [(0.001, 0), (0.030, 0.012), (0.018, 0.035), (0.034, 0.06), (0.026, 0.09), (0.001, 0.115)], (0, crest[1], crest[2] + 0.015), 10, angle=None))

    # The swingletree the traces hang on.
    ty, tz = 1.49, 0.72
    mid.append(bar("wood", [(-0.46, ty, tz), (-0.25, ty, tz), (0, ty, tz), (0.25, ty, tz), (0.46, ty, tz)], [0.020, 0.028, 0.036, 0.028, 0.020], sides=8, per=2))
    for s in (-1, 1):
        mid.append(lathe("gold", [(0.001, -0.045), (0.029, -0.04), (0.029, 0.012), (0.034, 0.018), (0.034, 0.030), (0.020, 0.04), (0.001, 0.042)], (s * 0.46, ty, tz), 10, turn=(0, 90 * s, 0)))
        r = [(s * 0.46, ty + 0.035 + 0.030 * math.cos(a), tz + 0.030 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 9)[:-1]]
        mid.append(bar("gold", r, 0.008, up=(1, 0, 0), sides=5, per=1, closed=True))
        mid.append(bar("gold", [(s * 0.17, ty, tz), (s * 0.18, ty - 0.12, tz - 0.015), (s * 0.20, 1.17, 0.70)], [0.020, 0.015, 0.026], sides=7, per=3))
    POINTS["hitch"] = (0.46, ty + 0.05, tz)
    POINTS["trail"] = (X, -1.60, 0.10)
    POINTS["seat"] = (0.0, 0.05, 0.98)

    # The shaft between the first pair, a part of its own.
    pole = [bar("wood", [(0, 1.13, 0.60), (0, 1.7, 0.66), (0, 2.5, 0.83), (0, 3.3, 1.02), (0, 4.02, 1.13)], [(0.032, 0.036), (0.032, 0.036), (0.029, 0.033), (0.026, 0.029), (0.022, 0.024)], profile=CHAMFER, per=4, angle=35)]
    for y, z, r in ((1.72, 0.664, 0.042), (2.5, 0.83, 0.038), (3.3, 1.02, 0.034)):
        pole.append(lathe("gold", [(r * 0.8, -0.035), (r, -0.028), (r, -0.008), (r * 1.14, 0), (r, 0.008), (r, 0.028), (r * 0.8, 0.035)], (0, y, z), 12, turn=(-77, 0, 0)))
    pole.append(lathe("gold", [(0.001, -0.05), (0.030, -0.045), (0.030, 0.0), (0.040, 0.012), (0.028, 0.03), (0.036, 0.06), (0.030, 0.085), (0.001, 0.115)], (0, 4.02, 1.13), 12, turn=(-80, 0, 0), angle=30))
    pole.append(bar("wood", [(-0.27, 3.93, 1.085), (0, 3.93, 1.075), (0.27, 3.93, 1.085)], [0.017, 0.026, 0.017], sides=8, per=3))
    for s in (-1, 1):
        pole.append(ball("gold", (s * 0.28, 3.93, 1.085), 0.027, 10, 6))
        for x in (0.09, 0.18):
            pole.append(bell((s * x, 3.93, 1.04)))
    return half, mid, pole


def bell(at):
    return lathe("gold", [(0.001, -0.036), (0.022, -0.030), (0.031, -0.014), (0.033, -0.003), (0.036, 0.0), (0.033, 0.003), (0.030, 0.016), (0.018, 0.030), (0.006, 0.036), (0.006, 0.046)], at, 10, angle=30)


def leaf_star(skin, at, angle, long):
    a = math.radians(angle)
    line = [skin.side(at[0] + long * t * math.cos(a), at[1] + long * t * math.sin(a), 0.003) for t in (0.0, 0.3, 0.65, 1.0)]
    return bar("gold", line, [(0.008, 0.012), (0.016, 0.013), (0.010, 0.010), (0.001, 0.004)], up=(1, 0, 0), sides=4, per=2, angle=30)


def skin_low(skin, x, y):
    hit, _, _, _ = skin.tree.ray_cast(Vector((x, y, -1)), Vector((0, 0, 1)))
    return hit.z


def lantern():
    """Six-sided, its middle in the origin."""
    out = [lathe("gold", [(0.001, -0.150), (0.014, -0.146), (0.020, -0.130), (0.030, -0.118), (0.062, -0.112), (0.068, -0.104), (0.068, -0.092), (0.056, -0.086)], sides=6, angle=25),
           lathe("gold", [(0.070, 0.092), (0.092, 0.094), (0.092, 0.104), (0.066, 0.128), (0.050, 0.136), (0.050, 0.150), (0.056, 0.154), (0.034, 0.178), (0.012, 0.186), (0.012, 0.198), (0.020, 0.206), (0.012, 0.218), (0.001, 0.220)], sides=6, angle=25),
           lathe("warm", [(0.048, -0.090), (0.066, 0.094)], sides=6, flat=True, swatch=0.5)]
    for k in range(6):
        a = 2 * math.pi * k / 6
        c, s = math.cos(a), math.sin(a)
        out.append(bar("gold", [(0.054 * c, 0.054 * s, -0.092), (0.074 * c, 0.074 * s, 0.096)], 0.0075, up=(-s, c, 0), sides=4, per=1))
        b = 2 * math.pi * (k + 1) / 6
        out.append(bar("gold", [(0.0665 * c, 0.0665 * s, 0.03), (0.0665 * math.cos(b), 0.0665 * math.sin(b), 0.03)], 0.0045, sides=4, per=1))
    return out


# ---- the sack ----

AT = Vector((0, -0.93, 0.0))
AROUND, UPWARD = 72, 42


def cloth_sack():
    """Lets a bag of cloth fill up: full of air, tied at the neck, standing between the back of the bench and the stern."""
    verts, faces, pins = [], [], []
    neck = 36
    rng = random.Random(7)
    pleat = [0.6 + 0.8 * rng.random() for _ in range(AROUND)]
    for j in range(UPWARD + 1):
        t = j / neck
        for k in range(AROUND):
            a = 2 * math.pi * k / AROUND
            if j <= neck:
                r = 0.10 + 0.44 * math.sin(min(1, t * 1.7) * math.pi / 2) if t < 0.59 else 0.54 - 0.20 * ((t - 0.59) / 0.41) ** 1.5
                z = 0.53 + 0.99 * max(0, (t - 0.12) / 0.88) ** 0.9
            else:
                s = (j - neck) / (UPWARD - neck)
                r, z = 0.34 + 0.19 * s, 1.52 + 0.13 * math.sin(s * 2.0)
            fold = 0.028 * math.cos(a * 18) * pleat[k // 4 * 4] * max(0, 1 - abs(j - neck) / 22) ** 1.2
            verts.append((AT.x + (r + fold) * 1.04 * math.cos(a), AT.y + (r + fold) * 0.82 * math.sin(a), z))
            if j == neck:
                pins.append(len(verts) - 1)
    for j in range(UPWARD):
        for k in range(AROUND):
            faces.append((j * AROUND + k, j * AROUND + (k + 1) % AROUND, (j + 1) * AROUND + (k + 1) % AROUND, (j + 1) * AROUND + k))
    verts.append((AT.x, AT.y, 0.53))
    faces += [(len(verts) - 1, (k + 1) % AROUND, k) for k in range(AROUND)]
    m = bpy.data.meshes.new("bag")
    m.from_pydata(verts, [], faces)
    bag = bpy.data.objects.new("bag", m)
    bpy.context.collection.objects.link(bag)
    group = bag.vertex_groups.new(name="pin")
    group.add(pins, 1.0, "REPLACE")
    # What it leans on, and the corners of the presents inside.
    hard = [box("red", (0, -0.90, 0.47), (1.4, 1.2, 0.08)), box("red", (0, -0.40, 1.0), (1.4, 0.06, 1.3)), box("red", (0, -1.43, 1.0), (1.4, 0.06, 1.4)),
            box("red", (0.66, -0.9, 0.8), (0.06, 1.2, 0.7)), box("red", (-0.66, -0.9, 0.8), (0.06, 1.2, 0.7)),
            box("red", (0.30, -0.95, 0.98), (0.34, 0.36, 0.30), 0.03, (12, 14, 24)), box("red", (-0.31, -0.93, 0.80), (0.36, 0.32, 0.36), 0.03, (6, 18, -28)), box("red", (-0.18, -1.02, 1.16), (0.32, 0.30, 0.24), 0.03, (16, -20, 40)), box("red", (0.22, -0.88, 0.70), (0.4, 0.4, 0.2), 0.03, (0, 0, 10))]
    for o in hard:
        o.modifiers.new("hit", "COLLISION")
        o.collision.thickness_outer = 0.012
        o.collision.cloth_friction = 12
    mod = bag.modifiers.new("cloth", "CLOTH")
    s = mod.settings
    s.quality, s.mass, s.vertex_group_mass, s.shrink_min = 8, 0.35, "pin", -0.10
    s.tension_stiffness = s.compression_stiffness = 18
    s.shear_stiffness, s.bending_stiffness = 8, 0.6
    s.use_pressure, s.uniform_pressure_force = True, 2.2
    mod.collision_settings.distance_min = 0.008
    mod.collision_settings.use_self_collision = True
    mod.collision_settings.self_distance_min = 0.006
    mod.point_cache.frame_end = 60
    scene = bpy.context.scene
    for f in range(1, 46):
        scene.frame_set(f)
    done = bpy.data.meshes.new_from_object(bag.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    out = np.array([v.co[:] for v in done.vertices])
    for o in hard + [bag]:
        bpy.data.objects.remove(o)
    size = out.max(0) - out.min(0)
    print("SACK", out.min(0).round(2), out.max(0).round(2))
    assert size.max() < 1.8, "the cloth has blown up"
    return out, faces, neck


def presents_above():
    out = []
    out += gift("paper-green", "ribbon-red", (0.17, -0.93, 1.66), (0.31, 0.29, 0.30), (10, 12, 22))
    out += gift("paper-red", "ribbon", (-0.16, -1.06, 1.67), (0.28, 0.25, 0.33), (-12, -10, 48))
    out += gift("paper-blue", "ribbon-white", (-0.11, -0.80, 1.63), (0.27, 0.25, 0.25), (14, -14, -14))
    out += gift("paper-white", "ribbon-red", (0.10, -1.16, 1.58), (0.24, 0.20, 0.26), (-20, 14, 8), knot=False)
    out += [cane((0.27, -0.78, 1.72), (12, 22, 30), 0.95), cane((-0.30, -0.90, 1.69), (-6, -20, 200), 0.9)]
    return out


def cord(verts, neck):
    ring = np.array([verts[neck * AROUND + k] for k in range(0, AROUND, 3)])
    c = ring.mean(0)
    line = [c + (p - c) * 1.035 for p in ring]
    out = [bar("rope", line, 0.021, sides=6, per=1, closed=True), bar("rope", [p + np.array([0, 0, 0.036]) for p in line], 0.019, sides=6, per=1, closed=True)]
    k = line[0]
    out.append(ball("rope", k + (0.02, 0, 0.018), 0.042, 9, 6))
    out.append(bar("rope", [k + (0.03, 0, 0.01), k + (0.10, 0.03, -0.05), k + (0.125, 0.05, -0.17), k + (0.13, 0.05, -0.27)], [0.016, 0.016, 0.016, 0.023], up=(0, 1, 0), sides=6, per=3))
    out.append(bar("rope", [k + (0.03, 0, 0.01), k + (0.09, -0.05, -0.04), k + (0.12, -0.08, -0.13), k + (0.125, -0.085, -0.20)], [0.016, 0.016, 0.016, 0.023], up=(0, 1, 0), sides=6, per=3))
    return out


def reverse(obj, paint=None):
    """The other side of a sheet of cloth."""
    o = bpy.data.objects.new("reverse", obj.data.copy())
    bpy.context.collection.objects.link(o)
    o.data.flip_normals()
    if paint:
        o.data.materials[0] = material(paint)
    return o


def kept_in(verts):
    """Pushes cloth back that has gone through the floor or the side."""
    skin, out, stern = Skin(), verts.copy(), FINE[LAST * 3 // 4:]
    for v in out:
        v[2] = max(v[2], 0.52, float(np.interp(v[1], FINE[::-1, 0][:-12], FINE[::-1, 1][:-12])) + 0.075)
        v[1] = max(v[1], float(np.interp(v[2], stern[:, 1], stern[:, 0])) + 0.06)
        far = skin.inner(v[1], v[2])
        if far:
            v[0] = math.copysign(min(abs(v[0]), far - 0.05), v[0])
    return out


def thinned(obj, ratio):
    """Fewer triangles; the ones that shape the folds stay."""
    d = obj.modifiers.new("thin", "DECIMATE")
    d.ratio = ratio
    m = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    obj.modifiers.clear()
    obj.data = m
    return obj


def sacks():
    verts, faces, neck = cloth_sack()
    loc = [(0.55 * math.pi * abs(1 - 2 * (i % AROUND) / AROUND), 0.03 * (i // AROUND), 0) for i in range(len(verts))]
    verts = kept_in(verts)
    lip = [f for f in faces if min(f) >= neck * AROUND]
    whole = [thinned(mesh("burlap", verts, [f for f in faces if min(f) < neck * AROUND], loc), 0.42)]
    outer = thinned(mesh("burlap", verts, lip, loc), 0.6)
    whole += [outer, reverse(outer)]
    whole += cord(verts, neck) + presents_above()

    # Torn: sunk together, two long gashes, the presents roll out over the side and the stern.
    rng = random.Random(3)
    low = verts.copy()
    for v in low:
        t = max(0, v[2] - 0.55)
        fall = 0.88 + 0.10 * noise.noise(Vector((v[0] * 3, v[1] * 3, 2)))
        v[2] = 0.55 + t * fall - 0.06 * t * math.sin(v[0] * 7)
        v[0] += 0.10 * t + 0.03 * noise.noise(Vector((v[1] * 5, v[2] * 5, 5)))
        v[1] -= 0.12 * t
        c = np.array([AT.x, AT.y, v[2]])
        v[:2] = c[:2] + (v[:2] - c[:2]) * (1 + 0.10 * math.sin(math.pi * min(1, t)))
    gone = set()
    shut = lambda a: (a + math.pi) % (2 * math.pi) - math.pi
    rims = {}
    for n, f in enumerate(faces[:-AROUND]):
        j, k = divmod(f[0], AROUND)
        a = 2 * math.pi * (k + 0.5) / AROUND
        for at, wide, a0, a1 in ((0.10, 0.50, 17, 42), (math.pi * 1.36, 0.45, 18, 42), (math.pi * 0.88, 0.36, 20, 38)):
            m = (j - a0) / (a1 - a0)
            if not 0 <= m <= 1:
                continue
            width = wide * math.sin(math.pi * m) ** 0.7 * (0.8 + 0.35 * math.sin(j * 1.9) + 0.2 * math.sin(j * 4.1 + at))
            if abs(shut(a - at)) < width:
                gone.add(n)
    kept = [f for n, f in enumerate(faces) if n not in gone]
    left = {i for f in kept for i in f}
    edge = {i for n in gone for i in faces[n]} & left
    for i in edge:
        out_ = Vector((low[i][0] - AT.x, low[i][1] - AT.y, 0)).normalized()
        by = rng.uniform(0.02, 0.085)
        low[i] += np.array([out_.x * by, out_.y * by, rng.uniform(-0.06, 0.01)])
    outer = thinned(mesh("burlap", kept_in(low), kept, loc), 0.45)
    torn = [outer, reverse(outer, "inside")]
    # Rags that hang over the sides and the stern.
    for path, across, wide in ((((0.30, -1.02, 1.42), (0.54, -1.02, 1.45), (0.72, -1.01, 1.35), (0.805, -1.00, 1.16), (0.80, -0.99, 1.00), (0.815, -0.98, 0.84)), (0, 1, 0), 0.23),
                               (((-0.34, -0.80, 1.30), (-0.56, -0.80, 1.31), (-0.73, -0.80, 1.22), (-0.80, -0.80, 1.08), (-0.80, -0.81, 0.95), (-0.81, -0.82, 0.80)), (0, 1, 0), 0.17),
                               (((-0.20, -1.22, 1.50), (-0.22, -1.42, 1.68), (-0.24, -1.56, 1.69), (-0.25, -1.645, 1.58), (-0.26, -1.62, 1.44), (-0.27, -1.60, 1.33)), (1, 0, 0), 0.15)):
        rows = []
        line = smooth(path, 3)
        for i, q in enumerate(line):
            t = i / (len(line) - 1)
            half_ = wide * (1 - 0.75 * t ** 1.5)
            rows.append([q + np.array(across) * (half_ * u + rng.uniform(-0.03, 0.03) * (abs(u) == 1)) + np.array([0, 0, 0.018 * math.sin(u * 5 + i * 0.5) - (rng.uniform(0, 0.10) if i == len(line) - 1 else 0)]) for u in (-1, -0.66, -0.33, 0, 0.33, 0.66, 1)])
        rag = sheet("burlap", rows, loc=[(0.03 * k, 0.04 * i, 0) for i in range(len(rows)) for k in range(7)])
        torn += [rag, reverse(rag)]
    for o in torn:
        b = bmesh.new()
        b.from_mesh(o.data)
        bmesh.ops.delete(b, geom=[v for v in b.verts if not v.link_faces], context="VERTS")
        b.to_mesh(o.data)
        b.free()
    line = [(0.16, -0.62, 1.32), (0.40, -0.70, 1.28), (0.58, -0.80, 1.17), (0.70, -0.82, 1.13), (0.775, -0.84, 0.98), (0.765, -0.82, 0.84)]
    torn.append(bar("rope", line, [0.018] * 5 + [0.026], up=(0, 1, 0), sides=7, per=4))
    for paper, ribbon, at, size, turn in (
            ("paper-green", "ribbon-red", (0.40, -1.00, 1.19), (0.31, 0.29, 0.29), (24, 28, 32)), ("paper-red", "ribbon", (-0.06, -1.16, 1.56), (0.28, 0.25, 0.30), (-34, -8, 24)),
            ("paper-blue", "ribbon-white", (-0.47, -0.90, 1.18), (0.29, 0.26, 0.27), (12, -34, -20)), ("paper-white", "ribbon-red", (0.24, -1.20, 1.44), (0.25, 0.22, 0.26), (-40, 24, -18)),
            ("paper-red", "ribbon-white", (0.06, -0.86, 1.24), (0.32, 0.30, 0.26), (14, 8, 60)), ("paper-green", "ribbon", (-0.18, -0.70, 1.22), (0.22, 0.22, 0.22), (30, 20, 10))):
        torn += gift(paper, ribbon, at, size, turn)
    torn += [cane((0.62, -0.68, 1.12), (40, 70, 20), 0.9), cane((-0.30, -1.10, 1.52), (-50, -20, 160), 0.9)]
    return whole, torn


# ---- paint ----

def material(name):
    if name in MATERIALS:
        return MATERIALS[name]
    m = MATERIALS[name] = bpy.data.materials.new(name)
    if name in SWATCH:
        return m
    p = PAINTS[name]
    m.use_nodes = True
    t = m.node_tree
    N, L = t.nodes, t.links
    shade = N["Principled BSDF"]

    def node(kind, inputs=(), **props):
        n = N.new("ShaderNode" + kind)
        for k, v in props.items():
            setattr(n, k, v)
        for k, v in dict(inputs).items():
            if hasattr(v, "is_output"):
                L.new(v, n.inputs[k])
            else:
                n.inputs[k].default_value = v
        return n

    def maths(op, a, b=0.0):
        n = node("Math", {0: a, 1: b}, operation=op)
        return n.outputs[0]

    def mix(f, a, b, kind="MIX"):
        n = node("Mix", {0: f, 6: a, 7: b}, data_type="RGBA", blend_type=kind)
        return n.outputs[2]
    loc = node("Attribute", attribute_name="loc").outputs["Vector"]
    where = node("NewGeometry")
    xyz = node("SeparateXYZ", {0: loc}).outputs
    a, b = (*p["a"], 1), (*p["b"], 1)
    big = node("TexNoise", {"Vector": where.outputs["Position"], "Scale": 5.0, "Detail": 5.0}).outputs[0]
    fine = node("TexNoise", {"Vector": where.outputs["Position"], "Scale": 60.0, "Detail": 4.0}).outputs[0]
    bump, deep = fine, 0.0006
    grain = p["grain"]
    sharp = lambda v, lo, hi: node("MapRange", {0: v, 1: lo, 2: hi}).outputs[0]
    if grain == "cloud":
        f = sharp(big, 0.3, 0.7)
    elif grain == "velvet":
        f, deep = sharp(node("TexNoise", {"Vector": where.outputs["Position"], "Scale": 22.0, "Detail": 6.0}).outputs[0], 0.3, 0.7), 0.0015
    elif grain == "wood":
        w = node("TexNoise", {"Vector": node("Mapping", {"Vector": loc, "Scale": (2.0, 55.0, 55.0)}).outputs[0], "Scale": 1.6, "Detail": 7.0, "Distortion": 0.6}).outputs[0]
        f, bump, deep = sharp(w, 0.35, 0.65), w, 0.002
    elif grain == "weave":
        s = 2 * math.pi / 0.020
        c = maths("MULTIPLY", maths("SINE", maths("MULTIPLY", xyz[0], s)), maths("SINE", maths("MULTIPLY", xyz[1], s)))
        f = maths("ADD", maths("MULTIPLY", c, 0.28), sharp(big, 0.25, 0.75))
        bump, deep = c, 0.0035
    elif grain == "rope":
        c = maths("SINE", maths("ADD", maths("MULTIPLY", xyz[0], 2 * math.pi / 0.045), maths("MULTIPLY", xyz[1], 2 * math.pi * 2 / 0.05)))
        f, bump, deep = sharp(c, 0.6, -0.9), c, 0.010
    elif grain == "stripes":
        f = sharp(maths("SINE", maths("MULTIPLY", maths("ADD", maths("ADD", xyz[0], xyz[1]), xyz[2]), 2 * math.pi / 0.085)), 0.62, 0.72)
    elif grain == "check":
        f = maths("MULTIPLY", maths("ADD", sharp(maths("SINE", maths("MULTIPLY", maths("ADD", xyz[0], xyz[1]), 2 * math.pi / 0.07)), 0.45, 0.55), sharp(maths("SINE", maths("MULTIPLY", xyz[2], 2 * math.pi / 0.07)), 0.45, 0.55)), 0.5)
    elif grain == "dots":
        d = node("TexVoronoi", {"Vector": loc, "Scale": 17.0, "Randomness": 0.0}).outputs[0]
        f = sharp(d, 0.30, 0.25)
    elif grain == "candy":
        f = sharp(maths("SINE", maths("ADD", maths("MULTIPLY", xyz[0], 2 * math.pi / 0.11), maths("MULTIPLY", xyz[1], 2 * math.pi / 0.05))), 0.0, 0.1)
    colour = mix(f, a, b)
    colour = mix(maths("MULTIPLY", sharp(fine, 0.35, 0.75), 0.22), colour, (0.0, 0.0, 0.0, 1))
    worn = mix(1.0, colour, (0.10, 0.09, 0.08, 1), "ADD") if grain != "velvet" else mix(1.0, colour, (0.03, 0.12, 0.06, 1), "ADD")
    colour = mix(maths("MULTIPLY", sharp(where.outputs["Pointiness"], 0.51, 0.60), min(1.0, p["wear"] * 2.2)), colour, worn)
    L.new(colour, shade.inputs["Base Color"])
    L.new(colour, shade.inputs["Emission Color"])
    shade.inputs["Emission Strength"].default_value = 1.0
    L.new(node("Bump", {"Height": bump, "Distance": deep}).outputs[0], shade.inputs["Normal"])
    return m


def join(name, objs):
    ctx = bpy.context
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    ctx.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = ctx.view_layer.objects.active
    o.name = o.data.name = name
    return o


def unwrap(objs):
    """Gives every painted face its own place above the strips."""
    def choose(all_):
        for o in objs:
            plain = {i for i, m in enumerate(o.data.materials) if m.name in SWATCH}
            own = [d.value for d in o.data.attributes["own"].data]
            for part in (o.data.vertices, o.data.edges, o.data.polygons):
                part.foreach_set("select", [False] * len(part))
            for p in o.data.polygons:
                p.select = p.material_index not in plain and (all_ or not own[p.index])
    scene = bpy.context.scene
    scene.tool_settings.mesh_select_mode = (False, False, True)
    scene.tool_settings.use_uv_select_sync = False
    choose(False)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(75), island_margin=0.0, area_weight=0.3)
    bpy.ops.object.mode_set(mode="OBJECT")
    choose(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in objs:
        uv = o.data.uv_layers[0].data
        rooms = [PAINTS[m.name]["room"] if m.name in PAINTS else None for m in o.data.materials]
        for p in o.data.polygons:
            k = rooms[p.material_index]
            if k:
                for l in p.loop_indices:
                    uv[l].uv = uv[l].uv * k
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, scale=True, margin_method="FRACTION", margin=0.0016, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in objs:
        plain = {i for i, m in enumerate(o.data.materials) if m.name in SWATCH}
        uv = o.data.uv_layers[0].data
        for p in o.data.polygons:
            if p.material_index not in plain:
                for l in p.loop_indices:
                    u = uv[l].uv
                    uv[l].uv = (u.x, STRIP + 0.004 + (0.996 - STRIP) * u.y)


def grown(pixels, by=8):
    """Fills the gaps around the painted places (below 0 is empty) from their neighbours."""
    for _ in range(by):
        empty = pixels[..., 0] < -0.5
        total, many = np.zeros_like(pixels), np.zeros(pixels.shape[:2], np.float32)
        for axis, step in ((0, 1), (0, -1), (1, 1), (1, -1)):
            near = np.roll(pixels, step, axis)
            good = near[..., 0] > -0.5
            total += near * good[..., None]
            many += good
        fill = empty & (many > 0)
        pixels[fill] = total[fill] / many[fill][:, None]
    pixels[pixels[..., 0] < -0.5] = 0
    return pixels


def bake(parts):
    """parts: (object, what stands around it). Gives the painted atlas and its normal map as arrays, rows from the bottom."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA", "HIP", "ONEAPI"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            if any(d.type == kind for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == kind
                scene.cycles.device = "GPU"
                print("BAKE on", kind)
                break
        except TypeError as e:
            print("BAKE without", kind, e)
    world = scene.world or bpy.data.worlds.new("w")
    scene.world = world
    world.light_settings.distance = 0.45
    pics = {}
    for kind, samples in (("EMIT", 4), ("AO", 16 if DRAFT else 96), ("NORMAL", 4)):
        img = pics[kind] = bpy.data.images.new(kind, ATLAS, ATLAS, alpha=False, float_buffer=True)
        img.colorspace_settings.name = "Non-Color"
        img.pixels.foreach_set(np.full(ATLAS * ATLAS * 4, -1, np.float32))
        for m in MATERIALS.values():
            m.use_nodes = True
            n = m.node_tree.nodes.get("target") or m.node_tree.nodes.new("ShaderNodeTexImage")
            n.name, n.image = "target", img
            m.node_tree.nodes.active = n
        scene.cycles.samples = samples
        for o, around in parts:
            for other in scene.objects:
                other.hide_render = other is not o and other not in around
            bpy.ops.object.select_all(action="DESELECT")
            o.select_set(True)
            bpy.context.view_layer.objects.active = o
            bpy.ops.object.bake(type=kind, margin=0, use_clear=False, normal_space="TANGENT")
    get = lambda k: np.array(pics[k].pixels[:], np.float32).reshape(ATLAS, ATLAS, 4)[..., :3]
    colour, shade, relief = [grown(get(k)) for k in ("EMIT", "AO", "NORMAL")]
    shade = shade[..., :1]
    # Shadows in the corners keep some of the colour instead of turning grey.
    colour = np.clip(colour, 0, 1) ** (1 + 0.35 * (1 - shade)) * (0.22 + 0.78 * np.clip(shade * 1.12, 0, 1) ** 1.3)
    srgb = np.where(colour < 0.0031308, 12.92 * colour, 1.055 * np.maximum(colour, 1e-6) ** (1 / 2.4) - 0.055)
    relief[relief.sum(2) < 0.2] = (0.5, 0.5, 1.0)
    high = int(ATLAS * STRIP) // ROWS
    u = np.linspace(0, 1, ATLAS)[:, None]
    fade = lambda a, b: np.array(a)[None] * (1 - u) + np.array(b)[None] * u
    stitch = ((np.arange(ATLAS) * 48 / ATLAS) % 1 < 0.6)[:, None]
    flat = {"fir": fade((0.03, 0.13, 0.06), (0.16, 0.42, 0.17)), "fir2": fade((0.03, 0.12, 0.07), (0.34, 0.56, 0.30)), "strap": fade((0.19, 0.095, 0.05), (0.19, 0.095, 0.05)),
            "warm": fade((1.0, 0.74, 0.34), (1.0, 0.74, 0.34)), "bulb-red": fade((1.0, 0.16, 0.10), (1.0, 0.16, 0.10)), "bulb-green": fade((0.25, 1.0, 0.35), (0.25, 1.0, 0.35)),
            "bulb-blue": fade((0.30, 0.60, 1.0), (0.30, 0.60, 1.0)), "bulb-gold": fade((1.0, 0.62, 0.15), (1.0, 0.62, 0.15))}
    relief[:high * ROWS] = (0.5, 0.5, 1.0)
    for name, row in SWATCH.items():
        srgb[row * high:(row + 1) * high] = flat[name][None]
    r = SWATCH["strap"] * high
    for y in (int(high * 0.22), int(high * 0.78)):
        w = max(1, high // 14)
        srgb[r + y - w:r + y + w] = np.where(stitch, (0.80, 0.60, 0.30), (0.12, 0.06, 0.03))[None]
    return np.clip(srgb, 0, 1), np.clip(relief, 0, 1)


def picture(pixels, name, side, quality):
    img = bpy.data.images.new(name, ATLAS, ATLAS, alpha=False)
    img.colorspace_settings.name = "sRGB" if name == "atlas" else "Non-Color"
    img.pixels.foreach_set(np.dstack([pixels, np.ones(pixels.shape[:2], np.float32)]).astype(np.float32).reshape(-1))
    if side != ATLAS:
        img.scale(side, side)
    img.filepath_raw, img.file_format = str(pathlib.Path(bpy.app.tempdir) / (name + ".jpg")), "JPEG"
    img.save(quality=quality)
    return img, pathlib.Path(img.filepath_raw).read_bytes()


# ---- the strap: one metre along y, straight; the game bends it ----

def strap():
    many = 24
    ring = [(0.006, 0.017), (-0.006, 0.017), (-0.006, -0.017), (0.006, -0.017)]
    v, f, uv = [], [], []
    row = SWATCH["strap"] / ROWS * STRIP
    for s in range(4):
        (xa, za), (xb, zb) = ring[s], ring[(s + 1) % 4]
        n = len(v)
        wide = s % 2 == 1
        for i in range(many + 1):
            t = i / many
            v += [(xa, t, za), (xb, t, zb)]
            uv += [(0.004 + 0.992 * t, row + STRIP / ROWS * (0.96 if wide else 0.45)), (0.004 + 0.992 * t, row + STRIP / ROWS * (0.04 if wide else 0.55))]
        f += [(n + 2 * i, n + 2 * i + 1, n + 2 * i + 3, n + 2 * i + 2) for i in range(many)]
    m = bpy.data.meshes.new("strap")
    m.from_pydata(v, [], f)
    m.uv_layers.new(name="uv")
    for l in m.loops:
        m.uv_layers[0].data[l.index].uv = uv[l.vertex_index]
    m.materials.append(material("strap"))
    o = bpy.data.objects.new("strap", m)
    bpy.context.collection.objects.link(o)
    middle = Vector((0, 0.5, 0))
    m.calc_loop_triangles()
    if sum((p.center - middle).dot(p.normal) for p in m.polygons) < 0:
        m.flip_normals()
    return o


# ---- file and pictures ----

def look_of(paint):
    if paint in PAINTS:
        return PAINTS[paint]["look"]
    return "cloth" if paint in ("fir", "fir2", "strap") else "glow"


def pack(path, parts, atlas, relief):
    out = bytearray(b"WCD1")
    for jpg in (atlas, relief):
        out += struct.pack("<I", len(jpg)) + jpg
    text = lambda s: struct.pack("<B", len(s)) + s.encode()
    out += struct.pack("<B", len(POINTS))
    for name, (x, y, z) in POINTS.items():
        out += text(name) + struct.pack("<3f", x, z, y)
    out += struct.pack("<B", len(parts))
    total = 0
    for name, obj in parts:
        m = obj.data
        m.calc_loop_triangles()
        known, verts, index = {}, [], {k: [] for k in LOOKS}
        normals, uvs = m.corner_normals, m.uv_layers[0].data
        for t in m.loop_triangles:
            corner = []
            for v, l in zip(t.vertices, t.loops):
                p, n, u = m.vertices[v].co, normals[l].vector, uvs[l].uv
                key = (*[round(c, 4) for c in p], *[round(c, 1) for c in n], round(u.x, 4), round(u.y, 4))
                if key not in known:
                    known[key] = len(verts)
                    verts.append(((p.x, p.z, p.y), (n.x, n.z, n.y), (u.x, u.y)))
                corner.append(known[key])
            # Swapping two axes turns the winding, and the front faces of the game are clockwise: both cancel out.
            if len(set(corner)) == 3:
                index[look_of(m.materials[t.material_index].name)] += corner
        assert len(verts) < 65536, name
        low, high = np.min([v[0] for v in verts], 0), np.max([v[0] for v in verts], 0)
        middle, step = (low + high) / 2, float((high - low).max()) / 2 / 32000
        out += text(name) + struct.pack("<4fH", step, *middle, len(verts))
        for p, n, u in verts:
            out += struct.pack("<3h3b2H", *[round((c - q) / step) for c, q in zip(p, middle)], *[max(-127, min(127, round(c * 127))) for c in n], *[max(0, min(65535, round(c * 65535))) for c in u])
        for k in LOOKS:
            out += struct.pack("<I", len(index[k])) + struct.pack(f"<{len(index[k])}H", *index[k])
        many = sum(map(len, index.values())) // 3
        total += many
        print(f"PART {name}: {len(verts)} vertices, {many} triangles {({k: len(v) // 3 for k, v in index.items()})}, from {low.round(2)} to {high.round(2)}")
    if path:
        path.write_bytes(out)
    print(f"PACKED {path} {len(out) // 1024} KB, {total} triangles, points {POINTS}")


def pictures(folder, parts, atlas, relief):
    folder.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    looks = {}
    for k, (metal, rough) in {"paint": (0.0, 0.28), "gold": (0.35, 0.32), "cloth": (0.0, 0.88), "glow": (0.0, 0.5)}.items():
        m = looks[k] = bpy.data.materials.new("show " + k)
        m.use_nodes = True
        m.use_backface_culling = True
        t = m.node_tree
        b = t.nodes["Principled BSDF"]
        tex = t.nodes.new("ShaderNodeTexImage")
        tex.image = atlas
        t.links.new(tex.outputs[0], b.inputs["Base Color"])
        b.inputs["Metallic"].default_value, b.inputs["Roughness"].default_value = metal, rough
        if k == "glow":
            t.links.new(tex.outputs[0], b.inputs["Emission Color"])
            b.inputs["Emission Strength"].default_value = 3
        else:
            n, i = t.nodes.new("ShaderNodeNormalMap"), t.nodes.new("ShaderNodeTexImage")
            i.image = relief
            t.links.new(i.outputs[0], n.inputs["Color"])
            t.links.new(n.outputs[0], b.inputs["Normal"])
    for o in list(scene.objects):
        o.hide_render = True
    shown = {}
    for name, obj in parts:
        m = obj.data.copy()
        names = [x.name for x in m.materials]
        for i, x in enumerate(names):
            m.materials[i] = looks[look_of(x)]
        shown[name] = o = bpy.data.objects.new("show " + name, m)
        scene.collection.objects.link(o)
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in {e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items} else "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 1000
    scene.view_settings.view_transform = "Standard"
    world = scene.world
    world.use_nodes = True
    sky = world.node_tree.nodes.get("Background") or world.node_tree.nodes.new("ShaderNodeBackground")
    world.node_tree.links.new(sky.outputs[0], (world.node_tree.nodes.get("World Output") or world.node_tree.nodes.new("ShaderNodeOutputWorld")).inputs[0])
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    scene.collection.objects.link(sun)
    lamps = []
    for at, power in (((0, 1.9, 2.9), 160), ((0, 0.6, -1.6), 160)):
        l = bpy.data.objects.new("lamp", bpy.data.lights.new("lamp", "POINT"))
        l.data.energy, l.data.color, l.location = power, (1, 0.75, 0.46), at
        scene.collection.objects.link(l)
        lamps.append(l)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam

    def shot(name, eye, target, lens=50, torn=False, night=False):
        shown["sack"].hide_render, shown["sack-torn"].hide_render = torn, not torn
        shown["strap"].hide_render = True
        sky.inputs[0].default_value = (0.012, 0.018, 0.045, 1) if night else (0.30, 0.38, 0.52, 1)
        sun.data.energy = 0.15 if night else 3.2
        for l in lamps:
            l.hide_render = not night
        cam.location, cam.data.lens = eye, lens
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / (name + ".png"))
        bpy.ops.render.render(write_still=True)

    shot("side", (5.4, 0.9, 1.5), (0, 0.25, 0.95), 50)
    shot("front", (3.4, 5.0, 2.2), (0, 0.3, 0.9), 52)
    shot("below", (4.2, 3.0, -2.6), (0, 0.2, 0.8), 50)
    shot("back", (-3.1, -4.1, 2.5), (0, -0.1, 0.95), 50)
    shot("near", (2.5, 1.5, 1.35), (0.5, 0.45, 0.85), 50)
    shot("seat", (1.5, 2.3, 2.6), (0, -0.1, 0.95), 45)
    shot("torn", (3.0, -3.0, 2.4), (0, -0.8, 1.0), 55, torn=True)
    shot("sack", (2.6, -2.7, 2.2), (0, -0.9, 1.15), 60)
    shot("night", (6.5, 4.0, -5.0), (0, 0.3, 0.8), 60, night=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
half, mid, pole = sled()
whole, torn = sacks()
half, mid, pole, whole, torn = [join(n, o) for n, o in (("half", half), ("mid", mid), ("pole", pole), ("sack", whole), ("sack-torn", torn))]
unwrap([half, mid, pole, whole, torn])
other = bpy.data.objects.new("mirrored", half.data.copy())
bpy.context.collection.objects.link(other)
other.data.transform(Matrix.Diagonal((-1, 1, 1, 1)))
other.data.flip_normals()
body = [half, other, mid, pole]
colour, relief = bake([(half, body), (mid, body), (pole, body), (whole, body), (torn, body)])
atlas, atlas_jpg = picture(colour, "atlas", ATLAS, 90)
bumps, bumps_jpg = picture(relief, "relief", ATLAS // 2, 92)
sled_ = join("sled", [half, other, mid])
parts = [("sled", sled_), ("pole", pole), ("sack", whole), ("sack-torn", torn), ("strap", strap())]
pack(None if DRAFT else HERE / "sled.bin", parts, atlas_jpg, bumps_jpg)
if ARGS:
    folder = pathlib.Path(ARGS[0])
    pictures(folder, parts, atlas, bumps)
    (folder / "atlas.jpg").write_bytes(atlas_jpg)
    (folder / "relief.jpg").write_bytes(bumps_jpg)
