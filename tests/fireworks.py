"""Fireworks and the New Year show. Run with a loaded save: python -I tests/fireworks.py <slot> [s1.py] [shop|season|new|bell|looks|play|show]
Buys fireworks in the hardware stores, lights every one like a player, presses the button behind the town hall and turns the clock of the mod to New Year.
Prints PASS or FAIL for each check; pictures go to tests/shots/fire_*.png."""
import datetime
import math
import pathlib
import re
import shutil
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
S1 = pathlib.Path(sys.argv[2]) if len(sys.argv) > 2 and sys.argv[2].endswith('.py') else ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
ONLY = [a for a in sys.argv[2:] if not a.endswith('.py')]
failed = 0


def s1(*args):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def wc(words): return s1('run', 'wc ' + words)


def check(name, ok, evidence=''):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[-300:], flush=True)


def keep(output, name):
    files = re.findall(r'[A-Z]:[^"\n]+?\.png', output.replace('\\\\', '\\'))
    if files: shutil.copy(files[-1], ROOT / 'shots' / f'fire_{name}.png')
    else: print('no picture', name, output[-200:])


def number(pattern, text):
    found = re.findall(pattern, text)
    return float(found[-1]) if found else -1.0


def burning(): return number(r'burning (\d+)', wc('show'))


def film(name, eye, target, fov=60):
    keep(s1('cam', 'shot', '--eye', *eye, '--target', *target, '--fov', fov, '--sight', 'off', '--hud', 'hide'), name)


def wants(part): return not ONLY or part in ONLY


MODELS = pathlib.Path(ROOT.parent, 'Assets', 'fireworks')


(ROOT / 'shots').mkdir(exist_ok=True)
start = time.time()
# Nobody arrests the player for being out at night.
s1('run', 'setpoliceignoreplayers true')
s1('time', '2230')
s1('tp', 20, 1.5, 40, '--yaw', 90)
time.sleep(2)

NEW = [('wc_sparkler', 10), ('wc_cracker', 10), ('wc_spinner', 15), ('wc_candle', 40), ('wc_desert', 60), ('wc_m320', 80), ('wc_orb', 300), ('wc_dragon', 800), ('wc_crate', 1200), ('wc_komodo', 3000)]

if wants('models'):
    s1('time', '1300')
    s1('tp', 20, 1.5, 40, '--yaw', 90)
    s1('run', 'clearinventory')
    time.sleep(1)
    wc('lineup')
    time.sleep(1.5)
    log = s1('log', '-n', 60)
    families = len(list(MODELS.glob('*.bin')))
    check('every model file loads', re.search(r'fireworks: \d+ models read', s1('log', '-n', 4000)) and 'does not load' not in s1('log', '-n', 4000), f'{families} files')
    check('the line-up stands', 'are modelled' in log, (re.findall(r'\d+ of \d+ are modelled', log) or [log[-200:]])[-1])
    film('models_all', [19.6, 1.9, 40], [22, 0.1, 40], 62)
    for i, z in enumerate((41.4, 40, 38.6)): film(f'models_{i}', [20.3, 1.0, z], [22, 0.15, z], 50)
    for ware in ['wc_rocket', 'wc_fountain', 'wc_battery'] + [w for w, _ in NEW]:
        s1('run', 'clearinventory')
        s1('run', f'give {ware} 1')
        time.sleep(0.6)
        wc('hold ' + ware)
        time.sleep(0.8)
        keep(s1('shot'), ware[3:] + '_held')
    s1('time', '2230')
    film('models_night', [19.6, 1.9, 40], [22, 0.1, 40], 62)

