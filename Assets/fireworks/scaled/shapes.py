"""Shapes and paints for the dragon and the desert rocket. Runs inside Blender, kit.py packs the result.

Blender axes: z up, the side that looks at the player is -y, x to the player's right. Metres.
A part may have twins (mirrored or turned copies). A thin sheet gets a back and a rim when the parts are collected.
"""
import math
import pathlib

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

import kit

LABELS = pathlib.Path(__file__).resolve().parent
# The stickers are shared by all fireworks. The second folder lies beside the checkout and serves until the first one is there.
BRAND = (LABELS.parent / "brand", LABELS.parents[3] / "_drafts" / "firework-models" / "brand")
PARTS = []


def linear(c):
    if isinstance(c, str):
        c = [int(c.lstrip("#")[i:i + 2], 16) / 255 for i in (0, 2, 4)]
        return tuple(v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c)
    return tuple(c)


# ---- paints ----

class Paint:
    """A paint that gets baked. look names the surface of the game, see kit.LOOKS. bump is the depth of its stripes or scales."""

    def __init__(self, name, colour="#ffffff", image=None, look="paper", bump=0.0, attribute=False, wear=None, wear_width=0.0012, grain=0.10, grain_scale=80.0,
                 stripes=None, scales=None, wood=False, blotch=0.0):
        self.name = name
        m = self.m = kit.paint(name, (1, 1, 1), look)
        relief = None
        self.t = m.node_tree
        n = self.t.nodes
        self.bsdf = n["Principled BSDF"]
        if image:
            tex = n.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(str(LABELS / image), check_existing=True) if isinstance(image, str) else image
            tex.interpolation = "Cubic"
            tex.extension = "EXTEND"
            uv = n.new("ShaderNodeUVMap")
            uv.uv_map = "UVMap"
            self.link(uv.outputs[0], tex.inputs[0])
            c = tex.outputs[0]
        elif attribute:
            # The picture is made from the points of the part, see picture().
            self.tex = n.new("ShaderNodeTexImage")
            uv = n.new("ShaderNodeUVMap")
            uv.uv_map = "UVMap"
            self.link(uv.outputs[0], self.tex.inputs[0])
            c = self.tex.outputs[0]
        else:
            rgb = n.new("ShaderNodeRGB")
            rgb.outputs[0].default_value = (*linear(colour), 1)
            c = rgb.outputs[0]
        geo = n.new("ShaderNodeNewGeometry")
        if stripes:
            # Diagonal strands of a braid or a wound tube: (colour, turns per metre along v, share, slant)
            other, per, share, slant = stripes
            uv = n.new("ShaderNodeUVMap")
            uv.uv_map = "UVMap"
            sep = n.new("ShaderNodeSeparateXYZ")
            self.link(uv.outputs[0], sep.inputs[0])
            v = self.math("ADD", self.math("MULTIPLY", sep.outputs[1], per), self.math("MULTIPLY", sep.outputs[0], slant))
            f = self.math("FRACT", v)
            c = self.mix(c, linear(other), self.math("LESS_THAN", f, share))
            relief = self.math("SINE", self.math("MULTIPLY", f, math.pi))
        if wood:
            mp = n.new("ShaderNodeMapping")
            mp.inputs["Scale"].default_value = (1, 1, 0.08)
            self.link(geo.outputs["Position"], mp.inputs[0])
            k = self.noise(mp.outputs[0], 320, 4)
            c = self.scale(c, self.ramp(k, 0.3, 0.7, 0.55, 1.25))
        if scales:
            vor = n.new("ShaderNodeTexVoronoi")
            vor.feature = "DISTANCE_TO_EDGE"
            vor.inputs["Scale"].default_value = scales
            self.link(geo.outputs["Position"], vor.inputs["Vector"])
            c = self.scale(c, self.ramp(vor.outputs["Distance"], 0.0, 0.28, 0.5, 1.12))
            relief = self.ramp(vor.outputs["Distance"], 0.0, 0.3, 0.0, 1.0)
        if blotch:
            c = self.scale(c, self.ramp(self.noise(geo.outputs["Position"], 22, 3), 0.3, 0.7, 1 - blotch, 1 + blotch))
        if grain:
            k = self.noise(geo.outputs["Position"], grain_scale * 4, 5)
            c = self.scale(c, self.ramp(k, 0.3, 0.7, 1 - grain * 0.5, 1 + grain * 0.5))
        if wear:
            bev = n.new("ShaderNodeBevel")
            bev.samples = 8
            bev.inputs["Radius"].default_value = wear_width
            dot = n.new("ShaderNodeVectorMath")
            dot.operation = "DOT_PRODUCT"
            self.link(bev.outputs[0], dot.inputs[0])
            self.link(geo.outputs["Normal"], dot.inputs[1])
            edge = self.ramp(dot.outputs["Value"], 0.80, 0.985, 1.0, 0.0)
            rough_ = self.ramp(self.noise(geo.outputs["Position"], 260, 4), 0.38, 0.6, 0.15, 1.0)
            c = self.mix(c, linear(wear), self.math("MULTIPLY", edge, rough_))
        self.link(c, self.bsdf.inputs["Base Color"])
        if relief is not None and bump:
            q = n.new("ShaderNodeBump")
            q.inputs["Strength"].default_value = 1.0
            q.inputs["Distance"].default_value = bump
            self.link(relief, q.inputs["Height"])
            self.link(q.outputs[0], self.bsdf.inputs["Normal"])

    def link(self, a, b):
        self.t.links.new(a, b)

    def math(self, op, a, b=None):
        q = self.t.nodes.new("ShaderNodeMath")
        q.operation = op
        for i, v in enumerate((a, b)):
            if v is None:
                continue
            if isinstance(v, (int, float)):
                q.inputs[i].default_value = v
            else:
                self.link(v, q.inputs[i])
        return q.outputs[0]

    def noise(self, at, scale, detail):
        q = self.t.nodes.new("ShaderNodeTexNoise")
        q.inputs["Scale"].default_value = scale
        q.inputs["Detail"].default_value = detail
        self.link(at, q.inputs["Vector"])
        return q.outputs[0]

    def ramp(self, v, a, b, x, y):
        q = self.t.nodes.new("ShaderNodeMapRange")
        self.link(v, q.inputs[0])
        for i, k in enumerate((a, b, x, y)):
            q.inputs[i + 1].default_value = k
        return q.outputs[0]

    def mix(self, a, b, k):
        q = self.t.nodes.new("ShaderNodeMix")
        q.data_type = "RGBA"
        self.link(k, q.inputs["Factor"])
        self.link(a, q.inputs[6])
        q.inputs[7].default_value = (*b, 1)
        return q.outputs[2]

    def scale(self, a, k):
        q = self.t.nodes.new("ShaderNodeVectorMath")
        q.operation = "SCALE"
        self.link(a, q.inputs[0])
        self.link(k, q.inputs["Scale"])
        return q.outputs[0]


