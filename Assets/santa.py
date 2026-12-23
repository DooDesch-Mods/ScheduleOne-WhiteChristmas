"""Models Santa, his sleigh, the reindeer and the parachute, and packs them into Assets/santa.bin.

usage: blender --background --factory-startup --python-exit-code 1 --python Assets/santa.py [-- <picture folder>]

Blender's axes while modelling: x right, y forward, z up. The file holds the game's: x right, y up, z forward.
santa.bin: "WCS2", number of colours and their RGB bytes, number of parts, then per part: name, pivot, metres per step,
middle, vertex count, index count, vertices (3 x int16 place, 3 x int8 normal, uint8 colour) and indices (uint16).
Numbers are little endian.
"""
import math
import pathlib
import struct
import sys

import bpy
from mathutils import Matrix, Vector

HERE = pathlib.Path(__file__).resolve().parent
COLOURS = {
    "red": (0.55, 0.02, 0.03, 0.0, 0.55), "darkred": (0.3, 0.012, 0.02, 0.0, 0.5), "coat": (0.6, 0.025, 0.03, 0.0, 0.15),
    "fur": (0.86, 0.87, 0.9, 0.0, 0.05), "beard": (0.8, 0.8, 0.82, 0.0, 0.1), "skin": (0.72, 0.4, 0.28, 0.0, 0.35),
    "nose": (0.75, 0.28, 0.2, 0.0, 0.4), "eye": (0.012, 0.01, 0.01, 0.0, 0.85), "gold": (0.85, 0.52, 0.12, 0.9, 0.7),
    "leather": (0.05, 0.028, 0.018, 0.0, 0.45), "green": (0.03, 0.17, 0.07, 0.0, 0.25), "hide": (0.2, 0.095, 0.042, 0.0, 0.2),
    "light": (0.5, 0.34, 0.21, 0.0, 0.15), "hoof": (0.03, 0.022, 0.02, 0.0, 0.5), "antler": (0.42, 0.29, 0.17, 0.0, 0.3),
    "sack": (0.24, 0.13, 0.06, 0.0, 0.05), "rednose": (1.0, 0.05, 0.02, 0.0, 0.9), "lamp": (1.0, 0.72, 0.3, 0.0, 0.8),
    "white": (0.88, 0.88, 0.9, 0.0, 0.2), "blue": (0.05, 0.13, 0.42, 0.0, 0.5), "rope": (0.42, 0.33, 0.2, 0.0, 0.1),
}
MATERIALS = {}
PARTS = {}


def material(name):
    if name not in MATERIALS:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]
        r, g, bl, metal, smooth = COLOURS[name]
        b.inputs["Base Color"].default_value = (r, g, bl, 1)
        b.inputs["Metallic"].default_value = metal
        b.inputs["Roughness"].default_value = 1 - smooth
        if name in ("rednose", "lamp"):
            b.inputs["Emission Color"].default_value = (r, g, bl, 1)
            b.inputs["Emission Strength"].default_value = 4
        MATERIALS[name] = m
    return MATERIALS[name]


def apply(obj):
    """Bakes modifiers and the transform into the mesh."""
    deps = bpy.context.evaluated_depsgraph_get()
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(deps))
    mesh.transform(obj.matrix_world)
    if obj.matrix_world.determinant() < 0:
        mesh.flip_normals()
    out = bpy.data.objects.new(obj.name + ".baked", mesh)
    bpy.context.collection.objects.link(out)
    bpy.data.objects.remove(obj)
    return out


def finish(obj, look, smooth=True, angle=None):
    obj = apply(obj)
    obj.data.materials.clear()
    obj.data.materials.append(material(look))
    for p in obj.data.polygons:
        p.use_smooth = smooth
        p.material_index = 0
    if angle:
        obj.data.set_sharp_from_angle(angle=math.radians(angle))
    return obj


def new(name, verts, faces=(), edges=()):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([Vector(v) for v in verts], edges, faces)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def limb(look, points, edges=None, levels=2):
    """A soft body around a skeleton: points are (x, y, z, radius) or (x, y, z, rx, ry)."""
    obj = new("limb", [p[:3] for p in points], edges=edges or [(i, i + 1) for i in range(len(points) - 1)])
    obj.modifiers.new("skin", "SKIN").use_smooth_shade = True
    layer = obj.data.skin_vertices[0].data
    for i, p in enumerate(points):
        layer[i].radius = (p[3], p[4] if len(p) > 4 else p[3])
        layer[i].use_root = i == 0
    sub = obj.modifiers.new("sub", "SUBSURF")
    sub.levels = sub.render_levels = levels
    bpy.context.view_layer.update()
    return finish(obj, look)