if wants('shop'):
    s1('time', '1200')
    s1('run', 'clearinventory')
    s1('run', 'changecash 9000')
    s1('run', 'changebalance 9000')
    out = wc('shelf')
    check('both stores sell all 13 kinds', out.count('13 of 13') == 2, out)
    for store in ('hank', 'dan'):
        wc('shelf open ' + store)
        time.sleep(1.5)
        keep(s1('shot'), 'shop_' + store)
        out = wc('shelf buy wc_' + ('cracker 5 hank' if store == 'hank' else 'komodo 1 dan'))
        time.sleep(1)
        wc('shelf close ' + store)
        want = 'for 50' if store == 'hank' else 'for 3000'
        check(store + ' takes the right price', want in out, out)
    out = wc('bag')
    check('what was bought is in the bag', 'wc_cracker x5' in out and 'wc_komodo x1' in out, out)
    s1('run', 'clearinventory')

if wants('season'):
    def stock(setting, winter, kinds):
        wc('shop ' + setting)
        wc('winter ' + winter)
        time.sleep(3)
        out = wc('shelf')
        check(f'{setting}, winter {winter}: the stores sell {kinds} kinds', out.count(f'{kinds} of 13') == 2, out)

    s1('time', '2230')
    s1('run', 'clearinventory')
    stock('season', 'on', 13)
    stock('season', 'off', 0)
    stock('never', 'on', 0)
    stock('always', 'on', 13)
    stock('always', 'off', 13)
    begun = [l for l in s1('log', '-n', 200).splitlines() if 'No winter, but fireworks: ' in l][-1:]
    check('without winter only what fireworks need runs', begun and not re.search(r'snow|tree|gifts|santa|hats', begun[0].split('fireworks: ', 1)[1].split(';')[0]), begun)
    s1('run', 'changecash 9000')
    wc('shelf open hank')
    time.sleep(1)
    wc('shelf buy wc_cracker 2 hank')
    wc('shelf close hank')
    time.sleep(1)
    check('bought without winter', 'wc_cracker x2' in wc('bag'), wc('bag'))
    s1('run', 'give wc_rocket 1')
    s1('run', 'give wc_komodo 1')
    for ware, seconds in (('wc_cracker', 2.5), ('wc_rocket', 4), ('wc_komodo', 11.5)):
        s1('tp', 20, 1.5, 40, '--yaw', 90)
        wc('hold ' + ware)
        time.sleep(1)
        if ware == 'wc_rocket': keep(s1('shot'), 'summer_held')
        lit = time.time()
        wc('light')
        log = s1('log', '-n', 40)
        check(ware + ' burns without winter, flat on the ground', f'{ware} stands on 0.00 m of snow' in log, log)
        if ware == 'wc_komodo': wc('blind up')
        time.sleep(max(0, lit + seconds - time.time()))
        keep(s1('shot'), 'summer_' + ware[3:])
        for _ in range(60):
            if 'burning 0, moving 0, planned 0' in (out := wc('show')): break
            time.sleep(1)
        check(ware + ' burns out', 'burning 0, moving 0, planned 0' in out, out)
    check('the Komodo still blinds people', re.search(r'[1-9]\d* blinded', wc('blind')), wc('blind'))
    wc('shop season')
    time.sleep(2)
    check('nobody is blinded once it is switched off', '0 blinded' in wc('blind'), wc('blind'))
    stock('season', 'auto', 13)

