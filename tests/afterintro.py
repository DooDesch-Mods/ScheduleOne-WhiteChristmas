"""Snow can be scooped after the opening of a new game: the film and the character creator are finished, then the hands
are asked. Needs a Debug build. The game has to be in the menu or in a save: python -I tests/afterintro.py <slot>"""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT.parents[1] / "Workspace" / "tools" / "bridge"))
sys.path.insert(0, str(ROOT))
import s1  # noqa: E402
import snowhand  # noqa: E402

SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]
game = s1.Game(SLOT)
failed = 0


def py(*args):
    p = subprocess.run([sys.executable, "-I", *map(str, args)], capture_output=True, text=True, encoding="utf8", errors="replace")
    return (p.stdout + p.stderr).strip()


def cli(*args): return py(s1.__file__, "--slot", SLOT, *args)


def run(command): return cli("run", command)


def check(name, ok, evidence=""):
    global failed
    failed += not ok
    print("PASS" if ok else "FAIL", name, "-", " ".join(str(evidence).split())[-400:], flush=True)


def state():
    try:
        return game.call("get_state").get("result") or {}
    except TimeoutError as e:
        # The game answers late while it loads.
        print("waiting:", e, flush=True)
        return {}


def click(label):
    answer = game.call("ui_click", {"query": label})
    time.sleep(1.0)
    return (answer.get("result") or {}).get("clicked")


print(py(ROOT / "newgame.py", SLOT), flush=True)
end = time.time() + 90
while not (state().get("inGame") and not state().get("loading")):
    if time.time() > end:
        sys.exit(f"FAIL the new game did not load: {state()}")
    time.sleep(2)

end = time.time() + 60
during = run("wc intro")
while "playing True" not in during and time.time() < end:
    time.sleep(3)
    during = run("wc intro")
check("the film is running", "playing True, active True" in during, during)
hands = run("wc hands")
check("no hands during the film", "can use them False" in hands, hands)

done = "@CharacterCreator/Container/Character Creator Interface/Menu/Contents/Finalize/Done"
next_button = "@CharacterCreator/Container/Character Creator Interface/Menu/Topbar/Next"
end = time.time() + 120
while not click(next_button):
    if time.time() > end:
        sys.exit(f"FAIL the character creator did not open: {run('wc intro')}")
    print(run("wc intro skip"), flush=True)
    time.sleep(1.0)
for _ in range(8):
    if click(done):
        break
    click(next_button)
time.sleep(10)

after = run("wc intro")
check("the game leaves IsPlaying set and switches the intro off", "playing True, active False" in after, after)
print(run("wc snow"), flush=True)
snowhand.scoop_and_throw(cli, check, "after the opening")
print("shot " + cli("shot"), flush=True)
sys.exit(1 if failed else 0)
