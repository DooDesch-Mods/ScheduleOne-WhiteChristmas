"""Draws the item icons Assets/icon-*.png: a snowball, a yellow one and the letter. Same seed, same files.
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


snowball('snowball', (0.97, 0.985, 1.0))
snowball('yellow', (0.98, 0.86, 0.34))
letter()