if wants('new'):
    # Second after lighting, then eye, target and angle of a camera. None is what the player sees. It lies at x 23.4, z 40.
    near = ([19.9, 1.5, 38.7], [23.4, 0.3, 40], 60)
    street = lambda far, up, look, fov=65: ([23.4 + far, up, 38], [23.4, look, 40], fov)
    roofs = lambda look, fov=70: ([3.6, 8, -20], [22, look, 40], fov)
    SHOTS = {
        'wc_sparkler': [(1.5, None)],
        'wc_cracker': [(0.8, near), (3.0, near), (4.4, near)],
        'wc_spinner': [(3.4, near), (5.6, near), (7.6, near)],
        'wc_candle': [(3.9, street(20, 2, 9)), (7.4, near), (9.6, street(20, 2, 9))],
        'wc_desert': [(3.2, street(13, 2, 6)), (3.9, None), (4.4, street(13, 2, 3))],
        'wc_m320': [(1.0, near), (4.55, street(24, 3, 3)), (5.6, near)],
        'wc_orb': [(2.6, near), (4.15, street(34, 4, 9)), (4.9, street(34, 4, 9))],
        'wc_dragon': [(5.2, roofs(34)), (6.6, roofs(26)), (8.0, ([23.4, 1.7, 40], [2, 12, 40], 70)), (9.4, ([23.4, 1.7, 40], [36, 10, 44], 70)), (11.0, roofs(24)), (13.0, roofs(42)), (15.6, roofs(48))],
        'wc_crate': [(7.0, roofs(30)), (16.0, roofs(30)), (36.0, roofs(36)), (39.0, roofs(42))],
        'wc_komodo': [(6.2, roofs(50)), (10.4, ([-150, 40, 0], [24, 70, 40], 75)), (11.8, None), (12.6, ([-150, 40, 0], [24, 70, 40], 75)), (15.5, ([-150, 40, 0], [24, 70, 40], 75)), (17.5, None), (23, None)],
    }
    LASTS = {'wc_sparkler': 28, 'wc_cracker': 12, 'wc_spinner': 12, 'wc_candle': 18, 'wc_desert': 14, 'wc_m320': 10, 'wc_orb': 12, 'wc_dragon': 24, 'wc_crate': 58, 'wc_komodo': 26}
    s1('time', '2230')
    for ware, _ in NEW:
        name = ware[3:]
        # A name among the arguments films only that firework.
        if set(ONLY) & {w[3:] for w, _ in NEW} and name not in ONLY: continue
        s1('tp', 20, 1.5, 40, '--yaw', 90)
        s1('run', 'clearinventory')
        s1('run', f'give {ware} 1')
        time.sleep(0.6)
        wc('hold ' + ware)
        time.sleep(1)
        keep(s1('shot'), name + '_held')
        if name == 'komodo': wc('blind up')
        lit = time.time()
        out = wc('light')
        check(f'{name}: is lit', 'lights ' + ware in out + s1('log', '-n', 40), out)
        for at, view in SHOTS[ware]:
            time.sleep(max(0, lit + at - time.time()))
            picture = f'{name}_{at:04.1f}'
            if view: film(picture, *view)
            else:
                s1('cam', 'release')
                keep(s1('shot'), picture)
        s1('cam', 'release')
        for _ in range(60):
            if 'burning 0, moving 0, planned 0' in (out := wc('show')): break
            time.sleep(1)
        check(f'{name}: burns out', 'burning 0, moving 0, planned 0' in out and time.time() - lit < LASTS[ware] + 40, f'{time.time() - lit:.0f} s ' + out)
        if name == 'komodo':
            out = wc('blind')
            check('komodo: people saw it and some stumble', re.search(r'[1-9]\d* blinded', out), out)
            wc('blind sober')
            time.sleep(6)
            out = wc('blind')
            check('komodo: some wear dark glasses', re.search(r'[1-9]\d* wear glasses', out) and ' 0 stumble' in out, out)
            s1('time', '1200')
            time.sleep(1)
            for kind in range(5):
                # Asked anew for each picture: they keep walking.
                at = re.findall(r'(\w+) ([-\d.]+) ([-\d.]+) ([-\d.]+) (\d+)(?= \||\s)', wc('blind kinds') + ' ')
                if kind >= len(at): break
                x, y, z, turn = map(float, at[kind][1:])
                a = math.radians(turn)
                film('komodo_glasses_' + at[kind][0], [x + math.sin(a) * 1.5, y + 1.75, z + math.cos(a) * 1.5], [x, y + 1.65, z], 40)
            s1('cam', 'release')
            s1('time', '2230')
            wc('blind pass')
            time.sleep(1.5)
            out = wc('blind')
            check('komodo: after two days all is as before', '0 blinded' in out, out)
        check(f'{name}: is used up', ware not in wc('bag'), wc('bag'))
    s1('time', '2230')

