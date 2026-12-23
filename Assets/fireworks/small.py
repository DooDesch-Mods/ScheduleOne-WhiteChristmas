"""The small fireworks: rocket and its bottle, fountain, roman candle, ground spinner, jumping cracker, sparkler.
small_labels.py draws the paper that goes around them; brand/ holds the stickers of the maker.
usage: blender --background --factory-startup --python-exit-code 1 --python Assets/fireworks/small.py [-- draft] [<picture folder>]"""
import math
import pathlib
import random
import sys

import bpy
import numpy as np
from mathutils import Vector

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import kit  # noqa: E402

bpy.ops.wm.read_factory_settings(use_empty=True)
random.seed(24)
TAU = math.tau
FRONT = -math.pi / 2  # the middle of a label looks at whoever holds it


# ---- paint ----

def sticker(name, wide):
    """A picture from brand/, averaged down to about twice the sharpness of the atlas: the bake takes too few samples to
    shrink it cleanly."""
    full = bpy.data.images.load(str(HERE / "brand" / (name + ".png")), check_existing=True)
    w, h = full.size
    a = np.empty(w * h * 4, "float32")
    full.pixels.foreach_get(a)
    k = max(1, int(w / (wide * 2400 * 2)))
    w, h, a = w // k, h // k, a.reshape(h, w, 4)
    a = a[:h * k, :w * k].copy()
    a[..., :3] *= a[..., 3:]
    a = a.reshape(h, k, w, k, 4).mean((1, 3))
    a[..., :3] /= np.maximum(a[..., 3:], 1e-4)
    small = bpy.data.images.new(f"{name} {wide}", w, h, alpha=True)
    small.alpha_mode = "CHANNEL_PACKED"
    small.pixels.foreach_set(a.ravel())
    small.update()
    small.pack()
    return small


def stick(tree, under, sheet, name, u, v, wide, turn):
    """Puts a sticker over the colour that comes out of under. sheet: metres that one u and one v are long there."""
    img = sticker(name, wide)

    def calc(kind, a, b):
        n = tree.nodes.new("ShaderNodeMath")
        n.operation = kind
        for socket, value in zip(n.inputs, (a, b)):
            if isinstance(value, (int, float)):
                socket.default_value = value
            else:
                tree.links.new(value, socket)
        return n.outputs[0]

    at, split, join = (tree.nodes.new(k) for k in ("ShaderNodeUVMap", "ShaderNodeSeparateXYZ", "ShaderNodeCombineXYZ"))
    at.uv_map = "UVMap"
    tree.links.new(at.outputs[0], split.inputs[0])
    # The sheet meets itself at the back, so the way around is taken the short way.
    x = calc("MULTIPLY", calc("SUBTRACT", calc("FLOORED_MODULO", calc("SUBTRACT", split.outputs[0], u - 0.5), 1.0), 0.5), sheet[0])
    y = calc("MULTIPLY", calc("SUBTRACT", split.outputs[1], v), sheet[1])
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    high = wide * img.size[1] / img.size[0]
    tree.links.new(calc("ADD", calc("DIVIDE", calc("ADD", calc("MULTIPLY", x, c), calc("MULTIPLY", y, s)), wide), 0.5), join.inputs[0])
    tree.links.new(calc("ADD", calc("DIVIDE", calc("SUBTRACT", calc("MULTIPLY", y, c), calc("MULTIPLY", x, s)), high), 0.5), join.inputs[1])
    t = tree.nodes.new("ShaderNodeTexImage")
    t.image, t.extension = img, "CLIP"
    tree.links.new(join.outputs[0], t.inputs[0])
    mix = tree.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    tree.links.new(t.outputs["Alpha"], mix.inputs[0])
    if isinstance(under, tuple):
        mix.inputs[6].default_value = under
    else:
        tree.links.new(under, mix.inputs[6])
    tree.links.new(t.outputs["Color"], mix.inputs[7])
    return mix.outputs[2]


