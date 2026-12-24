"""Rolls snowballs, builds and breaks a snowman and prints PASS or FAIL for each step. Pictures: tests/shots/roll_*.png.
Needs a Debug build and a loaded save. Run: session.ps1 -Build <worktree> -NoApp -Check tests/rolling.py,
or python -I tests/rolling.py [slot]. ROLL_STEPS (space separated) picks the steps."""
import json
import math
import os
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ['S1_SLOT']
LOG = ROOT.parent.parent / f'_{SLOT.replace("mptest", "MPTest")}' / 'Schedule I' / 'MelonLoader' / 'Latest.log'
# An open stretch: start, and the point that is walked to.
START, GOAL = (float(v) for v in os.environ.get('ROLL_START', '45,51').split(',')), (float(v) for v in os.environ.get('ROLL_GOAL', '95,51').split(','))
START, GOAL = tuple(START), tuple(GOAL)
PARK = (38.0, 22.0)  # no cars
STEPS = os.environ.get('ROLL_STEPS', '').split()
failed = 0
(ROOT / 'shots').mkdir(exist_ok=True)


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def wc(command): return s1('run', 'wc ' + command)


def check(name, ok, evidence):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:420], flush=True)


def picture(name):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1('shot').replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'roll_{name}.png')
    else: print('no picture', name)


def rig(name, x, y, z, radius):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1('cam', 'rig', '--target', x, y, z, '--radius', radius, '--hud', 'hide').replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'roll_{name}.png')
    else: print('no picture', name)


def balls():
    text = wc('balls')
    found = {}
    for m in re.finditer(r'#(\d+) r ([\d.]+) at (\S+) (\S+) (\S+) v ([\d.]+) owner (-?\d+)([^\n]*)', text):
        found[int(m[1])] = dict(r=float(m[2]), at=tuple(float(m[i]) for i in (3, 4, 5)), v=float(m[6]), rest=m[8])
    men = re.search(r'(\d+) snowmen \((\d+) done', text)
    return found, (int(men[1]), int(men[2])) if men else (-1, -1), text


def heading(a, b): return math.degrees(math.atan2(b[0] - a[0], b[1] - a[1]))


def stand(at, to, up=-8):
    s1('tp', at[0], 1.5, at[1])
    time.sleep(1.2)
    wc(f'face {heading(at, to):.1f} {up}')
    time.sleep(0.4)


def along(metres):
    d = math.dist(START, GOAL)
    return tuple(START[i] + (GOAL[i] - START[i]) * metres / d for i in (0, 1))


def step(name):
    def wrap(f):
        if STEPS and name not in STEPS: return
        print('--', name, flush=True)
        f()
        wc('clearballs')
        time.sleep(0.5)
    return wrap


s1('time', 1200)
wc('winter on')
stand(START, GOAL)
time.sleep(25)
print(wc('snow'))


@step('throw')
def _():
    wc('throw 0.35')
    time.sleep(0.8)
    a = balls()
    time.sleep(3.5)
    b = balls()
    picture('thrown')
    one = next(iter(b[0].values()), None)
    check('a thrown ball stays whole and comes to rest', len(b[0]) == 1 and one and 'moving' not in one['rest'], a[2] + b[2])
    if not one: return
    # Feet
    at = (one['at'][0], one['at'][2])
    back = heading(at, START)
    from_ = (at[0] + math.sin(math.radians(back)) * 2, at[1] + math.cos(math.radians(back)) * 2)
    stand(from_, GOAL, -25)
    wc(f'walk {at[0] + (GOAL[0] - at[0]) * 0.06:.2f} {at[1] + (GOAL[1] - at[1]) * 0.06:.2f} 3.2')
    time.sleep(0.9)
    picture('kick')
    time.sleep(3)
    c = balls()
    kicked = next(iter(c[0].values()), None)
    check('walking into it kicks it, and it grows', bool(kicked) and math.dist(kicked['at'], one['at']) > 0.8 and kicked['r'] > one['r'], c[2])


@step('push')
def _():
    stand(START, GOAL, -14)
    wc('roll 0.3 1.2')
    time.sleep(0.5)
    a = balls()[0]
    goal = along(22)
    wc(f'walk {goal[0]:.2f} {goal[1]:.2f} 3')
    time.sleep(1.5)
    print(wc('pushing'))
    picture('push1')
    time.sleep(3)
    picture('push2')
    print(wc('pushing'))
    time.sleep(12)
    b = balls()
    r0, r1 = next(iter(a.values()))['r'], next(iter(b[0].values()))['r']
    moved = math.dist(next(iter(a.values()))['at'], next(iter(b[0].values()))['at'])
    check('the hands push a ball and it grows', moved > 15 and r1 > r0 * 1.6, f'{moved:.1f} m, radius {r0} to {r1}')
    out = wc('pushing')
    check('the hands let go when the player stands', 'pushing nothing' in out, out)
    # Back over the bare strip
    wc('clearballs')
    stand(along(15), START, -14)
    wc('roll 0.3 1.2')
    time.sleep(0.4)
    home = along(3)
    wc(f'walk {home[0]:.2f} {home[1]:.2f} 3')
    time.sleep(6)
    c = balls()
    r2 = next(iter(c[0].values()))['r']
    picture('strip')
    check('it grows less on a strip that is bare already', r2 - 0.3 < 0.35 * (r1 - r0), f'radius 0.3 to {r2}')


