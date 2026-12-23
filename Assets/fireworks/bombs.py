"""The M-320 and the Hallowed Orb. Their shapes and prints come from bombs/m320.py and bombs/orb.py, which run in the
Python on the path (numpy, scipy, Pillow); this script takes them into Blender and packs them with kit.py.
usage: blender --background --factory-startup --python-exit-code 1 --python Assets/fireworks/bombs.py [-- draft] [<picture folder>]"""
import math
import pathlib
import random
import shutil
import subprocess
import sys
import tempfile

HERE = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import bpy
import kit
import numpy as np

bpy.ops.wm.read_factory_settings(use_empty=True)
WORK = pathlib.Path(tempfile.mkdtemp(prefix="bombs-"))
game = lambda a: np.stack([a[..., 0], -a[..., 2], a[..., 1]], -1)      # y up, front along +z -> z up, front along -y


def crafted(name):
    """Runs the script of one model and gives its object and its named points."""
    subprocess.run([shutil.which("python"), str(HERE / "bombs" / (name + ".py")), str(WORK)], check=True)
    data = np.load(WORK / (name + ".npz"))
    p, n, uv, t, look = game(data["p"]), game(data["n"]), data["uv"], data["t"], data["look"]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(p.tolist(), [], t.tolist())
    corner = np.array([l.vertex_index for l in mesh.loops])
    mesh.uv_layers.new(name="UVMap").data.foreach_set("uv", uv[corner].astype("float32").ravel())
    names = sorted(set(look.tolist()))
    mesh.polygons.foreach_set("material_index", [names.index(k) for k in look.tolist()])
    mesh.polygons.foreach_set("use_smooth", [True] * len(t))
    mesh.normals_split_custom_set(n[corner].tolist())
    pictures = {}
    for tag in ("colour", "normal"):
        pictures[tag] = bpy.data.images.load(str(WORK / f"{name}-{tag}.png"))
        pictures[tag].colorspace_settings.name = "sRGB" if tag == "colour" else "Non-Color"
    for k in names:
        m = kit.paint(f"{name} {k}", (1, 1, 1), k)
        tree = m.node_tree
        base = tree.nodes["Principled BSDF"].inputs
        at = tree.nodes.new("ShaderNodeUVMap")
        at.uv_map = "UVMap"
        for tag, picture in pictures.items():
            tex = tree.nodes.new("ShaderNodeTexImage")
            tex.image = picture
            tree.links.new(at.outputs[0], tex.inputs[0])
            if tag == "colour":
                tree.links.new(tex.outputs[0], base["Base Color"])
                continue
            bump = tree.nodes.new("ShaderNodeNormalMap")
            bump.uv_map = "UVMap"
            tree.links.new(tex.outputs[0], bump.inputs["Color"])
            tree.links.new(bump.outputs[0], base["Normal"])
        mesh.materials.append(m)
    o = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(o)
    return o, {k: tuple(float(c) for c in game(data[k])) for k in ("fuse", "muzzle")}


def sparks(at, size, seed):
    """A burst of sparks for the icon only: thin spikes around a bright middle."""
    r = random.Random(seed)
    made = []
    for name, colour, glow, count, reach, thick in (("hot", (1, 0.30, 0.02), 0.95, 13, 1.0, 0.085), ("bright", (1, 0.80, 0.22), 1.0, 11, 0.62, 0.12)):
        m = kit.paint("spark " + name, colour, "glow")
        b = m.node_tree.nodes["Principled BSDF"].inputs
        b["Base Color"].default_value = (0, 0, 0, 1)
        b["Emission Color"].default_value, b["Emission Strength"].default_value = (*colour, 1), glow
        verts, faces = [], []
        for i in range(count):
            a = 2 * math.pi * (i + r.uniform(-0.25, 0.25)) / count
            way = np.array([math.cos(a), r.uniform(-0.3, 0.1), math.sin(a)])
            way /= np.linalg.norm(way)
            u = np.cross(way, (0, 1, 0))
            u /= np.linalg.norm(u)
            v = np.cross(way, u)
            far, k = size * reach * r.uniform(0.7, 1.05), len(verts)
            waist = [way * far * 0.3 + (u * math.cos(q) + v * math.sin(q)) * size * thick for q in (0, 2.1, 4.2)]
            verts += [tuple(np.array(at) + (0, -0.006 if name == "hot" else -0.012, 0) + p) for p in (way * 0, *waist, way * far)]
            for c, d in ((1, 2), (2, 3), (3, 1)):
                faces += [(k, k + d, k + c), (k + 4, k + c, k + d)]
        mesh = bpy.data.meshes.new("spark " + name)
        mesh.from_pydata(verts, [], faces)
        mesh.materials.append(m)
        o = bpy.data.objects.new("spark " + name, mesh)
        bpy.context.scene.collection.objects.link(o)
        made.append(o)
    return made


m320, m320_at = crafted("m320")
m320.rotation_euler.z = math.radians(-20)      # held at the right, its label looks at the player
orb, orb_at = crafted("orb")
kit.build(__file__, {
    "wc_m320": kit.Model([m320], icon="m320", view=(-23, 24, 9), detail=1.5, extra=sparks(m320_at["fuse"], 0.026, 4), **m320_at),
    "wc_orb": kit.Model([orb], icon="orb", view=(12, 20, 6), extra=sparks(orb_at["fuse"], 0.030, 9), **orb_at),
})
shutil.rmtree(WORK)
