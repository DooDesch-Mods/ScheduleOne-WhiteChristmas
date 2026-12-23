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


def shape(size, colour, draw):
    """One shaded part: draw paints its outline in white on black."""
    mask = Image.new('L', size, 0)
    draw(ImageDraw.Draw(mask))
    face = colour if isinstance(colour, Image.Image) else Image.new('RGBA', size, colour + (255,))
    face.putalpha(mask)
    return rounded(face)


def tube(p, x, y, w, h, colour, round_=0):
    p.alpha_composite(shape((w, h), colour, lambda d: d.rounded_rectangle((0, 0, w - 1, h - 1), round_, fill=255)), (x, y))


def turned(p, angle):
    return p.rotate(angle, resample=Image.BICUBIC, center=(FINE // 2, FINE // 2))


def blank():
    return Image.new('RGBA', (FINE, FINE), (0, 0, 0, 0))


def patterned(w, h, back, front, kind):
    face = Image.new('RGBA', (w, h), back + (255,))
    d = ImageDraw.Draw(face)
    if kind == 'stars':
        for i, y in enumerate(range(20, h + 40, 62)):
            for x in range(-10 + (i % 2) * 38, w + 40, 76):
                d.polygon([(x + np.sin(k * np.pi / 5) * (22 if k % 2 == 0 else 9), y - np.cos(k * np.pi / 5) * (22 if k % 2 == 0 else 9)) for k in range(10)], fill=front + (255,))
    elif kind == 'scales':
        for i, y in enumerate(range(h, -60, -34)):
            for x in range(-40 + (i % 2) * 28, w + 40, 56):
                d.ellipse((x, y, x + 54, y + 62), fill=front + (255,), outline=back + (255,), width=6)
    else:
        for k in range(-h, w + h, 90):
            d.polygon([(k, 0), (k + 45, 0), (k + 45 - h, h), (k - h, h)], fill=front + (255,))
    return face


GREEN, BLUE, SAND, WOOD = (24, 110, 52), (22, 40, 128), (214, 148, 62), (140, 96, 56)


def sparkler():
    p = blank()
    tube(p, 376, 300, 16, 430, (110, 110, 116))
    tube(p, 368, 300, 32, 230, (150, 148, 152), 14)
    spray(p, (384, 270), [(a, 245 if k % 2 else 185) for k, a in enumerate(range(0, 360, 20))], 12)
    finish(turned(p, -24), 'sparkler')


def cracker():
    p = blank()
    for i, x in enumerate((190, 290, 390, 490)):
        tube(p, x, 250 + (i % 2) * 14, 92, 400, RED if i % 2 == 0 else GREEN, 12)
    tube(p, 172, 430, 428, 54, GOLD, 8)
    d = ImageDraw.Draw(p)
    d.line([(384, 250), (400, 180), (360, 130), (410, 84)], fill=(196, 170, 120, 255), width=16, joint='curve')
    spray(p, (410, 84), [(a, 90) for a in range(0, 360, 45)], 3)
    finish(turned(p, -14), 'cracker')


def spinner():
    p = blank()
    for k in range(3):
        spray(p, (384 + np.sin(k * 2.094) * 215, 384 - np.cos(k * 2.094) * 215), [(k * 120 + 62 + a, 135) for a in (-16, 0, 16)], 5 + k)
    face = striped(460, 460)
    mask = Image.new('L', face.size, 0)
    ImageDraw.Draw(mask).ellipse((0, 0, 459, 459), fill=255)
    face.putalpha(mask)
    p.alpha_composite(rounded(face), (154, 154))
    d = ImageDraw.Draw(p)
    d.ellipse((154, 154, 613, 613), outline=GOLD + (255,), width=22)
    d.ellipse((310, 310, 458, 458), fill=(170, 118, 34, 255))
    d.ellipse((318, 312, 446, 440), fill=GOLD + (255,))
    finish(p, 'spinner')


def candle():
    p = blank()
    tube(p, 314, 250, 140, 480, patterned(140, 480, BLUE, (250, 214, 92), 'stars'), 6)
    for y in (246, 470, 694):
        tube(p, 306, y, 156, 38, GOLD, 6)
    d = ImageDraw.Draw(p)
    for (x, y, r, c) in ((384, 170, 46, (255, 70, 60)), (330, 74, 34, (90, 230, 120)), (452, 60, 28, (120, 170, 255))):
        glow = blank()
        ImageDraw.Draw(glow).ellipse((x - r * 1.7, y - r * 1.7, x + r * 1.7, y + r * 1.7), fill=c + (170,))
        p.alpha_composite(glow.filter(ImageFilter.GaussianBlur(18)))
        d.ellipse((x - r, y - r, x + r, y + r), fill=c + (255,))
        d.ellipse((x - r * 0.5, y - r * 0.6, x + r * 0.2, y + r * 0.1), fill=(255, 250, 235, 255))
    finish(turned(p, -16), 'candle')


def desert():
    p = blank()
    d = ImageDraw.Draw(p)
    for s in (-1, 1):
        d.polygon([(384 + s * 80, 470), (384 + s * 210, 640), (384 + s * 210, 730), (384 + s * 80, 600)], fill=SAND + (255,))
    p.alpha_composite(shape((150, 90), DARK, lambda q: q.polygon([(35, 0), (115, 0), (150, 90), (0, 90)], fill=255)), (309, 610))
    tube(p, 289, 230, 190, 390, RED, 8)
    for y in (230, 580):
        tube(p, 281, y, 206, 40, GOLD, 6)
    p.alpha_composite(shape((190, 200), GOLD, lambda q: q.pieslice((0, 0, 189, 420), 180, 360, fill=255)), (289, 36))
    d.polygon([(384 - 14, 470), (384 + 14, 470), (384 + 8, 690), (384 - 8, 690)], fill=(178, 110, 40, 255))
    finish(turned(p, -34), 'desert')


def m320():
    p = blank()
    tube(p, 244, 330, 280, 380, RED, 26)
    d = ImageDraw.Draw(p)
    d.ellipse((244, 292, 523, 372), fill=(120, 14, 18, 255))
    d.ellipse((262, 302, 505, 362), fill=(168, 22, 26, 255))
    d.line([(384, 330), (392, 230), (450, 170), (430, 100)], fill=(36, 130, 60, 255), width=24, joint='curve')
    spray(p, (430, 100), [(a, 100) for a in range(0, 360, 40)], 6)
    finish(turned(p, -8), 'm320')


def orb():
    p = blank()
    glow = blank()
    ImageDraw.Draw(glow).ellipse((90, 160, 678, 748), fill=(255, 214, 110, 120))
    p.alpha_composite(glow.filter(ImageFilter.GaussianBlur(40)))
    tube(p, 362, 40, 44, 190, GOLD, 8)
    tube(p, 304, 88, 160, 44, GOLD, 8)
    y, x = np.mgrid[0:480, 0:480].astype('float32') / 240 - 1
    r = np.sqrt(x * x + y * y)
    light = np.clip(1.12 - np.sqrt((x + 0.35) ** 2 + (y + 0.4) ** 2) * 0.72, 0.22, 1.1)[..., None]
    rgb = np.array(GOLD, dtype='float32') * light
    belt = (np.abs(y - 0.06 * (1 - x * x) * 2) < 0.12)[..., None]
    rgb = np.where(belt, np.array(RED, dtype='float32') * light, rgb)
    rgb += 190 * np.clip(1 - np.sqrt((x + 0.42) ** 2 + (y + 0.48) ** 2) * 4.5, 0, 1)[..., None]
    layer = np.dstack([np.clip(rgb, 0, 255), np.clip((1 - r) * 120, 0, 1) * 255]).astype('uint8')
    p.alpha_composite(Image.fromarray(layer, 'RGBA'), (144, 226))
    tube(p, 314, 204, 140, 44, GOLD, 12)
    finish(p, 'orb')


def dragon():
    p = blank()
    d = ImageDraw.Draw(p)
    d.rectangle((374, 470, 394, 760), fill=WOOD + (255,))
    for s in (-1, 1):
        d.polygon([(384 + s * 70, 330), (384 + s * 230, 190), (384 + s * 330, 270), (384 + s * 262, 330), (384 + s * 236, 420), (384 + s * 170, 400), (384 + s * 130, 470), (384 + s * 70, 440)], fill=(178, 24, 28, 255), outline=(110, 10, 16, 255), width=6)
        d.line([(384 + s * 70, 335), (384 + s * 236, 420)], fill=(110, 10, 16, 255), width=6)
        d.line([(384 + s * 70, 335), (384 + s * 262, 330)], fill=(110, 10, 16, 255), width=6)
    tube(p, 304, 220, 160, 340, patterned(160, 340, (10, 60, 28), (40, 150, 64), 'scales'), 6)
    for y in (216, 530):
        tube(p, 296, y, 176, 36, GOLD, 6)
    p.alpha_composite(shape((200, 180), RED, lambda q: q.polygon([(100, 0), (200, 180), (0, 180)], fill=255)), (284, 40))
    finish(turned(p, -18), 'dragon')


def crate():
    p = blank()
    spray(p, (384, 210), [(-44, 170), (-22, 205), (0, 215), (22, 205), (44, 170)], 9)
    d = ImageDraw.Draw(p)
    d.polygon([(384, 190), (740, 310), (384, 450), (28, 310)], fill=(120, 18, 22, 255))
    for i in range(10):
        for j in range(10):
            x, y = 384 + (i - j) * 33.5, 204 + (i + j) * 12.2
            d.ellipse((x - 14, y - 7, x + 14, y + 9), fill=DARK + (255,), outline=GOLD + (255,), width=3)
    d.polygon([(28, 310), (384, 450), (384, 758), (28, 600)], fill=RED + (255,))
    d.polygon([(384, 450), (740, 310), (740, 600), (384, 758)], fill=(148, 16, 22, 255))
    d.polygon([(28, 400), (384, 545), (384, 660), (28, 508)], fill=BLUE + (255,))
    d.polygon([(384, 545), (740, 400), (740, 508), (384, 660)], fill=(15, 28, 92, 255))
    for k in range(4):
        for x, y in ((90 + k * 82, 480 + k * 33), (440 + k * 82, 580 - k * 33)):
            d.polygon([(x + np.sin(m * np.pi / 5) * (28 if m % 2 == 0 else 11), y - np.cos(m * np.pi / 5) * (28 if m % 2 == 0 else 11)) for m in range(10)], fill=(250, 214, 92, 255))
    for y in (0, 262):
        d.polygon([(28, 310 + y), (384, 450 + y), (384, 480 + y), (28, 340 + y)], fill=GOLD + (255,))
        d.polygon([(384, 450 + y), (740, 310 + y), (740, 340 + y), (384, 480 + y)], fill=(176, 126, 40, 255))
    finish(p, 'crate')


def komodo():
    p = blank()
    tube(p, 134, 620, 500, 120, WOOD, 8)
    p.alpha_composite(shape((260, 200), RED, lambda q: q.ellipse((0, 0, 259, 259), fill=255)), (254, 40))
    tube(p, 224, 170, 320, 470, (52, 50, 56), 10)
    tube(p, 224, 340, 320, 150, patterned(320, 150, (20, 19, 20), (242, 188, 24), 'hazard'), 0)
    for y in (166, 590):
        tube(p, 210, y, 348, 46, GOLD, 8)
    finish(turned(p, -6), 'komodo')


snowball('snowball', (0.97, 0.985, 1.0))
snowball('yellow', (0.98, 0.86, 0.34))
letter()
rocket()
fountain()
battery()
bell()
for draw in (sparkler, cracker, spinner, candle, desert, m320, orb, dragon, crate, komodo):
    draw()