@step('snowman')
def _():
    global START, GOAL
    street, (START, GOAL) = (START, GOAL), (PARK, (80.0, 22.0))
    stand(START, GOAL, -14)
    wc('roll 0.55 6')
    wc('roll 0.4 1.3')
    time.sleep(0.5)
    goal = along(5)
    wc(f'walk {goal[0]:.2f} {goal[1]:.2f} 3')
    for i in range(12):
        time.sleep(0.3)
        got = balls()
        if got[1][0] == 1: break
    picture('hop')
    check('the smaller ball jumps onto the larger one', got[1][0] == 1, got[2])
    time.sleep(2)
    picture('two')
    stand(START, GOAL, -14)
    wc('roll 0.29 1.2')
    time.sleep(0.4)
    wc(f'walk {goal[0]:.2f} {goal[1]:.2f} 3')
    for i in range(14):
        time.sleep(0.3)
        got = balls()
        if got[1][1] == 1: break
    check('the third ball makes a snowman', got[1] == (1, 1), got[2])
    time.sleep(1.4)
    picture('dressing')
    time.sleep(2.6)
    picture('snowman')
    at = next(iter(got[0].values()))['at']
    rig('rig', at[0], at[1] + 0.6, at[2], 3)
    wc('smash 20')
    time.sleep(0.2)
    picture('chip')
    for i in range(12):
        wc('smash 60')
        if balls()[1][1] == 0: break
    time.sleep(0.15)
    picture('collapse')
    time.sleep(3)
    end = balls()
    picture('ruin')
    check('blows bring it down', end[1][1] == 0 and len(end[0]) == 2, end[2])
    START, GOAL = street


@step('large')
def _():
    for r in (0.9, 1.6, 3.0):
        stand(START, GOAL, -6)
        wc(f'roll {r} {r + 1.0}')
        time.sleep(1)
        goal = along(20)
        wc(f'walk {goal[0]:.2f} {goal[1]:.2f} 2.2')
        time.sleep(3.5)
        picture(f'large_{r}')
        print(wc('pushing'))
        time.sleep(1)
        b = balls()
        one = next(iter(b[0].values()))
        check(f'a ball of radius {r} is pushed', math.dist((one['at'][0], one['at'][2]), START) > r + 4, b[2])
        wc('walk off')
        time.sleep(1.2)
        picture(f'large_{r}_free')
        if r == 1.6:
            wc('smash 5000')
            time.sleep(0.12)
            picture('burst')
        wc('clearballs')
        time.sleep(3)


@step('many')
def _():
    stand(START, GOAL, -14)
    for i in range(8):
        wc(f'roll {0.08 + i * 0.05:.2f} {3 + i % 4} 0 {(i - 4) * 1.4}')
    time.sleep(2)
    picture('many')
    b = balls()
    check('balls lie side by side at rest', len(b[0]) == 8 and '(0 moving)' in b[2], b[2][:200])


@step('people')
def _():
    stand(START, GOAL)
    for r, falls in ((0.2, False), (0.7, True)):
        out = wc(f'bowl {r} 6')
        time.sleep(1.2)
        got = LOG.read_text(encoding='utf8', errors='replace')
        fell = 'rolling: ball bowls' in got
        check(f'a ball of radius {r} ' + ('bowls somebody over' if falls else 'leaves people standing'), fell == falls, out)
        time.sleep(1)


@step('car')
def _():
    for i in range(60):
        out = wc('roadblock 0.6')
        if 'comes with' in out: break
        time.sleep(1.5)
    time.sleep(3)
    b = balls()
    check('a car breaks a ball on the road', 'comes with' in out and not b[0], out + b[2])


@step('save')
def _():
    # The second half runs after a restart with session.ps1 -KeepSlot and ROLL_STEPS=load.
    stand(PARK, (80, 22))
    wc('man 0.5 4 -2 cowboyhat')
    wc('roll 0.8 5 0 2.5')
    wc('roll 0.1 3 0 0.5')
    time.sleep(6)
    b = balls()
    print(s1('run', 'save'))
    time.sleep(4)
    kept = [dict(r=v['r'], at=v['at']) for v in b[0].values()]
    (ROOT / 'shots' / 'saved.json').write_text(json.dumps(kept))
    check('balls and a snowman are there to be saved', len(kept) == 5 and b[1] == (1, 1), b[2])


if 'load' in STEPS:
    print('-- load')
    b = balls()
    kept = [k for k in json.loads((ROOT / 'shots' / 'saved.json').read_text()) if k['r'] >= 0.25]
    same = sum(any(abs(k['r'] - v['r']) < 0.02 and math.dist(k['at'], v['at']) < 0.4 for v in b[0].values()) for k in kept)
    stand(PARK, (80, 22))
    time.sleep(1)
    picture('loaded')
    check('large balls and the snowman come back, the small ball is gone', same == len(kept) == len(b[0]) == 4 and b[1] == (1, 1), b[2])


log = LOG.read_text(encoding='utf8', errors='replace')
errors = [l for l in log.splitlines() if 'White_Christmas' in l and ('[ERROR]' in l or 'WARNING' in l)]
check('no error or warning from the mod', not errors, errors[:3] or 'log is clean')
sys.exit(1 if failed else 0)
