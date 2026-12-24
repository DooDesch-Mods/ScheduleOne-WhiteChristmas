"""Pictures of snowmen and rolled balls without the interface, for the README and the store pages. Needs a Debug build and
a loaded save. Run: session.ps1 -Build <worktree> -NoApp -Full -Check tests/rolling_shots.py. Pictures: tests/shots/kit_*.png."""
import os
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = os.environ.get('S1_SLOT') or sys.argv[1]
bad = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def wc(command): return s1('run', 'wc ' + command)


def shot(name, eye, target, fov=50):
    global bad
    text = s1('cam', 'shot', '--eye', *eye, '--target', *target, '--fov', fov, '--hud', 'hide', '--sight', 'off')
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', text.replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'kit_{name}.png')
    bad += not files
    print('PASS' if files else 'FAIL', name, '' if files else text[:300], flush=True)


def stand(x, z, yaw):
    s1('tp', x, 1.5, z)
    time.sleep(1.2)
    wc(f'face {yaw} -8')


s1('time', '1200')
wc('winter on')
time.sleep(25)
wc('clearballs')

s1('run', 'hideui')


def view(name):
    """What the player sees. The camera of the game climbs above large balls, so a free one would be moved, too."""
    global bad
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1('shot').replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'kit_{name}.png')
    bad += not files
    print('PASS' if files else 'FAIL', name, flush=True)


# Three snowmen on the street.
for x, z, r, hat in ((51, 49.6, 0.62, 'cowboyhat'), (51.6, 51.4, 0.5, 'santahat'), (51, 53, 0.42, 'beanie')):
    stand(x - 4, z, 90)
    wc(f'man {r} 4 0 {hat}')
time.sleep(3)
s1('tp', 40, 1.5, 56)
time.sleep(1)
for i in range(3):
    shot(f'three_{i}', (47.4, 1.0, 50.9), (51.2, 1.25, 51.3), 50)
    time.sleep(1.1)
shot('one', (48.6, 1.2, 50.4), (51, 1.45, 49.6), 45)
s1('cam', 'release')

# The largest one falls to pieces.
stand(48.4, 49.6, 90)
wc('face 90 2')
time.sleep(1)
wc('smash 9999')
view('burst_0')
view('burst_1')
time.sleep(1)
wc('clearballs')

# Hands on a ball, then a ball far larger than the player.
stand(56, 53, 90)
wc('face 90 -20')
wc('roll 0.5 1.6')
wc('walk 64 53 2')
time.sleep(1.6)
view('hands_0')
view('hands_1')
wc('walk off')
wc('clearballs')
stand(45, 49.5, 90)
wc('face 90 -6')
wc('roll 1.9 3')
wc('walk 75 49.5 2')
time.sleep(3)
for i in range(4):
    view(f'giant_{i}')
    time.sleep(0.8)
wc('walk off')
wc('clearballs')
s1('run', 'hideui')
sys.exit(1 if bad else 0)