# ---- parts ----

class Part:
    def __init__(self, name, verts, faces, src, atlas, paint, weight=1.0, smooth=40.0, colour=None, unwrap=False, thick=0.0, blank=None):
        """src and atlas: one (u, v) per corner of every face, as nested lists like faces."""
        # blank: place in the picture that the back of a printed sheet shows.
        self.blank = blank
        self.name, self.paint, self.colour, self.thick, self.twins, self.weight = name, paint, colour, thick, [], weight
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(map(float, v)) for v in verts], [], faces)
        me.materials.append(paint.m)
        for key, data, k in (("atlas", atlas, weight), ("src", src, 1.0)):
            layer = me.uv_layers.new(name=key)
            if data is not None:
                flat = np.array([c for f in data for c in f], dtype="f4") * k
                layer.data.foreach_set("uv", flat.ravel())
        me.validate()
        me.shade_smooth()
        me.set_sharp_from_angle(angle=math.radians(smooth))
        self.o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(self.o)
        if unwrap:
            self.unwrap()
        PARTS.append(self)

    def unwrap(self):
        select([self.o])
        me = self.o.data
        me.uv_layers.active = me.uv_layers["atlas"]
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.0, area_weight=0.3, scale_to_bounds=False)
        bpy.ops.uv.average_islands_scale()
        bpy.ops.object.mode_set(mode="OBJECT")
        # Back to metres: compare the area on the surface with the area on the map.
        uv = np.zeros(len(me.loops) * 2, "f4")
        me.uv_layers["atlas"].data.foreach_get("uv", uv)
        uv = uv.reshape(-1, 2)
        area = 0.0
        for p in me.polygons:
            q = uv[list(p.loop_indices)]
            area += abs(sum(q[i - 1][0] * q[i][1] - q[i][0] * q[i - 1][1] for i in range(len(q)))) / 2
        uv *= math.sqrt(sum(p.area for p in me.polygons) / max(area, 1e-12)) * self.weight
        me.uv_layers["atlas"].data.foreach_set("uv", uv.ravel())

    def twin(self, *matrices):
        self.twins += matrices
        return self

    def move(self, matrix):
        self.o.data.transform(matrix)
        if matrix.determinant() < 0:
            self.o.data.flip_normals()
        return self


