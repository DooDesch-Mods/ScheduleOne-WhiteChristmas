"""Shared by the M-320 and the Hallowed Orb: patches of a mesh, sheets of painted paper, and how both are saved.
Runs in a plain Python with numpy, scipy and Pillow; bombs.py starts it and takes the result into Blender.

Space: metres, y up, the front looks along +z and x points to the viewer's right (as glTF). The game's space is the
same with z mirrored.
Every patch names one of the looks of kit.py. The sheets also hold metal and smoothness per pixel; the packer has one
value per look, so those two only go into <name>-metal.png. A patch is a grid of points with u to the right and v up when seen from outside.
"""
import math
import pathlib

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter, map_coordinates

FONTS = pathlib.Path('C:/Windows/Fonts')
# The stickers of the house brand; before they are in the repo they lie in the drafts of the workspace.
_HERE = pathlib.Path(__file__).resolve()
BRAND = next((p for p in (_HERE.parents[1] / 'brand', *(q / '_drafts/firework-models/brand' for q in _HERE.parents)) if (p / 'seal.png').exists()), None)
if BRAND is None:
    raise FileNotFoundError('the stickers of the house brand are missing: Assets/fireworks/brand/seal.png')
SIZE = 2048


# ---- mesh ----

class Mesh:
    def __init__(self):
        self.p, self.n, self.uv, self.t, self.looks, self.look, self.count = [], [], [], [], [], 'paper', 0

    def add(self, p, n, uv, t):
        self.p.append(np.asarray(p, float).reshape(-1, 3))
        self.n.append(np.asarray(n, float).reshape(-1, 3))
        self.uv.append(np.asarray(uv, float).reshape(-1, 2))
        self.t.append(np.asarray(t, int).reshape(-1, 3) + self.count)
        self.looks += [self.look] * len(self.t[-1])
        self.count += len(self.p[-1])

    def grid(self, points, rect, wrap=False, tile=1, us=None, vs=None, flat=False):
        """points[row][column]; rect is the place in the atlas in pixels (x, y, w, h), y from the top."""
        g = np.asarray(points, float)
        rows, cols = g.shape[:2]
        us = np.linspace(0, tile, cols) if us is None else np.asarray(us, float)
        vs = np.linspace(0, 1, rows) if vs is None else np.asarray(vs, float)
        if tile > 1:
            # Each repetition is a patch of its own, so that it stays inside its rectangle.
            each = (cols - 1) // tile
            normal = self._normals(g, wrap)
            for k in range(tile):
                cut = slice(k * each, (k + 1) * each + 1)
                self._emit(g[:, cut], normal[:, cut], rect, np.linspace(0, 1, each + 1), vs)
            return
        self._emit(g, self._normals(g, wrap), rect, us, vs)

    @staticmethod
    def _normals(g, wrap):
        if wrap:
            du = np.empty_like(g)
            ring = g[:, :-1]
            du[:, :-1] = np.roll(ring, -1, 1) - np.roll(ring, 1, 1)
            du[:, -1] = du[:, 0]
        else:
            du = np.gradient(g, axis=1)
        dv = np.gradient(g, axis=0)
        n = np.cross(du, dv)
        size = np.linalg.norm(n, axis=2, keepdims=True)
        bad = size[..., 0] < 1e-14
        n = n / np.maximum(size, 1e-14)
        if bad.any():  # poles take the mean of the next row
            for r in range(g.shape[0]):
                if bad[r].all():
                    m = n[1 if r == 0 else r - 1].mean(0)
                    n[r] = m / max(np.linalg.norm(m), 1e-9)
        return n

    def _emit(self, g, n, rect, us, vs):
        rows, cols = g.shape[:2]
        x, y, w, h = rect
        pad = 1.5
        u = (x + pad + np.asarray(us) * (w - 2 * pad)) / SIZE
        v = 1 - (y + h - pad - np.asarray(vs) * (h - 2 * pad)) / SIZE
        uv = np.stack(np.broadcast_arrays(u[None, :], v[:, None]), -1)
        t = []
        for r in range(rows - 1):
            for c in range(cols - 1):
                a, b, d, e = r * cols + c, r * cols + c + 1, (r + 1) * cols + c, (r + 1) * cols + c + 1
                for tri in ((a, b, e), (a, e, d)):
                    q = g.reshape(-1, 3)[list(tri)]
                    if np.linalg.norm(np.cross(q[1] - q[0], q[2] - q[0])) > 1e-12:
                        t.append(tri)
        self.add(g, n, uv, t)

    def disc(self, ring, middle, rect, up=True, dome=0.0):
        """A cap over a closed ring of points (last = first), drawn flat into its rectangle."""
        ring = np.asarray(ring, float)[:-1]
        k = len(ring)
        r = np.max(np.linalg.norm((ring - middle)[:, [0, 2]], axis=1))
        x, y, w, h = rect
        pts, nor, uv = [], [], []
        s = 1 if up else -1
        for f, lift in ((1.0, 0.0), (0.55, dome * 0.75), (0.0, dome)):
            for q in (ring if f > 0 else [middle]):
                p = middle + (q - middle) * f
                p = np.array([p[0], p[1] + s * lift, p[2]])
                d = (q - middle) * f / r
                n = np.array([d[0] * dome * 60, s, d[2] * dome * 60])
                pts.append(p), nor.append(n / np.linalg.norm(n))
                uv.append(((x + w * (0.5 + d[0] * 0.49)) / SIZE, 1 - (y + h * (0.5 + s * d[2] * 0.49)) / SIZE))
        t = []
        for i in range(k):
            j = (i + 1) % k
            quad = [(i, j, k + j), (i, k + j, k + i), (k + i, k + j, 2 * k)]
            t += [q if up else q[::-1] for q in quad]
        self.add(pts, nor, uv, t)

    def tube(self, path, radius, around, rect, repeat=1):
        """A cord along a path of points."""
        path = np.asarray(path, float)
        radius = np.broadcast_to(radius, len(path))
        way = np.gradient(path, axis=0)
        way /= np.linalg.norm(way, axis=1, keepdims=True)
        side = np.cross(way[0], [0.0, 0.0, 1.0])
        if np.linalg.norm(side) < 1e-3:
            side = np.cross(way[0], [1.0, 0.0, 0.0])
        rows = []
        for p, w, r in zip(path, way, radius):
            side = side - w * np.dot(side, w)
            side /= np.linalg.norm(side)
            up = np.cross(w, side)
            a = np.linspace(0, 2 * math.pi, around + 1)
            rows.append(p + r * (np.cos(a)[:, None] * side + np.sin(a)[:, None] * up))
        g = np.asarray(rows)                                  # along x around
        x, y, w, h = rect
        n = self._normals(g, True)
        u = (x + 1.5 + np.linspace(0, 1, len(path)) * (w - 3)) / SIZE
        v = 1 - (y + 1.5 + np.linspace(0, 1, around + 1) * (h - 3)) / SIZE
        uv = np.stack(np.broadcast_arrays(u[:, None], v[None, :]), -1)
        t = []
        c = around + 1
        for i in range(len(path) - 1):
            for j in range(around):
                a, b, d, e = i * c + j, i * c + j + 1, (i + 1) * c + j, (i + 1) * c + j + 1
                t += [(a, b, e), (a, e, d)]
        self.add(g, n, uv, t)

    def arrays(self):
        p, n, uv, t = np.concatenate(self.p), np.concatenate(self.n), np.concatenate(self.uv), np.concatenate(self.t)
        n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
        q = p[t]
        face = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0])
        wrong = (np.einsum('ij,ij->i', face, n[t].mean(1)) < 0).mean()
        print(f'  {len(p)} points, {len(t)} triangles, {wrong:.1%} turned away from their normals')
        return p, n, uv, t


