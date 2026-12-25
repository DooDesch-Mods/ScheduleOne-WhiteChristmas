"""The game's own quest lookup works while the winter quests are listed. Run without Polyfill, which repairs the same:
python -I tests/lookup.py <slot>, with a save loaded."""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parents[1] / "Workspace" / "tools" / "bridge" / "s1.py"
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ["S1_SLOT"]


def cli(*args):
    p = subprocess.run([sys.executable, "-I", str(S1), "--slot", SLOT, *args], capture_output=True, text=True, encoding="utf8", errors="replace")
    return p.stdout + p.stderr


time.sleep(5)
ours = "Oh Tannenbaum" in cli("log", "-n", "100000", "--grep", "quests:")
out = cli("run", "setqueststate zzz active")
ok = ours and "Failed to find quest" in out and "NullReference" not in out and "Exception" not in out
print("PASS" if ok else "FAIL", "quest lookup - winter quests there:", ours, "-", " ".join(out.split())[:300])
sys.exit(0 if ok else 1)
