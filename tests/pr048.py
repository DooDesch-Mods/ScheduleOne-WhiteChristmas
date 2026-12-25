"""Checks on game 0.4.8: the firework shelves, tyre tracks behind a car and behind the camper of the intro.
Run it through session.ps1 -Check: python -I tests/pr048.py <slot>"""
import os
import pathlib
import re
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parents[1] / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]
failed = 0


def run(*args):
    p = subprocess.run([sys.executable, "-I", *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return p.stdout + p.stderr


def s1(*args): return run(S1, "--slot", SLOT, *args)


def check(name, ok, evidence):
    global failed
    failed += not ok
    print("PASS" if ok else "FAIL", name, "-", " ".join(str(evidence).split())[:300])


out = s1("run", "wc shelf")
check("both stores sell all 13 kinds", out.count("13 of 13") == 2, out)
for store in ("hank", "dan"):
    s1("run", "wc shelf open " + store)
    time.sleep(1.5)
    print("shop", store, s1("shot").strip())
    s1("run", "wc shelf close " + store)
    time.sleep(1)

print(run(ROOT / "car.py", SLOT, "spawn"))
found = re.search(r" at \((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\)", s1("run", "wc cars"))
if found:
    x, y, z = map(float, found.groups())
    print("above", s1("cam", "shot", "--eye", x + 1, y + 14, z + 9, "--target", x, y, z, "--hud", "hide", "--sight", "off", "--settle", 20).strip())
    s1("cam", "release")
log = s1("log", "-n", "600")
check("every car has a wheel list", "has no wheel list" not in log, [l for l in log.splitlines() if "tracks:" in l])

print(run(ROOT / "newgame.py", SLOT))
end = time.time() + 300
line = None
while time.time() < end and line is None:
    line = next((l for l in s1("log", "-n", "400").splitlines() if "intro camper" in l), None)
    time.sleep(1)
check("intro camper leaves tracks", line is not None and "leaves tracks with" in line, line)
if line:
    for i in range(40):
        time.sleep(4)
        print("intro", i, s1("shot").strip())
errors = [l for l in s1("log", "-n", "2000").splitlines() if "Exception" in l and "White" in l]
check("no White Christmas exception", not errors, errors[:3])
sys.exit(1 if failed else 0)
