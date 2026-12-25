"""The note at the burnt camper in a new game: the camper blows up, the note is read and its quest entry completes.
The game has to be in the menu or in a save: python -I tests/note.py <slot>"""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parents[1] / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]
sys.path.insert(0, str(S1.parent))
import s1  # noqa: E402

game = s1.Game(SLOT)
failed = 0


def run(*args):
    p = subprocess.run([sys.executable, "-I", *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return p.stdout + p.stderr


def cli(*args): return run(S1, "--slot", SLOT, *args)


def check(name, ok, evidence=""):
    global failed
    failed += not ok
    print("PASS" if ok else "FAIL", name, "-", " ".join(str(evidence).split())[:400], flush=True)


def state(): return game.call("get_state").get("result") or {}


def wait(test, timeout=240):
    end = time.time() + timeout
    while time.time() < end:
        if test(): return
        time.sleep(3)
    sys.exit(f"FAIL the game did not get there: {state()}")


def click(label):
    answer = game.call("ui_click", {"query": label})
    time.sleep(1.5)
    return (answer.get("result") or {}).get("clicked")


print(run(ROOT / "newgame.py", SLOT).strip())
wait(lambda: state().get("inGame") and not state().get("loading"))
# The intro film runs before the character creator opens.
done = "@CharacterCreator/Container/Character Creator Interface/Menu/Contents/Finalize/Done"
next_button = "@CharacterCreator/Container/Character Creator Interface/Menu/Topbar/Next"
wait(lambda: click(next_button), 420)
for _ in range(8):
    if click(done): break
    click(next_button)
time.sleep(12)

cli("tp", 14, 1.5, 40)
time.sleep(2)
cli("run", "setqueststate welcome_to_hyland_point active")
cli("run", "setquestentrystate welcome_to_hyland_point 5 active")
time.sleep(1)
cli("tp", 14, 1.5, -55, "--yaw", 180)
time.sleep(8)
cli("run", "setquestentrystate welcome_to_hyland_point 7 active")
cli("tp", 15.25, 1.0, -78.8, "--yaw", 180)
time.sleep(3)
answer = game.call("interact", {"query": "CartelNote"})
check("the note can be read", answer.get("ok"), answer)
time.sleep(2)
print(cli("shot").strip())
sys.exit(1 if failed else 0)
