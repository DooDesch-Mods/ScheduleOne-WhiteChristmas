"""Draws the printed paper of both fireworks as SVG and renders it with headless Edge.
usage: python labels.py   -> *.png beside this script
"""
import math
import os
import pathlib
import random
import subprocess
import sys

from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent
OUT = HERE
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
# Almendra and Lora are open fonts, installed for the user; Impact and Ink Free come with Windows.
FONTS = (pathlib.Path(os.environ["LOCALAPPDATA"]) / "Microsoft/Windows/Fonts").as_uri() + "/"
CSS = f"""
@font-face {{ font-family: Alm; src: url('{FONTS}Almendra-Regular.otf'); }}
@font-face {{ font-family: Alm; font-weight: 700; src: url('{FONTS}Almendra-Bold.otf'); }}
@font-face {{ font-family: Alm; font-weight: 700; font-style: italic; src: url('{FONTS}Almendra-BoldItalic.otf'); }}
@font-face {{ font-family: Lor; src: url('{FONTS}Lora-Regular.ttf'); }}
@font-face {{ font-family: Lor; font-weight: 700; src: url('{FONTS}Lora-Bold.ttf'); }}
@font-face {{ font-family: Mon; font-weight: 700; src: url('{FONTS}Montserrat-Bold.ttf'); }}
html, body {{ margin: 0; background: transparent; }}
"""


def render(name, w, h, body, wide, defs=""):
    """wide: pixels across in the file, about twice what the atlas has room for, so that nothing flickers when it is baked."""
    svg = f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}"><defs>{defs}</defs>{body}</svg>'
    page = OUT / f"{name}.html"
    page.write_text(f"<!doctype html><meta charset=utf-8><style>{CSS}</style>{svg}", encoding="utf-8")
    png = OUT / f"{name}.png"
    png.unlink(missing_ok=True)
    subprocess.run([EDGE, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1", "--default-background-color=00000000",
                    "--allow-file-access-from-files", "--virtual-time-budget=4000", f"--window-size={w},{h}", f"--screenshot={png}", page.as_uri()],
                   check=False, capture_output=True, timeout=90)
    if not png.exists():
        sys.exit(f"FAIL {name}: Edge wrote no picture")
    page.unlink()
    picture = Image.open(png).convert("RGBA")
    picture.resize((wide, round(h * wide / w)), Image.LANCZOS).save(png, optimize=True)
    print(f"PASS {name}.png {wide}")


def star(x, y, r, inner=0.42, n=5, turn=0.0, fill="#000", extra=""):
    p = []
    for k in range(n * 2):
        a = math.radians(turn) + k * math.pi / n
        q = r if k % 2 == 0 else r * inner
        p.append(f"{x + math.sin(a) * q:.1f},{y - math.cos(a) * q:.1f}")
    return f'<polygon points="{" ".join(p)}" fill="{fill}" {extra}/>'


def text(x, y, s, size, font="Alm", fill="#2a1a10", weight=700, anchor="middle", extra=""):
    return f'<text x="{x}" y="{y}" font-family="{font}" font-size="{size}" font-weight="{weight}" fill="{fill}" text-anchor="{anchor}" {extra}>{s}</text>'


# ---- the dragon's label: once around the tube, 2048 x 800, its middle looks at the player ----

def hat(cx, cy, s, ink, band, gold):
    """A bent pointed hat with moon and stars."""
    g = f'<g transform="translate({cx},{cy}) scale({s})">'
    g += f'<path d="M-150 70 C-120 52 -84 46 -72 40 C-52 -30 -40 -84 -6 -138 C10 -166 48 -178 86 -160 C60 -156 46 -140 44 -118 C44 -70 62 -10 74 40 C88 46 124 52 150 70 C96 96 -96 96 -150 70 Z" fill="{ink}"/>'
    g += f'<path d="M-72 40 C-40 56 40 56 74 40 L67 12 C38 26 -34 26 -63 12 Z" fill="{band}"/>'
    g += f'<path d="M-46 -20 C-34 -8 -14 -8 -4 -22 C-14 -4 -36 0 -46 -20 Z" fill="{gold}"/>'
    g += star(20, -60, 15, fill=gold) + star(-14, -84, 9, fill=gold) + star(34, -20, 9, fill=gold)
    g += f'<path d="M-134 70 C-90 86 90 86 134 70" fill="none" stroke="{gold}" stroke-width="4" opacity=".7"/>'
    return g + "</g>"


