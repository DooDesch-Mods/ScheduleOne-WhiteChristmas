"""Pictures of the held ball, of a sniff and of snow that sticks to a wall: tests/shots/juice.png.
Run with a loaded save: python tests/juice.py <slot> ["<wc arms arguments>" ...]"""
import pathlib
import re
import subprocess
import sys
import time

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def picture(*args):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1(*(args or ('shot',))).replace('\\\\', '\\'))
    return Image.open(files[-1]).convert('RGB') if files else Image.new('RGB', (1920, 1080), 'red')


def sheet(name, pictures):
    s = Image.new('RGB', (1920, 540 * ((len(pictures) + 1) // 2)))
    for i, p in enumerate(pictures): s.paste(p.resize((960, 540)), (960 * (i % 2), 540 * (i // 2)))
    s.save(ROOT / 'shots' / f'{name}.png')
    print('wrote', name, len(pictures))


s1('run', 'time 1200')
s1('tp', 60, 1.5, 14)
time.sleep(3)
s1('run', 'wc hands scoop')
time.sleep(1.5)
hands = []
for a in sys.argv[2:] or ['']:
    s1('run', 'wc arms ' + a)
    time.sleep(0.4)
    hands.append(picture())
sheet('juice_hand', hands)

# The game reads numbers in the language of the system, here with a comma.
s1('run', 'settimescale 0,1')
s1('run', 'wc hands sniff')
sniff = [picture() for _ in range(16)]
s1('run', 'settimescale 1')
sheet('juice_sniff', sniff)

walls = []
s1('run', 'clearinventory')
s1('tp', -30, 1.5, 60)
time.sleep(2)
for kind in ('', ' yellow'):
    said = s1('run', 'wc splat' + kind)
    m = re.search(r'at (\S+) (\S+) (\S+) facing (\S+) (\S+) (\S+)', said)
    print(said.strip()[:160])
    if not m: continue
    x, y, z, nx, ny, nz = map(float, m.groups())
    time.sleep(0.5)
    for d, side in ((0.7, 0.35), (2.2, 0.8)):
        walls.append(picture('cam', 'shot', '--eye', x + nx * d + nz * side, y + 0.12, z + nz * d - nx * side, '--target', x, y, z, '--hud', 'hide', '--sight', 'off', '--settle', 10))
time.sleep(5)
if walls: walls.append(picture('cam', 'shot', '--eye', x + nx * 0.9, y, z + nz * 0.9, '--target', x, y - 0.1, z, '--hud', 'hide', '--sight', 'off', '--settle', 10))
sheet('juice_wall', walls)
