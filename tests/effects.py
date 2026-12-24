"""Films how the fireworks look and feel. Start the slot with -Full and a loaded save:
python -I tests/effects.py <slot> [rocket|garage|winter|snow|sound|breath|looks|sparkler|komodo|santa|others|frames], or the name of one firework
Writes clips with sound to tests/shots/film/ and pictures to tests/shots/fx_*.png. Prints PASS or FAIL for each check."""
import math
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
TOOLS = ROOT.parent.parent / 'Workspace' / 'tools'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest'
ONLY = sys.argv[2:]
SHOTS = ROOT / 'shots'
(SHOTS / 'film').mkdir(parents=True, exist_ok=True)
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(TOOLS / 'bridge' / 's1.py'), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def wc(words): return s1('run', 'wc ' + words)


def check(name, ok, evidence=''):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[-300:], flush=True)


def keep(output, name):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', output.replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], SHOTS / f'fx_{name}.png')
    else: print('no picture', name, output[-200:])


def shot(name, eye, target, fov=60):
    keep(s1('cam', 'shot', '--eye', *eye, '--target', *target, '--fov', fov, '--sight', 'off', '--hud', 'hide'), name)


def camera(eye, target, fov): return f"!cam set --eye {' '.join(map(str, eye))} --target {' '.join(map(str, target))} --fov {fov} --sight off --hud hide"


def film(name, seconds, step, pre, at):
    words = [sys.executable, str(TOOLS / 'film' / 'film.py'), '--slot', SLOT, '--out', str(SHOTS / 'film'), '--name', name, '--seconds', str(seconds), '--step', str(step)]
    for p in pre: words += ['--pre', p]
    for second, p in at: words += ['--at', str(second), p]
    p = subprocess.run(words, capture_output=True, text=True, encoding='utf8', errors='replace')
    said = p.stdout + p.stderr
    check(f'clip {name}', p.returncode == 0 and not re.search(r'peak 0[.,]000\b', said), said[-200:])


def wants(part): return not ONLY or part in ONLY


def ready(ware, clock):
    s1('time', clock)
    s1('cam', 'release')
    s1('tp', 20, 1.5, 40, '--yaw', 90)
    s1('run', 'clearinventory')
    s1('run', f'give {ware} 1')
    time.sleep(0.8)
    wc('hold ' + ware)
    time.sleep(1)


s1('run', 'setpoliceignoreplayers true')

if wants('rocket'):
    for name, clock, look in (('rocket_day', '1300', 'Peony'), ('rocket_night', '2230', 'Peony')):
        ready('wc_rocket', clock)
        wc('look ' + look)
        keep(s1('shot'), name + '_preview')
        close = camera([20.9, 1.2, 38.9], [22.4, 0.55, 40], 55)
        wide = camera([3.6, 8, -20], [22, 40, 40], 78)
        film(name, 12, 0.75, [close], [(1.2, 'wc light'), (3.75, wide)])
        s1('cam', 'release')
        log = s1('log', '-n', 60)
        check(name + ': was lit', 'lights wc_rocket' in log, log)
    wc('look')

if wants('looks'):
    for clock, when in (('1300', 'day'), ('2230', 'night')):
        s1('time', clock)
        s1('run', 'clearinventory')
        s1('tp', 20, 1.5, 40, '--yaw', 90)
        time.sleep(1)
        for look, age in (('Peony', 0.8), ('Peony', 2.2), ('Ring', 0.9), ('Palm', 1.3), ('Willow', 2.6), ('Crackle', 1.5), ('Heart', 1.2), ('Year', 1.4)):
            wc(f'shell hold {age}')
            wc(f'shell {look} 30 85 62')
            time.sleep(age + 0.5)
            shot(f'{when}_{look.lower()}_{age}', [20, 3, 40], [100, 62, 40], 60)
            wc('shell hold')
            wc('show off')