def emblem(ink, red, gold):
    """A dragon curled around a star: one body stroke that thins, a wing and a head, drawn in the middle of 0,0."""
    out = ""
    pts = []
    for i in range(121):
        t = i / 120
        a = math.radians(-60 + 330 * t)
        r = 128 + 10 * math.sin(t * 9)
        pts.append((math.cos(a) * r, math.sin(a) * r, 5 + 27 * math.sin(math.pi * min(1, t * 1.05) ** 1.2) ** 0.8 * (1 if t < .75 else 1) + (6 if t > .8 else 0)))
    left, right = [], []
    for i, (x, y, w) in enumerate(pts):
        x2, y2, _ = pts[min(i + 1, 120)]
        x1, y1, _ = pts[max(i - 1, 0)]
        dx, dy = x2 - x1, y2 - y1
        d = math.hypot(dx, dy) or 1
        spike = 11 if i % 6 == 0 and 8 < i < 112 else 0
        left.append((x + dy / d * (w / 2 + spike), y - dx / d * (w / 2 + spike)))
        right.append((x - dy / d * w / 2, y + dx / d * w / 2))
    outline = " ".join(f"{x:.1f},{y:.1f}" for x, y in left + right[::-1])
    out += f'<polygon points="{outline}" fill="{ink}"/>'
    out += f'<g transform="translate({pts[0][0]:.1f},{pts[0][1]:.1f}) rotate(-62)"><path d="M-6 -4 L-30 -20 L-8 -34 L14 -52 L24 -28 L34 -6 L8 -8 Z" fill="{red}"/></g>'
    hx, hy, _ = pts[120]
    out += f'<g transform="translate({hx:.1f},{hy:.1f}) rotate(6)">' \
           f'<path d="M-16 18 C-26 -14 -6 -40 26 -44 L4 -70 L44 -50 C62 -50 74 -42 84 -30 L118 -22 C124 -16 122 -8 116 -4 L74 -2 L104 14 C104 22 98 26 90 26 L50 22 C36 34 10 40 -16 18 Z" fill="{ink}"/>' \
           f'<circle cx="54" cy="-30" r="6.5" fill="{gold}"/><path d="M78 6 C112 0 126 10 150 -4 C136 12 146 18 160 22 C132 26 112 22 78 6 Z" fill="{red}"/></g>'
    out += f'<path d="M-104 -40 C-70 -130 -10 -150 74 -122 C40 -112 28 -96 30 -76 C4 -90 -14 -82 -20 -58 C-40 -72 -60 -64 -66 -38 C-80 -48 -92 -46 -104 -40 Z" fill="{red}"/>'
    out += f'<path d="M-104 -40 C-60 -92 -10 -116 74 -122 M-104 -40 C-60 -76 -20 -84 30 -76 M-104 -40 C-70 -56 -46 -62 -20 -58" fill="none" stroke="{ink}" stroke-width="6"/>'
    out += star(4, 34, 44, 0.45, 8, fill=gold) + star(4, 34, 20, 0.5, 8, 22, fill=red)
    return out


