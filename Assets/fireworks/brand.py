"""Paints the stickers of the maker of the fireworks as PNG files with transparency.

usage: python brand.py <folder of the fonts> <output folder> <first word> <second word> <slogan>
brand/ holds the set made with "DooBoom" "Pyrotechnics" "Safe-ish since Tuesday."
Only the words change with the name; every sticker fits itself to their length.
"""
import math
import sys

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

import boxes_labels as ink
from boxes_labels import CREAM, INK, OUT, S, canvas, curve, font, lettering, noise, poly, put, shade, star, words

NAME, KIND, SLOGAN = sys.argv[3:6]
TEAL, DARK, HOT, SUN, PAPER = (20, 160, 156), (8, 84, 92), (240, 70, 40), (255, 204, 60), (250, 246, 234)


def fitted(im, text, at, size, wide, fill, face="fat", turn=0):
    """Words that shrink until they are no wider than asked."""
    l, _, r, _ = font(face, size * S).getbbox(text)
    words(im, text, at, size * min(1, wide * S / (r - l)), fill, face, turn=turn)


def disc(im, at, r, fill, edge=None, width=0):
    ImageDraw.Draw(im).ellipse([(at[0] - r) * S, (at[1] - r) * S, (at[0] + r) * S, (at[1] + r) * S], fill=fill and fill + (255,), outline=edge and edge + (255,), width=int(width * S))


def bomb(size):
    """The face of the brand: a round bomb with a short fuse and far too much confidence."""
    im = canvas(size, size)
    k = size / 200
    p = lambda pts: [(x * k, y * k) for x, y in pts]
    d = ImageDraw.Draw(im)
    line = lambda pts, tone, w: d.line([(x * k * S, y * k * S) for x, y in pts], fill=tone + (255,), width=int(w * k * S), joint="curve")
    rope = curve([(122, 50), (130, 28), (150, 22), (164, 36)])
    line(rope, INK, 15)
    line(rope, (214, 170, 104), 7)
    poly(im, p(star((168, 38), 31, 9, 0.5, 0.2)), INK)
    poly(im, p(star((168, 38), 25, 9, 0.5, 0.2)), HOT)
    poly(im, p(star((168, 38), 14, 9, 0.5, 0.2)), SUN)
    poly(im, p([(92, 58), (106, 34), (142, 48), (134, 74)]), INK)
    poly(im, p([(101, 56), (110, 42), (134, 52), (129, 66)]), (112, 116, 130))
    disc(im, (92 * k, 120 * k), 70 * k, INK)
    disc(im, (92 * k, 120 * k), 64 * k, (46, 48, 62))
    y, x = np.mgrid[0:im.height, 0:im.width] / (k * S)
    light = np.clip(1 - np.hypot(x - 68, y - 88) / 74, 0, 1)[..., None] * (np.hypot(x - 92, y - 120) < 63)[..., None]
    a = np.asarray(im).astype("float32").copy()
    a[..., :3] += (np.array((132, 144, 176)) - a[..., :3]) * light * 0.65
    im = Image.fromarray(a.astype("uint8"), "RGBA")
    d = ImageDraw.Draw(im)
    poly(im, p(curve([(48, 82), (62, 68), (76, 64), (68, 76), (56, 90)], closed=True)), (226, 234, 246))
    # Sunglasses, because of the flash.
    for x0 in (44, 96):
        poly(im, p(curve([(x0, 100), (x0 + 22, 97), (x0 + 44, 101), (x0 + 38, 122), (x0 + 20, 128), (x0 + 5, 120)], closed=True)), INK)
        poly(im, p(curve([(x0 + 5, 104), (x0 + 22, 102), (x0 + 39, 105), (x0 + 34, 119), (x0 + 20, 123), (x0 + 9, 117)], closed=True)), TEAL)
        poly(im, p([(x0 + 13, 103), (x0 + 21, 103), (x0 + 13, 119), (x0 + 9, 115)]), (190, 246, 240))
    line([(26, 96), (48, 103)], INK, 7)
    line([(86, 104), (100, 104)], INK, 8)
    line([(138, 104), (158, 98)], INK, 7)
    grin = curve([(58, 140), (76, 148), (96, 150), (118, 146), (134, 134)]) + curve([(134, 134), (128, 156), (106, 170), (80, 168), (64, 156), (58, 140)])
    poly(im, p(grin), INK, INK, 5 * k)
    poly(im, p(curve([(64, 144), (84, 151), (104, 151), (128, 142), (122, 152), (104, 158), (82, 157), (70, 152)], closed=True)), PAPER)
    for x in (80, 95, 110):
        line([(x, 148), (x, 159)], INK, 2.4)
    return im


def cut(im, rim=7, paper=PAPER):
    """Cuts the sticker out along its shape, with a rim of white paper."""
    room = int((rim + 4) * S)
    big = Image.new("RGBA", (im.width + 2 * room, im.height + 2 * room), (0, 0, 0, 0))
    big.alpha_composite(im, (room, room))
    mask = big.getchannel("A").filter(ImageFilter.GaussianBlur(rim * S / 2)).point(lambda v: min(255, max(0, (v - 14) * 14)))
    out = Image.new("RGBA", big.size, paper + (0,))
    out.paste(paper + (255,), (0, 0), mask)
    out.alpha_composite(big)
    out.putalpha(mask)
    return out


