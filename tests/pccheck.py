"""The hand checks in one game: loading the save again, then the new game. Frame times run on their own, tests/fpsdrop.py.
Run: session.ps1 -Check tests/pccheck.py, or python -I tests/pccheck.py <slot>."""
import pathlib
import subprocess
import sys

TESTS = pathlib.Path(__file__).resolve().parent
codes = []
for name in ("reload.py", "afterintro.py"):
    codes.append(subprocess.run([sys.executable, "-I", str(TESTS / name), *sys.argv[1:]]).returncode)
    print(f"== {name} exit {codes[-1]}", flush=True)
sys.exit(max(codes))
