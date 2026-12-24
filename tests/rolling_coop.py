"""Two games in one world see the same snowballs. Needs a Debug build in both: duo.ps1 -Build <worktree> -Join -Full, then
python -I tests/rolling_coop.py <host slot> <client slot> [late]. With late it only compares the two sides, for a client
that joined after the balls were rolled. Pictures: tests/shots/coop_*.png."""
import math
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
HOST, CLIENT = sys.argv[1:3]
failed = 0
(ROOT / 'shots').mkdir(exist_ok=True)


def s1(slot, *args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', slot, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def wc(slot, command): return s1(slot, 'run', 'wc ' + command)


def check(name, ok, evidence):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:700], flush=True)


def picture(slot, name):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1(slot, 'shot').replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'coop_{name}.png')
    else: print('no picture', name)


def balls(slot):
    text = wc(slot, 'balls')
    found = {int(m[1]): (float(m[2]), tuple(float(m[i]) for i in (3, 4, 5)), int(m[6])) for m in
             re.finditer(r'#(\d+) r ([\d.]+) at (\S+) (\S+) (\S+) v [\d.]+ owner (-?\d+)', text)}
    men = re.search(r'(\d+) snowmen \((\d+) done', text)
    return found, (int(men[1]), int(men[2])) if men else (-1, -1), text


def same(name, count=None, men=None):
    a, b = balls(HOST), balls(CLIENT)
    ok = a[0].keys() == b[0].keys() and a[1] == b[1] and all(abs(a[0][k][0] - b[0][k][0]) < 0.03 and math.dist(a[0][k][1], b[0][k][1]) < 0.35 for k in a[0])
    if count is not None: ok &= len(a[0]) == count
    if men is not None: ok &= a[1] == men
    check(name, ok, 'HOST ' + a[2] + ' CLIENT ' + b[2])
    return a, b


if 'late' in sys.argv:
    same('somebody who joins later gets the balls and the snowman', 4, (1, 1))
    s1(CLIENT, 'tp', 38, 1.5, 22)
    time.sleep(3)
    wc(CLIENT, 'face 75 -5')
    time.sleep(1)
    picture(CLIENT, 'late')
    sys.exit(1 if failed else 0)

for slot in (HOST, CLIENT): wc(slot, 'winter on')
s1(HOST, 'time', 1200)
s1(HOST, 'tp', 38, 1.5, 19)
s1(CLIENT, 'tp', 38, 1.5, 22)
time.sleep(25)
wc(HOST, 'clearballs')
wc(CLIENT, 'face 90 -14')
wc(HOST, 'face 45 -8')

wc(CLIENT, 'throw 0.35')
time.sleep(5)
same('a ball thrown by the client lies in both worlds', 1)
wc(HOST, 'clearballs')
time.sleep(1)

# The client pushes a ball of the host; the host sees it roll and grow.
s1(HOST, 'tp', 40, 1.5, 19)
wc(HOST, 'face 0 -10')
s1(CLIENT, 'tp', 38, 1.5, 22)
time.sleep(1.5)
wc(CLIENT, 'face 90 -14')
wc(CLIENT, 'roll 0.4 1.3')
time.sleep(1)
before = balls(HOST)
wc(CLIENT, 'walk 45 22 2')
time.sleep(0.8)
picture(HOST, 'client_pushes')
picture(CLIENT, 'pushing')
time.sleep(5)
a, b = same('a ball pushed by the client is the same size and place for both', 1)
r0, r1 = (next(iter(x[0].values()), (0, 0, 0))[0] for x in (before, a))
check('it grew for the host, too', r1 > r0 + 0.03, f'radius {r0} to {r1}')

wc(CLIENT, 'smash 9999')
time.sleep(2)
same('a blow by the client breaks it for both', 0)

wc(HOST, 'clearballs')
s1(CLIENT, 'tp', 38, 1.5, 22)
time.sleep(1.5)
wc(CLIENT, 'face 90 -14')
for r, m in ((0.5, 5.0), (0.38, 6.1)): wc(CLIENT, f'roll {r} {m}')
time.sleep(4)
wc(CLIENT, 'roll 0.27 4')
wc(CLIENT, 'walk 40 22 2')
time.sleep(9)
same('three balls of the client make a snowman for both', 3, (1, 1))
picture(CLIENT, 'man_client')
picture(HOST, 'man_host')
wc(HOST, 'roll 0.6 3 0 -3')
time.sleep(2)
same('a snowman and a ball are there for the late join', 4, (1, 1))
for slot in (HOST, CLIENT):
    log = (ROOT.parent.parent / f'_{slot.replace("mptest", "MPTest")}' / 'Schedule I' / 'MelonLoader' / 'Latest.log').read_text(encoding='utf8', errors='replace')
    bad = [l for l in log.splitlines() if 'White_Christmas' in l and ('[ERROR]' in l or 'WARNING' in l)]
    check(f'no error or warning in {slot}', not bad, bad[:3] or 'log is clean')
sys.exit(1 if failed else 0)
