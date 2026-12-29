"""What the tracks and the blown snow cost, the old way against the new one in the same game, and whether a pushed car
still leaves tracks and loses snow. Needs a measuring build with "wc cost" and "wc perf old|new" and a loaded save.
Run: python -I tests/perfab.py <slot>. Numbers go to tests/shots/perfab.txt."""
import os
import pathlib
import re
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT.parents[1] / "Workspace" / "tools" / "bridge"))
import s1  # noqa: E402

SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]
SPOT = (38, 1.5, 22)
ROUNDS = 4
(ROOT / "shots").mkdir(exist_ok=True)
OUT = (ROOT / "shots" / "perfab.txt").open("w", encoding="utf8")


def cli(*args):
    p = subprocess.run([sys.executable, "-I", s1.__file__, "--slot", SLOT, *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return (p.stdout + p.stderr).strip()


def run(command): return cli("run", command)


def say(text):
    print(text, flush=True)
    OUT.write(text + "\n")
    OUT.flush()


def view(yaw=90, pitch=-8, at=SPOT):
    # A click into the window turns the view, so it is set anew every time.
    cli("tp", *at)
    run(f"wc face {yaw} {pitch}")


cli("time", 1200)
view()
say(run("wc scale 1"))
time.sleep(20)
cost = {"old": [], "new": []}
for turn in range(ROUNDS):
    # The order alternates, so that neither side always comes first.
    for mode in (("old", "new") if turn % 2 == 0 else ("new", "old")):
        answer = run(f"wc perf {mode}")
        if f"perf: {mode}" not in answer:
            sys.exit(f"FAIL the measuring build did not switch to {mode}: {answer}")
        view()
        time.sleep(3)
        run("wc cost")
        frames = " ".join(cli("frames", 10).split())
        text = run("wc cost")
        parts = {name: float(m.group(1)) if (m := re.search(rf"^{name}: ([\d.]+) ms", text, re.M)) else None for name in ("tracks", "snow")}
        if None in parts.values():
            sys.exit(f"FAIL no cost for tracks and snow: {text[:400]}")
        ms = re.search(r'"avgMs": ([\d.]+)', frames)
        cost[mode].append((parts["tracks"], parts["snow"], float(ms.group(1))))
        say(f"round {turn + 1} {mode}: tracks {parts['tracks']:.3f} ms, snow {parts['snow']:.3f} ms, frame {ms.group(1)} ms")
        if turn == ROUNDS - 1:
            say(f"shot view {mode} " + cli("shot"))

for index, name in enumerate(("tracks", "snow", "frame")):
    for mode in ("old", "new"):
        values = [c[index] for c in cost[mode]]
        say(f"{name} {mode}: mean {sum(values) / len(values):.3f} ms, {min(values):.3f} to {max(values):.3f}")

# A car that was parked has to be seen moving: its wheels draw, its snow blows off.
run("wc perf new")
cars = run("wc cars")
first = re.search(r" at \((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\): \d+ km/h, (\d+) % blown off", cars)
if first:
    x, y, z, lost = float(first[1]), float(first[2]), float(first[3]), int(first[4])
    view(0, -60, (x, y + 9, z - 5))
    time.sleep(2)
    say(run("wc push 30 3"))
    time.sleep(1.5)
    view(0, -60, (x, y + 9, z - 5))
    time.sleep(2.5)
    after = run("wc cars")
    say(cars.splitlines()[0][:200])
    say(after[:600])
    say("shot push " + cli("shot"))
else:
    say(f"FAIL no car to push: {cars[:300]}")
failed = [line for line in cli("log", "-n", 400).splitlines() if "failed in" in line]
say("FAIL " + failed[0][:300] if failed else "PASS no part failed")
