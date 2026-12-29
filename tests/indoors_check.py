"""Full storm after loading: the motel stays in the map, no flakes in rooms or down a shut shaft, ragged ends under bridges.

python -I tests/indoors_check.py <slot> <folder for pictures>. Needs a loaded save in that slot.
"""
import pathlib
import re
import subprocess
import sys
import time

S1 = pathlib.Path(__file__).resolve().parents[2] / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1]
OUT = pathlib.Path(sys.argv[2])
OUT.mkdir(parents=True, exist_ok=True)


def s1(*args):
    p = subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *map(str, args)], capture_output=True, text=True, timeout=90)
    return (p.stdout + p.stderr).strip()


def check(name, ok, detail):
    print(("PASS" if ok else "FAIL"), name, "-", detail, flush=True)


def shot(name, stand, eye, target):
    s1("tp", *stand)
    time.sleep(6)  # the map around the camera is redrawn after a jump
    text = s1("cam", "shot", "--eye", *eye, "--target", *target, "--hud", "hide", "--sight", "off", "--settle", 30)
    paths = re.findall(r"[A-Z]:/[^\"]*?\.png", text.replace("\\\\", "/").replace("\\", "/"))
    if paths:
        (OUT / f"{name}.png").write_bytes(pathlib.Path(paths[-1]).read_bytes())
    print("PICTURE" if paths else "NO PICTURE", name, flush=True)


time.sleep(30)  # mods change the world shortly after loading, which has the map looked through again
log = s1("log", "-n", 2000)
for needle in ("looked through the map again", "switched off for now", "manhole lids are watched"):
    hits = [line.strip()[:200] for line in log.splitlines() if needle in line]
    check(needle, bool(hits), hits[-1] if hits else "not in the log")
for cmd in ("wc winter on", "settime 1200", "setweather heavyrain", "wc squall 1"):
    s1("run", cmd)
time.sleep(20)
# The bridges and the shaft first: they are what is still open.
s1("tp", -24.1, 1.1, 82.9)
time.sleep(12)
probe = s1("run", "wc probe -22 83 4")
flagged = len(re.findall(r"\| 10\.\d\d 1 \|", probe))
check("the steel bridge counts as a bridge", flagged > 12, f"{flagged} of 24 spots")
# name, player, eye, target
shot("steel_bridge", (-24.1, 1.1, 82.9), (-24.1, 1.9, 82.9), (-24.1, 2.3, 100.0))
shot("steel_bridge_under", (-17.0, 1.1, 80.0), (-16.0, 2.0, 80.0), (-30.0, 3.0, 92.0))
shot("canal_bridge", (-84.0, -3.5, 63.0), (-86.0, -2.4, 58.0), (-84.0, -2.8, 72.0))
shot("canal_bridge_under", (-84.0, -3.5, 63.0), (-83.0, -2.3, 63.5), (-95.0, -1.8, 66.0))
below = ((2.6, -4.0, 54.3), (2.6, -3.2, 54.3), (-0.4, -2.0, 51.7))
for name, lid in (("shaft_open", 1), ("shaft_shut", 0)):
    s1("run", f"wc lid 0.5 0 52.5 {lid}")
    time.sleep(6)
    shot(name, *below)
s1("tp", -70.9, 1.0, 84.2)
time.sleep(12)
roof = s1("run", "wc near -70.9 4.5 84.2 2")
line = next((l for l in roof.splitlines() if "Motel_Unit1 < Motel unit" in l), "")
check("motel roof is in the map", "stops" in line, line[-40:] or "not listed")
inside = s1("run", "wc indoors -73.9 81.7 -67.9 87.0")
print("INDOORS", " ".join(inside.split())[:200], flush=True)
shot("motel_room", (-70.9, 1.0, 84.2), (-69.0, 2.4, 86.2), (-72.5, 1.4, 82.5))
shot("pawnshop", (-61.2, 1.0, 49.2), (-59.0, 2.6, 52.0), (-63.0, 1.2, 46.5))
errors = [l.strip()[:200] for l in s1("log", "-n", 3000).splitlines() if "[White_Christmas]" in l and ("error" in l.lower() or "Exception" in l)]
check("no errors from the mod", not errors, errors[:3])