def dragon_label():
    w, h = 2048, 800
    ink, red, gold, cream = "#1c130d", "#a3161b", "#c8912c", "#ecdcb4"
    b = f'<rect width="{w}" height="{h}" fill="{cream}"/>'
    rng = random.Random(4)
    # Aged paper: soft brown clouds and specks.
    for _ in range(70):
        b += f'<circle cx="{rng.uniform(0, w):.0f}" cy="{rng.uniform(0, h):.0f}" r="{rng.uniform(40, 170):.0f}" fill="#a87932" opacity="{rng.uniform(.02, .06):.3f}"/>'
    for y0, y1 in ((0, 74), (h - 74, h)):
        b += f'<rect y="{y0}" width="{w}" height="74" fill="{red}"/>'
        for k in range(32):
            x = 32 + k * 64
            b += f'<path d="M{x - 32} {y0 + 37} L{x} {y0 + 12} L{x + 32} {y0 + 37} L{x} {y0 + 62} Z" fill="none" stroke="{gold}" stroke-width="5"/>' + star(x, y0 + 37, 13, .4, 4, fill=gold)
    for y in (84, h - 90):
        b += f'<rect y="{y}" width="{w}" height="6" fill="{ink}"/>'
    # Front: the name in two arches around the emblem.
    m = w / 2
    b += f'<path id="up" d="M{m - 330} 330 Q{m} 96 {m + 330} 330" fill="none"/><path id="down" d="M{m - 335} 590 Q{m} 790 {m + 335} 590" fill="none"/>'
    b += f'<g font-family="Alm" font-weight="700" text-anchor="middle" fill="{red}" stroke="{ink}" stroke-width="10" paint-order="stroke" stroke-linejoin="round">'
    b += f'<text font-size="128" letter-spacing="4"><textPath href="#up" startOffset="50%">WIZARD’S</textPath></text><text font-size="142" letter-spacing="8"><textPath href="#down" startOffset="50%">DRAGON</textPath></text></g>'
    b += f'<g transform="translate({m - 8},{418}) scale(.98)">{emblem("#1f5a2c", red, gold)}</g>'
    for s in (-1, 1):
        b += star(m + s * 330, 460, 26, .4, 4, fill=gold, extra=f'stroke="{ink}" stroke-width="4"') + star(m + s * 385, 400, 13, .4, 4, fill=ink) + star(m + s * 385, 520, 13, .4, 4, fill=ink)
    # Right: the maker.
    x = m + 640
    b += f'<rect x="{x - 185}" y="118" width="370" height="564" rx="14" fill="none" stroke="{ink}" stroke-width="6"/><rect x="{x - 172}" y="131" width="344" height="538" rx="8" fill="none" stroke="{red}" stroke-width="3"/>'
    b += hat(x, 318, .92, "#2b3a63", red, gold)
    b += text(x, 456, "Made by hand by", 38) + text(x, 508, "an old man", 60, fill=red) + text(x, 556, "with a pointed hat", 38)
    b += text(x, 622, "Never late.", 42, extra='font-style="italic"')
    # Left: the directions.
    x = m - 640
    b += f'<rect x="{x - 185}" y="118" width="370" height="564" rx="14" fill="{red}"/><rect x="{x - 172}" y="131" width="344" height="538" rx="8" fill="none" stroke="{gold}" stroke-width="4"/>'
    b += text(x, 200, "DIRECTIONS", 54, fill="#f3dfae")
    for i, line in enumerate(("Plant the stick", "Light the tail", "Duck", "Duck lower")):
        y = 280 + i * 78
        b += f'<circle cx="{x - 136}" cy="{y - 13}" r="25" fill="{gold}"/>' + text(x - 136, y + 1, str(i + 1), 40, fill=ink) + text(x - 100, y, line, 36, fill="#f3dfae", anchor="start")
    b += text(x, 612, "Not inside a tent.", 34, fill="#f3dfae", extra='font-style="italic"')
    b += text(x, 648, "Not again.", 34, fill="#f3dfae", extra='font-style="italic"')
    # The back, over the seam.
    for x in (0, w):
        b += star(x, 400, 90, .45, 8, fill=gold, extra=f'stroke="{ink}" stroke-width="6"') + star(x, 400, 44, .5, 8, 22, fill=red)
    render("dragon-label", w, h, b, 1024)


