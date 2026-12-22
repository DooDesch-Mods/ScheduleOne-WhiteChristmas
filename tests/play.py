"""Plays the parts of the mod that a picture cannot show and prints PASS or FAIL for each.
Run with a loaded save: python -I tests/play.py <slot>. Pictures go to tests/shots/play_*.png."""
import json
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def wc(command): return s1('run', 'wc ' + command)


def check(name, ok, evidence):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:260])


def picture(name):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1('shot').replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'play_{name}.png')


def height(): return json.loads(s1('where'))['position'][1]


# Ice carries the player: pond and sea.
for name, x, z in (('pond', 97, -119), ('sea', -110, -40)):
    s1('tp', x, 6, z)
    time.sleep(4)
    a = height()
    time.sleep(2)
    b = height()
    ground = s1('ground', x, z)
    check(f'ice carries on the {name}', abs(a - b) < 0.05 and 'ice' in ground, f'height {a} then {b}')

# Snowballs: a thrown one flies and leaves a mark, a hit one makes somebody angry.
s1('tp', 38, 1.5, 22)
time.sleep(4)
wc('throw 0.8 1.4')
time.sleep(0.25)
picture('throw')
out = wc('hit 2')
time.sleep(1)
picture('hit')
angry = wc('grudges')
check('a hit is noticed', re.search(r'\w', angry.split('[wc]')[-1]) is not None and 'nobody' not in angry, angry)

# Snow up the nose.
wc('sniff')
time.sleep(1.2)
picture('sniff')
time.sleep(4)
wc('sniff yellow')
time.sleep(4)
picture('yellow1')
time.sleep(6)
picture('yellow2')

# The errors of the whole session.
log = (ROOT.parent.parent / f'_{SLOT.replace("mptest", "MPTest")}' / 'Schedule I' / 'MelonLoader' / 'Latest.log').read_text(encoding='utf8', errors='replace')
errors = [l for l in log.splitlines() if 'White_Christmas' in l and ('[ERROR]' in l or 'WARNING' in l)]
check('no error or warning from the mod', not errors, errors[:3] or 'log is clean')
sys.exit(1 if failed else 0)
