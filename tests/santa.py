"""Santa's round. Run with a loaded save: python -I tests/santa.py <slot>
Waits for ten at night in the game, throws real snowballs at him, opens a present, tears the sack and goes to the next
morning. Prints PASS or FAIL for each check; pictures go to tests/shots/santa_*.png."""
import json
import math
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
# On the beta slot this script runs through s1beta.py, which knows that slot.
S1 = pathlib.Path(sys.argv[2]) if len(sys.argv) > 2 else S1
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def santa(words=''): return s1('run', 'wc santa ' + words)


def check(name, ok, evidence=''):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[-300:], flush=True)


def keep(output, name):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', output.replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'santa_{name}.png')
    else: print('no picture', name, output[-200:])


def number(pattern, text):
    found = re.findall(pattern, text)
    return float(found[-1]) if found else -1.0


def place(text):
    found = re.findall(r'sleigh at \(([-\d.]+), ([-\d.]+), ([-\d.]+)\)', text)
    return [float(v) for v in found[-1]] if found else None


def far(text): return number(r'\), (\d+) m away', text)


def hits(text): return number(r'hits (\d+)', text)


def film(name, eye, target, fov=50):
    keep(s1('cam', 'shot', '--eye', *eye, '--target', *target, '--fov', fov, '--sight', 'off', '--hud', 'hide'), name)


(ROOT / 'shots').mkdir(exist_ok=True)
start = time.time()
# Nobody arrests the player for being out at night.
s1('run', 'setpoliceignoreplayers true')
s1('tp', 38, 1.5, 22)
s1('time', '2154')
santa('anyday')
time.sleep(3)
early = santa()
check('he does not come before ten', 'no sleigh' in early, early)
out = ''
for _ in range(20):
    time.sleep(1)
    out = santa()
    if 'no sleigh' not in out: break
check('he comes at ten with five reindeer', '5 reindeer' in out and 'live: True' in out, out)

# He flies past the player, again and again. Throw whenever he is close.
nearest, passes, was, thrown, shot, first = 999.0, 0, 999.0, 0, 0, None
until = time.time() + 75
while time.time() < until:
    out = santa()
    d = far(out)
    if d < 0: break
    nearest = min(nearest, d)
    if d < 32 <= was: passes += 1
    was = d
    if d < 30:
        santa('throw')
        thrown += 1
        if first is None and hits(santa()) >= 1: first = santa()
        if shot < 3:
            shot += 1
            santa('freeze')
            at = place(santa())
            me = json.loads(s1('where'))['position']
            film(f'street{shot}', [me[0], me[1] + 1.6, me[2]], [at[0], at[1] + 1.5, at[2]], 60)
            if shot == 1:
                film('close', [at[0] + 9, at[1] + 2.5, at[2] + 9], [at[0], at[1] + 1.8, at[2]], 55)
                film('above', [at[0] - 11, at[1] + 7, at[2] + 7], [at[0], at[1] + 1.5, at[2]], 55)
            santa('freeze')
    else: time.sleep(0.4)
out = santa()
check('he comes close', nearest < 26 and passes >= 2, f'nearest {nearest} m, {passes} passes')
check('a thrown snowball hits him', hits(out) >= 1, f'{thrown} thrown, {out}')
log = s1('log', '-n', 1500)
check('he throws coal back', 'throws coal at player' in log, [l for l in log.splitlines() if 'coal' in l][-2:])
check('a present fell on a parachute', number(r'dropped (\d+)', out) >= 1, out)

# The first present is on the ground by now.
for _ in range(20):
    if number(r'(\d+) on the ground', santa()) >= 1: break
    time.sleep(1)
out = santa()
check('it lies on the ground with a prompt', number(r'(\d+) on the ground', out) >= 1 and 'down at' in out and 'prompt on' in out, out)
santa('goto')
time.sleep(1.5)
spot = re.findall(r'down at ([-\d.]+) ([-\d.]+) ([-\d.]+)', santa())
if spot:
    x, y, z = map(float, spot[0])
    film('present', [x + 3.2, y + 1.7, z + 3.2], [x, y + 0.6, z])
    film('beam', [x + 26, y + 5, z + 22], [x, y + 9, z], 65)
before = number(r'(\d+) present\(s\)', santa())
s1('run', 'wc santa open')
time.sleep(1.1)
keep(s1('shot'), 'opened')
time.sleep(3.5)
check('an opened present is gone', number(r'(\d+) present\(s\)', santa()) < before, santa())

# Eight hits tear the sack.
left = int(8 - max(0, hits(santa())))
santa(f'hit {left}')
time.sleep(1.2)
santa('freeze')
out = santa()
at = place(out)
# The snowballs above may have done it already, then he is gone by now and only the log knows.
check('the sack tears at eight hits', 'leaving True' in out and hits(out) == 8 and 'sack torn' in out + s1('log', '-n', 3000), out)
if at:
    film('torn', [at[0] + 10, at[1] + 3, at[2] + 10], [at[0], at[1] + 1.8, at[2]], 60)
santa('freeze')
time.sleep(7)
out = santa()
check('the presents rain down', number(r'(\d+) on the ground', out) >= 9, out)
for _ in range(45):
    out = santa()
    if 'no sleigh' in out: break
    time.sleep(1)
check('he flies away', 'no sleigh' in out and 'live: False' in out, out)
time.sleep(3)
again = santa()
check('he comes once a night', 'no sleigh' in again, again)
check('the cash of the night has a limit', 0 <= number(r'cash (\d+)', again) <= 3000, again)
s1('time', '0700')
time.sleep(3)
check('in the morning nothing is left', '0 present(s)' in santa(), santa())
log = s1('log', '-n', 4000)
bad = [l for l in log.splitlines() if re.search(r'White.Christmas.*(failed|ERROR|Exception)|santa.*failed', l)]
check('no errors', not bad, bad[-2:])
print(f'{failed} failed, {time.time() - start:.0f} s')
sys.exit(1 if failed else 0)
