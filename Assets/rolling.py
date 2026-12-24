"""Makes everything the rolling snowballs and the snowman are drawn and heard with. Same seed, same files.

rolling/skin*.jpg, rolling/bump*.jpg  colour and relief of packed snow, the six faces of a cube blown up to a ball;
                                    the second pair has finer clods and is for balls larger than a person
rolling/knit.png                    the scarf
rolling/shapes.bin                  the ball in three levels of detail, carrot, twigs, coal and scarf
sounds/roll*.wav ...                rolling, breaking, stacking

Needs numpy, scipy and Pillow. usage: python Assets/rolling.py [shapes|sounds]"""
import importlib.util
import math
import pathlib
import random
import struct
import sys

import numpy as np
from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent
OUT = HERE / 'rolling'
FACE, PAD = 512, 6

# Way out, then the ways u and v run on each face of the cube; u x v points out.
FACES = [((1, 0, 0), (0, 0, -1), (0, 1, 0)), ((-1, 0, 0), (0, 0, 1), (0, 1, 0)), ((0, 1, 0), (1, 0, 0), (0, 0, -1)),
         ((0, -1, 0), (1, 0, 0), (0, 0, 1)), ((0, 0, 1), (1, 0, 0), (0, 1, 0)), ((0, 0, -1), (-1, 0, 0), (0, 1, 0))]


def noise(p, seed):
    """Gradient noise in space, about -1..1."""
    cell = np.floor(p).astype(np.int64)
    f = p - cell
    w = f * f * f * (f * (f * 6 - 15) + 10)
    out = np.zeros(p.shape[:-1])
    for i in range(8):
        corner = np.array([i & 1, i >> 1 & 1, i >> 2 & 1])
        c = cell + corner
        h = (c[..., 0] * 374761393 + c[..., 1] * 668265263 + c[..., 2] * 2147483647 + seed * 974711) & 0xffffffff
        h = ((h ^ h >> 13) * 1274126177) & 0xffffffff
        a, z = (h & 0xffff) / 65535 * 2 * np.pi, (h >> 16) / 65535 * 2 - 1
        r = np.sqrt(np.maximum(0, 1 - z * z))
        d = f - corner
        dot = d[..., 0] * r * np.cos(a) + d[..., 1] * r * np.sin(a) + d[..., 2] * z
        out += dot * np.prod(np.where(corner == 1, w, 1 - w), axis=-1)
    return out * 1.6


def layers(p, start, count, seed):
    return sum(noise(p * start * 2.03 ** k, seed + k) * 0.5 ** k for k in range(count))


def around(face, s, t):
    """Directions for places -1..1 on a face, spread evenly over the ball."""
    out, u, v = (np.array(a, float) for a in FACES[face])
    p = out + u * np.tan(s * np.pi / 4)[..., None] + v * np.tan(t * np.pi / 4)[..., None]
    return p / np.linalg.norm(p, axis=-1, keepdims=True)


def bulge(d):
    """The coarse shape: clods that were pressed on from all sides."""
    clods = layers(d, 2.1, 2, 5)
    return 1 + 0.045 * noise(d * 1.3, 1) + 0.04 * clods + 0.018 * np.abs(noise(d * 6.5, 9))


def relief(d, fine):
    """The fine shape, in the texture: crumbs, pressed plates with soft seams between them, grain."""
    d = d * fine
    plates = np.abs(noise(d * 5 + 0.6 * noise(d * 3, 40)[..., None], 41))
    crumbs = np.maximum(0, noise(d * 17, 42)) ** 1.5
    return 0.42 * np.sin(np.minimum(plates * 1.7, 1) * np.pi / 2) + 0.75 * crumbs + 0.3 * layers(d, 26, 3, 43)