def grid_part(name, rows, paint, src=None, close=False, flip=False, **kw):
    """rows: lists of points. The columns run around (u), the rows along (v)."""
    h, w = len(rows), len(rows[0])
    P = np.array(rows, dtype=float)
    du = np.zeros((h, w + 1))
    wrap = np.concatenate([P, P[:, :1]], axis=1) if close else P
    seg = np.linalg.norm(np.diff(wrap, axis=1), axis=2)
    du = np.concatenate([np.zeros((h, 1)), np.cumsum(seg, axis=1)], axis=1)
    du -= du[:, -1:] / 2
    dv = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2).mean(axis=1))])
    n = w if close else w - 1
    verts = P.reshape(-1, 3)
    faces, us, ua = [], [], []
    for r in range(h - 1):
        for c in range(n):
            c2 = (c + 1) % w
            ids = [(r, c, c), (r, c2, c + 1), (r + 1, c2, c + 1), (r + 1, c, c)]
            if flip:
                ids = ids[::-1]
            faces.append([a * w + b for a, b, _ in ids])
            ua.append([(du[a][k], dv[a]) for a, _, k in ids])
            us.append([(k / n, a / (h - 1)) if src is None else src(k / n, a / (h - 1), dv[a]) for a, _, k in ids])
    return Part(name, verts, faces, us, ua, paint, **kw)


def revolve(name, profile, segs, paint, at=(0, 0, 0), start=math.pi / 2, src=None, **kw):
    """profile: (radius, height) from bottom to top on the outside. The seam lies at the back, the middle of u at the front."""
    rows = []
    for r, z in profile:
        rows.append([(at[0] + math.cos(start + 2 * math.pi * k / segs) * r, at[1] + math.sin(start + 2 * math.pi * k / segs) * r, at[2] + z) for k in range(segs)])
    return grid_part(name, rows, paint, src, close=True, **kw)


def disc(name, r, z, segs, paint, up=True, dish=0.0, at=(0, 0), **kw):
    verts = [(at[0] + math.cos(2 * math.pi * k / segs) * r, at[1] + math.sin(2 * math.pi * k / segs) * r, z) for k in range(segs)] + [(at[0], at[1], z + dish)]
    faces = [[k, (k + 1) % segs, segs] if up else [(k + 1) % segs, k, segs] for k in range(segs)]
    uv = [[(verts[i][0] - at[0], verts[i][1] - at[1]) for i in f] for f in faces]
    return Part(name, verts, faces, [[(a / r / 2 + 0.5, b / r / 2 + 0.5) for a, b in f] for f in uv], uv, paint, **kw)


def spline(points, count):
    """Catmull-Rom through points of any width; the spacing is even."""
    P = np.array(points, dtype=float)
    Q = np.vstack([2 * P[0] - P[1], P, 2 * P[-1] - P[-2]])
    fine = []
    for i in range(1, len(Q) - 2):
        for t in np.linspace(0, 1, 24, endpoint=False):
            a, b, c, d = Q[i - 1:i + 3]
            fine.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    fine = np.array(fine + [P[-1]])
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(fine[:, :3], axis=0), axis=1))])
    q = np.linspace(0, s[-1], count)
    return np.stack([np.interp(q, s, fine[:, k]) for k in range(fine.shape[1])], axis=1)