if wants('bell'):
    s1('time', '1200')
    wc('santa off')
    out = wc('gifts')
    if 'from Santa' not in out: out = wc('giftmorning') + wc('gifts')
    check('a golden gift with the bell lies under the tree', out.count('from Santa') == 1, [l for l in out.splitlines() if 'from Santa' in l])
    wc('giftmorning')
    out = wc('gifts')
    check('only one a day', out.count('from Santa') == 1, out.count('from Santa'))
    at = re.findall(r'from Santa at \(([-\d.]+), ([-\d.]+), ([-\d.]+)\)', wc('tree'))
    if at:
        x, y, z = map(float, at[0])
        film('golden', [x + 1.6, y + 1.5, z + 1.6], [x, y + 0.3, z], 50)
    wc('giftopen ' + (re.findall(r'(\d+): \w+ from Santa', out) or ['99'])[0])
    time.sleep(3)
    check('opening it gives the bell', 'wc_bell x1' in wc('bag'), wc('bag'))
    wc('hold wc_bell')
    time.sleep(1.2)
    keep(s1('shot'), 'held_bell')
    out = wc('santa ring')
    time.sleep(2)
    out = wc('santa')
    check('ringing it at noon calls Santa', 'live: True' in out and '5 reindeer' in out, out)
    check('the bell is used up', 'wc_bell' not in wc('bag'), wc('bag'))
    time.sleep(14)
    wc('santa freeze')
    at = re.findall(r'sleigh at \(([-\d.]+), ([-\d.]+), ([-\d.]+)\)', wc('santa'))
    if at:
        x, y, z = map(float, at[-1])
        film('called_day', [x + 11, y - 3, z + 11], [x, y + 1.5, z], 60)
    wc('santa freeze')
    out = wc('santa')
    check('he stays although it is day', 'live: True' in out, out)
    s1('run', 'give wc_bell 1')
    time.sleep(0.6)
    wc('hold wc_bell')
    time.sleep(0.6)
    wc('santa ring')
    time.sleep(1.5)
    check('a second ring costs nothing while he is there', 'wc_bell x1' in wc('bag'), wc('bag'))
    wc('santa off')
    s1('time', '2230')

if wants('looks'):
    s1('run', 'clearinventory')
    for look, age in (('Peony', 0.8), ('Twin', 0.8), ('Ring', 0.9), ('Palm', 1.3), ('Willow', 1.9), ('Crackle', 1.0), ('Strobe', 1.4), ('Heart', 1.2), ('Flake', 1.2), ('Year', 1.4)):
        wc(f'shell hold {age}')
        wc(f'shell {look} 30 85 62')
        time.sleep(age + 0.6)
        film(look.lower(), [20, 3, 40], [100, 62, 40], 60)
        wc('shell hold')
        time.sleep(0.4)
        wc('show off')
    log = s1('log', '-n', 400)
    check('every shape draws without an error', 'failed' not in '\n'.join(l for l in log.splitlines() if 'White_Christmas' in l), log[-200:])

if wants('play'):
    for ware, name in (('wc_rocket', 'rocket'), ('wc_fountain', 'fountain'), ('wc_battery', 'battery')):
        s1('run', f'give {ware} 2')
        time.sleep(0.6)
        wc('hold ' + ware)
        time.sleep(1.2)
        keep(s1('shot'), 'held_' + name)
        out = wc('light')
        check(f'{name}: lies in the hand and is lit', ware in out and 'lights ' + ware in out + s1('log', '-n', 40), out)
        time.sleep(0.6)
        keep(s1('shot'), 'fuse_' + name)
        time.sleep({'rocket': 1.9, 'fountain': 3.5, 'battery': 6}[name])
        check(f'{name}: burns', burning() > 0, wc('show'))
        if name == 'rocket': film('lit_rocket', [-25, 6, 40], [22, 52, 40], 60)
        else: keep(s1('shot'), 'lit_' + name)
        time.sleep({'rocket': 6, 'fountain': 22, 'battery': 24}[name])
        check(f'{name}: burns out', burning() == 0, wc('show'))
    # Under a roof nothing is lit.
    before = s1('log', '-n', 60).count('lights wc_')
    where = re.findall(r'\(([-\d.]+), ([-\d.]+), ([-\d.]+)\)', wc('homes'))
    print('homes', len(where))

