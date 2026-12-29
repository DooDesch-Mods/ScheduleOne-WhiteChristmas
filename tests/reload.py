"""Loads save 5, goes to the menu and loads it again; the mod's items have to be there both times, and a snowball has to
reach the inventory. Needs a Debug build.
Run it through session.ps1 -Check: python -I tests/reload.py <slot>"""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parents[1] / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]
sys.path.insert(0, str(S1.parent))
sys.path.insert(0, str(ROOT))
import s1  # noqa: E402
import snowhand  # noqa: E402

game = s1.Game(SLOT)
failed = 0


def cli(*args):
    return subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *map(str, args)],
                          capture_output=True, text=True, encoding="utf8", errors="replace").stdout


def log(): return cli("log", "-n", "100000")


def check(name, ok, evidence=""):
    global failed
    failed += not ok
    print("PASS" if ok else "FAIL", name, "-", str(evidence)[:300])


def wait(state, timeout=240):
    end = time.time() + timeout
    now = {}
    while time.time() < end:
        try:
            now = game.call("get_state").get("result") or {}
        except TimeoutError as e:
            # The game answers late while it loads.
            print("waiting:", e)
        if state(now): return True
        time.sleep(3)
    sys.exit(f"FAIL the game did not get there: {now}")


time.sleep(15)
snowhand.scoop_and_throw(cli, check, "load 1")
for turn in (2,):
    before = len(log())
    game.call("return_to_menu")
    wait(lambda s: s.get("scene") == "Menu" and not s.get("loading"))
    time.sleep(5)
    print("load", game.call("load_save", {"slot": 5}).get("ok"))
    wait(lambda s: s.get("inGame") and not s.get("loading"))
    time.sleep(15)
    new = log()[before:]
    check(f"load {turn}: letters registered", new.count("items: registered wc_letter_") == 11, new.count("items: registered wc_letter_"))
    lost = [l for l in new.splitlines() if "is not registered" in l or "AddToRegistry" in l]
    check(f"load {turn}: no item gets lost", not lost, lost[:2])
    snowhand.scoop_and_throw(cli, check, f"load {turn}")

sys.exit(1 if failed else 0)
