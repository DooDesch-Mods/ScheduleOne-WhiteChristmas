"""A drivable RV carries no snow in its rooms. Needs Debug builds of WhiteChristmas and RVRepairVan and a loaded save:
python -I tests/drivable.py <slot>
Gives the RV its engine, takes the wheel, lets Marco bring it back and sends it home. Prints PASS or FAIL for the game
staying alive after every step and saves pictures as tests/shots/rv_<step>.png."""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]


def s1(*args):
    p = subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *map(str, args)], capture_output=True, text=True,
                       encoding="utf8", errors="replace")
    return p.returncode, p.stdout + p.stderr


def run(command, wait=3.0):
    code, out = s1("run", command)
    time.sleep(wait)
    print(f"> {command}\n{out[-800:]}", flush=True)
    return code


def step(name, command, wait=8.0):
    run(command, wait)
    code, out = s1("shot")
    path = next((part for part in reversed(out.replace("\\\\", "\\").split('"')) if part.lower().endswith(".png")), out.strip())
    if pathlib.Path(path).is_file():
        (ROOT / "shots" / f"rv_{name}.png").write_bytes(pathlib.Path(path).read_bytes())
    alive = code == 0
    print("PASS" if alive else "FAIL", f"{name}: the game answers", flush=True)
    if not alive:
        print(s1("log", "-n", "60")[1])
        sys.exit(1)


(ROOT / "shots").mkdir(exist_ok=True)
run("settime 1200")
run("rvrepair")
run("rvupg 16")
step("wheel", "rvdrive")
step("left-the-wheel", "rvdrive exit", 4)
step("inside", "rvdrive board", 6)
step("recovered", "rvdrive marcorv", 10)
step("inside-recovered", "rvdrive board", 6)
step("home", "rvdrive home", 8)
run("wc cars")
