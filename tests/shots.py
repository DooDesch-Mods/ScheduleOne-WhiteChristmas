"""Takes the fixed set of review pictures of a running game and lays them out on one sheet.
usage: python -I shots.py <slot> [name ...]   writes tests/shots/<name>.png and tests/shots/sheet.png"""
import json
import pathlib
import re
import subprocess
import sys
import time

from PIL import Image, ImageDraw

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = pathlib.Path(__file__).resolve().parent / "shots"
# name: eye, target, time of day
VIEWS = {
    "camp": ((103, 5.8, -120), (95, 4.2, -126), 1000),
    "steps": ((102.6, 5.4, -122.2), (99.5, 4, -121.6), 1000),
    "bridge": ((99, 5.2, -117), (92, 3.8, -117), 1200),
    "under": ((-3, 2.2, 47), (-22, 0.2, 53), 1200),
    "under2": ((-32, 2.2, 58), (-16, 0.2, 52), 1200),
    "plaza": ((30, 5, 14), (46, 2, 31), 1200),
    "plaza2": ((44, 14, 58), (44, 0, 28), 1200),
    "pond": ((88, 6.2, -112), (94, 3.6, -121), 1200),
    "town": ((20, 6, 12), (44, 1, 31), 1200),
    "sea": ((-60, 3, -60), (-110, -6, -40), 1200),
    "forest": ((60, 14, -75), (40, 1, -30), 1200),
    "roofs": ((0, 60, -60), (20, 0, 20), 1200),
}


def s1(slot, *args):
    r = subprocess.run([sys.executable, "-I", str(ROOT / "Workspace/tools/bridge/s1.py"), "--slot", slot, *map(str, args)],
                       capture_output=True, text=True, encoding="utf8", errors="replace")
    return r.stdout + r.stderr


def main():
    slot, names = sys.argv[1], sys.argv[2:] or list(VIEWS)
    OUT.mkdir(exist_ok=True)
    made = []
    for name in names:
        eye, target, clock = VIEWS[name]
        s1(slot, "time", clock)
        # The snow detail follows the camera, so it needs a moment there before the picture.
        s1(slot, "cam", "set", "--eye", *eye, "--target", *target, "--sight", "off")
        time.sleep(2)
        text = s1(slot, "cam", "shot", "--eye", *eye, "--target", *target, "--hud", "hide", "--sight", "off", "--settle", 30)
        found = re.findall(r'[A-Z]:[^"\n]+?\.png', text.replace("\\\\", "\\"))
        if not found:
            print("FAIL", name, text[-300:])
            continue
        img = Image.open(found[-1]).convert("RGB")
        img.save(OUT / f"{name}.png")
        made.append((name, img))
        print("PASS", name, found[-1])
    s1(slot, "cam", "release")
    if made:
        w, h = 960, 540
        sheet = Image.new("RGB", (w * 2, h * ((len(made) + 1) // 2)))
        for i, (name, img) in enumerate(made):
            tile = img.resize((w, h))
            ImageDraw.Draw(tile).text((10, 10), name, fill=(255, 0, 0))
            sheet.paste(tile, (w * (i % 2), h * (i // 2)))
        sheet.save(OUT / "sheet.png")


main()
