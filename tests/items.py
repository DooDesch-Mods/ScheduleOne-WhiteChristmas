"""Snowballs in the bar, the keys at the bottom left and the letter from a gift.
Run with a loaded save: python -I tests/items.py <slot>. After saving and loading it again: ... <slot> after
Pictures go to tests/shots/items_*.png."""
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
FILLERS = ['cuke', 'banana', 'baggie', 'jar', 'soil', 'fertilizer', 'energydrink', 'donut', 'flashlight']
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def wc(command): return s1('run', 'wc ' + command)


def bag(): return re.findall(r'bar: ([^\n"]+)', wc('bag'))[-1].strip().split(', ')


def balls(kind='wc_snowball'): return sum(int(s.split(' x')[1]) for s in bag() if s.split(' x')[0] == kind)


def check(name, ok, evidence):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:300], flush=True)


def picture(name):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1('shot').replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'items_{name}.png')


if 'after' in sys.argv:
    out = wc('letters')
    check('the letter still hangs after loading and can be read', 'wc_letter_doodesch at' in out, out)
    check('snowballs are still in the bar after loading', balls() > 0, bag())
    sys.exit(1 if failed else 0)

s1('run', 'clearinventory')
s1('tp', 60, 1.5, 14)
time.sleep(4)
picture('empty')
for _ in range(3):
    wc('hands scoop')
    time.sleep(1.3)
check('three scoops are three balls in one slot', balls() == 3 and sum('wc_snowball' in s for s in bag()) == 1, bag())
picture('ball')
wc('hands throw')
time.sleep(0.12)
picture('throw')
time.sleep(1)
check('a throw takes one', balls() == 2, bag())
wc('hands sniff')
time.sleep(1.5)
check('sniffing takes one', balls() == 1, bag())

# The gift of the maker: refused with a full bar, cash and letter with room for it.
time.sleep(4)
wc('giftclear')
wc('giftfriend DooDesch')
time.sleep(1)
for item in FILLERS:
    if '-' in bag(): s1('run', f'give {item}')
full = bag()
wc('giftopen 0')
time.sleep(1.5)
check('a full bar keeps the box shut', '-' not in full and 'Friend from DooDesch' in wc('gifts') and 'wc_letter_doodesch x1' not in bag(), full)
s1('run', 'clearinventory')
wc('giftopen 0')
time.sleep(3.2)
check('the letter comes along', 'wc_letter_doodesch x1' in bag(), bag())
picture('card')
wc('giftcard off')

out = wc('hang DooDesch')
at = re.search(r'hung in .*? at (\S+) (\S+) (\S+) eye (\S+) (\S+) ([-\d.]+)', out)
check('the letter hangs on a wall', at is not None, out)
if at:
    x, y, z, ex, ey, ez = map(float, at.groups())
    print('letter at', x, y, z, 'eye', ex, ey, ez)
sys.exit(1 if failed else 0)
