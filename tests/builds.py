"""Snow follows a building that changes. Run with Based and a loaded save: python -I tests/builds.py <slot> <tag>
Puts up the second floor of the bungalow stage by stage and takes two pictures of each: tests/shots/build_<tag>.png."""
import pathlib
import re
import subprocess
import sys
import time

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT, TAG = sys.argv[1], sys.argv[2]
BUILD = "ray.bungalow-storey"
HOUSE = (-172, -1, 112)
EYES = ((-157, 7, 99), (-187, 8, 126))


def s1(*args):
    p = subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return p.stdout + p.stderr


(ROOT / "shots").mkdir(exist_ok=True)
s1("time", "1200")
s1("tp", -160, -2, 104)
time.sleep(8)
stages = ("none", "storey-floor", "storey-walls", "storey-rafters", "complete", "none")
sheet = Image.new("RGB", (1920, 540 * len(stages)))
for row, stage in enumerate(stages):
    answer = s1("run", f"baseddiag site=ray.bungalow phase {BUILD}:{stage}")
    time.sleep(18)
    print(stage, "|", *re.findall(r"construction moved.*|Exception.*", answer)[:1], flush=True)
    for column, eye in enumerate(EYES):
        t = s1("cam", "shot", "--eye", *eye, "--target", *HOUSE, "--hud", "hide", "--sight", "off", "--settle", 30)
        f = re.findall(r"[A-Z]:[^\"\n]+?\.png", t.replace("\\\\", "\\"))
        if not f: print("no picture", stage, column); continue
        sheet.paste(Image.open(f[-1]).convert("RGB").resize((960, 540)), (column * 960, row * 540))
s1("cam", "release")
sheet.save(ROOT / "shots" / f"build_{TAG}.png")