def ball(look, at, size, segments=20, rings=12, turn=(0, 0, 0)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, location=at, rotation=[math.radians(t) for t in turn])
    obj = bpy.context.object
    obj.scale = size if hasattr(size, "__len__") else (size, size, size)
    bpy.context.view_layer.update()
    return finish(obj, look)


def block(look, at, size, bevel=0.01, turn=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=at, rotation=[math.radians(t) for t in turn])
    obj = bpy.context.object
    obj.data.transform(Matrix.Diagonal((*size, 1)))
    b = obj.modifiers.new("bevel", "BEVEL")
    b.width, b.segments = bevel, 2
    bpy.context.view_layer.update()
    return finish(obj, look, angle=50)


def tube(look, points, radius, closed=False, sides=3, steps=6, tilt=None):
    """A round bar along a smooth line; radius is one number or one per point."""
    curve = bpy.data.curves.new("tube", "CURVE")
    curve.dimensions, curve.bevel_depth, curve.bevel_resolution, curve.resolution_u = "3D", 1.0, sides, steps
    curve.use_fill_caps = True
    s = curve.splines.new("BEZIER")
    s.bezier_points.add(len(points) - 1)
    for i, p in enumerate(points):
        b = s.bezier_points[i]
        b.co = p[:3]
        b.handle_left_type = b.handle_right_type = "AUTO"
        b.radius = radius[i] if hasattr(radius, "__len__") else radius
    s.use_cyclic_u = closed
    obj = bpy.data.objects.new("tube", curve)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.update()
    return finish(obj, look)


def ring(look, at, wide, deep, thick, turn=(0, 0, 0), count=24):
    m = Matrix.Translation(at) @ (Matrix.Rotation(math.radians(turn[2]), 4, "Z") @ Matrix.Rotation(math.radians(turn[1]), 4, "Y") @ Matrix.Rotation(math.radians(turn[0]), 4, "X"))
    pts = [m @ Vector((wide * math.cos(2 * math.pi * i / 12), deep * math.sin(2 * math.pi * i / 12), 0)) for i in range(12)]
    return tube(look, pts, thick, closed=True, sides=3, steps=3)


def grid(look, rows, thick=0.0, levels=0, angle=None):
    """A surface through rows of points."""
    n = len(rows[0])
    verts = [p for row in rows for p in row]
    faces = [(r * n + k, r * n + k + 1, (r + 1) * n + k + 1, (r + 1) * n + k) for r in range(len(rows) - 1) for k in range(n - 1)]
    obj = new("grid", verts, faces)
    if thick:
        s = obj.modifiers.new("solid", "SOLIDIFY")
        s.thickness, s.offset = thick, 0
    if levels:
        s = obj.modifiers.new("sub", "SUBSURF")
        s.levels = s.render_levels = levels
    bpy.context.view_layer.update()
    return finish(obj, look, angle=angle)


def mirrored(objs):
    out = []
    for o in objs:
        c = bpy.data.objects.new(o.name, o.data.copy())
        c.data.transform(Matrix.Diagonal((-1, 1, 1, 1)))
        c.data.flip_normals()
        bpy.context.collection.objects.link(c)
        out.append(c)
    return objs + out


def part(name, objs, pivot=(0, 0, 0)):
    """Joins the pieces; the part turns around its pivot."""
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = name
    obj.data.transform(Matrix.Translation(-Vector(pivot)))
    obj.location = pivot
    PARTS[name] = obj
    return obj


# ---- reindeer: the hooves stand on z = 0, the body looks along +y ----

HIP, SHOULDER, NECK = (0.0, -0.5, 0.98), (0.0, 0.42, 0.95), (0.0, 0.62, 1.2)


