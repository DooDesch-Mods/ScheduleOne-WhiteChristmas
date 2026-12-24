"""Measures what each shader of the mod costs. Start the slot with -Full and a loaded save, other games may run:
python -I tests/load.py <slot> [width of the picture ...]
Prints how long the graphics card draws one picture, in ms, and how much of it goes away without each shader."""
import pathlib
import subprocess
import sys
import time

TOOLS = pathlib.Path(__file__).resolve().parents[2] / "Workspace" / "tools"
SLOT = sys.argv[1] if len(sys.argv) > 1 else "mptest"
WIDTHS = sys.argv[2:] or ["1920", "3840"]


def s1(*args):
    p = subprocess.run([sys.executable, "-I", str(TOOLS / "bridge" / "s1.py"), "--slot", SLOT, *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return p.stdout + p.stderr


def wc(words): return s1("run", "wc " + words)


seen = set()


def bench(spot, wide):
    wc(f"bench {wide}")
    end = time.time() + 180
    while time.time() < end:
        time.sleep(4)
        found = [l for l in s1("log", "-n", 60).splitlines() if f"bench {wide}:" in l and l not in seen]
        if found:
            seen.update(found)
            print("LOAD", spot, found[-1].split("[wc] ")[-1], flush=True)
            return
    sys.exit("FAIL the bench did not end")


s1("run", "setpoliceignoreplayers true")
s1("run", "clearinventory")
for spot, x, z, yaw, clock in (("square", 20, 40, 90, 1300), ("street", -4, 60, 180, 1300), ("woods", 120, 100, 45, 1300), ("street at night", -4, 60, 180, 2230)):
    s1("time", clock)
    s1("tp", x, 1.5, z, "--yaw", yaw)
    time.sleep(15)
    s1("run", "wc snow")
    for wide in WIDTHS:
        bench(spot, wide)
        s1("run", "wc cost")
        time.sleep(1)
print("PASS measured")
