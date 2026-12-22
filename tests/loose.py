"""Snow falls off loose things that are knocked over. Run with a loaded save: python -I tests/loose.py <slot> <name> [more names]
Pictures: tests/shots/loose_<name>_0.png (at rest), _1.png (knocked, snow kept on as in 1.0.1), _2.png (knocked again, snow falls)."""
import re
import subprocess
import sys
import time
import pathlib

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
SPEED = 7
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def check(name, ok, evidence):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:300])


def near(name):
    t = s1("run", "wc loose")
    found = re.finditer(r"(\S[^\n]*?) < [^\n]*? at \((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\): (\d+) % off, (\d+) parts, free", t)
    return next(((m[1], tuple(float(m[i]) for i in (2, 3, 4)), int(m[5])) for m in found if name.lower() in m[1].lower()), None)


def picture(name, at):
    x, y, z = at
    t = s1("cam", "shot", "--eye", x + 2.2, y + 1.6, z + 2.0, "--target", x, y + 0.2, z, "--hud", "hide", "--sight", "off", "--settle", 20)
    f = re.findall(r"[A-Z]:[^\"\n]+?\.png", t.replace("\\\\", "\\"))
    if f: Image.open(f[-1]).convert("RGB").save(ROOT / "shots" / f"{name}.png")
    else: print("no picture", name, t[-200:])


(ROOT / "shots").mkdir(exist_ok=True)
s1("time", "1200")
for name in sys.argv[2:] or ["cone"]:
    s1("run", "wc loose off")
    rest = near(name)
    check(f"{name} carries snow at rest", rest and rest[2] == 0, rest)
    if not rest: continue
    picture(f"loose_{name}_0", rest[1])
    s1("run", "wc knock", rest[0].replace(" ", "_"), SPEED)
    time.sleep(3)
    kept = near(rest[0])
    picture(f"loose_{name}_1", kept[1])
    s1("run", "wc loose on")
    time.sleep(1)
    s1("run", "wc knock", rest[0].replace(" ", "_"), SPEED)
    time.sleep(3)
    bare = near(rest[0])
    check(f"{name} loses its snow when it is knocked", bare and bare[2] >= 80, bare)
    picture(f"loose_{name}_2", bare[1])
    time.sleep(10)
    later = near(rest[0])
    check(f"{name} snows in again", later and later[2] < bare[2], later)
s1("cam", "release")
sys.exit(1 if failed else 0)
