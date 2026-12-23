
"""The switches of the preferences. Run with a loaded save: python -I tests/options.py <slot>
Pictures: tests/shots/options_on.png, options_off.png (only snow is left), options_again.png."""
import pathlib
import re
import subprocess
import sys
import time

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
NAMES = ('ChristmasTree', 'Gifts', 'FairyLights', 'Quests', 'Ice', 'ShortDays', 'YellowSnow', 'Santa', 'Fireworks')
PARTS = ('tree', 'gifts', 'ice', 'days', 'yellow snow')
QUESTS = ('Oh Tannenbaum', 'Snowball Fight', 'Yellow Snow')
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def check(name, ok, evidence=''):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[-260:])


def log():
    path = ROOT.parent.parent / {'mptest': '_MPTest'}.get(SLOT, '_MPTest' + SLOT[6:]) / 'Schedule I' / 'MelonLoader' / 'Latest.log'
    return path.read_text(encoding='utf8', errors='replace')


def picture(name):
    t = s1('cam', 'shot', '--eye', 58, 7, 52, '--target', 44, 4, 31, '--hud', 'hide', '--sight', 'off', '--settle', 20)
    f = re.findall(r'[A-Z]:[^"\n]+?\.png', t.replace('\\\\', '\\'))
    if f: Image.open(f[-1]).convert('RGB').resize((1280, 720)).save(ROOT / 'shots' / f'options_{name}.png')
    else: print('no picture', name, t[-200:])


def turn(names, state):
    before = len(log())
    for n in names: s1('run', f'wc option {n} {state}')
    time.sleep(22)
    return log()[before:]


def parts(text):
    lines = re.findall(r'Winter begins: ([^\n]*)', text)
    return [p.strip() for p in lines[-1].split(';')[0].split(',')] if lines else []


def gifts():
    return re.findall(r'(\d+) parcel\(s\) for (\d+) gift', s1('run', 'wc tree'))


s1('tp', 52, 1.2, 44)
s1('time', '1630')
time.sleep(6)
picture('on')
had = gifts()
off = turn(NAMES, 'off')
left = parts(off)
check('only the wanted parts start', left and not set(PARTS) & set(left) and {'snow', 'snowballs', 'steps'} <= set(left), left)
for q in QUESTS: check(f'the page of {q} leaves the journal', bool(re.search(f"{q}' is cancelled", off)))
check('no errors', not re.findall(r'\[White_Christmas\] [^\n]*(?:failed|Exception)|\[ERROR\] \[White', off), re.findall(r'\[ERROR\][^\n]*', off)[:2])
picture('off')
again = turn(NAMES, 'on')
back = parts(again)
check('all parts are back', set(PARTS) <= set(back), back)
for q in QUESTS: check(f'the page of {q} is back', bool(re.search(f"{q}' started", again)))
check('the gifts are back', gifts() == had, f'{had} -> {gifts()}')
check('no errors', not re.findall(r'\[ERROR\] \[White', again), re.findall(r'\[ERROR\][^\n]*', again)[:2])
only = turn(('Gifts',), 'off')
check('without gifts the tree stays, its quest goes', 'tree' in parts(only) and 'gifts' not in parts(only) and "Oh Tannenbaum' is cancelled" in only and "Snowball Fight' is cancelled" not in only, parts(only))
turn(('Gifts',), 'on')
picture('again')
s1('cam', 'release')
print('failed:', failed)
sys.exit(failed > 0)

