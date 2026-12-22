"""Pictures of the held ball and of a bursting one, in one sheet each: tests/shots/hand.png and burst.png.
Run with a loaded save: python tests/hand.py <slot> [hand "<wc arms arguments>" ...] [burst]"""
import pathlib
import re
import subprocess
import sys
import time

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
words = sys.argv[2:] or ['hand', '', 'burst']


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def picture():
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', s1('shot').replace('\\\\', '\\'))
    return Image.open(files[-1]).convert('RGB') if files else Image.new('RGB', (1920, 1080))


def sheet(name, pictures, crop=None):
    tiles = [(p.crop(crop) if crop else p).resize((960, 540)) for p in pictures]
    s = Image.new('RGB', (1920, 540 * ((len(tiles) + 1) // 2)))
    for i, t in enumerate(tiles): s.paste(t, (960 * (i % 2), 540 * (i // 2)))
    s.save(ROOT / 'shots' / f'{name}.png')
    print('wrote', name, len(tiles))


s1('run', 'time 1200')
s1('tp', 60, 1.5, 14)
time.sleep(4)
if 'hand' in words:
    end = words.index('burst') if 'burst' in words else len(words)
    if 'nothing' in s1('run', 'wc hands'): s1('run', 'wc hands scoop')
    time.sleep(1.5)
    pictures = []
    for a in words[words.index('hand') + 1:end] or ['']:
        print(re.findall(r'arms active[^\n]*', s1('run', 'wc arms ' + a)))
        time.sleep(0.5)
        pictures.append(picture())
    sheet('hand', pictures)
if 'burst' in words:
    pictures = []
    # The game reads numbers in the language of the system, here with a comma.
    s1('run', 'settimescale 0,05')
    for kind in ('', ' yellow'):
        s1('run', 'wc burst 2.5' + kind)
        for _ in range(3):
            pictures.append(picture())
            time.sleep(1.2)
        s1('run', 'settimescale 1')
        time.sleep(2.5)
        s1('run', 'settimescale 0,05')
    s1('run', 'settimescale 1')
    sheet('burst', pictures, (480, 270, 1440, 810))