def sweep(name, points, paint, sides=8, count=16, flat=1.0, close=False, smooth_path=True, cap=True, normal=None, **kw):
    """A tube along points (x, y, z, radius). flat squeezes it across its first normal."""
    P = spline(points, count) if smooth_path else np.array(points, dtype=float)
    if close:
        P = P[:-1]
    m = len(P)
    T = np.zeros((m, 3))
    for i in range(m):
        a, b = (P[(i + 1) % m], P[i - 1]) if close else (P[min(i + 1, m - 1)], P[max(i - 1, 0)])
        T[i] = (a - b)[:3] / (np.linalg.norm((a - b)[:3]) or 1)
    n = np.array(normal if normal is not None else (0, 0, 1) if abs(T[0][2]) < 0.9 else (0, -1, 0), dtype=float)
    rows = []
    for i in range(m):
        n = n - T[i] * np.dot(n, T[i])
        n /= np.linalg.norm(n) or 1
        b = np.cross(T[i], n)
        rows.append([P[i][:3] + (n * math.cos(2 * math.pi * k / sides) * flat + b * math.sin(2 * math.pi * k / sides)) * P[i][3] for k in range(sides)])
    if close:
        rows.append(rows[0])
    elif cap:
        for end in (0, -1):
            if P[end][3] > 0.0004:
                c = P[end][:3]
                rows.insert(0, [c] * sides) if end == 0 else rows.append([c] * sides)
    # u stays as it is, v counts metres, so that braids keep their pitch.
    kw.setdefault("smooth", 75)
    part = grid_part(name, rows, paint, lambda u, v, d: (u, d), close=True, **kw)
    clean(part)
    return part


def clean(part):
    """Merges the points of caps that lie on one spot."""
    bm = bmesh.new()
    bm.from_mesh(part.o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-7)
    bm.to_mesh(part.o.data)
    bm.free()


def poly_part(name, verts, faces, plane, paint, src_box=None, **kw):
    """Flat or nearly flat faces, mapped by plane(vertex) -> (u, v) in metres. src_box: (u0, v0, u1, v1) of the picture."""
    uv = [[plane(verts[i]) for i in f] for f in faces]
    if src_box:
        u0, v0, u1, v1 = src_box
    else:
        flat = np.array([c for f in uv for c in f])
        (u0, v0), (u1, v1) = flat.min(axis=0), flat.max(axis=0)
    src = [[((a - u0) / (u1 - u0), (b - v0) / (v1 - v0)) for a, b in f] for f in uv]
    return Part(name, verts, faces, src, uv, paint, **kw)


