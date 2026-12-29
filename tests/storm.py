"""The snowstorm that takes the place of heavy rain. Needs the Debug build, a loaded save and a slot started with
-Full: python -I tests/storm.py <slot> [folder for the clip]
Films the change from calm winter weather to the storm and prints PASS or FAIL for the sound, the rain and the log."""
import pathlib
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
s1("tp", -15, 1.2, 94)
time.sleep(25)
code, out = py(TOOLS / "film" / "film.py", "--slot", SLOT, "--out", OUT, "--name", "snowstorm", "--seconds", 30, "--step", 2.5,
               "--pre", "!cam set --eye -13 3.4 104 --target -20 1.6 88 --hud hide --sight off",
               "--at", 3, "setweather heavyrain")
check(code == 0, f"clip {OUT / 'snowstorm.mp4'}" + ("" if code == 0 else ": " + out[-600:]))
log = s1("log", "-n", 4000)
check("the storm howls with" in log, "storm sound started")
check("the storm stays silent" not in log, "the wind sound of the game was found")
sounds = s1("run", "wc sounds")
print(sounds[-900:])
s1("run", "setweather clear")
s1("cam", "release")
sys.exit(1 if failed else 0)
