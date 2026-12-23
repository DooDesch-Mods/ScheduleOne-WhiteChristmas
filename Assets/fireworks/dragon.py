"""The Wizard's Dragon and the Desert Rocket. Their parts are modelled in scaled/wizard.py and scaled/coyote.py; the
printed paper is scaled/*.png, drawn by scaled/labels.py.
usage: blender --background --factory-startup --python-exit-code 1 --python Assets/fireworks/dragon.py [-- draft] [<picture folder> [close]]
"close" adds pictures from near, and one as in the hand. The back of a face, which the game does not draw, is magenta there.
"""
import math
import pathlib
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import bpy
import kit
from mathutils import Matrix, Vector

bpy.ops.wm.read_factory_settings(use_empty=True)
from scaled import coyote, wizard

models = {"wc_dragon": wizard.model, "wc_desert": coyote.model}

# Share of the atlas by paint: print has to stay readable, plain colours can do with less.
SHARE = {"sticker": 2.3, "label": 1.35, "body": 1.15, "sign": 1.4, "tag": 1.5, "fin": 0.9, "twine": 0.7, "card": 0.6, "dark": 0.3, "rubber": 0.8, "strap": 0.8, "wood": 0.75, "bamboo": 0.8,
         "tail": 0.8, "bone": 0.8, "claw": 0.7, "red": 0.8, "nose": 0.7, "brass": 0.8, "steel": 0.8, "burnt": 0.8, "wool": 0.7, "foil": 0.8}
select = kit._select


def packed(objects):
    """Runs between the unwrapping and the baking of kit.py: gives every paint its share and packs the atlas tighter."""
    select(objects)
    if any("atlas" not in o.data.uv_layers for o in objects):
        return
    # The first call with an atlas comes before the unwrapping, the second one after it.
    packed.calls += 1
    if packed.calls != 2:
        return
    for o in objects:
        me = o.data
        shares = [next((v for k, v in SHARE.items() if m.name == k or m.name.startswith((k + " ", k + "."))), 1.0) for m in me.materials]
        uv = me.uv_layers["atlas"].data
        for p in me.polygons:
            for i in p.loop_indices:
                uv[i].uv *= shares[p.material_index]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, rotate_method="CARDINAL", scale=True, margin_method="FRACTION", margin=0.0018, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    print("PART atlas packed again")


packed.calls = 0
kit._select = packed
kit.build(__file__, models)

# Turn, tilt and lean of the icon's camera, as in kit.Model.
ICONS = {"wc_dragon": ("dragon", 6, 8, 16), "wc_desert": ("desert", 20, 8, 35)}


def icon(name):
    """Draws the icon again and fills the square: kit.py frames the box around a model, this frames its points."""
    scene, o = bpy.context.scene, bpy.data.objects[name]
    cam, sky = scene.camera, scene.world.node_tree.nodes["Background"].inputs
    file, turn, tilt, lean = ICONS[name]
    a, b, c = math.radians(turn), math.radians(tilt), math.radians(lean)
    back = Vector((math.sin(a) * math.cos(b), -math.cos(a) * math.cos(b), math.sin(b)))
    side = Vector((math.cos(a), math.sin(a), 0))
    up = back.cross(side)
    side, up = side * math.cos(c) + up * math.sin(c), up * math.cos(c) - side * math.sin(c)
    wide, high = ([v.co.dot(axis) for v in o.data.vertices] for axis in (side, up))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = max(max(wide) - min(wide), max(high) - min(high)) * 1.04
    cam.rotation_euler = Matrix((side, up, back)).transposed().to_euler()
    cam.location = back * 6 + side * (min(wide) + max(wide)) / 2 + up * (min(high) + max(high)) / 2
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 256
    sky[0].default_value, sky[1].default_value = (0.85, 0.88, 0.95, 1), 1.0
    for lamp in [q for q in scene.objects if q.type == "LIGHT"]:
        lamp.data.energy = 3.6 if lamp.name.startswith("key") else 2.2
    o.hide_render = False
    scene.render.filepath = str(kit.ASSETS / f"icon-{file}.png")
    bpy.ops.render.render(write_still=True)
    o.hide_render = True


if not kit.DRAFT:
    for name in models:
        icon(name)