def reindeer():
    body = [limb("hide", [
        (0, -0.72, 1.06, 0.1, 0.11), (0, -0.55, 1.04, 0.2, 0.22), (0, -0.25, 1.0, 0.215, 0.23), (0, 0.1, 0.98, 0.225, 0.25),
        (0, 0.4, 1.02, 0.2, 0.25), (0, 0.58, 1.16, 0.14, 0.19), (0, 0.7, 1.34, 0.1, 0.13), (0, 0.76, 1.46, 0.085, 0.1)])]
    body.append(limb("light", [(0, -0.74, 1.12, 0.05), (0, -0.84, 1.13, 0.055), (0, -0.92, 1.06, 0.025)]))
    # The thick pale mane below the neck.
    body.append(limb("light", [(0, 0.42, 0.8, 0.07, 0.06), (0, 0.55, 0.9, 0.135, 0.11), (0, 0.64, 1.06, 0.14, 0.12), (0, 0.71, 1.22, 0.11, 0.1), (0, 0.78, 1.38, 0.07, 0.06)]))
    # Harness: a saddle cloth, straps and bells.
    rows = []
    for y in (-0.3, -0.2, -0.08, 0.04, 0.14):
        rows.append([(0.243 * math.sin(a), y, 0.985 + 0.262 * math.cos(a)) for a in [math.radians(d) for d in range(-74, 75, 12)]])
    body.append(grid("red", rows, 0.02))
    for y in (-0.31, 0.15):
        body.append(tube("gold", [(0.246 * math.sin(math.radians(d)), y, 0.985 + 0.265 * math.cos(math.radians(d))) for d in range(-74, 75, 21)], 0.014))
    body.append(ring("leather", (0, 0.52, 1.05), 0.205, 0.3, 0.024, turn=(-62, 0, 0)))
    for d in (-60, -30, 0, 30, 60):
        a = math.radians(d)
        body.append(ball("gold", (0.215 * math.sin(a), 0.52 + 0.17 * math.cos(a), 1.05 - 0.28 * math.cos(a)), 0.036, 10, 8))
    for x in (-0.245, 0.245):
        body.append(tube("leather", [(x * 0.8, 0.47, 1.0), (x, 0.1, 0.93), (x, -0.3, 0.92), (x, -0.75, 0.94)], 0.014))
    part("deer-body", body)

    head = [limb("hide", [(0, 0.72, 1.42, 0.08, 0.09), (0, 0.8, 1.53, 0.098, 0.105), (0, 0.93, 1.5, 0.082, 0.088), (0, 1.05, 1.44, 0.058, 0.062)])]
    head.append(limb("light", [(0, 0.94, 1.475, 0.06, 0.06), (0, 1.03, 1.44, 0.07, 0.068), (0, 1.11, 1.41, 0.066, 0.062), (0, 1.15, 1.405, 0.04, 0.04)]))
    ears = [limb("hide", [(0.08, 0.74, 1.6, 0.025, 0.02), (0.18, 0.72, 1.65, 0.05, 0.03), (0.28, 0.7, 1.66, 0.012, 0.01)])]
    ears.append(ball("eye", (0.083, 0.87, 1.555), (0.018, 0.024, 0.026), 10, 8))
    ears.append(ball("fur", (0.094, 0.878, 1.563), 0.006, 6, 5))
    # Antlers: a beam that sweeps back and up, with tines.
    ears.append(tube("antler", [(0.05, 0.76, 1.62), (0.14, 0.62, 1.8), (0.27, 0.55, 2.0), (0.33, 0.66, 2.2), (0.27, 0.82, 2.33)], [0.021, 0.019, 0.018, 0.015, 0.007], steps=4, sides=2))
    ears.append(tube("antler", [(0.09, 0.7, 1.71), (0.11, 0.85, 1.78), (0.1, 0.96, 1.86)], [0.018, 0.015, 0.006], steps=3, sides=2))
    ears.append(tube("antler", [(0.26, 0.55, 1.98), (0.36, 0.46, 2.08), (0.4, 0.45, 2.2)], [0.017, 0.014, 0.006], steps=3, sides=2))
    ears.append(tube("antler", [(0.33, 0.64, 2.17), (0.42, 0.65, 2.27), (0.44, 0.7, 2.37)], [0.015, 0.012, 0.006], steps=3, sides=2))
    head += mirrored(ears)
    head.append(ring("leather", (0, 0.98, 1.477), 0.077, 0.082, 0.009, turn=(68, 0, 0)))
    part("deer-head", head, NECK)
    part("deer-nose", [ball("eye", (0, 1.165, 1.43), (0.034, 0.024, 0.026), 12, 8)], NECK)
    part("deer-rednose", [ball("rednose", (0, 1.175, 1.435), 0.05, 14, 10)], NECK)

    part("deer-fore-upper", [limb("hide", [(0, 0.42, 0.98, 0.1, 0.12), (0, 0.42, 0.8, 0.068, 0.082), (0, 0.42, 0.55, 0.042, 0.048)])], SHOULDER)
    part("deer-fore-lower", [limb("hide", [(0, 0.42, 0.57, 0.043, 0.047), (0, 0.42, 0.4, 0.027, 0.03), (0, 0.42, 0.13, 0.026, 0.03)]),
                             limb("light", [(0, 0.42, 0.16, 0.034, 0.038), (0, 0.42, 0.09, 0.034, 0.038)], levels=1),
                             limb("hoof", [(0, 0.42, 0.09, 0.034, 0.038), (0, 0.44, 0.02, 0.043, 0.058)], levels=1)], (0, 0.42, 0.55))
    part("deer-hind-upper", [limb("hide", [(0, -0.5, 1.02, 0.12, 0.17), (0, -0.5, 0.82, 0.092, 0.13), (0, -0.56, 0.58, 0.048, 0.058)])], HIP)
    part("deer-hind-lower", [limb("hide", [(0, -0.56, 0.6, 0.047, 0.056), (0, -0.6, 0.46, 0.032, 0.037), (0, -0.55, 0.13, 0.027, 0.031)]),
                             limb("light", [(0, -0.555, 0.16, 0.035, 0.039), (0, -0.55, 0.09, 0.035, 0.039)], levels=1),
                             limb("hoof", [(0, -0.55, 0.09, 0.035, 0.039), (0, -0.53, 0.02, 0.043, 0.058)], levels=1)], (0, -0.56, 0.58))