if wants('garage'):
    s1('time', '1300')
    s1('tp', -4, 4.6, 80, '--yaw', 0)
    time.sleep(9)
    for name, eye, target in (('girders', [-5, 2.4, 85.4], [-17, 9.8, 80]), ('girders2', [-6, 2.6, 85.4], [-16, 9.8, 88]), ('deck', [-11.5, 6, 77], [-3, 4, 86]), ('deck2', [4.5, 6, 87], [-6, 4, 84]),
                              ('ramp', [1.5, 5.8, 85.5], [-7, 3, 85.5]), ('wall', [-3, 5.6, 85.5], [-4, 3.6, 87.9]), ('wall2', [-9.5, 5.8, 86], [-3, 3.5, 87.7])):
        shot('garage_' + name, eye, target, 65)
    s1('cam', 'release')

if wants('winter'):
    s1('time', '1300')
    s1('tp', 20, 1.5, 40, '--yaw', 90)
    s1('run', 'clearinventory')
    out = wc('option Christmas off')
    check('snow only: the switch is known', 'switched off: Christmas' in out, out)
    time.sleep(12)
    keep(s1('shot'), 'winter_only')
    out = wc('hats') + wc('tree') + wc('santa')
    print(out[:900])
    wc('option WinterFog on')
    time.sleep(16)
    for clock in ('1300', '2230'):
        s1('time', clock)
        time.sleep(4)
        keep(s1('shot'), 'winter_fog_' + clock)
    wc('option WinterFog off')
    wc('option Christmas on')
    time.sleep(14)
    s1('time', '1300')
    time.sleep(2)
    keep(s1('shot'), 'winter_back')

if wants('snow'):
    # The same views by day and by night: ground close by, prints, a long street, roofs and a wall.
    s1('run', 'clearinventory')
    for clock in ('1000', '2230'):
        s1('time', clock)
        s1('tp', 20, 1.5, 40, '--yaw', 90)
        time.sleep(14)
        for name, eye, target, fov in (('ground', [20, 0.9, 40], [26, 0.2, 42], 60), ('prints', [21, 1.7, 38], [22.5, 0.1, 40], 50), ('square', [14, 4, 30], [40, 0, 50], 65),
                                       ('street', [-4, 2.2, 62], [-4, 0, 20], 60), ('roofs', [3.6, 14, -20], [30, 2, 40], 70)):
            shot(f'snow_{name}_{clock}', eye, target, fov)
    s1('cam', 'release')

def heard(seconds, sound=''):
    wc(f'hear {seconds} {sound}'.strip())
    time.sleep(seconds + 1.5)
    lines = re.findall(rf'heard {seconds}: ([\d. ]+)', s1('log', '-n', 80))
    return [float(v) for v in lines[-1].split()] if lines else []


if wants('sound'):
    # Read inside the game: how much quieter a sound is further away, the volume setting of the steps, and the fountain to its end.
    s1('run', 'clearinventory')
    s1('time', '2230')
    s1('tp', 20, 1.5, 40, '--yaw', 90)
    time.sleep(8)
    still = max(heard(3) or [0])
    print('SOUND quiet', still, flush=True)
    for name, reach, near in (('boom1', 500, 0), ('launch', 260, 7)):
        loud = []
        for metres in (2, 24, 80):
            loud.append(max(heard(2, f'{name} {metres} {reach} {near}') or [0]))
        check(f'{name} is quieter further away', loud[0] > loud[1] > loud[2], loud)
    loud = {}
    for volume in (1, 0.5, 0):
        wc(f'steps {volume}')
        for metres in (2, 10):
            best = []
            for _ in range(5):
                best.append(max(heard(1, f'crunch {metres}') or [0]))
            loud[volume, metres] = sorted(best)[2]
    wc('steps 1')
    check('a step is quieter further away', loud[1, 2] > loud[1, 10], loud)
    check('the volume of the steps follows the setting', loud[1, 2] > loud[0.5, 2] > loud[0, 2], loud)
    ready('wc_fountain', '2230')
    wc('light')
    burn = heard(24)
    check('the fountain is heard all the time', len(burn) == 24 and min(burn[4:20]) > still * 1.5, burn)

