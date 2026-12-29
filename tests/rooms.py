"""No snow on the floor inside the rooms of the game, while the ground outside keeps it. Needs the Debug build and a
loaded save: python -I tests/indoors.py <slot>
Prints the rooms the game holds, then PASS or FAIL per spot and saves a picture of each as tests/shots/in_<name>.png."""
import pathlib
import re
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else "mptest6"

# name, x0, z0, x1, z1, eye, target, expectation: "dry" = closed room, "open" = snow stays
SPOTS = [
    ("taco-front", -34.8, 64.3, -26.0, 75.8, (-27, 3, 66), (-34, 0.3, 74), "dry"),
    ("taco-back", -34.8, 76.3, -26.0, 83.3, (-34, 3, 82), (-26, 0.5, 76), "dry"),
    ("street", -20.0, 88.0, -10.0, 100.0, (-13, 4, 104), (-18, 0, 92), "open"),
]


def s1(*args):
    p = subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *map(str, args)], capture_output=True, text=True,
                       encoding="utf8", errors="replace")
    return p.stdout + p.stderr


def run(command, wait=2.0):
    out = s1("run", command)
    time.sleep(wait)
    return out


(ROOT / "shots").mkdir(exist_ok=True)
run("settime 1200", 20)
failed = 0
for name, x0, z0, x1, z1, eye, target, want in SPOTS:
    s1("tp", (x0 + x1) / 2, 1.2, (z0 + z1) / 2)
    time.sleep(12)
    print(run("wc rooms")[-700:], flush=True)
    out = run(f"wc indoors {x0} {z0} {x1} {z1}")
    found = re.search(r"covered ([\d.,]+) m2, snow reaches ([\d.,]+) m2", out)
    if not found:
        print("FAIL", name, "no answer", out[-300:], flush=True)
        failed += 1
        continue
    covered, snowy = (float(g.replace(",", ".")) for g in found.groups())
    ok = snowy < 1.0 if want == "dry" else snowy + 1.0 > covered or covered < 1.0
    failed += not ok
    print("PASS" if ok else "FAIL", f"{name}: covered {covered} m2, snow reaches {snowy} m2 ({want})", flush=True)
    picture = s1("cam", "shot", "--eye", *eye, "--target", *target, "--hud", "hide", "--sight", "off", "--settle", 30)
    paths = re.findall(r"[A-Z]:[^\"\n]+?\.png", picture.replace("\\\\", "\\"))
    if paths:
        (ROOT / "shots" / f"in_{name}.png").write_bytes(pathlib.Path(paths[-1]).read_bytes())
    s1("cam", "release")
sys.exit(1 if failed else 0)