# ---- sleigh: the runners stand on z = 0 ----

def sleigh():
    # Along the length: y, height of the side, half width, height of the floor.
    stations = [(-1.42, 1.52, 0.5, 0.62), (-1.36, 1.42, 0.6, 0.5), (-1.15, 1.28, 0.7, 0.42), (-0.8, 1.13, 0.76, 0.4), (-0.35, 0.99, 0.78, 0.4), (0.05, 0.9, 0.78, 0.4),
                (0.45, 0.93, 0.75, 0.42), (0.8, 1.07, 0.68, 0.47), (1.08, 1.27, 0.58, 0.58), (1.27, 1.5, 0.48, 0.76), (1.33, 1.68, 0.42, 0.98)]
    rows, rim = [], []
    for y, top, half, floor in stations:
        row = []
        for x, z in ((1, 1), (1.02, 0.72), (0.98, 0.4), (0.86, 0.14), (0.6, 0.02), (0.3, 0), (0, 0), (-0.3, 0), (-0.6, 0.02), (-0.86, 0.14), (-0.98, 0.4), (-1.02, 0.72), (-1, 1)):
            row.append((x * half, y, floor + z * (top - floor)))
        rows.append(row)
        rim.append((half, y, top))
    pieces = [grid("red", rows, 0.05, 2)]
    # The back and the front are closed.
    for i, lean in ((0, -0.05), (-1, 0.05)):
        y, top, half, floor = stations[i]
        wall = []
        for t in (0, 0.33, 0.66, 1):
            wall.append([(x * (half + 0.012) * (0.82 + 0.2 * min(1, t * 1.8)), y + lean * (1 - x * x) + 0.004, floor + t * (top - floor) + (0.12 * (1 - x * x) if t == 1 else 0)) for x in (-1, -0.66, -0.33, 0, 0.33, 0.66, 1)])
        pieces.append(grid("red", wall, 0.05, 2))
    left = [(-x, y, z) for x, y, z in rim]
    back = [(-0.25, -1.47, 1.61), (0.25, -1.47, 1.61)]
    front = [(0.2, 1.385, 1.78), (-0.2, 1.385, 1.78)]
    pieces.append(tube("gold", left[::-1][-1:] + back + rim + front + left[::-1][:-1], 0.032, closed=True, steps=5))
    # Scrolls on the sides.
    def flank(y, z):
        a, b = next(((a, b) for a, b in zip(stations, stations[1:]) if a[0] <= y <= b[0]), stations[-2:])
        k = (y - a[0]) / (b[0] - a[0])
        top, half, floor = (a[i] + (b[i] - a[i]) * k for i in (1, 2, 3))
        t = (z - floor) / (top - floor)
        return half * (1.0 + 0.02 * (t - 0.5) - max(0, 0.5 - t) ** 2 * 1.1) + 0.027

    side = []
    for turn, at, big in ((1, (0.0, 0.70), 0.17), (-1, (-0.62, 0.8), 0.2), (1, (0.62, 0.76), 0.14)):
        pts = []
        for k in range(12):
            a, r = math.radians(200 + turn * k * 38), big * (1 - k / 14)
            pts.append((0.0, at[0] + r * math.cos(a), at[1] + r * math.sin(a)))
        side.append(tube("gold", [(flank(p[1], p[2]), p[1], p[2]) for p in pts], 0.015, steps=3, sides=2))
    # Runners with a curl in front, on struts.
    side.append(tube("gold", [(0.6, -1.6, 0.13), (0.6, -1.45, 0.05), (0.6, -0.9, 0.035), (0.6, 0.2, 0.035), (0.6, 1.1, 0.06), (0.6, 1.6, 0.24), (0.6, 1.86, 0.6), (0.6, 1.8, 0.95),
                              (0.6, 1.58, 1.02), (0.6, 1.48, 0.86), (0.6, 1.58, 0.75)], [0.03] * 8 + [0.028, 0.024, 0.02], steps=5))
    for y in (-0.95, -0.2, 0.6):
        side.append(tube("gold", [(0.6, y - 0.12, 0.05), (0.57, y - 0.02, 0.24), (0.55, y, 0.46)], 0.024, steps=3))
        side.append(tube("gold", [(0.6, y + 0.16, 0.05), (0.57, y + 0.03, 0.24), (0.55, y, 0.46)], 0.024, steps=3))
    side.append(tube("gold", [(0.6, 1.2, 0.09), (0.52, 1.13, 0.4), (0.46, 1.08, 0.6)], 0.022, steps=3))
    # A lantern at each front corner.
    side.append(tube("gold", [(0.5, 1.28, 1.5), (0.62, 1.42, 1.56), (0.66, 1.5, 1.5)], 0.014, steps=4))
    side.append(block("gold", (0.66, 1.5, 1.47), (0.13, 0.13, 0.025), 0.008))
    side.append(block("lamp", (0.66, 1.5, 1.37), (0.095, 0.095, 0.17), 0.02))
    for dx in (-0.052, 0.052):
        for dy in (-0.052, 0.052):
            side.append(block("gold", (0.66 + dx, 1.5 + dy, 1.37), (0.014, 0.014, 0.19), 0.003))
    side.append(block("gold", (0.66, 1.5, 1.275), (0.13, 0.13, 0.025), 0.008))
    pieces += mirrored(side)
    for y in (-0.95, -0.2, 0.6):
        pieces.append(tube("gold", [(-0.57, y, 0.25), (0, y, 0.27), (0.57, y, 0.25)], 0.02, steps=3))
    # The bench with a green cushion.
    pieces.append(block("green", (0, -0.1, 0.72), (1.34, 0.44, 0.17), 0.06))
    pieces.append(block("green", (0, -0.36, 1.08), (1.36, 0.15, 0.74), 0.06, turn=(-10, 0, 0)))
    pieces.append(tube("gold", [(-0.68, -0.44, 1.42), (-0.35, -0.44, 1.5), (0, -0.44, 1.53), (0.35, -0.44, 1.5), (0.68, -0.44, 1.42)], 0.026, steps=4))
    part("sleigh", pieces)

    # The sack behind the bench, full of presents.
    rows = []
    for t in range(13):
        h = t / 12
        wide = 0.56 * math.sin(math.pi * min(0.86, 0.16 + 0.66 * h)) ** 0.75 * (1.0 if h < 0.8 else 1 - 1.4 * (h - 0.8))
        rows.append([((wide + 0.022 * math.sin(k * 2.62 + t) * (0.4 + h)) * math.cos(2 * math.pi * k / 24) * 1.08, -0.93 + (wide + 0.02 * math.cos(k * 3.1 + t * 0.7)) * math.sin(2 * math.pi * k / 24) * 0.84,
                      0.46 + 1.3 * h + 0.03 * math.sin(k * 1.7) * h) for k in range(24)])
        rows[-1].append(rows[-1][0])
    sack = [grid("sack", rows, 0.03, 1)]
    sack.append(ring("rope", (0, -0.93, 1.6), 0.45, 0.36, 0.024))
    for look, bow, at, size, turn in (("green", "gold", (0.14, -0.86, 1.84), (0.34, 0.3, 0.32), (12, 8, 20)), ("blue", "white", (-0.2, -0.95, 1.85), (0.28, 0.28, 0.36), (-6, -12, 50)),
                                      ("white", "red", (0.02, -1.1, 1.82), (0.34, 0.24, 0.26), (-14, 4, -12)), ("red", "gold", (-0.02, -0.72, 1.78), (0.24, 0.24, 0.24), (18, 0, 40))):
        sack.append(block(look, at, size, 0.012, turn))
        sack.append(block(bow, at, (size[0] * 0.2, size[1] + 0.012, size[2] + 0.012), 0.004, turn))
        sack.append(block(bow, at, (size[0] + 0.012, size[1] * 0.2, size[2] + 0.014), 0.004, turn))
    part("sack", sack, (0, -0.93, 0.46))

    rows = []
    for t in range(9):
        h = t / 8
        wide = 0.58 * (1 - 0.45 * h)
        rows.append([((wide + 0.06 * math.sin(k * 2.62 + t * 1.3)) * math.cos(2 * math.pi * k / 24) * 1.05, -0.93 - 0.18 * h + (wide + 0.05 * math.cos(k * 3.1 + t)) * math.sin(2 * math.pi * k / 24) * 0.82,
                      0.46 + 0.66 * math.sin(h * 1.9) + 0.07 * math.sin(k * 1.7 + 1) * h) for k in range(24)])
        rows[-1].append(rows[-1][0])
    part("sack-torn", [grid("sack", rows, 0.03, 1), ring("rope", (0.08, -1.0, 1.0), 0.42, 0.33, 0.022, turn=(14, 10, 0))], (0, -0.93, 0.46))