if wants('breath'):
    s1('run', 'clearinventory')
    faces = 0
    for clock in ('1000', '2230'):
        s1('time', clock)
        s1('tp', 20, 1.5, 40, '--yaw', 90)
        time.sleep(8)
        # Your own, seen by the camera of the game: standing still, a little after it leaves the mouth.
        wc('breathe')
        for part in range(3): keep(s1('shot'), f'breath_own{part}_{clock}')
        for turn in range(5):
            face = re.search(r'face ([-\d.]+) ([-\d.]+) ([-\d.]+) looks ([-\d.]+) ([-\d.]+)', wc('breathe'))
            if not face:
                wc('atme')
                time.sleep(4)
                continue
            faces += 1
            x, y, z, fx, fz = map(float, face.groups())
            # From the side and a little ahead of them, so the cloud stands beside the face.
            shot(f'breath_{turn}_{clock}', [x + fx * 0.5 + fz * 1.7, y + 0.05, z + fz * 0.5 - fx * 1.7], [x + fx * 0.35, y, z + fz * 0.35], 45)
            time.sleep(2)
        s1('cam', 'release')
    check('people breathe near the camera', faces > 0, faces)

if wants('sparkler'):
    ready('wc_sparkler', '2230')
    out = wc('light')
    lit = time.time()
    turns = [(0.6 + i * 0.35, f'!tp 20 1.5 40 --yaw {90 + 14 * math.sin(i * 1.3):.0f}') for i in range(8)]
    film('sparkler', 5, 0.32, [], turns)
    for at in (9, 16, 23):
        time.sleep(max(0, lit + at - time.time()))
        keep(s1('shot'), f'sparkler_{at}')
    time.sleep(max(0, lit + 28 - time.time()))
    ready('wc_sparkler', '2230')
    wc('light')
    wc('outside')
    time.sleep(2)
    shot('sparkler_outside', [22.2, 1.6, 41], [20, 1.1, 40], 50)
    shot('sparkler_hand', [21.1, 1.5, 40.6], [20.2, 1.15, 40], 40)
    wc('outside')
    s1('cam', 'release')

if wants('komodo'):
    ready('wc_komodo', '2230')
    film('komodo', 34, 2.1, [], [(0.5, 'wc light'), (1.5, 'wc blind up')])
    out = s1('log', '-n', 200)
    check('komodo: the eyes go wild and come back', 'the eyes go wild' in out and 'back to normal' in out, [l for l in out.splitlines() if 'komodo' in l])
    keep(s1('shot'), 'komodo_after')
    # The clip takes longer than they stumble, so the lasting looks are already there.
    wc('blind sober')
    time.sleep(5)
    looks = {}
    for clock in ('2230', '1200'):
        s1('time', clock)
        time.sleep(1.5)
        for kind in ('Burning', 'Electric', 'Huge', 'Pinned', 'Crossed', 'Blank', 'Rainbow'):
            # Asked anew for each picture: they keep walking.
            at = re.search(kind + r' ([-\d.]+) ([-\d.]+) ([-\d.]+) (\d+)', wc('blind eyes'))
            if not at: continue
            looks[kind] = True
            x, y, z, turn = map(float, at.groups())
            a = math.radians(turn)
            shot(f'eyes_{kind}_{clock}', [x + math.sin(a) * 0.75, y + 0.04, z + math.cos(a) * 0.75], [x, y, z], 38)
    s1('cam', 'release')
    check('komodo: people have strange eyes', len(looks) >= 4, list(looks))
    wc('blind pass')