def used(im, seed):
    """Grain, scuffs and a little dirt; the shape stays."""
    w, h = im.size
    im = shade(im, (0.93 + 0.10 * noise(w, h, w / 5, h / 5, seed) + 0.08 * (noise(w, h, 6, 5, seed + 1) - 0.5)).astype("float32"))
    a = np.asarray(im).astype("float32").copy()
    rub = np.clip((noise(w, h, w / 8, h / 8, seed + 2) * 0.6 + noise(w, h, w / 50, h / 50, seed + 3) * 0.6 - 0.97) * 8, 0, 1)[..., None]
    a[..., :3] += (np.array((226, 214, 190)) - a[..., :3]) * rub * 0.7
    return Image.fromarray(a.astype("uint8"), "RGBA")


def torn(im, line, seed):
    """Rips off what lies right of a line (upper and lower end as shares of the width) and shows the fibres of the paper."""
    w, h = im.size
    y, x = np.mgrid[0:h, 0:w].astype("float32")
    at = (line[0] + (line[1] - line[0]) * y / h) * w
    at = at + (noise(w, h, 3, 9, seed)[:, :1] - 0.5) * w * 0.10 + (noise(w, h, 3, 60, seed + 1)[:, :1] - 0.5) * w * 0.03
    fibre = (5 + 13 * noise(w, h, 3, 34, seed + 2)[:, :1]) * S
    a = np.asarray(im).astype("float32").copy()
    bare = np.clip((x - at + fibre) / S, 0, 1)[..., None]
    a[..., :3] += (np.array((236, 228, 210)) * (0.88 + 0.16 * noise(w, h, w / 3, h / 3, seed + 3))[..., None] - a[..., :3]) * bare
    a[..., 3] *= np.clip((at - x) / S + 0.5, 0, 1)
    return Image.fromarray(np.clip(a, 0, 255).astype("uint8"), "RGBA")


def curled(im, size):
    """Folds the lower right corner over: its back is bare paper and throws a shadow on the front."""
    box = im.getbbox()
    im = im.crop(box)
    w, h = im.size
    y, x = np.mgrid[0:h, 0:w].astype("float32")
    c = size * S
    past = (x - (w - c) + y - (h - c)) / math.sqrt(2)
    a = np.asarray(im).astype("float32").copy()
    # Everything beyond the fold is mirrored back over it.
    fold = c / math.sqrt(2)
    flap = (past > -fold * 0.72) & (past <= 0) & (np.abs((x - (w - c)) - (y - (h - c))) < (c + past * math.sqrt(2)) * 0.98)
    near = np.clip(1 - (-past - fold * 0.72) / (9 * S), 0, 1) * (past <= -fold * 0.72)
    a[..., :3] *= (1 - 0.45 * near)[..., None]
    back = 0.72 + 0.34 * np.clip(-past / (fold * 0.72), 0, 1)
    a[..., :3] = np.where(flap[..., None], np.array((232, 226, 212)) * back[..., None], a[..., :3])
    a[..., 3] = np.where(past > 0, 0, a[..., 3])
    return Image.fromarray(np.clip(a, 0, 255).astype("uint8"), "RGBA")


def ring(im, text, centre, r, size, fill, start, sweep):
    """Letters along a circle, clockwise from start, spread over sweep degrees."""
    f = font("fat", size * S)
    wide = [f.getlength(c) for c in text]
    whole, far = sum(wide), 0.0
    for c, w in zip(text, wide):
        a = math.radians(start + (far + w / 2) / whole * sweep)
        far += w
        words(im, c, (centre[0] + math.sin(a) * r, centre[1] - math.cos(a) * r), size, fill, "fat", turn=-math.degrees(a) or 0.01)


def logo():
    im = canvas(500, 270)
    im.alpha_composite(bomb(210), (int(6 * S), int(24 * S)))
    # The two words sit on a burst.
    whole = canvas(500, 270)
    for r, tone in ((168, INK), (158, SUN)):
        poly(whole, [(x, 134 + (y - 134) * 0.76) for x, y in star((330, 134), r, 17, 0.82, 0.1)], tone)
    whole.alpha_composite(im)
    put(whole, lettering(NAME.upper(), "fat", 268, HOT, stroke=6, deep=(3, 8), top=(255, 122, 50), side=(130, 16, 20), arch=16), (336, 108), 4)
    ribbon = canvas(300, 60)
    poly(ribbon, [(0, 8), (30, 8), (30, 52), (0, 52), (14, 30)], DARK, INK, 3)
    poly(ribbon, [(300, 8), (270, 8), (270, 52), (300, 52), (286, 30)], DARK, INK, 3)
    poly(ribbon, [(20, 3), (280, 3), (280, 45), (20, 45)], TEAL, INK, 4)
    fitted(ribbon, KIND.upper(), (150, 24), 31, 236, PAPER)
    put(whole, ribbon, (338, 188), 4)
    return cut(whole.crop(whole.getbbox()))


