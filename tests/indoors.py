"""No snow inside the properties. Run with a loaded save: python -I tests/indoors.py <slot> [property codes]
Prints for every property how much of its covered floor the snow reaches, with a picture tests/shots/in_<code>_<n>.png of each side of the room."""
import pathlib
import re
import subprocess
import sys
import time

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else "mptest3"
N = r"(-?[\d.]+)"
V = rf"\({N}, {N}, {N}\)"


def s1(*args):
    p = subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return p.stdout + p.stderr


(ROOT / "shots").mkdir(exist_ok=True)
s1("time", "1200")
homes = re.findall(rf"home (\S+) at {V} from {V} to {V}", s1("run", "wc homes"))
print(len(homes), "properties")
rows = []
# The sewer kills, so its office comes last.
for code, *numbers in sorted(dict((h[0], h) for h in homes).values(), key=lambda h: h[0].startswith("sewer")):
    if sys.argv[2:] and code not in sys.argv[2:]: continue
    x, y, z, x0, y0, z0, x1, y1, z1 = map(float, numbers)
    s1("tp", x, y + 0.5, z)
    time.sleep(6)
    found = re.search(r"covered .*", s1("run", f"wc indoors {x0} {z0} {x1} {z1}"))
    print(code, found[0] if found else "no answer", flush=True)
    row = []
    spots = [tuple(map(float, s)) for s in re.findall(V, found[0])] if found else []
    views = [(s, d) for s in spots for d in ((2, 1), (-2, -1))]
    for i, ((x, y, z), (dx, dz)) in enumerate(views):
        t = s1("cam", "shot", "--eye", x, y + 1.7, z, "--target", x + dx, y, z + dz, "--hud", "hide", "--sight", "off", "--settle", 20)
        f = re.findall(r"[A-Z]:[^\"\n]+?\.png", t.replace("\\\\", "\\"))
        if not f: print("no picture", code, i); continue
        Image.open(f[-1]).convert("RGB").save(ROOT / "shots" / f"in_{code}_{i}.png")
        row.append(Image.open(f[-1]).convert("RGB").resize((480, 270)))
    rows.append(row)
s1("cam", "release")
for part in range(0, len(rows), 5):
    sheet = Image.new("RGB", (1920, 270 * len(rows[part:part + 5])))
    for r, row in enumerate(rows[part:part + 5]):
        for c, im in enumerate(row): sheet.paste(im, (c * 480, r * 270))
    sheet.save(ROOT / "shots" / f"indoors_{part // 5}.png")