# ---- Santa: stands behind the front of the sleigh, his soles on z = 0 ----

def santa():
    body = [limb("coat", [(0, 0, 0.5, 0.36, 0.32), (0, 0.02, 0.72, 0.41, 0.4), (0, 0.03, 0.95, 0.42, 0.42), (0, 0.0, 1.17, 0.34, 0.31), (0, -0.01, 1.34, 0.22, 0.2)])]
    body += mirrored([limb("coat", [(0.17, 0, 0.62, 0.17, 0.19), (0.19, 0.01, 0.36, 0.15, 0.17), (0.19, 0.0, 0.24, 0.13, 0.14)]),
                      limb("leather", [(0.19, 0.0, 0.33, 0.13, 0.14), (0.19, 0.0, 0.1, 0.115, 0.125), (0.19, 0.12, 0.06, 0.1, 0.075), (0.19, 0.2, 0.05, 0.07, 0.05)]),
                      ring("fur", (0.19, 0.0, 0.33), 0.14, 0.15, 0.045)])
    body.append(ring("fur", (0, 0.015, 0.5), 0.36, 0.34, 0.065))
    body.append(ring("leather", (0, 0.025, 0.83), 0.405, 0.405, 0.045))
    body.append(ring("leather", (0, 0.025, 0.79), 0.405, 0.405, 0.045))
    body.append(tube("gold", [(-0.085, 0.462, 0.735), (0.085, 0.462, 0.735), (0.085, 0.462, 0.885), (-0.085, 0.462, 0.885)], 0.017, closed=True, steps=2))
    body.append(tube("fur", [(0, 0.35, 0.5), (0, 0.435, 0.66), (0, 0.45, 0.95), (0, 0.33, 1.2), (0, 0.2, 1.33)], 0.052, steps=4))
    body.append(ring("fur", (0, 0.0, 1.35), 0.17, 0.16, 0.06))
    part("santa-body", body)

    neck = (0, 0.0, 1.36)
    head = [ball("skin", (0, 0.03, 1.55), (0.185, 0.185, 0.2)), ball("nose", (0, 0.24, 1.55), (0.05, 0.05, 0.046), 14, 10), ball("beard", (0, -0.03, 1.56), (0.2, 0.175, 0.2))]
    head += mirrored([ball("nose", (0.095, 0.185, 1.55), (0.045, 0.032, 0.036), 12, 8), ball("eye", (0.066, 0.2, 1.605), (0.018, 0.014, 0.026), 10, 8),
                      limb("beard", [(0.028, 0.222, 1.642, 0.014), (0.075, 0.213, 1.664, 0.022), (0.13, 0.178, 1.65, 0.01)], levels=1),
                      limb("beard", [(0.012, 0.29, 1.5, 0.036), (0.075, 0.285, 1.478, 0.044), (0.15, 0.25, 1.485, 0.032), (0.215, 0.2, 1.53, 0.01)]),
                      ball("skin", (0.186, 0.02, 1.55), (0.022, 0.035, 0.045), 10, 8)])
    # The beard: locks that hang from ear to ear.
    for k in range(-4, 5):
        a = math.radians(k * 23)
        long = 0.36 - 0.045 * abs(k)
        x, y = 0.17 * math.sin(a), 0.03 + 0.165 * math.cos(a)
        head.append(limb("beard", [(x, y, 1.53 + 0.012 * abs(k), 0.035), (x * 1.12, y + 0.05, 1.47, 0.062), (x * 0.95, y + 0.07, 1.47 - long * 0.5, 0.058), (x * 0.55 + 0.02 * math.sin(k * 2.1), y + 0.06, 1.47 - long, 0.014)]))
    head.append(limb("beard", [(0, 0.12, 1.47, 0.12, 0.09), (0, 0.17, 1.34, 0.115, 0.075), (0, 0.2, 1.2, 0.05, 0.04)]))
    # The hat falls back to one side.
    head.append(limb("coat", [(0, 0.0, 1.7, 0.215, 0.21), (0, -0.02, 1.83, 0.165, 0.16), (0.05, -0.1, 1.97, 0.11, 0.11), (0.16, -0.2, 1.98, 0.065, 0.065), (0.24, -0.27, 1.88, 0.03, 0.03)]))
    head.append(ring("fur", (0, 0.01, 1.725), 0.19, 0.19, 0.05, turn=(-6, 0, 0)))
    head.append(ball("fur", (0.26, -0.29, 1.84), 0.07, 14, 10))
    part("santa-head", head, neck)

    shoulder = (0.3, 0.0, 1.2)
    arm = [limb("coat", [(0.27, 0, 1.2, 0.13), (0.4, 0.02, 1.04, 0.115), (0.46, 0.14, 0.9, 0.1), (0.42, 0.33, 0.93, 0.09)]),
           ring("fur", (0.415, 0.35, 0.932), 0.085, 0.085, 0.042, turn=(84, 0, 10)),
           limb("leather", [(0.41, 0.36, 0.935, 0.06), (0.4, 0.45, 0.95, 0.078, 0.072), (0.395, 0.52, 0.965, 0.055)]),
           limb("leather", [(0.36, 0.42, 0.96, 0.03), (0.325, 0.47, 0.99, 0.028)], levels=1)]
    other = [bpy.data.objects.new("arm", o.data.copy()) for o in arm]
    for o in other:
        bpy.context.collection.objects.link(o)
        o.data.transform(Matrix.Diagonal((-1, 1, 1, 1)))
        o.data.flip_normals()
    part("santa-arm-right", arm, shoulder)
    part("santa-arm-left", other, (-0.3, 0, 1.2))