def snow(number, fine):
    skin = np.zeros((FACE * 2, FACE * 3, 3))
    bump = np.zeros((FACE * 2, FACE * 3, 3))
    for face in range(6):
        span = (np.arange(FACE) + 0.5 - PAD) / (FACE - 2 * PAD) * 2 - 1
        s, t = np.meshgrid(span, span)
        d = around(face, s, t)
        h = relief(d, fine)
        step = span[1] - span[0]
        hu, hv = np.gradient(h, step, axis=1), np.gradient(h, step, axis=0)
        soft = 0.034 / fine ** 0.55
        n = np.dstack([-hu * soft, -hv * soft, np.ones_like(h)])
        n /= np.linalg.norm(n, axis=2, keepdims=True)

        pits = np.clip((h - 0.25) / 1.1, 0, 1)
        colour = np.array([0.89, 0.935, 0.985]) + (np.array([1.0, 1.0, 1.0]) - np.array([0.89, 0.935, 0.985])) * (pits ** 0.7)[..., None]
        colour *= (0.965 + 0.05 * noise(d * 2.2, 60))[..., None]
        # What a ball picks up from the ground: grit, and a few blades of old grass.
        patch = np.clip(noise(d * 2.7, 70) * 2.2 - 0.25, 0, 1)
        grit = np.clip((noise(d * 48 * fine, 71) - 0.62) * 9, 0, 1) * (0.15 + 0.85 * patch)
        blade = np.clip((noise(d * fine * np.array([70, 9, 70]), 72) - 0.66) * 10, 0, 1) * patch
        colour += (np.array([0.36, 0.31, 0.26]) - colour) * (grit * 0.8)[..., None]
        colour += (np.array([0.42, 0.40, 0.22]) - colour) * (blade * 0.7)[..., None]
        x, y = face % 3 * FACE, face // 3 * FACE
        skin[y:y + FACE, x:x + FACE] = colour
        bump[y:y + FACE, x:x + FACE] = n * 0.5 + 0.5
    for name, picture in (('skin', skin), ('bump', bump)):
        # Row 0 of the arrays is v = 0, a picture starts at the top.
        Image.fromarray((np.clip(picture[::-1], 0, 1) * 255 + 0.5).astype('uint8')).save(OUT / f'{name}{number}.jpg', quality=88, subsampling=0)


