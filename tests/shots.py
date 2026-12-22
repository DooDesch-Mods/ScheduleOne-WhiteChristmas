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
    "bridgeclose": ((95.5, 5.6, -115.2), (91.8, 4.2, -118.6), 1200),
    "bridgeend": ((91.9, 5.7, -113.6), (91.9, 4.0, -118), 1200),
    "patch": ((116.3, 5.4, -101.4), (115.07, 4.0, -102.6), 1200),
    "grass": ((37.4, 1.7, 22), (39.4, 0.2, 25), 1200),
    "street": ((-14, 1.8, 40), (-20, 0.0, 53), 1200),
    "yellow": ((-51, 0.8, -52), (-55, -1.5, -55), 1200),
    "docks": ((-62, 0.6, -57), (-72, -1.4, -50), 1200),
    "night": ((26, 3, 12), (46, 5, 31), 2100),
    "tree": ((27, 6, 14), (44, 8, 31), 1200),
    "treefoot": ((38, 3.2, 24), (43, 1.2, 30), 1200),
    "treenight": ((27, 6, 14), (44, 8, 31), 2100),
    "van": ((-54, 0.4, -57), (-59, -1.2, -58), 1200),
    "curb": ((-60, -0.6, -53), (-64, -2.4, -51), 1200),
    "gifts": ((47.6, 1.5, 37.6), (45.8, 0.4, 35.6), 1200),
    "gifts2": ((49.9, 1.3, 35.3), (47.6, 0.4, 33.9), 1200),
    "shrub": ((54, 1.8, 28.5), (57, 0.6, 32), 1200),
    "baubles": ((38.5, 1.7, 26.5), (43, 9, 31), 1200),
    "baubles2": ((50, 1.7, 25), (45, 12, 31), 1200),
    "edge": ((-21, 3, -56), (-26, 0, -51), 1200),
    "kerb": ((24, 2.2, 10), (31, 0, 16), 1200),
    "under": ((-3, 2.2, 47), (-22, 0.2, 53), 1200),
    "under2": ((-32, 2.2, 58), (-16, 0.2, 52), 1200),
    "plaza": ((30, 5, 14), (46, 2, 31), 1200),
    "plaza2": ((44, 14, 58), (44, 0, 28), 1200),
    "pond": ((88, 6.2, -112), (94, 3.6, -121), 1200),
    "town": ((20, 6, 12), (44, 1, 31), 1200),
    "sea": ((-60, 3, -60), (-110, -6, -40), 1200),
    "forest": ((60, 14, -75), (40, 1, -30), 1200),
    "sewer": ((19, -4.2, 66), (19, -5.2, 76), 1200),
    "sewer2": ((14, -4.2, 75), (24, -5.2, 75), 1200),
    "dumpster": ((-112, -1.2, 104.5), (-115, -3.2, 101), 1200),
    "bridgeside": ((92, 3.6, -108), (92, 4.0, -118), 1200),
    "roofs": ((0, 60, -60), (20, 0, 20), 1200),
    "north": ((0, 45, 130), (30, 0, 230), 1200),
    "stores": ((-20, 22, 45), (10, 2, 75), 1200),
    "diner": ((-4.2, 2.6, 48.6), (-6.8, 0.6, 45), 1200),
    "grocer": ((8, 13, 75), (17, 7, 64), 1200),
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
