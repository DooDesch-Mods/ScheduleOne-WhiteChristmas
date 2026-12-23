"""Models the Firework Battery, the Block Party and the Komodo 3000 and packs them into boxes.bin, see kit.py.

usage: blender --background --factory-startup --python-exit-code 1 --python Assets/fireworks/boxes.py [-- draft] [<picture folder>]
The pictures on them come from boxes_labels.py, which runs in the Python on the path and needs Pillow, NumPy and the fonts
of Breed to Seed beside this repository. Every face takes its place in that atlas from here, so nothing is unwrapped and
the 125 tubes share the same few pixels; only their shade is baked.
The front of a model faces -y, toward whoever holds it.
"""
import math
import pathlib
import random
import subprocess
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import kit

SIZE = 2048
FONTS = HERE.parents[2] / "BreedToSeed" / "Assets" / "weedtimesmag"
PAINTED = pathlib.Path(bpy.app.tempdir)
LOOKS = ("paper", "metal", "matte")


class Model:
    """Collects the faces of one firework, part by part."""

    def __init__(self, name):
        self.name, self.parts, self.part = name, {}, "body"
        rows = [l.split() for l in (PAINTED / "spots.txt").read_text().splitlines()]
        self.spot = {r[1]: tuple(map(float, r[2:])) for r in rows if r[0] == name}

    def face(self, points, uv, look="paper", smooth=False):
        """uv: per corner the place in pixels of the atlas, y down."""
        self.parts.setdefault(self.part, []).append(([Vector(p) for p in points], [tuple(q) for q in uv], look, smooth))

    def at(self, spot, u, v):
        """A place inside a picture: u from left to right, v from bottom to top."""
        x, y, w, h = self.spot[spot]
        return x + 0.5 + u * (w - 1), y + 0.5 + (1 - v) * (h - 1)

    def grid(self, rows, spot, look="paper", smooth=True, area=(0, 0, 1, 1), flip=False, us=None, vs=None):
        """rows[i][j]: j runs along u, i along v."""
        n, k = len(rows), len(rows[0])
        us = us or [j / (k - 1) for j in range(k)]
        vs = vs or [i / (n - 1) for i in range(n)]
        uv = lambda i, j: self.at(spot, area[0] + us[j] * (area[2] - area[0]), area[1] + vs[i] * (area[3] - area[1]))
        for i in range(n - 1):
            for j in range(k - 1):
                c = [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)]
                c = c[::-1] if flip else c
                self.face([rows[a][b] for a, b in c], [uv(a, b) for a, b in c], look, smooth)

    def lathe(self, profile, spot, sides, at=(0, 0, 0), look="paper", smooth=True, area=(0, 0, 1, 1), start=-math.pi / 2 - math.pi, flip=False, matrix=None, vs=None):
        """Turns (radius, height) around the upright axis. Seen from outside u runs to the right and starts at the back."""
        rows = []
        for r, z in profile:
            row = [Vector((r * math.cos(start + j / sides * 2 * math.pi), r * math.sin(start + j / sides * 2 * math.pi), z)) for j in range(sides + 1)]
            rows.append([(matrix @ p if matrix else p) + Vector(at) for p in row])
        self.grid(rows, spot, look, smooth, area, flip, vs=vs)

    def disc(self, r, z, spot, sides, at=(0, 0, 0), look="paper", down=False, area=(0, 0, 1, 1)):
        c, h = ((area[0] + area[2]) / 2, (area[1] + area[3]) / 2), ((area[2] - area[0]) / 2, (area[3] - area[1]) / 2)
        a = [i / sides * 2 * math.pi for i in range(sides)]
        a = a[::-1] if down else a
        self.face([Vector((r * math.cos(t), r * math.sin(t), z)) + Vector(at) for t in a], [self.at(spot, c[0] + h[0] * math.cos(t), c[1] + h[1] * math.sin(t)) for t in a], look)

    def quad(self, a, b, c, d, spot, look="paper", area=(0, 0, 1, 1)):
        """Corners: lower left, lower right, upper right, upper left, seen from the front."""
        x0, y0, x1, y1 = area
        self.face([a, b, c, d], [self.at(spot, x0, y0), self.at(spot, x1, y0), self.at(spot, x1, y1), self.at(spot, x0, y1)], look)

    def cord(self, line, r, spot, sides=5, look="paper", repeat=1.0):
        """A string along a line. The picture is laid along it as often as it fits."""
        line = [Vector(p) for p in line]
        rows, far, up = [], 0.0, Vector((0.13, 0.2, 1)).normalized()
        for i, p in enumerate(line):
            way = (line[min(i + 1, len(line) - 1)] - line[max(i - 1, 0)]).normalized()
            side = way.cross(up)
            if side.length < 0.05:
                side = way.cross(Vector((1, 0, 0)))
            side.normalize()
            top = side.cross(way)
            up = top
            rows.append([p + (side * math.cos(a) + top * math.sin(a)) * r for a in [j / sides * 2 * math.pi for j in range(sides + 1)]])
        whole = sum((b - a).length for a, b in zip(line, line[1:]))
        for i in range(len(rows) - 1):
            step = (line[i + 1] - line[i]).length
            u0 = (far * repeat) % 1
            u1 = min(1, u0 + step * repeat)
            far += step
            for j in range(sides):
                self.face([rows[i][j], rows[i + 1][j], rows[i + 1][j + 1], rows[i][j + 1]], [self.at(spot, u0, j / sides), self.at(spot, u1, j / sides), self.at(spot, u1, (j + 1) / sides), self.at(spot, u0, (j + 1) / sides)], look, True)
        self.face(rows[-1][:-1], [self.at(spot, 0.5, 0.5)] * sides, look)

    def beam(self, at, size, spot, turn=0.0, area=(0, 0, 1, 1), bevel=0.0, end=None, look="matte", bottom=False):
        """A block with its long side along x. Its top takes the upper part of the picture, all sides the lower part."""
        x, y, z = (s / 2 for s in size)
        m = Matrix.Translation(at) @ Matrix.Rotation(turn, 4, "Z")
        b = bevel
        p = lambda *q: m @ Vector(q)
        u0, v0, u1, v1 = area
        cut = v0 + (v1 - v0) * 0.30
        for s in (1, -1):
            self.quad(p(-x * s, -y * s, -z), p(x * s, -y * s, -z), p(x * s, -y * s, z - b), p(-x * s, -y * s, z - b), spot, look, (u0, v0, u1, cut))
            self.quad(p(-x * s, -y * s, z - b), p(x * s, -y * s, z - b), p((x - b) * s, (-y + b) * s, z), p((-x + b) * s, (-y + b) * s, z), spot, look, (u0, cut, u1, cut + 0.06))
            self.quad(p(x * s, -y * s, -z), p(x * s, y * s, -z), p(x * s, y * s, z - b), p(x * s, -y * s, z - b), end or spot, look, (0, 0, 1, 1) if end else (u0, v0, u0 + (u1 - u0) * 0.1, cut))
            self.quad(p(x * s, -y * s, z - b), p(x * s, y * s, z - b), p((x - b) * s, (y - b) * s, z), p((x - b) * s, (-y + b) * s, z), end or spot, look, (0, 0.8, 1, 1) if end else (u0, cut, u0 + (u1 - u0) * 0.1, cut + 0.06))
        self.quad(p(-x + b, -y + b, z), p(x - b, -y + b, z), p(x - b, y - b, z), p(-x + b, y - b, z), spot, look, (u0, cut + 0.06, u1, v1))
        if bottom:
            self.quad(p(-x, y, -z), p(x, y, -z), p(x, -y, -z), p(-x, -y, -z), spot, look, (u0, v0, u1, cut))

    def upright(self, a, b, c, d, spot, look="matte", area=(0, 0, 1, 1)):
        """Like quad, with the picture lying on its side, so that the grain runs up."""
        u0, v0, u1, v1 = area
        self.face([a, b, c, d], [self.at(spot, u0, v0), self.at(spot, u0, v1), self.at(spot, u1, v1), self.at(spot, u1, v0)], look)

    def sheet(self, m, w, h, spot, nx=6, ny=4, lift=0.0, corner=None, area=(0, 0, 1, 1)):
        """A glued sheet of paper; one corner curls away from the wood. corner: (0 or 1, 0 or 1)."""
        rows = []
        for i in range(ny + 1):
            row = []
            for j in range(nx + 1):
                u, v = j / nx, i / ny
                z = 0.0
                x, y = (u - 0.5) * w, (v - 0.5) * h
                if corner:
                    d = max(0.0, 0.30 - (abs(u - corner[0]) * w + abs(v - corner[1]) * h) / h * 0.75)
                    z = lift * (d / 0.30) ** 1.7
                    pull = z * 0.35
                    x += pull * (0.5 - corner[0]) * 2
                    y += pull * (0.5 - corner[1]) * 2
                row.append(m @ Vector((x, y, z)))
            rows.append(row)
        self.grid(rows, spot, area=area)
        self.count = None

    def build(self):
        """One object per part, all with the picture coordinates of the atlas."""
        objects = {}
        for part, faces in self.parts.items():
            # Points that share a place are one, so round things shade round.
            index, verts, polys = {}, [], []
            for points, *_ in faces:
                poly = []
                for p in points:
                    key = tuple(round(c, 5) for c in p)
                    if key not in index:
                        index[key] = len(verts)
                        verts.append(tuple(p))
                    poly.append(index[key])
                polys.append(poly)
            m = bpy.data.meshes.new(f"{self.name}-{part}")
            m.from_pydata(verts, [], polys)
            layer = m.uv_layers.new(name="UVMap")
            for poly, (_, uv, look, smooth) in zip(m.polygons, faces):
                for (x, y), l in zip(uv, poly.loop_indices):
                    layer.data[l].uv = (x / SIZE, 1 - y / SIZE)
                poly.use_smooth = smooth
                poly.material_index = LOOKS.index(look)
            m.set_sharp_from_angle(angle=math.radians(42))
            for look in LOOKS:
                m.materials.append(material(look))
            o = objects[part] = bpy.data.objects.new(m.name, m)
            bpy.context.scene.collection.objects.link(o)
        return objects


