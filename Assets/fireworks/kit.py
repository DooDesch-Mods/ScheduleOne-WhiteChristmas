"""Shared by the model scripts of the fireworks: bakes the paint of a family into one atlas, packs it for the game and
renders the item icons and pictures.

A family script (for example Assets/fireworks/small.py) models in Blender and ends with
    kit.build(__file__, {"wc_rocket": kit.Model([objects], fuse=(0, 0, 0.3), muzzle=(0, 0, 0.5))})
usage: blender --background --factory-startup --python-exit-code 1 --python Assets/fireworks/<family>.py [-- draft] [<picture folder>]
"draft" bakes a small atlas quickly and writes only pictures.

Blender's axes while modelling: x right, y forward, z up, metres, origin on the ground in the middle of the foot.
<family>.bin holds the game's axes: x right, y up, z forward. Little endian: "WCF1", atlas and normal map (uint32 length,
JPEG each), number of looks (name, metallic, smoothness, glow), number of models, then per model: name, number of points
(name, 3 x float), metres per step, middle, vertex count (uint16), vertices (3 x int16 place, 3 x int8 normal, 2 x uint16
uv) and per look the index count (uint32) and indices (uint16).
"""
import array
import math
import pathlib
import struct
import sys

import bpy
from mathutils import Matrix, Vector

ASSETS = pathlib.Path(__file__).resolve().parent.parent
# Name: metallic, smoothness, glow. A material names one of these in material["look"]; its colour goes into the atlas.
LOOKS = {"matte": (0.0, 0.12, 0.0), "paper": (0.0, 0.38, 0.0), "gloss": (0.0, 0.75, 0.0), "metal": (0.75, 0.68, 0.0), "glow": (0.0, 0.4, 2.2)}
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
DRAFT = "draft" in ARGS


class Model:
    """objects: what is packed. points: named places, such as fuse and muzzle. detail: its share of the atlas, 2 is twice
    as sharp. icon: name of Assets/icon-<icon>.png, or none. extra: objects that only the icon shows, such as sparks.
    view: turn, tilt and lean of the icon's camera in degrees; a lean of 35 lays a long model across the square."""

    def __init__(self, objects, detail=1.0, icon=None, extra=(), view=(30, 18, 0), **points):
        self.objects, self.detail, self.icon, self.extra, self.view, self.points = list(objects), detail, icon, list(extra), view, points


def paint(name, colour, look="paper"):
    """A plain material; colour is linear RGB. Add nodes to its Base Color or Normal and they are baked as well."""
    assert look in LOOKS, look
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*colour[:3], 1)
    b.inputs["Metallic"].default_value, b.inputs["Roughness"].default_value = LOOKS[look][0], 1 - LOOKS[look][1]
    m["look"] = look
    return m


def _joined(name, objects):
    """One object of all given ones, with modifiers applied and transforms in the mesh."""
    deps = bpy.context.evaluated_depsgraph_get()
    copies = []
    for o in objects:
        mesh = bpy.data.meshes.new_from_object(o.evaluated_get(deps), preserve_all_data_layers=True, depsgraph=deps)
        mesh.transform(o.matrix_world)
        if o.matrix_world.determinant() < 0:
            mesh.flip_normals()
        if not mesh.uv_layers:
            mesh.uv_layers.new(name="UVMap")
        mesh.uv_layers[0].name = "UVMap"
        assert mesh.materials and all(m is not None and m.get("look") in LOOKS for m in mesh.materials), f"{o.name}: every material needs a look"
        copy = bpy.data.objects.new(o.name, mesh)
        bpy.context.scene.collection.objects.link(copy)
        copies.append(copy)
    _select(copies)
    bpy.ops.object.join()
    whole = bpy.context.view_layer.objects.active
    whole.name = name
    return whole


def _select(objects):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]


def _pixels(img):
    data = array.array("f", [0.0]) * (img.size[0] * img.size[1] * 4)
    img.pixels.foreach_get(data)
    return data