# ---- parachute: the lines meet in the origin ----

def parachute():
    pieces, gores, per = [], 8, 4
    for g in range(gores):
        rows = []
        for t in range(9):
            a = math.radians(6 + 84 * t / 8)
            row = []
            for k in range(per + 1):
                b = 2 * math.pi * (g + k / per) / gores
                bulge = 1 + 0.055 * math.sin(math.pi * k / per) * math.sin(a)
                sag = 0.07 * math.sin(math.pi * k / per) * (t / 8) ** 6
                row.append((0.95 * math.sin(a) * bulge * math.cos(b), 0.95 * math.sin(a) * bulge * math.sin(b), 1.5 + 0.72 * math.cos(a) * bulge + sag))
            rows.append(row)
        pieces.append(grid("coat" if g % 2 else "white", rows, 0.012))
        b = 2 * math.pi * g / gores
        pieces.append(tube("rope", [(0, 0, 0.02), (0.475 * math.cos(b), 0.475 * math.sin(b), 0.76), (0.948 * math.cos(b), 0.948 * math.sin(b), 1.5)], 0.007, steps=1, sides=1))
    part("parachute", pieces)


# ---- file and pictures ----

def pack(path):
    srgb = lambda c: round(255 * (12.92 * c if c < 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055))
    names = list(COLOURS)
    out = bytearray(b"WCS2" + struct.pack("<B", len(names)))
    for c in COLOURS.values():
        out += struct.pack("<3B", *[srgb(v) for v in c[:3]])
    out += struct.pack("<H", len(PARTS))
    total = 0
    for name, obj in PARTS.items():
        mesh = obj.data
        mesh.calc_loop_triangles()
        known, verts, index = {}, [], []
        normals = mesh.corner_normals
        for t in mesh.loop_triangles:
            look = names.index(mesh.materials[t.material_index].name)
            corner = []
            for v, l in zip(t.vertices, t.loops):
                p, n = mesh.vertices[v].co, normals[l].vector
                key = (look, *[round(c, 4) for c in p], *[round(c, 1) for c in n])
                if key not in known:
                    known[key] = len(verts)
                    verts.append(((p.x, p.z, p.y), (n.x, n.z, n.y), look))
                corner.append(known[key])
            # Swapping two axes turns the winding, and the front faces of the game are clockwise: both cancel out.
            if len(set(corner)) == 3:
                index += corner
        assert len(verts) < 65536, name
        low = [min(v[0][i] for v in verts) for i in range(3)]
        high = [max(v[0][i] for v in verts) for i in range(3)]
        middle = [(a + b) / 2 for a, b in zip(low, high)]
        step = max(b - a for a, b in zip(low, high)) / 2 / 32000
        out += struct.pack("<B", len(name)) + name.encode()
        out += struct.pack("<7fHI", obj.location.x, obj.location.z, obj.location.y, step, *middle, len(verts), len(index))
        for p, n, look in verts:
            out += struct.pack("<3h3bB", *[round((c - m) / step) for c, m in zip(p, middle)], *[max(-127, min(127, round(c * 127))) for c in n], look)
        out += struct.pack(f"<{len(index)}H", *index)
        total += len(index) // 3
        print(f"PART {name}: {len(verts)} vertices, {len(index) // 3} triangles, pivot {tuple(round(c, 3) for c in obj.location)}")
    path.write_bytes(out)
    print(f"PACKED {path} {len(out) // 1024} KB, {total} triangles")