def material(look):
    name = "boxes " + look
    if name not in bpy.data.materials:
        m = kit.paint(name, (1, 1, 1), look)
        tex = m.node_tree.nodes.new("ShaderNodeTexImage")
        tex.name, tex.image = "picture", bpy.data.images.load(str(PAINTED / "atlas.png"), check_existing=True)
        m.node_tree.links.new(tex.outputs[0], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    return bpy.data.materials[name]


def shaded(parts, size):
    """Takes the place of kit._bake: keeps the painted atlas as it is and bakes only the shade into it."""
    objects = [o for o, _ in parts]
    for i, o in enumerate(objects):
        layer = o.data.uv_layers.new(name="atlas")
        flat = np.empty(len(layer.data) * 2, "float32")
        o.data.uv_layers["UVMap"].data.foreach_get("uv", flat)
        layer.data.foreach_set("uv", flat)
        o.data.uv_layers.active = o.data.uv_layers["atlas"]
        o.data.uv_layers["UVMap"].active_render = True
        # Far apart, so that they do not shade each other.
        o.location = (i * 5, 0, 0)
    scene = bpy.context.scene
    scene.render.engine, scene.cycles.device = "CYCLES", "CPU"
    scene.cycles.samples = 16 if kit.DRAFT else 128
    scene.world = scene.world or bpy.data.worlds.new("sky")
    scene.world.light_settings.distance = 0.12
    shade = bpy.data.images.new("shade", SIZE // 2, SIZE // 2, alpha=False, float_buffer=True)
    shade.colorspace_settings.name = "Non-Color"
    # A place that no face covers stays bright.
    shade.generated_color = (1, 1, 1, 1)
    nodes = []
    for m in {m for o in objects for m in o.data.materials}:
        node = m.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = shade
        m.node_tree.nodes.active = node
        nodes.append((m.node_tree, node))
    kit._select(objects)
    bpy.ops.object.bake(type="AO", margin=4, use_clear=False)
    for tree, node in nodes:
        tree.nodes.remove(node)
    dark = np.array(kit._pixels(shade), "float32").reshape(SIZE // 2, SIZE // 2, 4)[..., :1]
    # A little blur hides the grain of the bake.
    dark = sum(np.roll(dark, (a, b), (0, 1)) for a in (-1, 0, 1) for b in (-1, 0, 1)) / 9
    dark = (0.45 + 0.55 * np.clip(dark, 0, 1)).repeat(2, 0).repeat(2, 1) ** (1 / 2.2)
    made = []
    for name in ("atlas", "relief"):
        img = bpy.data.images.load(str(PAINTED / f"{name}.png"), check_existing=False)
        img.colorspace_settings.name = "sRGB" if name == "atlas" else "Non-Color"
        data = np.array(kit._pixels(img), "float32").reshape(img.size[1], img.size[0], 4)
        if name == "atlas":
            data[..., :3] *= dark
        # Set in any case: Blender reads the file only when the pixels are asked for, and the path changes below.
        img.pixels.foreach_set(data.reshape(-1))
        img.filepath_raw, img.file_format = str(PAINTED / (name + ".jpg")), "JPEG"
        img.save(quality=86)
        img.name = "baked " + name
        made.append(img)
    # The icon shows some of the raw objects as well.
    for look in LOOKS:
        bpy.data.materials["boxes " + look].node_tree.nodes["picture"].image = made[0]
    return made


def smooth(points, per=6):
    p = np.array(points, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for i in range(1, len(p) - 2):
        for k in range(per):
            t = k / per
            out.append(0.5 * (2 * p[i] + (p[i + 1] - p[i - 1]) * t + (2 * p[i - 1] - 5 * p[i] + 4 * p[i + 1] - p[i + 2]) * t * t + (3 * p[i] - p[i - 1] - 3 * p[i + 1] + p[i + 2]) * t ** 3))
    out.append(p[-2])
    return out


SIDES = [Matrix.Rotation(k * math.pi / 2, 4, "Z") for k in range(4)]


def tubes(m, count, pitch, low, high, r, sides, paints, rng, deep=0.05):
    """Card tubes in rows, each a little different in height, with a printed coat, a bare rim and a dark mouth."""
    half = (count - 1) / 2
    for i in range(count * count):
        x, y = (i % count - half) * pitch, (i // count - half) * pitch
        top = high + rng.uniform(-0.004, 0.004)
        paint = paints(i % count, i // count)
        lean = Matrix.Rotation(rng.uniform(-0.02, 0.02), 4, "X") @ Matrix.Rotation(rng.uniform(-0.02, 0.02), 4, "Y")
        spin = rng.uniform(0, 6)
        at = (x, y, top)
        m.lathe([(r, low - top), (r, 0)], paint, sides, at, start=spin, matrix=lean, area=(0, 0, 0.5, 1))
        m.lathe([(r, 0), (r * 0.80, 0)], "rim", sides, at, start=spin, matrix=lean, smooth=False)
        m.lathe([(r * 0.80, 0), (r * 0.74, -deep)], "mouth", sides, at, start=spin, matrix=lean, vs=[1, 0])
        m.disc(r * 0.76, -deep, "mouth", sides, at, area=(0.4, 0.0, 0.6, 0.02))


def battery():
    m = Model("battery")
    rng = random.Random(4)
    h, z = 0.165, 0.184
    e = 0.004
    for k, turn in enumerate(SIDES):
        p = lambda x, y, up: turn @ Vector((x, y, up))
        label = "front" if k % 2 == 0 else "notes"
        # The printed sheet, slightly bulged by the tubes behind it.
        rows = [[p((j / 6 * 2 - 1) * (h - e), -h - 0.0035 * math.sin(j / 6 * math.pi), up) for j in range(7)] for up in (0.006, z - 0.012)]
        m.grid(rows, label)
        m.quad(p(h - e, -h, 0), p(h, -h + e, 0), p(h, -h + e, z), p(h - e, -h, z), label, area=(0.985, 0, 1, 1))
        # Gold foil, folded over the upper edge and cut into teeth inside.
        rim = [(-0.0050, z - 0.013), (-0.0050, z + 0.003), (0.004, z + 0.004)]
        m.grid([[p((j / 6 * 2 - 1) * (h + max(0, -d)), -h + d - (0.0035 * math.sin(j / 6 * math.pi) if d < 0 else 0), up) for j in range(7)] for d, up in rim], "foil", "metal", area=(0, 0.1, 1, 0.9))
        for j in range(9):
            a, b = (j / 9 * 2 - 1) * (h - 0.004), ((j + 1) / 9 * 2 - 1) * (h - 0.004)
            tip = p((a + b) / 2 + rng.uniform(-0.003, 0.003), -h + 0.018, z - 0.002 + rng.uniform(0, 0.006))
            m.face([p(a, -h + 0.004, z + 0.004), p(b, -h + 0.004, z + 0.004), tip], [m.at("foil", j / 9, 0.1), m.at("foil", (j + 1) / 9, 0.1), m.at("foil", (j + 0.5) / 9, 0.6)], "metal")
        m.grid([[p((j * 2 - 1) * (h + 0.004), -h - 0.003 + d, up) for j in range(2)] for d, up in ((-0.001, 0.0), (-0.001, 0.007))], "foil", "metal", area=(0, 0.5, 1, 0.8))
    m.quad((-h, -h, z - 0.006), (h, -h, z - 0.006), (h, h, z - 0.006), (-h, h, z - 0.006), "deck")
    tubes(m, 5, 0.062, z - 0.006, 0.202, 0.0275, 16, lambda x, y: ("tube", "tube2", "tube3")[(x + y) % 3], rng)
    # The fuse: out of the front, up over the edge and across the tubes to the middle, where it is lit.
    line = smooth([(0.134, -h + 0.004, 0.034), (0.134, -h - 0.009, 0.039), (0.136, -h - 0.009, 0.080), (0.132, -h - 0.009, 0.115), (0.129, -h - 0.012, 0.186), (0.112, -h + 0.004, 0.207), (0.078, -0.118, 0.212), (0.040, -0.070, 0.211), (0.012, -0.030, 0.212), (0.0, -0.006, 0.222), (0.0, 0.0, 0.240)], 3)
    m.cord(line, 0.0032, "fuse", 6, repeat=8)
    m.lathe([(0.0052, 0), (0.0052, 0.004), (0.0001, 0.004)], "cap", 8, (0.134, -h - 0.0015, 0.035), matrix=Matrix.Rotation(math.pi / 2, 4, "X"))
    tilt = Matrix.Translation((0.128, -h - 0.0142, 0.112)) @ Matrix.Rotation(math.pi / 2, 4, "X") @ Matrix.Rotation(math.radians(-7), 4, "Z")
    rows = [[tilt @ Vector(((j / 12 - 0.5) * 0.070, (i - 0.5) * 0.0125, -0.0112 * min(1, max(0, abs(j / 12 - 0.555) - 0.05) / 0.20))) for j in range(13)] for i in range(2)]
    m.grid(rows, "tape")
    return m


def crate():
    m = Model("crate")
    rng = random.Random(9)
    H, z = 0.346, 0.372
    boards = 4
    gap = 0.005
    each = z / boards
    for k, turn in enumerate(SIDES):
        spot = "side" if k % 2 else "boards"
        for b in range(boards):
            low, high = b * each + gap / 2, (b + 1) * each - gap / 2
            out = H - 0.004 + rng.uniform(-0.002, 0.003)
            wide = H - 0.012
            p = lambda x, y, up: turn @ Vector((x, y, up))
            v0, v1 = b / boards + 0.008, (b + 1) / boards - 0.008
            sag = rng.uniform(-0.002, 0.002)
            m.quad(p(-wide, -out, low + sag), p(wide, -out, low - sag), p(wide, -out, high - sag), p(-wide, -out, high + sag), spot, "matte", (0, v0, 1, v1))
            m.quad(p(-wide, -out, high + sag), p(wide, -out, high - sag), p(wide, -out + 0.018, high - sag), p(-wide, -out + 0.018, high + sag), spot, "matte", (0, v1 - 0.03, 1, v1))
        # Darkness behind the gaps.
        m.quad(p(-H + 0.02, -H + 0.016, 0), p(H - 0.02, -H + 0.016, 0), p(H - 0.02, -H + 0.016, z), p(-H + 0.02, -H + 0.016, z), "mouth", area=(0, 0, 1, 0.12))
        m.quad(p(H - 0.02, -H + 0.018, z - 0.03), p(-H + 0.02, -H + 0.018, z - 0.03), p(-H + 0.02, -H + 0.018, z), p(H - 0.02, -H + 0.018, z), spot, "matte", (0, 0.05, 1, 0.2))
        # A post on the corner, held by steel plates with bolts.
        c = turn @ Vector((H - 0.008, -H + 0.008, 0))
        s, t = 0.024, z + 0.010
        q = lambda x, y, up: turn @ Vector((H + 0.004 + x, -H - 0.004 + y, up))
        m.upright(q(-s * 2, 0, 0), q(0, 0, 0), q(0, 0, t), q(-s * 2, 0, t), "post", area=(0.0, 0.05, 0.42, 0.95))
        m.upright(q(0, 0, 0), q(0, s * 2, 0), q(0, s * 2, t), q(0, 0, t), "post", area=(0.45, 0.05, 0.87, 0.95))
        m.upright(q(-s * 2, s * 2, 0), q(-s * 2, 0, 0), q(-s * 2, 0, t), q(-s * 2, s * 2, t), "post", area=(0.0, 0.05, 0.42, 0.95))
        m.upright(q(0, s * 2, 0), q(-s * 2, s * 2, 0), q(-s * 2, s * 2, t), q(0, s * 2, t), "post", area=(0.0, 0.05, 0.42, 0.95))
        m.quad(q(-s * 2, 0, t), q(0, 0, t), q(0, s * 2, t), q(-s * 2, s * 2, t), "post", "matte", (0.90, 0.05, 1.0, 0.95))
        for low in (0.004, z - 0.062):
            high, d, L = low + 0.062, 0.003, 0.088
            m.quad(q(-L, -d, low), q(d, -d, low), q(d, -d, high), q(-L, -d, high), "steel", "metal", (0.02, 0.1, 0.42, 0.9))
            m.quad(q(d, -d, low), q(d, L, low), q(d, L, high), q(d, -d, high), "steel", "metal", (0.5, 0.1, 0.9, 0.9))
            m.quad(q(-L, -d, high), q(d, -d, high), q(d, 0.012, high), q(-L, 0.012, high), "steel", "metal", (0.02, 0.85, 0.42, 0.95))
            m.quad(q(-0.012, -d, high), q(d, -d, high), q(d, L, high), q(-0.012, L, high), "steel", "metal", (0.02, 0.85, 0.42, 0.95))
            m.quad(q(-L, 0.012, low), q(-L, -d, low), q(-L, -d, high), q(-L, 0.012, high), "steel", "metal", (0.0, 0.1, 0.02, 0.9))
            m.quad(q(d, L, low), q(-0.012, L, low), q(-0.012, L, high), q(d, L, high), "steel", "metal", (0.0, 0.1, 0.02, 0.9))
            for a in (0.022, 0.070):
                for way in (0, 1):
                    at = q(-a, -d, (low + high) / 2) if way == 0 else q(d, a, (low + high) / 2)
                    rot = turn @ (Matrix.Rotation(math.pi / 2, 4, "X") if way == 0 else Matrix.Rotation(math.pi / 2, 4, "Y"))
                    m.lathe([(0.0075, 0), (0.0055, 0.004), (0.0001, 0.005)], "steel", 6, at, "metal", matrix=rot, area=(0.1, 0.1, 0.2, 0.5))
    # Posters on the front and the back, one corner loose. Stencils are on the other two sides.
    for turn, corner in ((SIDES[0], (1, 1)), (SIDES[2], (0, 0))):
        place = turn @ Matrix.Translation((0.0, -H - 0.0015, z * 0.5)) @ Matrix.Rotation(math.pi / 2, 4, "X") @ Matrix.Rotation(math.radians(-1.2), 4, "Z")
        m.sheet(place, 0.545, 0.307, "poster", 8, 5, 0.035, corner)
        # The slogan of the maker, stuck across the corner that still holds.
        side = 1 - 2 * corner[0]
        m.sheet(place @ Matrix.Translation((side * 0.170, 0.128, 0.0016)) @ Matrix.Rotation(math.radians(5 * -side), 4, "Z"), 0.196, 0.032, "slogan", 3, 1)
    for turn in (SIDES[1], SIDES[3]):
        ends = [turn @ Vector((x, -H - 0.004, 0.318)) for x in (-0.115, 0.115)]
        line = smooth([turn @ Vector(p) for p in ((-0.115, -H + 0.01, 0.318), (-0.115, -H - 0.012, 0.316), (-0.095, -H - 0.024, 0.272), (-0.040, -H - 0.028, 0.243), (0.040, -H - 0.028, 0.243), (0.095, -H - 0.024, 0.272), (0.115, -H - 0.012, 0.316), (0.115, -H + 0.01, 0.318))], 3)
        m.cord(line, 0.010, "rope", 7, repeat=4)
        for at in ends:
            m.lathe([(0.019, 0), (0.017, 0.004), (0.011, 0.004)], "steel", 10, at, "metal", matrix=turn @ Matrix.Rotation(math.pi / 2, 4, "X"), area=(0.1, 0.1, 0.4, 0.4))
    # Four batteries inside.
    d = z - 0.016
    m.quad((-0.322, -0.322, d), (0.322, -0.322, d), (0.322, 0.322, d), (-0.322, 0.322, d), "deck")
    names = {(0, 1): "tube", (1, 1): "tube3", (0, 0): "tube2", (1, 0): "tube4"}
    tubes(m, 10, 0.064, d, 0.390, 0.0278, 10, lambda x, y: names[(x // 5, y // 5)], rng, 0.05)
    # One fuse for all four: a cross under silver tape, and the end that is lit in the middle.
    for a in range(4):
        w = a * math.pi / 2 + math.pi / 4
        c, s = math.cos(w), math.sin(w)
        line = smooth([(c * 0.30, s * 0.30, 0.388), (c * 0.272, s * 0.272, 0.402), (c * 0.18, s * 0.18, 0.400), (c * 0.09, s * 0.09, 0.402), (c * 0.012, s * 0.012, 0.404)], 2)
        m.cord(line, 0.0040, "fuse", 5, repeat=6)
    line = smooth([(0.0, 0.0, 0.400), (-0.012, -0.012, 0.414), (-0.016, 0.004, 0.428), (0.0, 0.010, 0.436), (0.004, 0.0, 0.452)], 3)
    m.cord(line, 0.0046, "fuse", 6, repeat=6)
    for turn in (0.3, 1.9):
        t = Matrix.Translation((0, 0, 0.4085 + turn * 0.0006)) @ Matrix.Rotation(turn, 4, "Z")
        m.grid([[t @ Vector(((j / 4 - 0.5) * 0.12, (i - 0.5) * 0.026, -0.010 * abs(j / 2 - 1) ** 2)) for j in range(5)] for i in range(2)], "tape")
    # A letter for the street, taped to the right side.
    place = SIDES[1] @ Matrix.Translation((-0.240, -H - 0.002, 0.135)) @ Matrix.Rotation(math.pi / 2, 4, "X") @ Matrix.Rotation(math.radians(6), 4, "Z")
    m.sheet(place, 0.126, 0.080, "letter", 5, 4, 0.018, (1, 0))
    place = place @ Matrix.Translation((0, 0.040, 0.0015)) @ Matrix.Rotation(math.radians(-9), 4, "Z")
    m.sheet(place, 0.050, 0.017, "tape", 1, 1, area=(0.1, 0, 0.5, 1))
    return m


def komodo():
    m = Model("komodo")
    rng = random.Random(12)
    base = 0.060
    # Two skids with four boards across.
    for y in (-0.215, 0.215):
        m.beam((0, y, 0.0275), (0.60, 0.075, 0.055), "skid", bevel=0.004, end="end")
    for i in range(5):
        x = (i - 2) * 0.122
        m.beam((x, 0, 0.055 + 0.012), (0.60, 0.112, 0.024), f"board{i}", math.pi / 2 + rng.uniform(-0.012, 0.012), bevel=0.003, end="end")
        for y in (-0.215, 0.215):
            for s in (-0.03, 0.03):
                m.lathe([(0.0062, 0), (0.0045, 0.003), (0.0001, 0.0035)], "steel", 6, (x + s, y, 0.079), "matte", area=(0.1, 0.1, 0.2, 0.5))
    deck = 0.079
    # Wedges that hold the tube.
    for k in range(4):
        turn = Matrix.Rotation(k * math.pi / 2 + math.pi / 4, 4, "Z")
        p = lambda x, y, up: turn @ Vector((x, y, up))
        t = 0.018
        a, b, c, d = (0.148, deck), (0.262, deck), (0.262, deck + 0.026), (0.148, deck + 0.118)
        for s in (-1, 1):
            q = [p(x, s * t, up) for x, up in (a, b, c, d)]
            uv = [m.at("wedge", 0.05 + (x - 0.14) * 4.5, 0.03 + (up - deck) * 3.7) for x, up in (a, b, c, d)]
            m.face(q if s < 0 else q[::-1], uv if s < 0 else uv[::-1], "matte")
        m.quad(p(b[0], -t, b[1]), p(b[0], t, b[1]), p(c[0], t, c[1]), p(c[0], -t, c[1]), "wedge", "matte", (0.62, 0.55, 0.70, 0.95))
        m.quad(p(c[0], -t, c[1]), p(c[0], t, c[1]), p(d[0], t, d[1]), p(d[0], -t, d[1]), "wedge", "matte", (0.72, 0.55, 0.98, 0.95))
    r, top = 0.150, 0.722
    sides = 40
    m.lathe([(r, deck), (r, 0.155)], "card", sides, area=(0, 0, 1, 1))
    m.lathe([(r + 0.0015, 0.150), (r + 0.0015, 0.650)], "label", sides)
    m.lathe([(r + 0.0015, 0.150), (r - 0.001, 0.150)], "rim", sides, flip=True)
    m.lathe([(r, 0.645), (r, top)], "card", sides, area=(0, 0.1, 1, 0.9))
    # Steel hoops with a clamp each.
    for z in (0.122, 0.664):
        m.lathe([(r, z), (r + 0.005, z + 0.002), (r + 0.005, z + 0.030), (r, z + 0.032)], "steel", sides, look="metal", area=(0, 0.1, 1, 0.9))
        place = Matrix.Rotation(math.radians(28), 4, "Z") @ Matrix.Translation((0, -r - 0.012, z + 0.016))
        m.beam(place.translation, (0.052, 0.020, 0.022), "steel", math.radians(28), look="metal", bottom=True, bevel=0.003)
        m.cord([place @ Vector((-0.040, -0.002, 0)), place @ Vector((0.046, -0.002, 0))], 0.0048, "steel", 6, "metal", 1)
    # The mouth: thick card, wound in layers, and the dark inside.
    w = 0.136
    m.lathe([(r, top), (r - 0.002, top + 0.003), (w + 0.002, top + 0.003), (w, top)], "rim", sides, vs=[0, 0.1, 0.9, 1], smooth=False)
    m.lathe([(w, top), (w, top - 0.30)], "mouth", sides, vs=[1, 0.05])
    m.disc(w, top - 0.30, "mouth", sides, area=(0.4, 0.0, 0.6, 0.03))

    m.part = "shell"
    # The shell looks over the edge. Its face looks at whoever lights it.
    R, foot, tip = 0.129, 0.690, 0.945
    body = []
    for i in range(12):
        t = i / 11
        body.append((max(0.012, R * math.cos(t * math.pi / 2 * 0.97) ** 0.62), foot + (tip - foot) * t))
    far = [0.0]
    for a, b in zip(body, body[1:]):
        far.append(far[-1] + math.dist(a, b))
    m.lathe(body, "face", 36, vs=[f / far[-1] for f in far])
    # A foil cap, a spike of red paper around the fuse, and the fuse.
    m.lathe([(0.030, tip - 0.016), (0.033, tip - 0.010), (0.018, tip + 0.006), (0.010, tip + 0.024), (0.014, tip + 0.034), (0.005, tip + 0.026)], "foil", 14, look="metal")
    line = smooth([(0, 0, tip + 0.02), (0.002, -0.002, tip + 0.045), (0.022, -0.014, tip + 0.068), (0.046, -0.030, tip + 0.052), (0.056, -0.040, tip + 0.022), (0.072, -0.052, tip + 0.012), (0.086, -0.062, tip + 0.030)], 4)
    m.cord(line, 0.0062, "fuse", 7, repeat=5)
    # Dorsal fins: a comb of red card down the back and the sides, so that it reads as a beast from every side.
    for k, turn in enumerate((90, 90 - 62, 90 + 62)):
        c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
        for i in range(4):
            t0, t1 = 0.40 + i * 0.12, 0.40 + (i + 1) * 0.12
            prof = lambda t: (max(0.012, R * math.cos(t * math.pi / 2 * 0.97) ** 0.62) - 0.003, foot + (tip - foot) * t)
            (r0, z0), (r1, z1) = prof(t0), prof(t1)
            size = (0.040 - i * 0.006) * (1 if k == 0 else 0.75)
            pt = (r1 + size, z1 + size * 0.55)
            q = [Vector((c * x, s * x, zz)) for x, zz in ((r0, z0), pt, (r1, z1))]
            uv = [m.at("tongue", 0.1, 0.1), m.at("tongue", 0.9, 0.5), m.at("tongue", 0.1, 0.9)]
            thick = Vector((-s, c, 0)) * 0.0016
            m.face([v - thick for v in q], uv)
            m.face([v + thick for v in q[::-1]], uv[::-1])
    # The tongue: a forked strip that hangs out of the painted grin.
    pr = lambda t: (max(0.012, R * math.cos(t * math.pi / 2 * 0.97) ** 0.62), foot + (tip - foot) * t)
    t = 0.19
    yy, zz = pr(t)
    mid = [(-yy + 0.004, zz), (-yy - 0.022, zz + 0.012), (-yy - 0.050, zz + 0.006), (-yy - 0.072, zz - 0.016)]
    wide = [0.017, 0.016, 0.014, 0.012]
    for way in (0, 1):
        off = 0.0012 * (1 if way == 0 else -1)
        rows = [[Vector((s * w2, y, z + off)) for s in (-1, 1)] for (y, z), w2 in zip(mid, wide)]
        m.grid(rows, "tongue", flip=way == 0)
        for s in (-1, 1):
            y, z = mid[-1]
            fork = [Vector((0, y, z + off)), Vector((s * 0.012, y, z + off)), Vector((s * 0.026, y - 0.022, z - 0.016 + off)), Vector((s * 0.030, y - 0.040, z - 0.018 + off)), Vector((s * 0.010, y - 0.020, z - 0.013 + off))]
            fork = fork if (s > 0) == (way == 1) else fork[::-1]
            m.face(fork, [m.at("tongue", 0.5 + v.x * 10, 0.5) for v in fork])
    return m


bpy.ops.wm.read_factory_settings(use_empty=True)
subprocess.run(["python", str(HERE / "boxes_labels.py"), str(FONTS), str(PAINTED)], check=True)
kit._bake = shaded
box, party, dragon = battery().build(), crate().build(), komodo().build()
kit.build(__file__, {
    "wc_battery": kit.Model(box.values(), icon="battery", view=(28, 34, 0), fuse=(0, 0, 0.240), muzzle=(0, 0, 0.2)),
    "wc_crate": kit.Model(party.values(), icon="crate", view=(28, 34, 0), fuse=(0.004, 0, 0.452), muzzle=(0, 0, 0.4)),
    "wc_komodo": kit.Model([dragon["shell"]], icon="komodo", extra=[dragon["body"]], view=(6, 14, 14), fuse=(0.086, -0.062, 0.975), muzzle=(0, 0, 0.95)),
    "wc_komodo-ground": kit.Model([dragon["body"]]),
})