CLOSE = {
    "wc_dragon": {"head": ((-0.13, -0.24, 0.57), (0, -0.01, 0.49)), "headside": ((0.27, -0.10, 0.52), (0, -0.01, 0.49)), "label": ((0.0, -0.3, 0.31), (0, 0, 0.30)),
                  "tail": ((0.14, -0.24, 0.17), (0.01, 0, 0.18)), "back": ((-0.12, 0.36, 0.47), (0, 0, 0.38)), "right": ((0.26, -0.12, 0.32), (0, 0, 0.30)),
                  "left": ((-0.26, -0.12, 0.32), (0, 0, 0.30)), "logo": ((-0.13, -0.17, 0.36), (-0.10, 0, 0.355)), "seal": ((0.12, -0.16, 0.24), (0.02, 0, 0.225)), "below": ((0.16, -0.26, -0.01), (0, 0, 0.17))},
    "wc_desert": {"saddle": ((-0.30, -0.10, 0.36), (-0.03, 0, 0.29)), "logo": ((-0.10, -0.20, 0.47), (-0.01, 0, 0.455)), "slogan": ((-0.20, 0.19, 0.31), (0, 0, 0.29)), "title": ((0.03, -0.42, 0.27), (0, 0, 0.27)), "nose": ((0.10, -0.26, 0.50), (0, 0, 0.45)),
                  "right": ((0.34, -0.10, 0.29), (0, 0, 0.27)), "back": ((0.05, 0.44, 0.28), (0, 0, 0.27)), "below": ((0.14, -0.28, 0.0), (0, 0, 0.08)),
                  "bars": ((-0.16, -0.24, 0.50), (-0.03, 0, 0.38))},
}
# Place, turn and scale in the hand, in the game's axes (Fireworks/Wares.cs).
HANDS = {"wc_dragon": ((0.22, -0.4, 0.6), (-8, 0, -12), 0.8), "wc_desert": ((0.22, -0.42, 0.6), (-16, 0, -14), 0.75)}

if "close" in kit.ARGS:
    folder = pathlib.Path(next(a for a in kit.ARGS if a not in ("draft", "close"))).resolve()
    scene, cam = bpy.context.scene, bpy.context.scene.camera
    scene.render.film_transparent = False
    sky = scene.world.node_tree.nodes["Background"].inputs
    sky[0].default_value, sky[1].default_value = (0.55, 0.62, 0.75, 1), 0.9
    for lamp in [o for o in scene.objects if o.type == "LIGHT"]:
        lamp.data.energy = 3.2 if lamp.name.startswith("key") else 1.8
    for m in [m for m in bpy.data.materials if m.name.startswith("game ")]:
        tree = m.node_tree
        out = next(n for n in tree.nodes if n.type == "OUTPUT_MATERIAL")
        front = out.inputs[0].links[0].from_socket
        mix, geo, wrong = (tree.nodes.new(f"ShaderNode{n}") for n in ("MixShader", "NewGeometry", "Emission"))
        wrong.inputs[0].default_value = (1, 0, 1, 1)
        for a, b in ((geo.outputs["Backfacing"], mix.inputs[0]), (front, mix.inputs[1]), (wrong.outputs[0], mix.inputs[2]), (mix.outputs[0], out.inputs[0])):
            tree.links.new(a, b)
    cam.data.type, cam.data.sensor_fit, cam.data.clip_start = "PERSP", "VERTICAL", 0.005

    def shot(tag, at, to, fov, size):
        cam.data.angle = math.radians(fov)
        cam.location = at
        cam.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        scene.render.resolution_x, scene.render.resolution_y = size
        scene.render.filepath = str(folder / f"{tag}.png")
        bpy.ops.render.render(write_still=True)

    for name in models:
        o = bpy.data.objects[name]
        o.hide_render = False
        for tag, (at, to) in CLOSE[name].items():
            shot(f"{name}-close-{tag}", at, to, 44, (900, 900))
        at, turn, size = HANDS[name]
        # The game turns around z, x, y, and its y and z are swapped here.
        x, y, z = (math.radians(v) for v in turn)
        q = Matrix.Rotation(-y, 4, "Z") @ Matrix.Rotation(-x, 4, "X") @ Matrix.Rotation(-z, 4, "Y")
        o.matrix_world = Matrix.Translation((at[0], at[2], at[1])) @ q @ Matrix.Scale(size, 4)
        shot(f"{name}-hand", (0, 0, 0), (0, 1, 0), 75, (1600, 900))
        o.hide_render = True