def pictures(folder):
    folder.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in {e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items} else "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 1280, 720
    scene.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("sky")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.25, 0.32, 0.45, 1)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.rotation_euler = 3, (math.radians(50), 0, math.radians(35))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam

    def copy(name, at, swing=0.0):
        o = bpy.data.objects.new(name, PARTS[name].data)
        o.location = Vector(at) + PARTS[name].location
        o.rotation_euler = (swing, 0, 0)
        scene.collection.objects.link(o)
        return o

    def deer(at, phase, red):
        copy("deer-body", at)
        copy("deer-head", at)
        copy("deer-rednose" if red else "deer-nose", at)
        for x, front, shift in ((0.11, True, 0), (-0.11, True, 0.5), (0.12, False, 2.6), (-0.12, False, 3.1)):
            s = math.sin(phase + shift)
            knee = -max(0, math.cos(phase + shift)) * 1.1 if front else max(0, math.cos(phase + shift)) * 0.9
            kind = "fore" if front else "hind"
            side = Vector(at) + Vector((x, 0, 0))
            upper = copy(f"deer-{kind}-upper", side, s * 0.6)
            lower = copy(f"deer-{kind}-lower", side)
            hinge = PARTS[f"deer-{kind}-lower"].location - PARTS[f"deer-{kind}-upper"].location
            lower.location = upper.location + Matrix.Rotation(s * 0.6, 3, "X") @ hinge
            lower.rotation_euler = (s * 0.6 + knee, 0, 0)

    for o in PARTS.values():
        o.hide_render = True
    copy("sleigh", (0, 0, 0)); copy("sack", (0, 0, 0))
    for n in ("santa-body", "santa-head", "santa-arm-right", "santa-arm-left"):
        copy(n, (0, 0.3, 0.42))
    deer((0.55, 3.6, 0), 0.5, False); deer((-0.55, 3.6, 0), 1.7, False); deer((0, 5.6, 0), 1.0, True)
    copy("parachute", (6, 0, 0.5)); copy("sack-torn", (4, 0.9, 0))

    def shot(name, eye, target, lens=50):
        cam.location, cam.data.lens = eye, lens
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / (name + ".png"))
        bpy.ops.render.render(write_still=True)

    shot("all", (8, 9, 2.5), (0, 2.2, 1.0), 50)
    shot("below", (5, 6, -3.5), (0, 2.2, 1.0), 45)
    shot("santa", (1.5, 3.4, 2.5), (0, 0.4, 1.8), 65)
    shot("deer", (3.2, 7.4, 1.6), (0, 5.8, 1.2), 50)
    shot("back", (-3.5, -4.5, 3.2), (0, 0.2, 1.0), 50)
    shot("rest", (6, -6, 2.5), (5, 0.4, 1.4), 45)


bpy.ops.wm.read_factory_settings(use_empty=True)
reindeer()
sleigh()
santa()
parachute()
pack(HERE / "santa.bin")
if "--" in sys.argv:
    pictures(pathlib.Path(sys.argv[sys.argv.index("--") + 1]))