def surface(name, colour=(0.8, 0.8, 0.8), look="paper", image=None, rough=0.0, cells=400.0, spots=None, sheet=None, stickers=()):
    """image: a sheet from small/. rough: how deep the grain is, in metres. spots: a second colour in the grain.
    stickers: (picture from brand/, u, v, width in metres, turn to the left in degrees), on a sheet of that many metres."""
    m = kit.paint(name, colour, look)
    tree = m.node_tree
    b = tree.nodes["Principled BSDF"]
    if image:
        at = tree.nodes.new("ShaderNodeUVMap")
        at.uv_map = "UVMap"
        t = tree.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(str(HERE / "small" / (image + ".png")), check_existing=True)
        tree.links.new(at.outputs[0], t.inputs[0])
        tree.links.new(t.outputs[0], b.inputs["Base Color"])
    if rough or spots:
        where = tree.nodes.new("ShaderNodeTexCoord")
        noise = tree.nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value, noise.inputs["Detail"].default_value = cells, 3
        tree.links.new(where.outputs["Object"], noise.inputs["Vector"])
        if spots:
            ramp = tree.nodes.new("ShaderNodeValToRGB")
            ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[1].position = 0.42, 0.6
            ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (*colour, 1), (*spots, 1)
            tree.links.new(noise.outputs[0], ramp.inputs[0])
            tree.links.new(ramp.outputs[0], b.inputs["Base Color"])
        if rough:
            bump = tree.nodes.new("ShaderNodeBump")
            bump.inputs["Distance"].default_value = rough
            tree.links.new(noise.outputs[0], bump.inputs["Height"])
            tree.links.new(bump.outputs[0], b.inputs["Normal"])
    for one in stickers:
        base = b.inputs["Base Color"]
        under = base.links[0].from_socket if base.links else (*colour, 1)
        tree.links.new(stick(tree, under, sheet, *one), base)
    return m


GOLD = surface("gold foil", (0.80, 0.47, 0.10), "metal", rough=0.0014, cells=130, spots=(0.95, 0.66, 0.22))
RED_FOIL = surface("red foil", (0.55, 0.02, 0.03), "metal", rough=0.0014, cells=130, spots=(0.80, 0.05, 0.05))
KRAFT = surface("kraft", (0.43, 0.27, 0.13), rough=0.0003, cells=700, spots=(0.52, 0.35, 0.18))
CLAY = surface("clay", (0.32, 0.29, 0.26), rough=0.0008, cells=500, spots=(0.22, 0.20, 0.18))
SOOT = surface("soot", (0.012, 0.010, 0.010))
WOOD = surface("wood", image="wood")
FUSE = surface("fuse", image="fuse")
STRIPES = surface("stripes", image="stripes")
TWINE = surface("twine", (0.60, 0.44, 0.22), rough=0.0008, cells=900, spots=(0.36, 0.24, 0.11))


# ---- shapes ----

def mesh(name, verts, faces, uvs, mat, smooth=True):
    m = bpy.data.meshes.new(name)
    m.from_pydata(verts, [], faces)
    layer = m.uv_layers.new(name="UVMap")
    flat = [uv for face in uvs for uv in face]
    for i, uv in enumerate(flat):
        layer.data[i].uv = uv
    m.materials.append(mat)
    m.polygons.foreach_set("use_smooth", [smooth] * len(m.polygons))
    m.update()
    o = bpy.data.objects.new(name, m)
    bpy.context.scene.collection.objects.link(o)
    return o


def lathe(name, mat, profile, n=16, at=(0, 0, 0), turns=1.0, spike=None, twist=0.0):
    """A profile of (radius, height), from the bottom up on the outside, turned around the upright axis. u runs around with
    its middle in front, v along the profile. spike(i, k) moves point i of ring k in radius and height."""
    long = [0.0]
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        long.append(long[-1] + math.hypot(r1 - r0, z1 - z0))
    verts, faces, uvs = [], [], []
    for k, (r, z) in enumerate(profile):
        for i in range(n):
            a = FRONT - math.pi + (i + 0.5 * (n % 2)) * TAU / n + twist * long[k] / long[-1]
            dr, dz = spike(i, k) if spike else (0, 0)
            verts.append((at[0] + math.cos(a) * (r + dr), at[1] + math.sin(a) * (r + dr), at[2] + z + dz))
    for k in range(len(profile) - 1):
        for i in range(n):
            j = (i + 1) % n
            faces.append((k * n + i, k * n + j, (k + 1) * n + j, (k + 1) * n + i))
            u0, u1, v0, v1 = i / n * turns, (i + 1) / n * turns, long[k] / long[-1], long[k + 1] / long[-1]
            uvs.append(((u0, v0), (u1, v0), (u1, v1), (u0, v1)))
    return mesh(name, verts, faces, uvs, mat)