def dragon_scales():
    """Printed scales with a gold rim, once around the tube; every row covers the one above."""
    w, h = 2048, 640
    n, deep = 22, 58
    wide = w / n
    b = f'<rect width="{w}" height="{h}" fill="#0f3d22"/>'
    rng = random.Random(11)
    for row in range(-1, h // deep + 2):
        y = row * deep
        b = b + ""
        for k in range(-1, n + 1):
            x = (k + 0.5 * (row % 2)) * wide
            rng.seed((k % n) * 97 + row)
            tone = rng.choice(("#1f6f3a", "#24793f", "#1b6534", "#2a8245"))
            shape = lambda q: f"M{x + q:.1f} {y - 40} V{y + 26} Q{x + wide / 2:.1f} {y + 104 - q * 1.6:.1f} {x + wide - q:.1f} {y + 26} V{y - 40} Z"
            b += f'<path d="{shape(1)}" fill="#0a2a17"/><path d="{shape(4)}" fill="#d3a03a"/><path d="{shape(9)}" fill="{tone}"/><path d="M{x + wide / 2:.1f} {y - 20} V{y + 44}" stroke="#4fae62" stroke-width="7" stroke-linecap="round" opacity=".55"/>'
    # The lowest row lies on top, so the rows are drawn from the bottom up.
    parts = b.split("<path")
    head, tiles = parts[0], ["<path" + "<path".join(parts[1 + i:1 + i + 4]) for i in range(0, len(parts) - 1, 4)]
    per = n + 1 + 1
    lines = [tiles[i:i + per] for i in range(0, len(tiles), per)]
    render("dragon-scales", w, h, head + "".join("".join(line) for line in reversed(lines)), 900)


def dragon_tag():
    w, h = 512, 768
    b = f'<path d="M110 0 H402 L512 120 V768 H0 V120 Z" fill="#d9bd84"/><path d="M118 20 H394 L492 128 V748 H20 V128 Z" fill="none" stroke="#7b5426" stroke-width="7"/>'
    b += '<circle cx="256" cy="92" r="44" fill="#a3161b"/><circle cx="256" cy="92" r="22" fill="#20140c"/>'
    t = lambda y, s, z, r=0: f'<text x="256" y="{y}" font-family="Ink Free" font-weight="700" font-size="{z}" fill="#2a1a10" stroke="#2a1a10" stroke-width="2.5" text-anchor="middle" transform="rotate({r} 256 {y})">{s}</text>'
    b += t(240, "For the big", 74, -4) + t(322, "birthday!", 84, -3) + t(470, "Do NOT", 100, 2) + t(570, "let the two", 70, -2) + t(650, "small ones", 70, 1) + t(724, "near it", 66, -2)
    render("dragon-tag", w, h, b, 160)


# ---- the desert rocket: the whole body, 2048 x 1960, its middle looks at the player ----

def cactus(x, y, s, fill, line):
    return f'<g transform="translate({x},{y}) scale({s})" fill="none" stroke-linecap="round" stroke-linejoin="round"><path d="M0 0 V-120 M0 -44 H-38 V-84 M0 -30 H36 V-70" stroke="{line}" stroke-width="38"/><path d="M0 0 V-120 M0 -44 H-38 V-84 M0 -30 H36 V-70" stroke="{fill}" stroke-width="24"/></g>'


def rider(x, y, turn, s, ink, red, wild=False):
    """A stick figure on a rocket that flies to the right."""
    arms = "M-6 -52 L22 -78 M-6 -52 L-34 -80" if wild else "M-6 -52 L30 -34"
    return f'''<g transform="translate({x},{y}) rotate({turn}) scale({s})" stroke-linecap="round" stroke-linejoin="round">
<path d="M-74 16 L-100 40 L-62 34 Z M-74 -16 L-100 -40 L-62 -34 Z" fill="{ink}"/><path d="M-78 -18 H40 C72 -18 92 -8 104 0 C92 8 72 18 40 18 H-78 Z" fill="{red}" stroke="{ink}" stroke-width="7"/>
<path d="M-88 -10 L-128 -16 L-108 0 L-132 14 L-88 10" fill="#f0a51e" stroke="{ink}" stroke-width="5"/>
<path d="M-10 -20 L-6 -54 M-10 -20 L14 -8 L8 14 {arms}" fill="none" stroke="{ink}" stroke-width="10"/><circle cx="0" cy="-76" r="17" fill="#fff6df" stroke="{ink}" stroke-width="8"/></g>'''


def desert_body():
    w, h = 2048, 1960
    red, cream, ink, blue, sand = "#c01d16", "#f6e8c6", "#1d1512", "#1d4f86", "#e8a63a"
    b = f'<rect width="{w}" height="{h}" fill="{red}"/>'
    # Cream bands with a check at the ends of the tube.
    for y in (150, h - 330):
        b += f'<rect y="{y}" width="{w}" height="180" fill="{cream}"/><rect y="{y - 16}" width="{w}" height="16" fill="{ink}"/><rect y="{y + 180}" width="{w}" height="16" fill="{ink}"/>'
        for k in range(32):
            for r in range(2):
                if (k + r) % 2 == 0:
                    b += f'<rect x="{k * 64}" y="{y + 26 + r * 64}" width="64" height="64" fill="{ink}"/>'
    m = w / 2 + 40
    # The name runs up the front.
    b += f'<rect x="{m - 200}" y="360" width="400" height="1256" rx="46" fill="{cream}" stroke="{ink}" stroke-width="16"/><rect x="{m - 172}" y="388" width="344" height="1200" rx="28" fill="none" stroke="{red}" stroke-width="8"/>'
    b += f'<g transform="translate({m},{988}) rotate(-90)" font-family="Impact" text-anchor="middle" stroke-linejoin="round">'
    b += f'<text x="0" y="4" font-size="178" letter-spacing="10" fill="{red}" stroke="{ink}" stroke-width="16" paint-order="stroke" textLength="1080" lengthAdjust="spacingAndGlyphs">DESERT</text>'
    b += f'<text x="0" y="138" font-size="128" letter-spacing="6" textLength="1080" lengthAdjust="spacingAndGlyphs" fill="{blue}" stroke="{ink}" stroke-width="10" paint-order="stroke">ROCKET</text></g>'
    for y in (440, 1534):
        b += star(m + 118, y, 34, fill=sand, extra=f'stroke="{ink}" stroke-width="7"') if False else ""
    # Right: the maker's seal and the promise.
    x = m + 470
    b += f'<circle cx="{x}" cy="640" r="215" fill="{sand}" stroke="{ink}" stroke-width="14"/><circle cx="{x}" cy="640" r="142" fill="{cream}" stroke="{ink}" stroke-width="9"/>'
    b += f'<path id="ring" d="M{x - 163} 640 A163 163 0 0 1 {x + 163} 640" fill="none"/><path id="ring2" d="M{x - 196} 640 A196 196 0 0 0 {x + 196} 640" fill="none"/>'
    b += f'<g font-family="Impact" font-size="54" fill="{ink}" text-anchor="middle"><text letter-spacing="4"><textPath href="#ring" startOffset="50%">DUSTY GULCH</textPath></text><text letter-spacing="4"><textPath href="#ring2" startOffset="50%">MAIL ORDER</textPath></text></g>'
    b += f'<path d="M{x - 134} 686 H{x + 134} A142 142 0 0 1 {x - 134} 686" fill="{sand}"/><circle cx="{x + 58}" cy="586" r="32" fill="{red}"/><path d="M{x - 138} 684 L{x - 96} 610 H{x - 48} L{x - 22} 684 Z" fill="#b5642a"/>' + cactus(x + 26, 724, .92, "#2f7d3c", ink)
    # "This side up" with the arrow towards the ground.
    b += f'<g transform="translate({x},{1180}) rotate(5)"><rect x="-170" y="-205" width="340" height="440" rx="10" fill="{cream}" stroke="{ink}" stroke-width="8"/><g transform="rotate(180 0 15)"><path d="M0 -160 L88 -58 H36 V50 H-36 V-58 H-88 Z" fill="{red}"/><text y="128" font-family="Impact" font-size="66" text-anchor="middle" fill="{ink}">THIS SIDE</text><text y="206" font-family="Impact" font-size="84" text-anchor="middle" fill="{ink}">UP</text></g></g>'
    # The back: directions in pictures.
    x = m + 900 - w
    for x in (x, x + w):
        b += f'<rect x="{x - 200}" y="380" width="400" height="1210" rx="16" fill="{cream}" stroke="{ink}" stroke-width="12"/>'
        b += f'<rect x="{x - 200}" y="380" width="400" height="92" rx="16" fill="{blue}"/>' + text(x, 448, "HOW TO USE", 66, "Impact", cream, 400)
        for i in range(4):
            y = 490 + i * 270
            b += f'<rect x="{x - 176}" y="{y}" width="352" height="250" fill="#fff6df" stroke="{ink}" stroke-width="7"/><circle cx="{x - 144}" cy="{y + 34}" r="25" fill="{ink}"/>' + text(x - 144, y + 49, str(i + 1), 42, "Impact", cream, 400)
        b += rider(x + 10, 660, 0, 1.15, ink, red)
        b += f'<path d="M{x - 176} 1010 V930 H{x - 40} L{x - 56} 1010 Z" fill="#b5642a"/>' + rider(x + 40, 860, -14, 1.0, ink, red)
        b += f'<path d="M{x - 176} 1280 V1090 H{x - 90} L{x - 106} 1280 Z" fill="#b5642a"/>' + rider(x + 60, 1170, 78, .95, ink, red, True)
        b += f'<path d="M{x - 176} 1550 V1530 H{x + 176} V1550 Z" fill="#b5642a"/>'
        for dx, dy, r in ((0, 1500, 46), (-52, 1512, 34), (54, 1512, 36), (-20, 1470, 32), (26, 1462, 28)):
            b += f'<circle cx="{x + dx}" cy="{dy}" r="{r}" fill="#d9c9a4" stroke="{ink}" stroke-width="6"/>'
        b += f'<circle cx="{x}" cy="1500" r="40" fill="#d9c9a4"/>'
    # Left, half under the saddle: a bull's eye for the customer.
    x = m - 480
    b += "".join(f'<circle cx="{x}" cy="1440" r="{r}" fill="{c}"/>' for r, c in ((130, ink), (120, cream), (88, red), (56, cream), (26, red)))
    render("desert-body", w, h, b, 1100)


def desert_sign():
    w, h = 512, 320
    b = f'<rect width="{w}" height="{h}" fill="#f3e3bd"/><rect x="12" y="12" width="{w - 24}" height="{h - 24}" fill="none" stroke="#1d1512" stroke-width="8"/>'
    b += f'<text x="256" y="208" font-family="Ink Free" font-weight="700" font-size="150" fill="#1d1512" stroke="#1d1512" stroke-width="7" text-anchor="middle" transform="rotate(-4 256 160)">Uh-oh.</text>'
    render("desert-sign", w, h, b, 240)


def desert_fin():
    w, h = 512, 1096
    b = f'<rect width="{w}" height="{h}" fill="#e8a63a"/>'
    b += f'<g transform="translate(256,548) rotate(-90)" font-family="Impact" text-anchor="middle" fill="#1d1512"><text y="24" font-size="190" letter-spacing="8">No. 9</text><text y="92" font-size="52" letter-spacing="3">NO BRAKES</text></g>'
    render("desert-fin", w, h, b, 240)


if __name__ == "__main__":
    for draw in (dragon_label, dragon_scales, dragon_tag, desert_body, desert_sign, desert_fin):
        draw()