def brand(name, shrink):
    """A picture of the DooBoom stickers, made smaller by a whole number so that the bake does not flicker, and its opaque points."""
    file = next((d / f"{name}.png" for d in BRAND if (d / f"{name}.png").exists()), None)
    if file is None:
        raise FileNotFoundError(f"{name}.png in none of {[str(d) for d in BRAND]}")
    if file.parent != BRAND[0]:
        print(f"WARN sticker {name} comes from the drafts, {BRAND[0]} does not have it")
    full = bpy.data.images.load(str(file), check_existing=True)
    full.alpha_mode = "CHANNEL_PACKED"
    w, h = full.size
    px = np.zeros(w * h * 4, "f4")
    full.pixels.foreach_get(px)
    px = px.reshape(h, w, 4)
    small = px[:h - h % shrink, :w - w % shrink].reshape(h // shrink, shrink, w // shrink, shrink, 4).mean(axis=(1, 3))
    solid = px[..., 3] > 0.5
    small[..., 3] = 1
    img = bpy.data.images.new(f"brand {name}", w // shrink, h // shrink)
    img.pixels.foreach_set(small.astype("f4").ravel())
    img.pack()
    return img, solid


def sticker(name, wide, place, tilt=0.0, peel=0.0, peel_at=0.0, shrink=3, look="gloss", rays=28, rings=4, margin=0.0):
    """A DooBoom sticker, cut out along its picture. place(u, w) gives the point and its normal u metres to the right and
    w metres above the middle. peel lifts the end that lies at peel_at degrees by that many metres."""
    img, solid = brand(name, shrink)
    h, w = solid.shape
    size = np.array((wide, wide * h / w))
    ys, xs = np.nonzero(solid)
    p = (np.stack([(xs + 0.5) / w, (ys + 0.5) / h], axis=1) - 0.5) * 2
    ang = np.arctan2(p[:, 1], p[:, 0])
    far = np.linalg.norm(p, axis=1)
    if solid[3, 3]:
        rays = 32
    out = []
    for k in range(rays):
        # The farthest point of every slice; a full rectangle keeps its corners.
        t = -math.pi + 2 * math.pi * k / rays
        near = np.abs((ang - t + math.pi) % (2 * math.pi) - math.pi) < math.pi / rays
        r = 1 / max(abs(math.cos(t)), abs(math.sin(t))) if solid[3, 3] else far[near].max() + margin
        out.append(np.clip(np.array((math.cos(t), math.sin(t))) * r, -1, 1))
    c, s = math.cos(math.radians(tilt)), math.sin(math.radians(tilt))
    lift = np.array((math.cos(math.radians(peel_at)), math.sin(math.radians(peel_at))))
    verts, flat = [], []
    for q in [np.zeros(2)] + [o * (i + 1) / rings for i in range(rings) for o in out]:
        u, v = q * size / 2
        at, n = place(u * c - v * s, u * s + v * c)
        up = max(0.0, float(q @ lift) - 0.45) / 0.55
        verts.append(tuple(Vector(at) + Vector(n) * (0.0009 + peel * up ** 1.7)))
        flat.append(q)
    ring = lambda i, k: 1 + i * rays + k % rays
    faces = [[0, ring(0, k), ring(0, k + 1)] for k in range(rays)]
    faces += [[ring(i, k), ring(i + 1, k), ring(i + 1, k + 1), ring(i, k + 1)] for i in range(rings - 1) for k in range(rays)]
    src = [[tuple(flat[i] / 2 + 0.5) for i in f] for f in faces]
    atlas = [[tuple(flat[i] * size / 2) for i in f] for f in faces]
    paint = Paint(f"sticker {name}", image=img, look=look, grain=0.03)
    # Only a lifted sticker shows its back.
    return Part(f"sticker {name}", verts, faces, src, atlas, paint, thick=0.0005 if peel else 0.0, blank=(0.5, 0.99), smooth=70)


def on_tube(phi, z, radius):
    """place for sticker(): a point on a tube or a cone; phi in degrees from the front to the player's right, radius a number or a function of z."""
    r = radius if callable(radius) else lambda _: radius

    def place(u, w):
        q = r(z + w)
        a = math.radians(phi) + u / r(z)
        slope = (r(z + w + 0.001) - r(z + w - 0.001)) / 0.002
        return (math.sin(a) * q, -math.cos(a) * q, z + w), Vector((math.sin(a), -math.cos(a), -slope)).normalized()
    return place


# ---- solid shapes from distance fields ----

class Field:
    def __init__(self, lo, hi, voxel):
        self.lo, self.voxel = np.array(lo, "f4"), voxel
        self.n = np.ceil((np.array(hi) - lo) / voxel).astype(int)
        g = [np.arange(k, dtype="f4") * voxel + lo[i] for i, k in enumerate(self.n)]
        self.x, self.y, self.z = np.meshgrid(*g, indexing="ij", sparse=False)
        self.d = np.full(self.x.shape, 1.0, "f4")

    def box(self, lo, hi, room=0.012):
        a = np.clip(np.floor((np.array(lo) - room - self.lo) / self.voxel).astype(int), 0, self.n)
        b = np.clip(np.ceil((np.array(hi) + room - self.lo) / self.voxel).astype(int), 0, self.n)
        return tuple(slice(i, max(i, j)) for i, j in zip(a, b))

    def cone(self, a, b, ra, rb, stretch=(1, 1, 1)):
        s = np.array(stretch, "f4")
        r = max(ra, rb) * s.max()
        at = self.box(np.minimum(a, b) - r, np.maximum(a, b) + r)
        a_, b_ = np.array(a, "f4") / s, np.array(b, "f4") / s
        X = [self.x[at] / s[0], self.y[at] / s[1], self.z[at] / s[2]]
        ab = b_ - a_
        t = np.clip(sum((X[i] - a_[i]) * ab[i] for i in range(3)) / max(float(ab @ ab), 1e-12), 0, 1)
        return at, (np.sqrt(sum((X[i] - a_[i] - t * ab[i]) ** 2 for i in range(3))) - (ra + (rb - ra) * t)) * s.min()

    def ball(self, c, r):
        r = np.array(r if hasattr(r, "__len__") else (r, r, r), "f4")
        at = self.box(np.array(c) - r, np.array(c) + r)
        return at, (np.sqrt(((self.x[at] - c[0]) / r[0]) ** 2 + ((self.y[at] - c[1]) / r[1]) ** 2 + ((self.z[at] - c[2]) / r[2]) ** 2) - 1) * r.min()

    def add(self, piece, k=0.006):
        at, d = piece
        h = np.clip(0.5 + 0.5 * (self.d[at] - d) / k, 0, 1)
        self.d[at] = self.d[at] + (d - self.d[at]) * h - k * h * (1 - h)

    def cut(self, piece, k=0.002):
        at, d = piece
        h = np.clip(0.5 - 0.5 * (self.d[at] + d) / k, 0, 1)
        self.d[at] = self.d[at] + (-d - self.d[at]) * h + k * h * (1 - h)

    def part(self, name, paint, tris, **kw):
        import openvdb
        g = openvdb.FloatGrid(1.0)
        g.copyFromArray(self.d)
        v, q = g.convertToQuads(0.0)
        v = v * self.voxel + self.lo
        me = bpy.data.meshes.new("field")
        me.from_pydata(v.tolist(), [], q[:, ::-1].tolist())
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        for _ in range(4):
            bmesh.ops.smooth_vert(bm, verts=bm.verts, factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        o = bpy.data.objects.new("field", me)
        bpy.context.scene.collection.objects.link(o)
        mod = o.modifiers.new("d", "DECIMATE")
        mod.ratio = min(1.0, tris / len(me.polygons))
        ev = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
        verts, faces = [tuple(p.co) for p in ev.vertices], [list(p.vertices) for p in ev.polygons]
        bpy.data.objects.remove(o)
        return Part(name, verts, faces, None, None, paint, unwrap=True, smooth=75, **kw)


# ---- collecting ----

def select(objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


def backed(part):
    """The back and the rim of a thin sheet, on the same place in the atlas."""
    me = part.o.data.copy()
    n = len(me.vertices)
    co = np.zeros(n * 3, "f4")
    no = np.zeros(n * 3, "f4")
    me.vertices.foreach_get("co", co)
    me.vertex_normals.foreach_get("vector", no)
    front = co.reshape(-1, 3)
    me.vertices.foreach_set("co", (front - no.reshape(-1, 3) * (part.thick if part.thick > 0.00055 else 0.0001)).ravel())
    me.flip_normals()
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    layers = list(bm.loops.layers.uv.values())
    # Neighbours share their points, so that the rim is one strip in the atlas. The thinnest sheets go without.
    outer = {}
    for e in [e for e in bm.edges if len(e.link_loops) == 1 and part.thick > 0.00055]:
        l = e.link_loops[0]
        a, b = l.vert, l.link_loop_next.vert
        ua, ub = [l[k].uv.copy() for k in layers], [l.link_loop_next[k].uv.copy() for k in layers]
        for v in (a, b):
            if v not in outer:
                outer[v] = bm.verts.new(front[v.index])
        a2, b2 = outer[a], outer[b]
        f = bm.faces.new((b, a, a2, b2))
        f.smooth = False
        for loop, uv in zip(f.loops, (ub, ua, ua, ub)):
            for k, layer in enumerate(layers):
                loop[layer].uv = uv[k]
    bm.to_mesh(me)
    bm.free()
    if part.blank:
        for corner in me.uv_layers["src"].data:
            corner.uv = part.blank
    o = bpy.data.objects.new(part.name + " back", me)
    bpy.context.scene.collection.objects.link(o)
    return o


def twin(o, matrix):
    me = o.data.copy()
    me.transform(matrix)
    if matrix.determinant() < 0:
        me.flip_normals()
    c = bpy.data.objects.new(o.name + " twin", me)
    bpy.context.scene.collection.objects.link(c)
    return c


def picture(part, size=1024):
    """Bakes the colours of a part, which its colour function gives for places on it, into a picture of its own."""
    me = part.o.data
    uv = np.zeros(len(me.loops) * 2, "f4")
    me.uv_layers["atlas"].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    low, high = uv.min(axis=0), uv.max(axis=0)
    me.uv_layers["src"].data.foreach_set("uv", ((uv - low) / (high - low) * 0.98 + 0.01).astype("f4").ravel())
    d = bpy.data.objects.new("fine", me.copy())
    bpy.context.scene.collection.objects.link(d)
    d.data.uv_layers.active = d.data.uv_layers["src"]
    while len(d.data.polygons) < 60000:
        bm = bmesh.new()
        bm.from_mesh(d.data)
        bmesh.ops.subdivide_edges(bm, edges=bm.edges, cuts=1, use_grid_fill=True)
        bm.to_mesh(d.data)
        bm.free()
    co = np.zeros(len(d.data.vertices) * 3, "f4")
    d.data.vertices.foreach_get("co", co)
    rgb = np.clip(part.colour(co.reshape(-1, 3)), 0, 1)
    a = d.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    a.data.foreach_set("color", np.concatenate([rgb, np.ones((len(rgb), 1))], axis=1).astype("f4").ravel())
    m = bpy.data.materials.new("fine")
    m.use_nodes = True
    n = m.node_tree.nodes
    col, emit, target = n.new("ShaderNodeAttribute"), n.new("ShaderNodeEmission"), n.new("ShaderNodeTexImage")
    col.attribute_name = "Col"
    m.node_tree.links.new(col.outputs["Color"], emit.inputs[0])
    m.node_tree.links.new(emit.outputs[0], n["Material Output"].inputs[0])
    img = target.image = bpy.data.images.new(part.name, size, size, float_buffer=True)
    img.colorspace_settings.name = "Non-Color"
    n.active = target
    d.data.materials[0] = m
    select([d])
    s = bpy.context.scene
    s.render.engine, s.cycles.device, s.cycles.samples = "CYCLES", "CPU", 4
    bpy.ops.object.bake(type="EMIT", margin=12, use_clear=True)
    img.pack()
    bpy.data.objects.remove(d)
    part.paint.tex.image = img


def quartered(o):
    """Cuts a ring into quarters, which fill the atlas far better than a ring, and keeps its shading."""
    me = o.data
    normals = [tuple(n.vector) for n in me.corner_normals]
    co = np.array([v.co for v in me.vertices])
    middle = (co.min(axis=0) + co.max(axis=0)) / 2
    known, verts, faces = {}, [], []
    for p in me.polygons:
        c = p.center
        quarter = int((math.atan2(c.y - middle[1], c.x - middle[0]) / math.pi + 1) * 2 - 1e-6)
        face = []
        for v in p.vertices:
            if (v, quarter) not in known:
                known[v, quarter] = len(verts)
                verts.append(tuple(co[v]))
            face.append(known[v, quarter])
        faces.append(face)
    new = bpy.data.meshes.new(me.name)
    new.from_pydata(verts, [], faces)
    new.materials.append(me.materials[0])
    uv = np.zeros(len(me.loops) * 2, "f4")
    me.uv_layers[0].data.foreach_get("uv", uv)
    new.uv_layers.new(name="UVMap").data.foreach_set("uv", uv)
    new.shade_smooth()
    new.normals_split_custom_set(normals)
    o.data = new


RINGS = ("band", "rim", "foot", "cord", "tail", "ring", "clamp", "torn", "buckle", "stirrup")


def collect(shift=(0, 0, 0)):
    """All parts with their backs and twins as plain objects for kit.Model, and none left for the next model."""
    out = []
    for p in PARTS:
        if p.colour:
            picture(p)
        own = [p.o] + ([backed(p)] if p.thick else [])
        out += own + [twin(o, m) for o in own for m in p.twins]
    for o in out:
        layers = o.data.uv_layers
        layers.remove(layers["atlas"])
        layers["src"].name = "UVMap"
        o.data.transform(Matrix.Translation(shift))
        if any(o.name == r or o.name.startswith((r + " ", r + ".")) for r in RINGS):
            quartered(o)
        o.hide_render = False
    PARTS.clear()
    return out


def matrix(at=(0, 0, 0), turn=(0, 0, 0), size=1.0):
    """turn: degrees around x, y, z in this order."""
    s = size if hasattr(size, "__len__") else (size, size, size)
    r = Matrix.Rotation(math.radians(turn[2]), 4, "Z") @ Matrix.Rotation(math.radians(turn[1]), 4, "Y") @ Matrix.Rotation(math.radians(turn[0]), 4, "X")
    return Matrix.Translation(at) @ r @ Matrix.Diagonal((*s, 1))


MIRROR = Matrix.Diagonal((-1, 1, 1, 1))


def around(deg):
    return Matrix.Rotation(math.radians(deg), 4, "Z")
