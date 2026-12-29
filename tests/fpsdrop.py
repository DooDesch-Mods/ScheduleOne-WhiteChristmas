"""Frame times at the town square with winter, without it, and with one part of it off at a time.
Needs a Debug build, Snitch and a loaded save.
Run: session.ps1 -Full -Mods Snitch -Check tests/fpsdrop.py, or python -I tests/fpsdrop.py <slot>. Numbers go to tests/shots/fpsdrop.txt."""
import os
import pathlib
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT.parents[1] / 'Workspace' / 'tools' / 'bridge'))
import s1  # noqa: E402
import subprocess  # noqa: E402

SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ['S1_SLOT']
SPOT = (38, 1.5, 22)
game = s1.Game(SLOT)
(ROOT / 'shots').mkdir(exist_ok=True)
OUT = (ROOT / 'shots' / 'fpsdrop.txt').open('w', encoding='utf8')


def cli(*args):
    p = subprocess.run([sys.executable, '-I', s1.__file__, '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return (p.stdout + p.stderr).strip()


def say(text):
    print(text, flush=True)
    OUT.write(text + '\n')
    OUT.flush()


def run(command): return cli('run', command)


def view():
    # A click into the window turns the view, so every measurement sets it anew.
    cli('tp', *SPOT)
    run('wc face 90 -8')


def measure(name):
    view()
    time.sleep(2)
    run('wc cost')
    run('snitch stop')
    run('snitch start')
    time.sleep(3)
    say(f'== {name}: frames ' + ' '.join(cli('frames', 8).split()))
    for command in ('wc cost', 'snitch unattributed'):
        say(run(command))
    say('shot ' + cli('shot'))


intro = run('wc intro')
if 'playing True, active True' in intro:
    sys.exit(f'FAIL the opening is still running, no frame times: {intro}')
cli('time', 1200)
cli('tp', *SPOT)
say(run('wc face 90 -8'))
say(run('wc scale 1'))
say(cli('render'))
run('snitch start')
time.sleep(8)
say(run('wc snow'))

measure('winter')
game.console('wc bench 2560 8', wait=0)
end = time.time() + 45
while time.time() < end:
    line = next((l for l in cli('log', '-n', 60).splitlines() if '[wc] bench' in l), None)
    if line:
        break
    time.sleep(2)
say(line or 'bench: no answer')


def without(name, *parts):
    for part in parts:
        say(run(f'wc hide {part}'))
    time.sleep(5)
    measure(name)
    for part in parts:
        say(run(f'wc hide {part} show'))


without('no coats', '=WhiteChristmas coat')
without('no tiles', '=tile')
time.sleep(5)
measure('winter again')
# The strings are hidden, not switched off: the option would end the winter and begin it anew.
without('no fairy lights', 'WhiteChristmas bulbs', 'WhiteChristmas cables')
say(run('wc winter off'))
time.sleep(30)
measure('winter off')
measure('winter off again')
say(run('wc winter auto'))