def knit():
    # Two rows of stitches, red with cream stripes across.
    w, h = 256, 64
    x, y = np.meshgrid(np.arange(w), np.arange(h))
    stripe = ((x // 32) % 4 == 3)[..., None]
    base = np.where(stripe, np.array([0.93, 0.88, 0.78]), np.array([0.66, 0.07, 0.08]))
    lean = np.abs((y % 8) - 4) * 1.0
    stitch = 0.72 + 0.28 * np.sin((x + lean) / 8 * 2 * np.pi) * np.where(y % 8 < 1, 0.2, 1)
    Image.fromarray((np.clip(base * stitch[..., None], 0, 1) * 255).astype('uint8')).save(OUT / 'knit.png', optimize=True)


def ball(cells):
    pos, nor, tan, uv, tri = [], [], [], [], []
    e = 1e-3
    for face in range(6):
        span = np.linspace(-1, 1, cells + 1)
        s, t = np.meshgrid(span, span)
        d = around(face, s, t)
        p = d * bulge(d)[..., None]
        ds = around(face, s + e, t)
        dt = around(face, s, t + e)
        pu, pv = ds * bulge(ds)[..., None] - p, dt * bulge(dt)[..., None] - p
        n = np.cross(pu, pv)
        n /= np.linalg.norm(n, axis=-1, keepdims=True)
        pu /= np.linalg.norm(pu, axis=-1, keepdims=True)
        # Which way the third axis runs, as Unity counts it: cross(n, t) * w.
        w = np.sign(np.sum(np.cross(n, pu) * pv, axis=-1))
        inside = (PAD + (np.dstack([s, t]) + 1) / 2 * (FACE - 2 * PAD)) / np.array([FACE * 3, FACE * 2])
        first = sum(len(a) for a in pos)
        pos.append(p.reshape(-1, 3))
        nor.append(n.reshape(-1, 3))
        tan.append(np.dstack([pu, w]).reshape(-1, 4))
        uv.append((inside + np.array([face % 3 / 3, face // 3 / 2])).reshape(-1, 2))
        for y in range(cells):
            for x in range(cells):
                a = first + y * (cells + 1) + x
                b = a + cells + 1
                # Unity shows the side from which a triangle runs clockwise.
                tri += [a, b + 1, a + 1, a, b, b + 1]
    return np.vstack(pos), np.vstack(nor), np.vstack(tan), np.vstack(uv), check(np.vstack(pos), np.vstack(nor), tri)


def check(pos, nor, tri):
    """Turns every triangle so that its front agrees with the normals."""
    tri = np.array(tri).reshape(-1, 3)
    a, b, c = pos[tri[:, 0]], pos[tri[:, 1]], pos[tri[:, 2]]
    # In Unity's left-handed space a clockwise triangle faces along cross(b - a, c - a).
    wrong = np.sum(np.cross(b - a, c - a) * nor[tri].mean(axis=1), axis=1) < 0
    tri[wrong] = tri[wrong][:, ::-1]
    return tri.reshape(-1)


def tube(path, radii, sides, rough=0.0, seed=0, flat=1.0, wide=1.0):
    """A round body along a path, closed at both ends. Flat and wide press it in its own cross directions."""
    path, rng = np.array(path, float), np.random.default_rng(seed)
    pos, uv, tri = [], [], []
    way = np.gradient(path, axis=0)
    way /= np.linalg.norm(way, axis=1, keepdims=True)
    side = np.cross(way[0], [0, 1, 0] if abs(way[0][1]) < 0.9 else [1, 0, 0])
    for i, p in enumerate(path):
        side -= way[i] * side.dot(way[i])
        side /= np.linalg.norm(side)
        up = np.cross(side, way[i])
        for k in range(sides + 1):
            a = 2 * math.pi * k / sides
            r = radii[i] * (1 + (rough * math.sin(3 * a + i * 0.9 + seed) if rough else 0))
            pos.append(p + side * math.cos(a) * r * wide + up * math.sin(a) * r * flat)
            uv.append((i / (len(path) - 1), k / sides))
    for i in range(len(path) - 1):
        for k in range(sides):
            a = i * (sides + 1) + k
            b = a + sides + 1
            tri += [a, a + 1, b + 1, a, b + 1, b]
    for end, ring in ((path[0], 0), (path[-1], len(path) - 1)):
        middle = len(pos)
        pos.append(end)
        uv.append((ring / (len(path) - 1), 0.5))
        for k in range(sides):
            tri += [middle, ring * (sides + 1) + k, ring * (sides + 1) + k + 1]
    pos = np.array(pos)
    # Fronts look away from the path.
    tri = np.array(tri).reshape(-1, 3)
    heart = np.array([path[np.argmin(np.linalg.norm(path - pos[t].mean(axis=0), axis=1))] for t in tri])
    middle = pos[tri].mean(axis=1)
    out = middle - heart
    for n, (end, w) in enumerate(((path[0], -way[0]), (path[-1], way[-1]))):
        cap = slice(len(tri) - (2 - n) * sides, len(tri) - (1 - n) * sides)
        out[cap] = w
    a, b, c = pos[tri[:, 0]], pos[tri[:, 1]], pos[tri[:, 2]]
    wrong = np.sum(np.cross(b - a, c - a) * out, axis=1) < 0
    tri[wrong] = tri[wrong][:, ::-1]
    return pos, np.array(uv), tri


def finish(parts, facets=False):
    """Joins bodies and gives them normals, smooth or one per face."""
    pos, uv, tri, first = [], [], [], 0
    for p, u, t in parts:
        pos.append(p)
        uv.append(u)
        tri.append(t + first)
        first += len(p)
    pos, uv, tri = np.vstack(pos), np.vstack(uv), np.vstack(tri)
    if facets:
        pos, uv = pos[tri].reshape(-1, 3), uv[tri].reshape(-1, 2)
        tri = np.arange(len(pos)).reshape(-1, 3)
    a, b, c = pos[tri[:, 0]], pos[tri[:, 1]], pos[tri[:, 2]]
    face = np.cross(b - a, c - a)
    if facets:
        nor = np.repeat(face, 3, axis=0)
    else:
        # Points that lie on each other, as along a seam, share one normal.
        _, same = np.unique(np.round(pos, 5), axis=0, return_inverse=True)
        same = same.reshape(-1)
        total = np.zeros((same.max() + 1, 3))
        for k in range(3):
            np.add.at(total, same[tri[:, k]], face)
        nor = total[same]
    nor /= np.maximum(np.linalg.norm(nor, axis=1, keepdims=True), 1e-9)
    tan = np.tile([1.0, 0, 0, 1], (len(pos), 1))
    return pos, nor, tan, np.clip(uv, 0, 1), tri.reshape(-1)


def carrot():
    """One long, along z, thick end at 0, with rings and a slight bend."""
    n, path, radii = 46, [], []
    for i in range(n):
        t = i / (n - 1)
        path.append((0.05 * math.sin(t * 2.4), -0.05 * t * t, t))
        groove = 0.93 if i % 5 == 2 or i in (11, 24, 38) else 1.0
        radii.append(0.155 * (1 - t) ** 0.72 * groove * (1 + 0.05 * math.sin(i * 2.1)) * min(1, 0.72 + t * 6) + 0.006)
    return finish([tube(path, radii, 14, 0.03, 3)])


def twig(seed):
    """An arm, one long along x, that forks into three fingers."""
    rng = random.Random(seed)

    def branch(start, way, length, thick, bends, k):
        p, path, radii = np.array(start, float), [], []
        way = np.array(way, float)
        for i in range(bends + 1):
            path.append(p.copy())
            knot = 1.35 if i in (2, 5) else 1.0
            radii.append(thick * (1 - 0.6 * i / bends) * knot)
            way += np.array([rng.uniform(-0.05, 0.05), rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2)])
            way /= np.linalg.norm(way)
            p = p + way * length / bends
        return path, tube(path, radii, 7, 0.12, k)

    path, main = branch((0, 0, 0), (1, 0.12, 0), 0.74, 0.034, 8, 1)
    parts = [main]
    for k, (at, way, length) in enumerate(((8, (1, 0.55, 0.1), 0.27), (8, (1, -0.05, -0.35), 0.29), (7, (1, -0.6, 0.3), 0.22), (4, (0.6, 0.8, 0.2), 0.15))):
        parts.append(branch(path[at], way, length, 0.02, 4, k + 2)[1])
    return finish(parts)


def coal():
    """A lump with a radius of 1 and flat broken faces."""
    rng = np.random.default_rng(12)
    d = rng.normal(size=(26, 3))
    d /= np.linalg.norm(d, axis=1, keepdims=True)
    from scipy.spatial import ConvexHull
    pos = d * rng.uniform(0.82, 1.05, (26, 1)) * np.array([1, 0.9, 0.75])
    tri = ConvexHull(pos).simplices.copy()
    a, b, c = pos[tri[:, 0]], pos[tri[:, 1]], pos[tri[:, 2]]
    wrong = np.sum(np.cross(b - a, c - a) * (a + b + c), axis=1) < 0
    tri[wrong] = tri[wrong][:, ::-1]
    return finish([(pos, np.full((len(pos), 2), 0.5), tri)], facets=True)


def scarf():
    """Around a neck of radius 1 in the plane of x and z, with a knot in front (+z) and two loose ends."""
    n, ring = 64, []
    for i in range(n + 1):
        a = 2 * math.pi * i / n
        ring.append(((1.05 + 0.03 * math.sin(5 * a)) * math.sin(a), 0.05 * math.sin(2 * a + 1) + 0.02 * math.sin(7 * a), (1.05 + 0.03 * math.sin(4 * a)) * math.cos(a)))
    radii = [0.17 * (1 + 0.1 * math.sin(i * 1.3) * math.sin(i * 0.37)) for i in range(n + 1)]
    pos, uv, tri = tube(ring, radii, 12, 0.05, 1, flat=1.25, wide=0.8)
    parts = [(pos, uv * np.array([1, 1]), tri)]
    knot = [(0.34 + 0.16 * (t - 0.5), 0.02 + 0.3 * (0.5 - t), 1.1 + 0.1 * math.sin(math.pi * t)) for t in np.linspace(0, 1, 9)]
    parts.append(tube(knot, [0.11, 0.18, 0.21, 0.22, 0.22, 0.22, 0.21, 0.18, 0.11], 12, 0.06, 2))
    for k, (x, long, out) in enumerate(((0.26, 1.15, 0.0), (0.5, 0.9, 0.06))):
        end = [(x + 0.07 * math.sin(t * 3 + k) + 0.12 * k * t, -0.05 - long * t, 1.1 + out + 0.34 * math.sin(math.pi * 0.62 * t) + 0.03 * math.sin(t * 9 + k)) for t in np.linspace(0, 1, 16)]
        wide = [0.12 + 0.07 * min(1, t * 2.5) for t in np.linspace(0, 1, 16)]
        parts.append(tube(end, wide, 12, 0.03, 5 + k, flat=0.32, wide=1.0))
    return finish(parts)


def shapes():
    OUT.mkdir(exist_ok=True)
    snow(1, 1.0)
    snow(2, 3.2)
    knit()
    made = [('ball far', ball(7)), ('ball', ball(15)), ('ball near', ball(34)), ('carrot', carrot()), ('twig 1', twig(4)), ('twig 2', twig(9)), ('coal', coal()), ('scarf', scarf())]
    data = bytearray(b'WCR1') + struct.pack('<B', len(made))
    for name, (pos, nor, tan, uv, tri) in made:
        assert len(pos) < 65536 and np.isfinite(pos).all() and np.isfinite(nor).all(), name
        data += struct.pack('<B', len(name)) + name.encode() + struct.pack('<HI', len(pos), len(tri))
        for p, n, t, u in zip(pos, nor, tan, uv):
            data += struct.pack('<3f3b4b2H', *p, *(np.clip(n, -1, 1) * 127).round().astype(int).tolist(), *(np.clip(t, -1, 1) * 127).round().astype(int).tolist(), *(np.clip(u, 0, 1) * 65535).round().astype(int).tolist())
        data += np.asarray(tri, '<u2').tobytes()
        print(f'{name}: {len(pos)} points, {len(tri) // 3} triangles, from {pos.min(axis=0).round(2)} to {pos.max(axis=0).round(2)}')
    (OUT / 'shapes.bin').write_bytes(data)
    for f in sorted(OUT.iterdir()):
        print(f.name, f.stat().st_size // 1024, 'KB')


def sounds():
    spec = importlib.util.spec_from_file_location('sounds', HERE / 'sounds.py')
    s = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(s)
    R = s.RATE
    rng = random.Random(2412)

    def clods(out, seconds, every, low, high, decay, gain, shape=lambda t: 1.0):
        t = 0.0
        while t < seconds:
            s.add(out, s.grain(rng, low, rng.uniform(high * 0.5, high * 1.3), rng.uniform(*decay)), t, rng.uniform(0.2, 1.0) * gain * shape(t))
            t += rng.expovariate(1 / every)
        return out

    def ring(samples, over):
        """Runs the end into the start, so that it loops."""
        k = int(over * R)
        n = len(samples) - k
        for i in range(k):
            samples[i] = samples[i] * (i / k) + samples[n + i] * (1 - i / k)
        return samples[:n]

    def thump(seconds, pitch, decay, gain=1.0):
        phase, out = 0.0, []
        for i in range(int(seconds * R)):
            t = i / R
            phase += 2 * math.pi * pitch * (0.55 + 1.1 * math.exp(-t * 22)) / R
            out.append(math.sin(phase) * math.exp(-t / decay) * min(1.0, t * 700) * gain)
        return out

    # Snow being pressed under a ball: a small one crunches, a large one grinds and rumbles.
    small = clods(s.silence(2.4), 2.35, 0.0045, 900, 5200, (0.004, 0.016), 0.8)
    s.add(small, s.band(s.noise(rng, 2.4), 500, 2600), 0, 0.10)
    s.save('roll1', ring(small, 0.3), 0.55, True)
    large = clods(s.silence(3.4), 3.3, 0.007, 180, 1500, (0.012, 0.05), 1.0)
    clods(large, 3.3, 0.012, 900, 4200, (0.004, 0.014), 0.45)
    rumble = s.band(s.noise(rng, 3.4), 28, 120)
    s.add(large, rumble, 0, 2.6)
    s.save('roll2', ring(large, 0.4), 0.7, True)

    # A foot against a small ball.
    for i in (1, 2):
        kick = s.silence(0.34)
        s.add(kick, thump(0.2, 125 + 25 * i, 0.035), 0, 1.0)
        s.add(kick, s.shaped(s.band(s.noise(rng, 0.2), 400, 3400), 0.001, 0.03), 0, 1.3)
        clods(kick, 0.22, 0.012, 1500, 6000, (0.002, 0.007), 0.4, lambda t: 1 - t / 0.24)
        s.save(f'kick{i}', kick, 0.8)

    # Snow set down on snow: a deep, soft press with a squeak.
    for i in (1, 2):
        press = s.silence(0.6)
        s.add(press, thump(0.4, 74 + 12 * i, 0.09), 0, 1.0)
        s.add(press, s.shaped(s.band(s.noise(rng, 0.4), 120, 1300), 0.004, 0.07), 0, 1.6)
        clods(press, 0.4, 0.008, 700, 3600, (0.005, 0.016), 0.6, lambda t: 1 - t / 0.42)
        s.save(f'press{i}', press, 0.85)

    # A ball that breaks: the crack, the body falling apart, lumps that patter down.
    for i in (1, 2):
        burst = s.silence(1.7)
        s.add(burst, thump(0.7, 58 + 8 * i, 0.16), 0, 1.5)
        s.add(burst, s.shaped(s.band(s.noise(rng, 0.7), 70, 900), 0.001, 0.12), 0, 2.4)
        s.add(burst, s.shaped(s.band(s.noise(rng, 0.3), 700, 5200), 0.0006, 0.035), 0, 1.2)
        clods(burst, 1.5, 0.010, 250, 2600, (0.008, 0.035), 0.9, lambda t: math.exp(-t * 2.2))
        s.save(f'crumble{i}', burst, 0.95)

    # A chunk that comes off, and a part that sits.
    chunk = s.silence(0.5)
    s.add(chunk, thump(0.25, 96, 0.05), 0, 0.9)
    s.add(chunk, s.shaped(s.band(s.noise(rng, 0.3), 200, 2600), 0.0008, 0.045), 0, 1.7)
    clods(chunk, 0.4, 0.013, 600, 3800, (0.004, 0.014), 0.6, lambda t: 1 - t / 0.45)
    s.save('chunk', chunk, 0.85)
    pop, phase = [], 0.0
    for i in range(int(0.12 * R)):
        t = i / R
        phase += 2 * math.pi * (420 + 900 * min(1, t / 0.03)) / R
        pop.append(math.sin(phase) * min(1, t * 900) * math.exp(-t * 42))
    s.add(pop, s.shaped(s.band(s.noise(rng, 0.05), 1200, 6000), 0.0004, 0.006), 0, 0.5)
    s.save('pop', pop, 0.6)

    # The snowman is done: a run on small bells that ends in a chord.
    done = s.silence(2.6)
    for i, step in enumerate((0, 4, 7, 12, 16, 19)):
        s.add(done, s.bell(784 * 2 ** (step / 12), 1.5, s.CHIME), i * 0.075, 0.5)
    for step in (0, 4, 7, 12):
        s.add(done, s.bell(784 * 2 ** (step / 12), 1.9, s.CHIME), 0.56, 0.4)
    s.add(done, s.jingles(rng, 1.5, 0.13), 0.5, 0.3)
    s.save('done', done, 0.75)


if __name__ == '__main__':
    what = sys.argv[1:] or ['shapes', 'sounds']
    if 'shapes' in what:
        shapes()
    if 'sounds' in what:
        sounds()
