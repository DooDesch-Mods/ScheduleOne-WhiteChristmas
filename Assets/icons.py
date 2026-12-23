"""Draws the item icons Assets/icon-*.png: the snowballs, the letter and the fireworks. Same seed, same files.
usage: python -I Assets/icons.py"""
import pathlib

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = pathlib.Path(__file__).resolve().parent
SIZE, FINE = 256, 768


def noise(shape, cells, rng):
    grid = rng.random((cells + 1, cells + 1)).astype('float32')
    return np.asarray(Image.fromarray(grid).resize((shape, shape), Image.BICUBIC))


def ball(picture, centre, radius, tint, seed):
    """One lump of snow, lit from the upper left, with a rough rim and grain."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:FINE, 0:FINE].astype('float32')
    dx, dy = (x - centre[0]) / radius, (y - centre[1]) / radius
    rough = (noise(FINE, 9, rng) - 0.5) * 0.10 + (noise(FINE, 40, rng) - 0.5) * 0.035
    r = np.sqrt(dx * dx + dy * dy) * (1 + rough)
    inside = r < 1
    z = np.sqrt(np.clip(1 - r * r, 0, 1))
    bumps = noise(FINE, 26, rng) * 0.6 + noise(FINE, 70, rng) * 0.4
    gy, gx = np.gradient(bumps)
    nx, ny = dx - gx * 7, dy - gy * 7
    light = np.clip(-nx * 0.5 - ny * 0.62 + z * 0.62, 0, 1)
    shade = 0.44 + 0.62 * light
    colour = np.array(tint, dtype='float32')
    cold = np.array([0.62, 0.74, 0.95], dtype='float32') * colour
    mix = np.clip(shade, 0, 1)[..., None]
    rgb = cold * (1 - mix) + colour * mix
    rgb = np.clip(rgb * (0.80 + 0.28 * np.clip(shade, 0, 1.1))[..., None], 0, 1)
    alpha = np.clip((1 - r) * radius / 2.5, 0, 1) * inside
    layer = np.dstack([rgb * 255, alpha * 255]).astype('uint8')
    picture.alpha_composite(Image.fromarray(layer, 'RGBA'))


def snowball(name, tint):
    picture = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    for centre, radius, seed in (((150, 600), 74, 3), ((640, 640), 52, 5), ((560, 690), 30, 8)):
        ball(picture, centre, radius, tint, seed)
    ball(picture, (392, 372), 292, tint, 24)
    picture.resize((SIZE, SIZE), Image.LANCZOS).save(OUT / f'icon-{name}.png')


def letter():
    w, h, rim = 520, 590, 30
    sheet = Image.new('RGBA', (w, h), (240, 236, 228, 255))
    draw = ImageDraw.Draw(sheet)
    stripes = Image.new('RGBA', (w, h), (240, 236, 228, 255))
    s = ImageDraw.Draw(stripes)
    for k in range(-h, w + h, 72):
        s.polygon([(k, 0), (k + 36, 0), (k + 36 - h, h), (k - h, h)], fill=(176, 24, 28, 255))
    frame = Image.new('L', (w, h), 255)
    ImageDraw.Draw(frame).rectangle((rim, rim, w - rim - 1, h - rim - 1), fill=0)
    sheet.paste(stripes, (0, 0), frame)
    draw.rectangle((rim + 9, rim + 9, w - rim - 10, h - rim - 10), outline=(200, 154, 64, 255), width=4)
    draw.rounded_rectangle((120, 92, w - 120, 126), 17, fill=(158, 20, 24, 255))
    for i, end in enumerate((420, 446, 380, 430, 300)):
        draw.rounded_rectangle((76, 186 + i * 50, end, 200 + i * 50), 7, fill=(88, 80, 92, 255))
    draw.rounded_rectangle((286, 478, 444, 498), 10, fill=(60, 52, 66, 255))
    picture = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    turned = sheet.rotate(8, expand=True, resample=Image.BICUBIC)
    at = ((FINE - turned.width) // 2, (FINE - turned.height) // 2 + 14)
    shadow = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    shadow.paste((0, 0, 0, 120), (at[0] + 10, at[1] + 16), turned.split()[3])
    picture.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(10)))
    picture.alpha_composite(turned, at)
    pin = ImageDraw.Draw(picture)
    pin.ellipse((338, 34, 426, 122), fill=(150, 14, 20, 255))
    pin.ellipse((344, 36, 418, 108), fill=(214, 34, 38, 255))
    pin.ellipse((358, 46, 386, 70), fill=(255, 190, 185, 255))
    picture.resize((SIZE, SIZE), Image.LANCZOS).save(OUT / 'icon-letter.png')


GOLD, RED, CREAM, DARK = (236, 178, 66), (206, 26, 32), (246, 240, 228), (34, 28, 30)


def striped(w, h, step=64):
    face = Image.new('RGBA', (w, h), CREAM + (255,))
    d = ImageDraw.Draw(face)
    for k in range(-h, w + h, step):
        d.polygon([(k, 0), (k + step // 2, 0), (k + step // 2 - h, h), (k - h, h)], fill=RED + (255,))
    return face


def rounded(face):
    """Shades a face like the side of a tube."""
    x = np.linspace(-1, 1, face.width)
    k = (0.42 + 0.66 * np.clip(1 - (x + 0.35) ** 2, 0, 1))[None, :, None]
    a = np.asarray(face).astype('float32')
    a[..., :3] = np.clip(a[..., :3] * k, 0, 255)
    return Image.fromarray(a.astype('uint8'), 'RGBA')


def spray(picture, at, lengths, seed):
    """Sparks with a glow."""
    rng = np.random.default_rng(seed)
    layer = Image.new('RGBA', (FINE, FINE), (255, 170, 40, 0))
    d = ImageDraw.Draw(layer)
    for a, reach in lengths:
        a = np.radians(a + rng.uniform(-4, 4))
        r0, r1 = reach * 0.25, reach * rng.uniform(0.85, 1.05)
        p = [(at[0] + np.sin(a) * r, at[1] - np.cos(a) * r) for r in (r0, r1)]
        d.line(p, fill=(255, 196, 76, 255), width=11)
        d.ellipse((p[1][0] - 13, p[1][1] - 13, p[1][0] + 13, p[1][1] + 13), fill=(255, 236, 170, 255))
    picture.alpha_composite(layer.filter(ImageFilter.GaussianBlur(16)))
    picture.alpha_composite(layer)


def finish(picture, name):
    shadow = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    shadow.paste((0, 0, 0, 110), (8, 14), picture.split()[3])
    out = shadow.filter(ImageFilter.GaussianBlur(9))
    out.alpha_composite(picture)
    out.resize((SIZE, SIZE), Image.LANCZOS).save(OUT / f'icon-{name}.png')


def rocket():
    p = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    d = ImageDraw.Draw(p)
    d.rectangle((374, 420, 394, 760), fill=(150, 104, 60, 255))
    p.alpha_composite(rounded(striped(150, 300)), (309, 210))
    for y in (206, 482):
        p.alpha_composite(rounded(Image.new('RGBA', (162, 34), GOLD + (255,))), (303, y))
    cone = Image.new('RGBA', (200, 180), (0, 0, 0, 0))
    ImageDraw.Draw(cone).polygon([(100, 0), (200, 180), (0, 180)], fill=RED + (255,))
    p.alpha_composite(rounded(cone), (284, 30))
    p = p.rotate(-28, resample=Image.BICUBIC, center=(FINE // 2, FINE // 2))
    finish(p, 'rocket')


def fountain():
    p = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    spray(p, (384, 400), [(a, 330 - abs(a) * 2.2) for a in range(-56, 57, 14)], 4)
    face = striped(340, 330)
    mask = Image.new('L', face.size, 0)
    ImageDraw.Draw(mask).polygon([(122, 0), (218, 0), (340, 330), (0, 330)], fill=255)
    face.putalpha(mask)
    p.alpha_composite(rounded(face), (214, 372))
    p.alpha_composite(rounded(Image.new('RGBA', (124, 34), GOLD + (255,))), (322, 352))
    p.alpha_composite(rounded(Image.new('RGBA', (420, 40), (24, 96, 48, 255))), (174, 694))
    finish(p, 'fountain')


def battery():
    p = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    spray(p, (384, 300), [(-30, 250), (0, 270), (30, 250)], 9)
    d = ImageDraw.Draw(p)
    d.polygon([(384, 250), (690, 350), (384, 470), (78, 350)], fill=(120, 18, 22, 255))
    for i in range(5):
        for j in range(5):
            x, y = 384 + (i - j) * 56, 258 + (i + j) * 24
            d.ellipse((x - 25, y - 12, x + 25, y + 16), fill=DARK + (255,), outline=GOLD + (255,), width=5)
    d.polygon([(78, 350), (384, 470), (384, 740), (78, 600)], fill=RED + (255,))
    d.polygon([(384, 470), (690, 350), (690, 600), (384, 740)], fill=(148, 16, 22, 255))
    for y in (20, 206):
        d.polygon([(78, 350 + y), (384, 470 + y), (384, 500 + y), (78, 380 + y)], fill=GOLD + (255,))
        d.polygon([(384, 470 + y), (690, 350 + y), (690, 380 + y), (384, 500 + y)], fill=(176, 126, 40, 255))
    finish(p, 'battery')


def bell():
    p = Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))
    grip = Image.new('RGBA', (76, 220), (0, 0, 0, 0))
    ImageDraw.Draw(grip).rounded_rectangle((0, 0, 75, 219), 36, fill=(138, 88, 48, 255))
    p.alpha_composite(rounded(grip), (346, 70))
    d = ImageDraw.Draw(p)
    d.ellipse((338, 610, 430, 702), fill=DARK + (255,))
    face = Image.new('RGBA', (460, 380), (0, 0, 0, 0))
    y = np.arange(380) / 379
    half = 78 + 74 * np.minimum(1, y / 0.22) ** 0.5 + 78 * y ** 3.2
    ImageDraw.Draw(face).polygon([(230 - h, k) for k, h in enumerate(half)] + [(230 + h, k) for k, h in reversed(list(enumerate(half)))], fill=GOLD + (255,))
    ImageDraw.Draw(face).rectangle((0, 296, 460, 312), fill=(176, 126, 40, 255))
    mask = Image.new('L', face.size, 0)
    ImageDraw.Draw(mask).polygon([(230 - h, k) for k, h in enumerate(half)] + [(230 + h, k) for k, h in reversed(list(enumerate(half)))], fill=255)
    face.putalpha(mask)
    p.alpha_composite(rounded(face), (154, 272))
    d.ellipse((150, 622, 618, 668), fill=(120, 82, 24, 255))
    d.ellipse((330, 624, 438, 716), fill=(60, 48, 44, 255))
    band = Image.new('RGBA', (170, 44), RED + (255,))
    p.alpha_composite(rounded(band), (299, 250))
    p = p.rotate(-18, resample=Image.BICUBIC, center=(FINE // 2, FINE // 2))
    finish(p, 'bell')


snowball('snowball', (0.97, 0.985, 1.0))
snowball('yellow', (0.98, 0.86, 0.34))
letter()
rocket()
fountain()
battery()
bell()
