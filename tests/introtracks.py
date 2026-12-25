"""Starts a new game and checks that the camper of the intro leaves tyre tracks: python -I tests/introtracks.py <slot>
Run it through session.ps1 -Check. Prints PASS or FAIL and the paths of pictures taken through the whole intro, text cards and drive."""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]
S1 = ROOT / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]


def run(*args):
    p = subprocess.run([sys.executable, "-I", *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return p.stdout + p.stderr


def log(): return run(S1, "--slot", SLOT, "log", "-n", "400")


print(run(pathlib.Path(__file__).with_name("newgame.py"), SLOT))
end = time.time() + 300
line = None
while time.time() < end and line is None:
    line = next((l for l in log().splitlines() if "intro camper" in l), None)
    time.sleep(1)
found = line is not None and "leaves tracks with" in line
print("PASS" if found else "FAIL", "intro camper -", line)
if found:
    for i in range(32):
        time.sleep(2)
        print(run(S1, "--slot", SLOT, "shot").strip())
sys.exit(0 if found else 1)
