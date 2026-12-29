"""The snowstorm that takes the place of heavy rain. Needs the Debug build, a loaded save and a slot started with
-Full: python -I tests/storm.py <slot> [folder for the clip]
Films the change from calm winter weather to the storm, takes pictures of a lull and a squall by day and at a street lamp
at night, and prints PASS or FAIL for the sound, the rain, the lamps and the log."""
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
TOOLS = ROOT.parent.parent / "Workspace" / "tools"
SLOT = sys.argv[1] if len(sys.argv) > 1 else "mptest6"
OUT = pathlib.Path(sys.argv[2]) if len(sys.argv) > 2 else ROOT / "shots"


def py(script, *args):
    p = subprocess.run([sys.executable, "-I", str(script), *map(str, args)], capture_output=True, text=True,
                       encoding="utf8", errors="replace")
    return p.returncode, p.stdout + p.stderr


def s1(*args):
    return py(TOOLS / "bridge" / "s1.py", "--slot", SLOT, *args)[1]


failed = 0


def check(ok, what):
    global failed
    failed += not ok
    print("PASS" if ok else "FAIL", what, flush=True)


OUT.mkdir(parents=True, exist_ok=True)
for command in ("wc winter on", "setweather clear", "settime 1300"):
    s1("run", command)
s1("tp", -30, 1.2, 55)
time.sleep(14)
CAMERA = "!cam set --eye -30 3 52 --target -55 1.5 62 --hud hide --sight off"


def film(name, seconds, fps, clock, weather):
    s1("run", "setweather clear")
    s1("run", f"settime {clock}")
    time.sleep(8)
    code, out = py(TOOLS / "film" / "film.py", "--slot", SLOT, "--out", OUT, "--name", name, "--seconds", seconds,
                   "--fps", fps, "--step", seconds / 16, "--pre", CAMERA, "--at", 1, "setweather " + weather)
    check(code == 0, f"clip {OUT / (name + '.mp4')}" + ("" if code == 0 else ": " + out[-600:]))


# The game moves a front in over two minutes; this take is sped up afterwards.
film("front_light", 135, 30, 1400, "cleartolightrain")
# The full storm in real time, for the sound.
s1("run", "setweather heavyrain")
time.sleep(14)
code, out = py(TOOLS / "film" / "film.py", "--slot", SLOT, "--out", OUT, "--name", "storm_live", "--seconds", 12, "--fps", 30,
               "--pre", CAMERA)
check(code == 0, "clip of the full storm with sound" + ("" if code == 0 else ": " + out[-600:]))


def picture(name, eye, target):
    text = s1("cam", "shot", "--eye", *eye, "--target", *target, "--hud", "hide", "--sight", "off", "--settle", 30)
    found = re.findall(r'[A-Z]:[^"\n]+?\.png', text.replace("\\\\", "\\"))
    if found:
        shutil.copy(found[-1], OUT / f"{name}.png")
    check(bool(found), f"picture {OUT / (name + '.png')}" + ("" if found else ": " + text[-300:]))


STREET = ((-30, 3, 52), (-55, 1.5, 62))
for clock, hour in ((1300, "day"), (2100, "night")):
    s1("run", f"settime {clock}")
    for squall, mood in ((0, "lull"), (1, "squall")):
        s1("run", f"wc squall {squall}")
        # The lamps are read a few per frame, and the sight follows the snow within a few seconds.
        time.sleep(8)
        picture(f"storm_{hour}_{mood}", *STREET)
        picture(f"storm_{hour}_{mood}_sky", STREET[0], (-50, 12, 60))
        # The underpass from the street, where the snow blows in under the deck and thins out, and out of it.
        picture(f"storm_{hour}_{mood}_underpass", STREET[0], (-11.5, 5, 44.5))
        picture(f"storm_{hour}_{mood}_under", (-16, 2, 46), (-30, 4, 52))
        picture(f"storm_{hour}_{mood}_lamp", STREET[0], (-22, 6, 34))
state = s1("run", "wc snow")
print(state[-400:])
lit = re.search(r"(\d+) of (\d+) lamps shine", state)
check(lit is not None and int(lit[1]) > 0, "street lamps light up the snow at night")
s1("run", "wc squall")
log = s1("log", "-n", 4000)
check("snowfall failed in" not in log and "fog failed in" not in log, "neither the snow nor the fog was switched off by an error")
check("is not supported here" not in log, "every shader is supported")
check("the storm howls with" in log, "storm sound started")
check("the storm stays silent" not in log, "the wind sound of the game was found")
sounds = s1("run", "wc sounds")
print(sounds[-900:])
s1("run", "setweather clear")
s1("cam", "release")
sys.exit(1 if failed else 0)