def disc(name, mat, r, z, n=16, at=(0, 0, 0), down=False, dome=0.0):
    """A round plate that looks up, or down; its picture is never mirrored."""
    rim = [(at[0] + math.cos(a) * r, at[1] + math.sin(a) * r, at[2] + z) for a in (FRONT - math.pi + i * TAU / n for i in range(n))]
    flat = lambda p: (0.5 + (p[0] - at[0]) / (2 * r) * (-1 if down else 1), 0.5 + (p[1] - at[1]) / (2 * r))
    if not dome:
        order = list(range(n))[::-1] if down else list(range(n))
        return mesh(name, rim, [order], [[flat(rim[i]) for i in order]], mat, False)
    verts = rim + [(at[0], at[1], at[2] + z + dome)]
    faces = [(i, (i + 1) % n, n) for i in range(n)]
    return mesh(name, verts, faces, [[flat(verts[i]) for i in f] for f in faces], mat)


def sweep(name, mat, path, wide, sides=5, high=None, closed=False, repeat=30.0, taper=None, side=(0, 1, 0)):
    """A cord along a path. wide and high are its half sizes; side is the way that wide points."""
    p = [Vector(q) for q in path]
    n, high = len(p), high or wide
    long = [0.0]
    for a, b in zip(p, p[1:] + p[:1]):
        long.append(long[-1] + (b - a).length)
    verts, faces, uvs = [], [], []
    across = Vector(side)
    for i in range(n):
        way = (p[(i + 1) % n] - p[i - 1]) if closed or 0 < i < n - 1 else (p[1] - p[0] if i == 0 else p[-1] - p[-2])
        way.normalize()
        across = (across - way * across.dot(way)).normalized()
        up = way.cross(across)
        k = taper(i / (n - 1)) if taper else 1.0
        for s in range(sides):
            a = s * TAU / sides
            verts.append(p[i] + across * (math.cos(a) * wide * k) + up * (math.sin(a) * high * k))
    for i in range(n if closed else n - 1):
        j = (i + 1) % n
        for s in range(sides):
            t = (s + 1) % sides
            faces.append((i * sides + s, i * sides + t, j * sides + t, j * sides + s))
            uvs.append(((s / sides, long[i] * repeat), ((s + 1) / sides, long[i] * repeat), ((s + 1) / sides, long[i + 1] * repeat), (s / sides, long[i + 1] * repeat)))
    if not closed:
        for ring in (list(range(sides))[::-1], [(n - 1) * sides + s for s in range(sides)]):
            faces.append(ring)
            uvs.append([(0.5 + 0.4 * math.cos(s * TAU / sides), long[ring[0] // sides] * repeat + 0.02 * math.sin(s * TAU / sides)) for s in range(sides)])
    return mesh(name, verts, faces, uvs, mat)


def curve(points, n):
    """n points on a smooth line through the given ones."""
    p = [Vector(q) for q in points]
    p = [2 * p[0] - p[1]] + p + [2 * p[-1] - p[-2]]
    out = []
    for i in range(n):
        f = i / (n - 1) * (len(p) - 3)
        k = min(int(f), len(p) - 4)
        q = f - k
        a, b, c, d = p[k:k + 4]
        out.append(0.5 * (2 * b + (c - a) * q + (2 * a - 5 * b + 4 * c - d) * q * q + (3 * b - a - 3 * c + d) * q ** 3))
    return out


def fuse(points, n=9):
    return sweep("fuse", FUSE, curve(points, n), 0.0019, 5, repeat=24)


def box(name, mat, low, high, long=2, scale=8.0):
    """Six flat sides; the grain runs along axis number long."""
    (x0, y0, z0), (x1, y1, z1) = low, high
    v = [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    uvs = []
    for f in faces:
        spread = [a for a in range(3) if len({v[i][a] for i in f}) > 1]
        run = long if long in spread else spread[0]
        other = next(a for a in spread if a != run)
        uvs.append([((v[i][other] - low[other]) * scale * 8, (v[i][run] - low[run]) * scale) for i in f])
    return mesh(name, v, faces, uvs, mat, False)


def ribbon(name, mat, points, half, n=8, thick=0.0004):
    """A flat strip with two sides that hangs along a line."""
    p = curve(points, n)
    out = []
    for sign in (1, -1):
        verts, faces, uvs = [], [], []
        for i, q in enumerate(p):
            way = (p[min(i + 1, n - 1)] - p[max(i - 1, 0)]).normalized()
            twist = 0.5 * math.sin(i * 0.9)
            across = Vector((math.cos(twist), math.sin(twist), 0))
            across = (across - way * across.dot(way)).normalized() * half
            off = way.cross(across).normalized() * thick * sign
            verts += [q - across + off, q + across + off]
        for i in range(n - 1):
            f = (i * 2, i * 2 + 1, i * 2 + 3, i * 2 + 2)
            f = f if sign < 0 else f[::-1]
            faces.append(f)
            uvs.append([(0.1 * (k % 2), k // 2 * 0.1) for k in f])
        out.append(mesh(name, verts, faces, uvs, mat))
    return out


# ---- the rocket ----

def rocket():
    x = 0.037
    label = surface("rocket label", image="rocket", sheet=(0.201, 0.170), stickers=[
        ("slogan", 612 / 1200, 1 - 868 / 1020, 0.080, 5), ("seal", 965 / 1200, 1 - 186 / 1020, 0.044, -14)])
    at = (x, 0, 0)
    parts = [
        box("stick", WOOD, (-0.0035, -0.0035, 0.002), (0.0035, 0.0035, 0.475), scale=1.5),
        lathe("tube", label, [(0.032, 0.342), (0.032, 0.512)], 18, at),
        lathe("lower ring", GOLD, [(0.031, 0.330), (0.0336, 0.331), (0.0336, 0.344), (0.032, 0.3455)], 18, at),
        lathe("upper ring", RED_FOIL, [(0.032, 0.506), (0.0334, 0.508), (0.0334, 0.519)], 18, at),
        lathe("edge", KRAFT, [(0.0255, 0.339), (0.026, 0.330), (0.031, 0.330)], 18, at),
        disc("clay", CLAY, 0.0262, 0.339, 18, at, down=True),
        # The cap is a rolled paper cone with a brim; its tip leans a little.
        lathe("brim", KRAFT, [(0.030, 0.520), (0.043, 0.513)], 18, at),
        lathe("cap", STRIPES, [(0.043, 0.513), (0.030, 0.551), (0.0165, 0.590), (0.0075, 0.616)], 18, at, turns=2.0),
        lathe("cap tip", GOLD, [(0.0088, 0.612), (0.0062, 0.622), (0.0005, 0.641)], 9, at),
        fuse([(x, 0, 0.339), (x - 0.001, -0.004, 0.322), (x - 0.012, -0.013, 0.309), (0.014, -0.017, 0.312), (0.002, -0.010, 0.302)]),
    ]
    for z in (0.366, 0.452):
        parts.append(box("tape", KRAFT, (-0.0052, -0.0052, z), (0.0075, 0.0052, z + 0.013)))
    parts.append(sweep("knot", RED_FOIL, [(-0.006, -0.001, 0.322), (0.0, -0.0065, 0.323), (0.006, -0.001, 0.322), (0.0, 0.0065, 0.321)], 0.003, 5, closed=True, side=(0, 0, 1)))
    parts += ribbon("ribbon", RED_FOIL, [(-0.004, -0.004, 0.322), (-0.020, -0.012, 0.316), (-0.024, -0.002, 0.288), (-0.034, -0.010, 0.262)], 0.0042)
    parts += ribbon("ribbon", GOLD, [(-0.003, -0.005, 0.322), (-0.012, -0.016, 0.302), (-0.010, -0.008, 0.276), (-0.018, -0.018, 0.252)], 0.0042)
    return parts


def bottle():
    glass = surface("glass", (0.016, 0.075, 0.022), "gloss", spots=(0.022, 0.10, 0.03), cells=18)
    paper = surface("bottle label", look="gloss", image="bottle", sheet=(0.281, 0.082), stickers=[("seal", 846 / 1100, 0.49, 0.076, 13)])
    return [
        lathe("glass", glass, [(0.0385, 0.0), (0.043, 0.004), (0.044, 0.012), (0.044, 0.108), (0.041, 0.125), (0.030, 0.143), (0.0195, 0.158), (0.0165, 0.175), (0.0150, 0.222)], 18),
        lathe("lip", glass, [(0.0150, 0.222), (0.0182, 0.2235), (0.0186, 0.232), (0.0165, 0.236), (0.0120, 0.236), (0.0112, 0.226)], 14),
        disc("inside", surface("dark glass", (0.004, 0.010, 0.005), "gloss"), 0.0118, 0.227, 14),
        disc("base", glass, 0.0385, 0.0, 18, down=True),
        lathe("label", paper, [(0.0447, 0.020), (0.0447, 0.102)], 18),
    ]


# ---- the fountain ----

def fountain():
    # The slope gets narrow towards the top: 0.30 m around at the height of the stickers.
    slope = surface("mountain", image="fountain", sheet=(0.300, 0.2155), stickers=[
        ("seal", 694 / 1800, 1 - 335 / 830, 0.060, 12), ("slogan", 0.0, 1 - 395 / 830, 0.092, -6)])
    grass = surface("grass", (0.03, 0.20, 0.06), rough=0.0002, spots=(0.05, 0.27, 0.08))
    lava = surface("lava", (0.95, 0.16, 0.01), spots=(1.0, 0.55, 0.06), cells=110)
    points = 14
    jag = lambda i, k: ((0.0045, 0.007) if i % 2 else (0.0, -0.004)) if k == 1 else (0, 0)
    back = lambda i, k: ((0.0045, 0.007) if i % 2 else (0.0, -0.004)) if k == 0 else (0, 0)
    parts = [
        lathe("foot", grass, [(0.098, 0.0), (0.100, 0.002), (0.100, 0.009), (0.097, 0.011)], 28),
        lathe("lawn", grass, [(0.097, 0.011), (0.079, 0.012)], 28),
        disc("under", KRAFT, 0.098, 0.0, 28, down=True),
        lathe("mountain", slope, [(0.0815, 0.010), (0.0660, 0.060), (0.0510, 0.117), (0.0385, 0.173), (0.0305, 0.224)], 24),
        # The crater: a crown of foil, inside and out, around a plug that looks like lava.
        lathe("crown", GOLD, [(0.0312, 0.205), (0.0345, 0.234)], points * 2, spike=jag),
        lathe("crown inside", GOLD, [(0.0341, 0.234), (0.0290, 0.221)], points * 2, spike=back),
        disc("lava", lava, 0.0292, 0.221, 14, dome=0.007),
        fuse([(0.002, 0.0, 0.224), (0.004, -0.001, 0.240), (-0.004, 0.002, 0.254), (0.001, -0.001, 0.271)]),
    ]
    return parts


# ---- the roman candle ----

def candle():
    # The free ends of the column that holds the name.
    paper = surface("candle label", image="candle", sheet=(0.1445, 0.332), stickers=[
        ("seal", 218 / 620, 1 - 205 / 1420, 0.040, 14), ("slogan", 236 / 620, 1 - 1256 / 1420, 0.066, 87),
        ("seal", 528 / 620, 1 - 215 / 1420, 0.040, -12)])
    grip = surface("candle grip", image="candle-grip", rough=0.0002, cells=700)
    tissue = surface("tissue", (0.36, 0.05, 0.50), rough=0.0012, cells=260, spots=(0.55, 0.12, 0.66))
    ragged = lambda i, k: ((0.0022, 0.004) if i % 2 else (-0.0012, -0.002)) if k == 4 else ((0.0011, 0) if i % 2 and k in (1, 2) else (0, 0))
    inside = lambda i, k: ((0.0020, 0.004) if i % 2 else (-0.0014, -0.002)) if k == 0 else (0, 0)
    return [
        lathe("grip", grip, [(0.0228, 0.0), (0.0228, 0.056)], 16),
        disc("under", CLAY, 0.0228, 0.0, 16, down=True),
        lathe("label", paper, [(0.0230, 0.055), (0.0230, 0.387)], 16),
        lathe("lower ring", GOLD, [(0.0230, 0.049), (0.0245, 0.0505), (0.0245, 0.0605), (0.0230, 0.062)], 16),
        lathe("upper ring", GOLD, [(0.0230, 0.373), (0.0247, 0.375), (0.0247, 0.387), (0.0225, 0.389)], 16),
        # Tissue paper gathered over the mouth and twisted around the fuse.
        lathe("tissue", tissue, [(0.0232, 0.386), (0.0190, 0.3935), (0.0095, 0.3975), (0.0052, 0.4015), (0.0128, 0.4125)], 16, spike=ragged, twist=0.9),
        lathe("tissue inside", tissue, [(0.0124, 0.4125), (0.0030, 0.4025)], 16, spike=inside),
        fuse([(0, 0, 0.402), (0.001, -0.001, 0.412), (0.004, -0.004, 0.422), (0.010, -0.005, 0.424)], 6),
    ]


def foot():
    """Two short laths, crossed and nailed under the candle."""
    parts = []
    for k in range(2):
        bar = box("lath", WOOD, (-0.080, -0.0095, 0.0), (0.080, 0.0095, 0.0150 - 0.0004 * k), long=0, scale=3)
        bar.rotation_euler.z = math.radians(45 + 90 * k)
        parts.append(bar)
        for s in (-1, 1):
            a = math.radians(45 + 90 * k)
            parts.append(lathe("nail", GOLD, [(0.0036, 0.0145), (0.0030, 0.0165), (0.0003, 0.0172)], 8, (s * 0.052 * math.cos(a), s * 0.052 * math.sin(a), 0)))
    return parts

# ---- the ground spinner ----

def spinner():
    top = surface("spinner top", image="spinner", sheet=(0.091, 0.091), stickers=[("seal", 612 / 900, 1 - 632 / 900, 0.0215, -16)])
    under = surface("spinner under", (0.43, 0.27, 0.13), rough=0.0003, cells=700, spots=(0.52, 0.35, 0.18), sheet=(0.091, 0.091), stickers=[("logo", 0.5, 0.5, 0.078, 11)])
    parts = [
        lathe("rim", STRIPES, [(0.0455, 0.0), (0.0495, 0.0035), (0.0495, 0.0165), (0.0470, 0.0195)], 24, turns=4.0),
        lathe("hoop", GOLD, [(0.0470, 0.0180), (0.0490, 0.0195), (0.0480, 0.0218), (0.0448, 0.0205)], 24),
        disc("top", top, 0.0455, 0.0200, 24, dome=0.0016),
        disc("under", under, 0.0455, 0.0, 24, down=True),
    ]
    for k in range(3):
        # Three jets that all push the same way round.
        a = math.radians(90 + 120 * k)
        out, along = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        middle, way = out * 0.0555 + Vector((0, 0, 0.0105)), (along + out * 0.22).normalized()
        ends = [middle - way * 0.021, middle + way * 0.021]
        parts.append(sweep("jet", KRAFT, ends, 0.0082, 10, side=(0, 0, 1)))
        parts.append(sweep("jet mouth", RED_FOIL, [ends[1] - way * 0.012, ends[1] + way * 0.0006], 0.0090, 10, side=(0, 0, 1)))
        parts.append(sweep("jet bore", SOOT, [ends[1], ends[1] + way * 0.0010], 0.0050, 8, side=(0, 0, 1)))
        parts.append(sweep("strap", GOLD, [middle - way * 0.013, middle - way * 0.007], 0.0089, 10, side=(0, 0, 1)))
    tail = Vector((0.0, 0.0555, 0.0105)) + Vector((-1, 0.22, 0)).normalized() * 0.022
    parts.append(fuse([tail, tail + Vector((-0.012, 0.0, 0.004)), tail + Vector((-0.014, -0.014, 0.017)), (-0.018, 0.027, 0.0275), (0.0, 0.018, 0.030)], 11))
    return parts


# ---- the jumping cracker ----

def cracker():
    paper = surface("cracker paper", image="cracker-paper", rough=0.0006, cells=420)
    size, yellow = (0.043, 0.0728), (0.90, 0.63, 0.05)
    slip = surface("cracker slip", image="cracker", sheet=size, stickers=[("seal", 455 / 560, 1 - 684 / 900, 0.0150, 12)])
    behind = surface("cracker slip behind", image="cracker", sheet=size, stickers=[("seal", 0.5, 1 - 575 / 900, 0.0385, -11)])
    lid = surface("cracker lid", yellow, spots=(0.95, 0.70, 0.08), sheet=(0.043, 0.0272), stickers=[("logo", 0.5, 0.5, 0.0405, 4)])
    legs, pitch, middle, half, reach = 7, 0.0098, 0.0415, 0.0052, 0.036
    path = []
    for i in range(legs):
        # Tied tight in the middle, spread at the bends.
        side = 1 if i % 2 == 0 else -1
        off = i - (legs - 1) / 2
        for q in (-1.0, -0.45, 0.45, 1.0):
            path.append((side * q * reach, 0, middle + off * pitch * (0.98 + 0.20 * abs(q) ** 1.5)))
        if i < legs - 1:
            z0, z1 = path[-1][2], middle + (off + 1) * pitch * 1.18
            for d in (0.25, 0.5, 0.75):
                path.append((side * (reach + (z1 - z0) * 0.6 * math.sin(d * math.pi)), 0, z0 + (z1 - z0) * (1 - math.cos(d * math.pi)) / 2))
    parts = [sweep("cracker", paper, path, 0.0125, 8, high=half, repeat=16)]
    # The slip of paper around the bundle: front, top, back and bottom in one strip.
    wide, deep, low, high = 0.0215, 0.0136, middle - 3 * pitch - 0.0070, middle + 3 * pitch + 0.0070
    for sign in (-1, 1):
        x0, x1 = (-wide, wide) if sign < 0 else (wide, -wide)
        parts.append(mesh("slip", [(x0, sign * deep, low), (x1, sign * deep, low), (x1, sign * deep, high), (x0, sign * deep, high)], [(0, 1, 2, 3)], [[(0, 0), (1, 0), (1, 1), (0, 1)]], slip if sign < 0 else behind, False))
    for z, f in ((high, (0, 1, 2, 3)), (low, (3, 2, 1, 0))):
        parts.append(mesh("slip edge", [(-wide, -deep, z), (wide, -deep, z), (wide, deep, z), (-wide, deep, z)], [f], [[((0, 0), (1, 0), (1, 1), (0, 1))[i] for i in f] if z == high else [(0.02, 0.985), (0.10, 0.985), (0.10, 0.995), (0.02, 0.995)]], lid if z == high else slip, False))
    for x in (-0.0255, 0.0255):
        y, z0, z1 = 0.0137, low - 0.0002, high + 0.0002
        loop = [(x, -y, z0 + 0.004), (x, -y, z1 - 0.004), (x, -y + 0.005, z1), (x, y - 0.005, z1), (x, y, z1 - 0.004), (x, y, z0 + 0.004), (x, y - 0.005, z0), (x, -y + 0.005, z0)]
        parts.append(sweep("twine", TWINE, loop, 0.0015, 5, closed=True, side=(1, 0, 0)))
    end = path[-1]
    parts.append(fuse([end, (end[0] + 0.010, 0.0, end[2] + 0.006), (end[0] + 0.004, -0.004, end[2] + 0.020), (0.018, -0.002, 0.092), (0.002, 0.0, 0.092)], 10))
    return parts


# ---- the sparkler ----

def sparkler():
    wire = surface("wire", (0.20, 0.20, 0.22), rough=0.0001, spots=(0.36, 0.35, 0.36), cells=300)
    coat = surface("coat", (0.10, 0.10, 0.11), "matte", rough=0.0022, cells=900, spots=(0.30, 0.30, 0.32))
    tip = surface("tip", (0.62, 0.05, 0.03), "matte", rough=0.0012, cells=900, spots=(0.85, 0.16, 0.06))
    cloth = surface("flag", image="flag")
    lump = lambda i, k: (random.uniform(-0.0006, 0.0007), random.uniform(-0.0012, 0.0012)) if 0 < k < 10 else (0, 0)
    eye = [(0.0062 * math.sin(a), 0.0, 0.0085 - 0.0070 * math.cos(a)) for a in (math.radians(d) for d in range(-170, 151, 40))]
    parts = [
        sweep("wire", wire, eye[::-1] + [(0, 0, 0.022), (0, 0, 0.125)], 0.0015, 5),
        lathe("coat", coat, [(0.0016, 0.117), (0.0040, 0.121)] + [(0.0045, 0.121 + i * 0.0195) for i in range(1, 9)] + [(0.0046, 0.288)], 8, spike=lump),
        lathe("tip", tip, [(0.0046, 0.288), (0.0047, 0.294), (0.0030, 0.2985), (0.0003, 0.3000)], 8),
    ]
    # A paper flag folded around the wire, with a swallow tail; both sides can be read.
    long, low, high, n = 0.084, 0.056, 0.0952, 6
    for sign in (-1, 1):
        verts, faces, uvs = [], [], []
        for i in range(n):
            q = i / (n - 1)
            wave = 0.0022 * math.sin(q * 5.5) * q
            for j, z in enumerate((low, (low + high) / 2, high)):
                x = q * long * (0.86 if j == 1 and i == n - 1 else 1)
                verts.append((x, wave + sign * (0.0018 * (1 - q) + 0.0003), z))
        for i in range(n - 1):
            for j in range(2):
                f = (i * 3 + j, i * 3 + 3 + j, i * 3 + 4 + j, i * 3 + 1 + j)
                f = f if sign < 0 else f[::-1]
                faces.append(f)
                uvs.append([(((verts[v][0] / long) if sign < 0 else 1 - verts[v][0] / long), (verts[v][2] - low) / (high - low)) for v in f])
        parts.append(mesh("flag", verts, faces, uvs, cloth))
    # The seal of the maker, stuck around the wire from both sides.
    r, half, middle, sides = 0.0166, 0.0019, 0.0384, 16
    seal = surface("seal", (0.012, 0.009, 0.013), sheet=(2 * r, 2 * r), stickers=[("seal", 0.5, 0.5, 2 * r * 1.03, 9)])
    ring = [(math.cos(i * TAU / sides), math.sin(i * TAU / sides)) for i in range(sides)]
    for sign in (-1, 1):
        order = list(range(sides))[::-sign]
        parts.append(mesh("seal", [(x * r, sign * half, middle + z * r) for x, z in ring], [order], [[(0.5 - sign * ring[i][0] / 2, 0.5 + ring[i][1] / 2) for i in order]], seal, False))
    rim = [(x * r, y, middle + z * r) for y in (-half, half) for x, z in ring]
    faces = [(i, sides + i, sides + (i + 1) % sides, (i + 1) % sides) for i in range(sides)]
    parts.append(mesh("seal edge", rim, faces, [[(0, 0)] * 4] * sides, SOOT))
    parts.append(sweep("fold", surface("fold", (0.009, 0.012, 0.10)), [(-0.0002, 0, low), (-0.0002, 0, high)], 0.0021, 6))
    return parts


# ---- sparks that only the icons show ----

def sparks(at, rays):
    m = bpy.data.materials.new("spark")
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (1, 0.6, 0.15, 1)
    b.inputs["Emission Color"].default_value, b.inputs["Emission Strength"].default_value = (1, 0.42, 0.07, 1), 1.25
    out = []
    for turn, tilt, near, far, wide in rays:
        a, b_ = math.radians(turn), math.radians(tilt)
        way = Vector((math.cos(a) * math.cos(b_), math.sin(a) * math.cos(b_), math.sin(b_)))
        p = Vector(at)
        out.append(sweep("spark", m, [p + way * near, p + way * (near * 0.7 + far * 0.3), p + way * far], wide, 5, taper=lambda q: (0.3, 1.0, 0.05)[round(q * 2)]))
    return out


star = [(k * 360 / 11 + (j * 17), -60 + j * 30, 0.007, random.uniform(0.045, 0.075), 0.0022) for j in range(5) for k in range(11)]
plume = [(k * 40 + j * 13, 88 - j * 9, 0.02 + j * 0.004, 0.17 - j * 0.014 + random.uniform(-0.02, 0.02), 0.0036) for j in range(5) for k in range(9)]

kit.build(__file__, {
    "wc_rocket": kit.Model(rocket(), detail=1.7, icon="rocket", view=(-20, 12, 45), fuse=(0.002, -0.010, 0.302), muzzle=(0.037, 0, 0.33)),
    "wc_rocket-ground": kit.Model(bottle(), detail=0.75),
    "wc_fountain": kit.Model(fountain(), detail=1.0, icon="fountain", extra=sparks((0, 0, 0.225), plume), view=(0, 14, 0), fuse=(0.001, -0.001, 0.271), muzzle=(0, 0, 0.23)),
    "wc_candle": kit.Model(candle() + foot(), detail=1.2, icon="candle", view=(0, 14, 40), fuse=(0.010, -0.005, 0.424), muzzle=(0, 0, 0.41)),

    "wc_spinner": kit.Model(spinner(), detail=1.6, icon="spinner", view=(0, 58, 0), fuse=(0.0, 0.018, 0.030), muzzle=(0, 0, 0.03)),
    "wc_cracker": kit.Model(cracker(), detail=1.6, icon="cracker", view=(22, 16, 0), fuse=(0.002, 0, 0.092), muzzle=(0, 0, 0.09)),
    "wc_sparkler": kit.Model(sparkler(), detail=1.6, icon="sparkler", extra=sparks((0, 0, 0.29), star), view=(0, 8, 35), fuse=(0, 0, 0.29), muzzle=(0, 0, 0.29)),
})