def seal():
    im = canvas(260, 260)
    m = (130, 130)
    poly(im, star(m, 127, 28, 0.93), INK)
    poly(im, star(m, 122, 28, 0.93), TEAL)
    disc(im, m, 106, DARK, PAPER, 3)
    ring(im, f"{NAME.upper()} {KIND.upper()}", m, 89, 25, PAPER, -118, 236)
    ring(im, "TESTED ONCE", (130, 130), 89, 19, SUN, 128, 104)
    disc(im, m, 70, SUN, INK, 4)
    put(im, bomb(124), (134, 126))
    return im


def slogan():
    im = canvas(460, 74, HOT)
    d = ImageDraw.Draw(im)
    d.rectangle([0, 0, im.width - 1, im.height - 1], outline=INK + (255,), width=3 * S)
    d.rectangle([6 * S, 6 * S, im.width - 6 * S, im.height - 6 * S], outline=PAPER + (255,), width=2 * S)
    im.alpha_composite(bomb(66), (int(10 * S), int(3 * S)))
    fitted(im, SLOGAN, (266, 38), 40, 358, PAPER)
    return im


def warning():
    im = canvas(230, 230)
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([2 * S, 2 * S, 228 * S, 228 * S], 16 * S, fill=INK + (255,))
    d.rounded_rectangle([8 * S, 8 * S, 222 * S, 222 * S], 11 * S, fill=SUN + (255,))
    d.rounded_rectangle([8 * S, 8 * S, 222 * S, 60 * S], 11 * S, fill=INK + (255,))
    fitted(im, "WARNING", (115, 36), 44, 190, SUN)
    fitted(im, "MAY CONTAIN", (115, 88), 32, 194, INK)
    fitted(im, "FIREWORKS", (115, 124), 42, 194, HOT)
    # Three hands, one of them a finger short.
    for i, x in enumerate((54, 115, 176)):
        poly(im, curve([(x - 13, 192), (x - 15, 178), (x + 13, 178), (x + 13, 194), (x + 8, 206), (x - 8, 206)], closed=True), INK)
        for k in range(4):
            long = (20, 25, 24, 18)[k] if not (i == 2 and k == 1) else 5
            d.line([((x - 11 + k * 7.3) * S, 184 * S), ((x - 12 + k * 8) * S, (180 - long) * S)], fill=INK + (255,), width=int(6 * S))
            disc(im, (x - 12 + k * 8, 180 - long), 3, INK)
        d.line([((x + 11) * S, 194 * S), ((x + 22) * S, 182 * S)], fill=INK + (255,), width=int(6.5 * S))
        disc(im, (x + 22, 182), 3.2, INK)
    fitted(im, f"{NAME} {KIND}", (115, 214), 11, 190, INK, "text")
    return im


def checked():
    im = canvas(250, 150, PAPER)
    d = ImageDraw.Draw(im)
    d.rectangle([3 * S, 3 * S, im.width - 4 * S, im.height - 4 * S], outline=DARK + (255,), width=3 * S)
    d.rectangle([3 * S, 3 * S, im.width - 4 * S, 40 * S], fill=DARK + (255,))
    fitted(im, f"{NAME.upper()} QUALITY CHECK", (125, 22), 22, 226, PAPER)
    for i, (text, tick) in enumerate((("Looks nice", True), ("Goes up", True), ("Comes down", False))):
        y = 60 + i * 23
        d.rectangle([16 * S, (y - 8) * S, 32 * S, (y + 8) * S], outline=INK + (255,), width=2 * S)
        words(im, text, (42, y), 17, INK, "text", "lm")
        if tick:
            d.line([(v * S, w * S) for v, w in ((17, y - 1), (24, y + 7), (38, y - 13))], fill=(34, 60, 160, 255), width=int(3.4 * S), joint="curve")
        else:
            words(im, "?", (25, y - 1), 24, (34, 60, 160), f=ink.hand(24 * S))
    words(im, "Bob (left in a hurry)", (125, 133), 0, (34, 60, 160), f=ink.hand(15 * S), turn=2)
    return im


def save(name, im):
    im = im.crop(im.getbbox())
    im.resize((im.width // S * 2, im.height // S * 2), Image.LANCZOS).save(OUT / f"{name}.png")


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    tilt = lambda im, a: im.rotate(a, Image.BICUBIC, expand=True)
    save("logo", used(logo(), 201))
    save("seal", used(seal(), 211))
    save("slogan", used(slogan(), 221))
    save("warning", used(warning(), 231))
    save("checked", used(checked(), 241))
    save("logo-torn", tilt(torn(used(logo(), 251), (0.86, 0.70), 252), -7))
    save("warning-curled", tilt(curled(used(warning(), 261), 62), 6))
    save("slogan-torn", tilt(torn(used(slogan(), 271), (0.80, 0.90), 275), 4))