def _bake(parts, size):
    """Unwraps all parts into one atlas and bakes colour with shade, and the normal map. Gives two images."""
    for o, detail in parts:
        o.data.uv_layers.new(name="atlas")
        o.data.uv_layers.active = o.data.uv_layers["atlas"]
        o.data.uv_layers["UVMap"].active_render = True
        for v in o.data.vertices:
            v.co *= detail
    objects = [o for o, _ in parts]
    _select(objects)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.005, area_weight=0.0, correct_aspect=False, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    for i, (o, detail) in enumerate(parts):
        for v in o.data.vertices:
            v.co /= detail
        # Far apart, so that they do not shade each other.
        o.location = (i * 5, 0, 0)

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.world = scene.world or bpy.data.worlds.new("sky")
    scene.world.light_settings.distance = 0.12
    materials = {m for o in objects for m in o.data.materials}
    pictures = {}
    for kind in ("EMIT", "AO", "NORMAL"):
        img = pictures[kind] = bpy.data.images.new(kind, size, size, alpha=False, float_buffer=True)
        img.colorspace_settings.name = "Non-Color"
        scene.cycles.samples = 48 if kind == "AO" else 4
        undo = []
        for m in materials:
            tree = m.node_tree
            node = tree.nodes.new("ShaderNodeTexImage")
            node.image = img
            tree.nodes.active = node
            undo.append((tree, node))
            if kind == "EMIT":
                out = next(n for n in tree.nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output)
                base = next(n for n in tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"]
                emit = tree.nodes.new("ShaderNodeEmission")
                if base.links:
                    tree.links.new(base.links[0].from_socket, emit.inputs["Color"])
                else:
                    emit.inputs["Color"].default_value = base.default_value
                before = out.inputs["Surface"].links[0].from_socket
                tree.links.new(emit.outputs[0], out.inputs["Surface"])
                undo.append((tree, emit, before, out))
        _select(objects)
        bpy.ops.object.bake(type=kind, margin=max(2, size // 340), use_clear=True, normal_space="TANGENT")
        for tree, node, *link in undo:
            if link:
                tree.links.new(link[0], link[1].inputs["Surface"])
            tree.nodes.remove(node)

    srgb = lambda c: 12.92 * c if c < 0.0031308 else 1.055 * min(c, 1.0) ** (1 / 2.4) - 0.055
    colour, shade, bumps = (_pixels(pictures[k]) for k in ("EMIT", "AO", "NORMAL"))
    for i in range(0, len(colour), 4):
        dark = 0.45 + 0.55 * shade[i]
        for k in range(3):
            colour[i + k] = srgb(max(colour[i + k], 0.0) * dark)
        colour[i + 3] = bumps[i + 3] = 1.0
        if bumps[i + 2] < 0.01:
            bumps[i], bumps[i + 1], bumps[i + 2] = 0.5, 0.5, 1.0
    made = []
    for name, data in (("atlas", colour), ("relief", bumps)):
        img = bpy.data.images.new(name, size, size, alpha=False)
        img.colorspace_settings.name = "sRGB" if name == "atlas" else "Non-Color"
        img.pixels.foreach_set(data)
        img.filepath_raw, img.file_format = str(pathlib.Path(bpy.app.tempdir) / (name + ".jpg")), "JPEG"
        img.save(quality=90)
        made.append(img)
    return made


def _finish(o, atlas, relief):
    """Gives the part the materials of the game: one per look, all with the atlas."""
    for i, m in enumerate(o.data.materials):
        look = m["look"]
        name = "game " + look
        if name not in bpy.data.materials:
            g = paint(name, (1, 1, 1), look)
            tree = g.node_tree
            b = tree.nodes["Principled BSDF"]
            at = tree.nodes.new("ShaderNodeUVMap")
            at.uv_map = "atlas"
            for img, socket in ((atlas, "Base Color"), (relief, "Normal")):
                tex = tree.nodes.new("ShaderNodeTexImage")
                tex.image = img
                tree.links.new(at.outputs[0], tex.inputs[0])
                if socket == "Normal":
                    bump = tree.nodes.new("ShaderNodeNormalMap")
                    bump.uv_map = "atlas"
                    tree.links.new(tex.outputs[0], bump.inputs["Color"])
                    tree.links.new(bump.outputs[0], b.inputs[socket])
                else:
                    tree.links.new(tex.outputs[0], b.inputs[socket])
                    if LOOKS[look][2] > 0:
                        tree.links.new(tex.outputs[0], b.inputs["Emission Color"])
                        b.inputs["Emission Strength"].default_value = LOOKS[look][2]
        o.data.materials[i] = bpy.data.materials[name]


def _pack(path, models, parts, images):
    text = lambda s: struct.pack("<B", len(s)) + s.encode("ascii")
    out = bytearray(b"WCF1")
    for img in images:
        jpg = pathlib.Path(img.filepath_raw).read_bytes()
        out += struct.pack("<I", len(jpg)) + jpg
    out += struct.pack("<B", len(LOOKS))
    for name, values in LOOKS.items():
        out += text(name) + struct.pack("<3f", *values)
    out += struct.pack("<B", len(parts))
    names = list(LOOKS)
    for name, o in parts.items():
        mesh = o.data
        mesh.calc_loop_triangles()
        uv, normals = mesh.uv_layers["atlas"].data, mesh.corner_normals
        known, verts, index = {}, [], [[] for _ in names]
        for t in mesh.loop_triangles:
            corner = []
            for v, l in zip(t.vertices, t.loops):
                p, n, u = mesh.vertices[v].co, normals[l].vector, uv[l].uv
                key = (v, *[round(c, 2) for c in n], round(u.x, 5), round(u.y, 5))
                if key not in known:
                    known[key] = len(verts)
                    verts.append(((p.x, p.z, p.y), (n.x, n.z, n.y), u))
                corner.append(known[key])
            # Swapping two axes turns the winding, and the front faces of the game are clockwise: both cancel out.
            if len(set(corner)) == 3:
                index[names.index(mesh.materials[t.material_index]["look"])] += corner
        assert 0 < len(verts) < 65536, f"{name}: {len(verts)} vertices"
        low = [min(v[0][i] for v in verts) for i in range(3)]
        high = [max(v[0][i] for v in verts) for i in range(3)]
        middle = [(a + b) / 2 for a, b in zip(low, high)]
        step = max(b - a for a, b in zip(low, high)) / 2 / 32000
        points = models[name].points
        out += text(name) + struct.pack("<B", len(points))
        for point, (x, y, z) in points.items():
            out += text(point) + struct.pack("<3f", x, z, y)
        out += struct.pack("<4fH", step, *middle, len(verts))
        for p, n, u in verts:
            out += struct.pack("<3h3b2H", *[round((c - m) / step) for c, m in zip(p, middle)], *[max(-127, min(127, round(c * 127))) for c in n], *[round(max(0.0, min(1.0, c)) * 65535) for c in u])
        for corners in index:
            out += struct.pack(f"<I{len(corners)}H", len(corners), *corners)
        print(f"PART {name}: {len(verts)} vertices, {sum(map(len, index)) // 3} triangles, {sum(1 for c in index if c)} looks, "
              f"size {tuple(round(b - a, 3) for a, b in zip(low, high))} (x, up, forward), foot at {low[1]:.3f}")
    if path:
        path.write_bytes(out)
    print(f"PACKED {path or 'nothing, draft'} {len(out) // 1024} KB")


def _aim(cam, o, turn, tilt, lean, room):
    """Points the camera at the box around the objects."""
    corners = [x.matrix_world @ Vector(c) for x in o for c in x.bound_box]
    middle = (Vector(map(min, zip(*corners))) + Vector(map(max, zip(*corners)))) / 2
    a, b = math.radians(turn), math.radians(tilt)
    back = Vector((math.sin(a) * math.cos(b), -math.cos(a) * math.cos(b), math.sin(b)))
    side = Vector((math.cos(a), math.sin(a), 0))
    up = back.cross(side)
    c, s = math.cos(math.radians(lean)), math.sin(math.radians(lean))
    side, up = side * c + up * s, up * c - side * s
    cam.rotation_euler = Matrix((side, up, back)).transposed().to_euler()
    wide, high = ([(c - middle).dot(axis) for c in corners] for axis in (side, up))
    cam.location = middle + back * 6 + side * (min(wide) + max(wide)) / 2 + up * (min(high) + max(high)) / 2
    cam.data.type, cam.data.clip_start = "ORTHO", 0.01
    render = bpy.context.scene.render
    cam.data.ortho_scale = max(max(wide) - min(wide), (max(high) - min(high)) * max(1, render.resolution_x / render.resolution_y)) * room


def _render(models, parts, folder):
    scene = bpy.context.scene
    engines = {e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items}
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format, scene.render.image_settings.color_mode = "PNG", "RGBA"
    scene.world.use_nodes = True
    sky = scene.world.node_tree.nodes["Background"].inputs
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    lights = []
    for name, energy, colour, turn in (("key", 3.2, (1, 0.96, 0.88), (48, 0, 40)), ("rim", 1.8, (0.7, 0.82, 1), (60, 0, 200))):
        lamp = bpy.data.objects.new(name, bpy.data.lights.new(name, "SUN"))
        lamp.data.energy, lamp.data.color, lamp.rotation_euler = energy, colour, [math.radians(v) for v in turn]
        scene.collection.objects.link(lamp)
        lights.append(lamp)
    for o in scene.objects:
        if o.type not in ("CAMERA", "LIGHT"):
            o.hide_render = True

    def shot(name, shown, turn, tilt, lean, size, room, light=1.0, path=None):
        for o in shown:
            o.hide_render = False
        scene.render.resolution_x, scene.render.resolution_y = size
        scene.render.film_transparent = path is not None
        sky[0].default_value, sky[1].default_value = ((0.55, 0.62, 0.75, 1), 0.9) if light == 1.0 else ((0.05, 0.08, 0.16, 1), 0.6)
        lights[0].data.energy, lights[1].data.energy = 3.2 * light, 1.8 * light
        _aim(cam, shown, turn, tilt, lean, room)
        scene.render.filepath = str(path or folder / (name + ".png"))
        bpy.ops.render.render(write_still=True)
        for o in shown:
            o.hide_render = True

    for o in parts.values():
        o.location = (0, 0, 0)
    bpy.context.view_layer.update()
    for name, model in models.items():
        if model.icon and not DRAFT:
            shot(name, [parts[name], *model.extra], *model.view, (256, 256), 1.08, path=ASSETS / f"icon-{model.icon}.png")
        if folder:
            folder.mkdir(parents=True, exist_ok=True)
            for view, turn, tilt, light in (("front", 25, 15, 1.0), ("back", 205, 15, 1.0), ("top", 40, 55, 1.0), ("night", 25, 15, 0.12)):
                shot(f"{name}-{view}", [parts[name]], turn, tilt, 0, (900, 900), 1.15, light)


def build(script, models, atlas=2048):
    """Bakes, packs next to the script, renders the icons, and the pictures if a folder is given."""
    script = pathlib.Path(script).resolve()
    folders = [a for a in ARGS if a != "draft"]
    bpy.context.view_layer.update()
    parts = {name: _joined(name, m.objects) for name, m in models.items()}
    images = _bake([(o, models[name].detail) for name, o in parts.items()], 512 if DRAFT else atlas)
    for o in parts.values():
        _finish(o, *images)
    _pack(None if DRAFT else script.with_suffix(".bin"), models, parts, images)
    _render(models, parts, pathlib.Path(folders[0]).resolve() if folders else None)