if wants('santa'):
    s1('time', '2230')
    s1('run', 'clearinventory')
    # In the middle of the houses, where the roofs used to lift him out of reach.
    s1('tp', 20, 1.5, 85, '--yaw', 90)
    wc('santa now')
    near, seen, start = 0, 0, time.time()
    while time.time() - start < 110:
        at = re.findall(r'sleigh at \(([-\d.]+), ([-\d.]+), ([-\d.]+)\)', wc('santa'))
        if at:
            x, y, z = map(float, at[-1])
            seen += 1
            near += math.dist((x, y, z), (20, 1.5, 85)) < 20
        time.sleep(0.25)
    log = [l for l in s1('log', '-n', 900).splitlines() if 'santa: passes' in l]
    share = near / max(1, seen)
    check('santa: comes within 20 m for a good part of the time', share > 0.12, f'{share:.0%} of {seen} looks; ' + ' | '.join(l.split('santa: ')[1] for l in log))
    wc('santa off')

# Seconds of film, then second and view of each camera. The first view stands before it is lit, and the game aims
# along it, so it has to look at the ground close by.
CLOSE = ([20.7, 1.3, 38.7], [22.4, 0.7, 40], 58)
YARD = ([10, 5, 28], [22.4, 7, 40], 75)
ROOFS = ([3.6, 8, -20], [22, 32, 40], 78)
SEEN = {
    'battery': (34, 0.5, [(0, CLOSE), (6.5, ROOFS)]),
    'fountain': (29, 0.6, [(0, CLOSE), (5, YARD)]),
    'candle': (18, 0.4, [(0, CLOSE), (6, ROOFS)]),
    'spinner': (13, 0.3, [(0, CLOSE)]),
    'cracker': (10, 0.3, [(0, CLOSE)]),
    'm320': (9, 0.2, [(0, CLOSE), (1.6, YARD)]),
    'orb': (12, 0.25, [(0, CLOSE), (5.6, ROOFS)]),
    'dragon': (22, 0.4, [(0, CLOSE), (4.4, ROOFS)]),
    'crate': (52, 0.8, [(0, CLOSE), (7, ROOFS)]),
}
for name, (seconds, step, views) in SEEN.items():
    if not (wants('others') or name in ONLY): continue
    ready('wc_' + name, '2230')
    film(name, seconds, step, [camera(*views[0][1])], [(1.0, 'wc light')] + [(at, camera(*view)) for at, view in views[1:]])
    s1('cam', 'release')
    log = s1('log', '-n', 80)
    check(f'{name}: was lit', f'lights wc_{name}' in log or f'wc_{name} stands' in s1('log', '-n', 400), log[-120:])
    time.sleep(4)

if wants('frames'):
    # Run it while no other game is open; its numbers are only worth something then.
    s1('run', 'clearinventory')
    for spot, x, z, yaw in (('square', 20, 40, 90), ('street', -4, 60, 180)):
        for clock in ('1300', '2230'):
            for winter in ('off', 'on'):
                wc('winter ' + winter)
                s1('time', clock)
                s1('tp', x, 1.5, z, '--yaw', yaw)
                time.sleep(25 if winter == 'on' else 8)
                wc('cost')
                print('FRAMES', spot, clock, 'winter', winter, ' '.join(s1('frames', 8).split()))
                if winter == 'on': print(wc('cost')[:700])
    wc('winter auto')
if wants('frames') or 'cost' in ONLY:
    ready('wc_rocket', '2230')
    wc('cost')
    print('FRAMES preview', ' '.join(s1('frames', 6).split()))
    print(wc('cost')[:300])
    wc('light')
    time.sleep(2.5)
    print('FRAMES rocket', ' '.join(s1('frames', 6).split()))
    wc('show party')
    time.sleep(6)
    print('FRAMES new year show', ' '.join(s1('frames', 15).split()))
    print(wc('cost')[:500])
    wc('show off')
    wc('winter auto')

log = s1('log', '-n', 6000)
bad = [l for l in log.splitlines() if re.search(r'White.Christmas.*(failed|ERROR|Exception|cannot be played|goes out early)', l)]
check('no errors', not bad, bad[-3:])
print(f'{failed} failed')
sys.exit(1 if failed else 0)
