"""Snow flies off a car that drives. Run with a loaded save: python -I tests/car.py <slot>
Pictures: tests/shots/car_0.png (parked), car_1.png (on the way), car_2.png (after the drive)."""
import re
import subprocess
import sys
import time
import pathlib

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def check(name, ok, evidence):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:300])


def car():
    t = s1('run', 'wc cars')
    m = re.search(r'(\S[^\n]*?) at \((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\): (\d+) km/h, (\d+) % blown off, (\d+) parts', t)
    return (m[1], tuple(float(m[i]) for i in (2, 3, 4)), int(m[5]), int(m[6]), int(m[7])) if m else None


def picture(name):
    _, (x, y, z), _, _, _ = car()
    eye, target = (x + 4.2, y + 2.6, z + 3.4), (x, y + 0.6, z)
    t = s1('cam', 'shot', '--eye', *eye, '--target', *target, '--hud', 'hide', '--sight', 'off', '--settle', 20)
    f = re.findall(r'[A-Z]:[^"\n]+?\.png', t.replace('\\\\', '\\'))
    if f: Image.open(f[-1]).convert('RGB').save(ROOT / 'shots' / f'{name}.png')
    else: print('no picture', name, t[-200:])


s1('time', '1200')
if 'spawn' in sys.argv:
    s1('run', 'spawnvehicle shitbox')
    time.sleep(5)
first = car()
check('a parked car carries snow', first is not None and first[3] == 0, first)
picture('car_0')
for i, kmh in enumerate((45, -45, 45, -45, 45)):
    s1('run', f'wc push {kmh} 2')
    time.sleep(2.6)
    if i == 0:
        middle = car()
        check('a short drive takes some of it', middle and 5 < middle[3] < 95, middle)
        picture('car_1')
last = car()
check('a longer drive clears the car', last and last[3] >= 90, last)
picture('car_2')
s1('cam', 'release')
sys.exit(1 if failed else 0)
