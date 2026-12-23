"""Models the parachute of the presents and packs it into Assets/santa.bin.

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
COLOURS = {"coat": (0.6, 0.025, 0.03, 0.0, 0.15), "white": (0.88, 0.88, 0.9, 0.0, 0.2), "rope": (0.42, 0.33, 0.2, 0.0, 0.1)}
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

    def shot(name, eye, target, lens=50):
        cam.location, cam.data.lens = eye, lens
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(folder / (name + ".png"))
        bpy.ops.render.render(write_still=True)

    shot("parachute", (3, -4, 1.6), (0, 0, 1.1), 50)


bpy.ops.wm.read_factory_settings(use_empty=True)
parachute()
pack(HERE / "santa.bin")
if "--" in sys.argv:
    pictures(pathlib.Path(sys.argv[sys.argv.index("--") + 1]))