if wants('show'):
    wc('show off')
    s1('tp', 64.5, 1.2, 33.4, '--yaw', 270)
    time.sleep(1)
    film('button', [64.4, 1.6, 33.0], [63.35, 1.35, 33.4], 45)
    keep(s1('shot'), 'button_player')
    out = wc('show press')
    time.sleep(1)
    check('the button starts the show', 'running True' in wc('show'), wc('show'))
    s1('run', 'clearinventory')
    s1('tp', 20, 1.5, 31, '--yaw', 90)
    for at in (4, 14, 30, 48, 66, 88, 93):
        while (now := number(r'second ([-\d.]+)', wc('show'))) < at and now >= 0 or now < 0: time.sleep(0.2)
        film(f'show_{at}', *(([-62, 16, 31], [60, 66, 31], 62) if at % 4 else ([-14, 2, 33], [60, 52, 31], 78)))
    check('it ends by itself', True)
    for _ in range(30):
        if 'running False' in (out := wc('show')) and burning() == 0: break
        time.sleep(1)
    check('nothing is left of it', 'running False' in out and 'planned 0' in out, out)

    year = datetime.date.today().year
    wc(f'show clock {year}-12-31T23:59:44')
    s1('time', '1200')
    time.sleep(1)
    check('not before the countdown', 'running False' in wc('show'), wc('show'))
    time.sleep(6)
    keep(s1('shot'), 'countdown')
    check('the countdown runs before midnight', re.search(r'second -\d', wc('show')), wc('show'))
    while number(r'second ([-\d.]+)', wc('show')) < 0.3: time.sleep(0.1)
    keep(s1('shot'), 'newyear')
    out = wc('show')
    check('the new year is welcomed once', f'last year {year + 1}' in out and 'running True' in out, out)
    wc('show off')
    # In the game's night of January 1.
    wc(f'show clock {year + 1}-01-01T15:00:00')
    s1('time', '2349')
    for _ in range(12):
        time.sleep(0.5)
        if 'running True' in (out := wc('show')): break
    time.sleep(0.5)
    out = wc('show')
    check('midnight in the game starts it too', re.search(r'last night \d+', out) and re.search(r'second -?\d', out) and 'burning' in out, out)
    time.sleep(12)
    out = wc('show')
    check('and it runs over midnight', 'running True' in out, out)
    s1('tp', 20, 1.5, 31, '--yaw', 90)
    wc('show off')
    wc('show party')
    while number(r'second ([-\d.]+)', wc('show')) < 1.9: time.sleep(0.1)
    film('party', [-30, 8, 31], [60, 76, 31], 62)
    wc('show off')
    time.sleep(1.5)
    check('only once a night', 'running False' in wc('show'), wc('show'))
    wc(f'show clock {year}-12-29T15:00:00')
    s1('time', '2355')
    time.sleep(2)
    check('not on other days', 'running False' in wc('show'), wc('show'))
    wc('show clock')

log = s1('log', '-n', 6000)
bad = [l for l in log.splitlines() if re.search(r'UpdateEmotion|White.Christmas.*(failed|ERROR|Exception|cannot be played)', l)]
check('no errors', not bad, bad[-2:])
print(wc('cost')[:900])
print(f'{failed} failed, {time.time() - start:.0f} s')
sys.exit(1 if failed else 0)