def spline(points, steps):
    """A smooth curve through the points."""
    p = np.asarray(points, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for s in np.linspace(0, len(points) - 1, steps):
        i = min(int(s), len(points) - 2)
        q = s - i
        a, b, c, d = p[i:i + 4]
        out.append(0.5 * (2 * b + (c - a) * q + (2 * a - 5 * b + 4 * c - d) * q * q + (3 * b - a - 3 * c + d) * q ** 3))
    return np.asarray(out)


# ---- texture ----

def noise(h, w, size, rng, stretch=(1, 1)):
    """Soft noise from 0 to 1 that repeats at its edges; size in pixels."""
    n = gaussian_filter(rng.standard_normal((h, w)), (size * stretch[0], size * stretch[1]), mode='wrap')
    n = (n - n.mean()) / max(n.std(), 1e-9)
    return np.clip(0.5 + n * 0.22, 0, 1)


def clouds(h, w, size, rng, stretch=(1, 1)):
    return sum(noise(h, w, max(size / 2 ** k, 0.6), rng, stretch) * f for k, f in enumerate((0.5, 0.27, 0.15, 0.08)))


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


class Sheet:
    """One rectangle of the atlas: colour (sRGB), height (mm), metal and smoothness."""

    def __init__(self, w, h, px_mm, colour=(1, 1, 1), smooth=0.3, metal=0.0):
        self.w, self.h, self.px = w, h, px_mm
        self.c = np.ones((h, w, 3)) * np.array(colour)
        self.z = np.zeros((h, w))
        self.s = np.full((h, w), float(smooth))
        self.m = np.full((h, w), float(metal))
        self.y, self.x = np.mgrid[0:h, 0:w].astype(float)

    def ink(self, mask, colour=None, smooth=None, metal=None, dz=0.0):
        k = np.clip(mask, 0, 1)
        if colour is not None:
            self.c = self.c * (1 - k[..., None]) + np.asarray(colour) * k[..., None]
        if smooth is not None:
            self.s = self.s * (1 - k) + smooth * k
        if metal is not None:
            self.m = self.m * (1 - k) + metal * k
        self.z = self.z + dz * k

    def shade(self, factor):
        self.c = self.c * factor[..., None]

    def draw(self, paint):
        """A mask painted with PIL: paint(draw)."""
        im = Image.new('L', (self.w, self.h), 0)
        paint(ImageDraw.Draw(im))
        return np.asarray(im) / 255.0

    def write(self, text, font, size, at, anchor='mm', angle=0.0, spread=0, squeeze=1.0):
        """A mask of one line of text; squeeze scales its width."""
        f = ImageFont.truetype(str(FONTS / font), size)
        box = f.getbbox(text)
        wide = int(sum(f.getlength(c) + spread for c in text) if spread else f.getlength(text)) + 20
        im = Image.new('L', (wide, box[3] + 20), 0)
        d = ImageDraw.Draw(im)
        if spread:
            x = 10
            for c in text:
                d.text((x, 5), c, font=f, fill=255)
                x += f.getlength(c) + spread
        else:
            d.text((10, 5), text, font=f, fill=255)
        im = im.crop(im.getbbox())
        if squeeze != 1.0:
            im = im.resize((max(1, int(im.width * squeeze)), im.height), Image.LANCZOS)
        if angle:
            im = im.rotate(angle, expand=True, resample=Image.BICUBIC)
        x, y = at
        x -= {'l': 0, 'm': im.width / 2, 'r': im.width}[anchor[0]]
        y -= {'t': 0, 'm': im.height / 2, 'b': im.height}[anchor[1]]
        out = Image.new('L', (self.w, self.h), 0)
        out.paste(im, (int(x), int(y)))
        return np.asarray(out) / 255.0

    def stick(self, name, at, wide, angle=0.0, dz=0.10):
        """Glues a sticker of the house brand on, its middle at the given place."""
        im = Image.open(BRAND / f'{name}.png').convert('RGBA')
        im = im.resize((int(wide), int(wide * im.height / im.width)), Image.LANCZOS)
        im = im.rotate(angle, expand=True, resample=Image.BICUBIC)
        whole = Image.new('RGBA', (self.w, self.h), (0, 0, 0, 0))
        whole.paste(im, (int(at[0] - im.width / 2), int(at[1] - im.height / 2)))
        a = np.asarray(whole) / 255.0
        mask = a[..., 3]
        self.shade(1 - 0.5 * np.clip(gaussian_filter(mask, 7) - mask, 0, 1))
        self.ink(mask, a[..., :3], 0.5, 0.0, dz=dz)

    def warp(self, mask, amount, rng, size=3):
        """Ragged edges, as ink on paper has them."""
        dx, dy = ((noise(self.h, self.w, size, rng) - 0.5) * 2 * amount for _ in range(2))
        return map_coordinates(mask, [self.y + dy, self.x + dx], order=1, mode='nearest')


def outline(name):
    """The rim of a round sticker with teeth: angles (counter-clockwise from the right) and radii, 1 is half its width."""
    a = np.asarray(Image.open(BRAND / f'{name}.png').convert('RGBA'))[..., 3] > 127
    middle = (a.shape[0] - 1) / 2
    turn = np.linspace(0, 2 * math.pi, 1440, endpoint=False)
    far = np.linspace(0.5, 1.0, 400)
    hit = a[np.round(middle - np.outer(np.sin(turn), far) * middle).astype(int), np.round(middle + np.outer(np.cos(turn), far) * middle).astype(int)]
    reach = gaussian_filter(np.array([far[row.nonzero()[0].max()] for row in hit]), 3, mode='wrap')
    peak = (reach > np.roll(reach, 1)) & (reach >= np.roll(reach, -1)) | (reach < np.roll(reach, 1)) & (reach <= np.roll(reach, -1))
    return turn[peak], reach[peak]


def seen(*a):
    return np.array(a) / 255.0


class Atlas:
    def __init__(self):
        self.c = np.zeros((SIZE, SIZE, 3)) + 0.3
        self.s = np.zeros((SIZE, SIZE))
        self.m = np.zeros((SIZE, SIZE))
        self.n = np.zeros((SIZE, SIZE, 3)) + (0.5, 0.5, 1.0)

    def put(self, sheet, rect, wrap=False, bump=1.0):
        x, y, w, h = rect
        assert (sheet.w, sheet.h) == (w, h), (rect, sheet.w, sheet.h)
        z = np.pad(sheet.z, 1, mode='edge')
        if wrap:
            z[:, 0], z[:, -1] = z[:, -3], z[:, 2]
        gx = (z[1:-1, 2:] - z[1:-1, :-2]) / 2 * sheet.px * bump
        gy = (z[2:, 1:-1] - z[:-2, 1:-1]) / 2 * sheet.px * bump
        n = np.stack([-gx, gy, np.ones_like(gx)], -1)        # green points up the picture
        n /= np.linalg.norm(n, axis=2, keepdims=True)
        cut = np.s_[y:y + h, x:x + w]
        self.c[cut], self.s[cut], self.m[cut], self.n[cut] = np.clip(sheet.c, 0, 1), np.clip(sheet.s, 0, 1), np.clip(sheet.m, 0, 1), n * 0.5 + 0.5

    def save(self, folder, name, size):
        folder = pathlib.Path(folder)
        folder.mkdir(parents=True, exist_ok=True)

        def out(a, tag):
            im = Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype('uint8'))
            if size != SIZE:
                im = im.resize((size, size), Image.LANCZOS)
            im.save(folder / f'{name}-{tag}.png', optimize=True)
        out(self.c, 'colour')
        out(self.n, 'normal')
        out(np.dstack([self.m, self.m, self.m, self.s]), 'metal')     # metal in red, smoothness in alpha


def save(folder, name, mesh, atlas, size=SIZE, **points):
    """points: named places on the model, such as fuse."""
    p, n, uv, t = mesh.arrays()
    atlas.save(folder, name, size)
    np.savez(pathlib.Path(folder) / f'{name}.npz', p=p, n=n, uv=uv, t=t, look=np.array(mesh.looks), **{k: np.array(v) for k, v in points.items()})
    lo, hi = p.min(0) * 1000, p.max(0) * 1000
    print(f'  {name}: from {lo.round(1)} to {hi.round(1)} mm')
