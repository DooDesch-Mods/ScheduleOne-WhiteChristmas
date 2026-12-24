"""Frame times and per-part cost, with and without winter. Needs a Debug build, Snitch and a loaded save.
Run: session.ps1 -Full -Check tests/perf.py, or python -I tests/perf.py [slot]. PERF_LABEL names the run,
PERF_PHASES (space separated) picks the phases. Numbers go to tests/shots/perf_<label>.txt."""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else os.environ['S1_SLOT']
LABEL = os.environ.get('PERF_LABEL', 'run')
PHASES = os.environ.get('PERF_PHASES', '').split() or ['ab', 'old', 'winter', 'storm', 'walk', 'summer']
SPOT = (38, 1.5, 22)
ROUTE = [(38, 1.5, 22), (80, 1.5, 22), (80, 1.5, -40), (20, 1.5, -60), (-40, 1.5, -20), (-20, 1.5, 40)]
out = []


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return (p.stdout + p.stderr).strip()


def say(text):
    print(text, flush=True)
    out.append(text)


def run(command): return s1('run', command)


def fresh():
    s1('lean', 'off')
    run('wc cost')
    run('snitch stop')
    run('snitch start')
    time.sleep(5)


def measure(name, seconds=15):
    fresh()
    say(f'== {name}: frames ' + ' '.join(s1('frames', seconds).split()))
    for command in ('wc cost', 'snitch sections', 'snitch unattributed', 'snitch garbage'):
        say(run(command))


def walk():
    fresh()
    worst = []
    for x, y, z in ROUTE:
        s1('tp', x, y, z)
        data = s1('frames', 4)
        worst.append(data)
    say('== walk: ' + ' | '.join(' '.join(w.split()) for w in worst))
    for command in ('wc cost', 'snitch sections', 'snitch unattributed', 'snitch garbage'):
        say(run(command))


s1('time', 1200)
s1('tp', *SPOT)
s1('lean', 'off')
run('snitch start')
time.sleep(45)
say(run('wc snow'))
say(s1('render'))
for phase in PHASES:
    if phase == 'summer':
        run('wc winter off'); time.sleep(20); measure('summer'); run('wc winter on'); time.sleep(45)
    elif phase == 'winter':
        measure('winter')
    elif phase == 'old':
        run('wc old on'); time.sleep(3); measure('winter, paths as in 1.1.0'); run('wc old off')
    elif phase == 'storm':
        for mode in ('on', 'off'):
            run('wc old ' + mode)
            run('wc storm 20'); time.sleep(3)
            measure(f'a change reported twice a second, old {mode}', 12)
            say(run('wc snow'))
            time.sleep(12)
        run('wc old off')
    elif phase == 'noshake':
        run('wc loose off'); run('wc follow off'); time.sleep(3); measure('winter without shake and follow')
        run('wc loose on'); run('wc follow on')
    elif phase == 'ab':
        for turn in range(3):
            s1('lean', 'off')
            say(f'== turn {turn} full: ' + ' '.join(s1('frames', 8).split()))
            run('wc hide =tile'); run('wc hide =WhiteChristmas coat'); time.sleep(2)
            say(f'== turn {turn} bare: ' + ' '.join(s1('frames', 8).split()))
            run('wc hide =tile show'); run('wc hide =WhiteChristmas coat show'); time.sleep(2)
    elif phase == 'bare':
        run('wc hide =tile'); run('wc hide =WhiteChristmas coat'); time.sleep(3)
        measure('winter with no second draw of the snow')
        run('wc hide =tile show'); run('wc hide =WhiteChristmas coat show')
    elif phase == 'notiles':
        run('wc hide =tile'); time.sleep(3); measure('winter without snow tiles'); run('wc hide =tile show')
    elif phase == 'nocoats':
        run('wc hide =WhiteChristmas coat'); time.sleep(3); measure('winter without coats'); run('wc hide =WhiteChristmas coat show')
    elif phase == 'walk':
        walk()
    elif phase == 'balls':
        # Same spot and view each time: nothing, balls at rest, a snowman, and a giant ball in the hands.
        run('wc face 90 -8'); time.sleep(2)
        for turn in range(2):
            s1('lean', 'off')
            run('wc clearballs'); time.sleep(4)
            measure(f'turn {turn}, no ball', 10)
            for i in range(20):
                run(f'wc roll {0.08 + i * 0.03:.2f} {4 + i % 5 * 1.6} 0 {(i // 5 - 1.5) * 2.2}')
            time.sleep(4)
            measure(f'turn {turn}, 20 balls at rest', 10)
            run('wc clearballs'); time.sleep(4)
            for r, m in ((0.55, 5), (0.4, 6.2)):
                run(f'wc roll {r} {m}')
            time.sleep(2.5); run('wc roll 0.29 4'); time.sleep(6)
            measure(f'turn {turn}, a snowman', 10)
            run('wc clearballs'); time.sleep(4)
            run('wc roll 3 4'); time.sleep(1)
            run('wc walk 110 22 1.6'); time.sleep(2)
            fresh()
            say(f'== turn {turn}, pushing a ball of 6 m: frames ' + ' '.join(s1('frames', 7).split()))
            for command in ('wc cost', 'snitch sections', 'snitch garbage', 'wc balls'):
                say(run(command))
            run('wc walk off'); run('wc clearballs'); s1('tp', *SPOT); time.sleep(3); run('wc face 90 -8')
    else:
        say(f'unknown phase {phase}')
say(run('wc snow'))
log = (ROOT.parent.parent / f'_{SLOT.replace("mptest", "MPTest")}' / 'Schedule I' / 'MelonLoader' / 'Latest.log').read_text(encoding='utf8', errors='replace')
rebuilds = [l for l in log.splitlines() if 'looked through the map again' in l or 'stutter' in l]
say(f'== {len(rebuilds)} rebuild or stutter lines')
for line in rebuilds[-40:]:
    say(line)
(ROOT / 'shots').mkdir(exist_ok=True)
(ROOT / 'shots' / f'perf_{LABEL}.txt').write_text('\n'.join(out), encoding='utf8')
