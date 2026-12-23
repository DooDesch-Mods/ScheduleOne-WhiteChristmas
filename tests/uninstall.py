"""Removing White Christmas from a save: nothing but the mod's own things may go.

Three game starts in one slot, each as session.ps1 -Check with the phase in $env:WC_PHASE (or as first argument).
The second and third start use -KeepSlot after WhiteChristmas.dll was taken out of the slot's Mods folder.
  with     mod installed: makes mod items, a hung letter and quest pages, saves, puts mod items into storage
  without  mod removed: loads and saves, every other entry has to be where it was
  again    mod removed: loads that save once more and saves
The state of the save between the phases lies in tests/shots/uninstall_state.json.
"""
import json
import os
import pathlib
import re
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
WORKSPACE = ROOT.parent.parent / 'Workspace'
S1 = WORKSPACE / 'tools' / 'bridge' / 's1.py'
SLOTS = WORKSPACE / 'tools' / 'slots' / 'slots.py'
PHASE = os.environ.get('WC_PHASE') or sys.argv[1]
SLOT = os.environ.get('S1_SLOT') or sys.argv[2]
STATE = ROOT / 'shots' / 'uninstall_state.json'
failed = 0


def run(tool, *args):
    p = subprocess.run([sys.executable, '-I', str(tool), *map(str, args)], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def s1(*args): return run(S1, '--slot', SLOT, *args)


def check(name, ok, evidence=''):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:400], flush=True)


steamid = json.loads(run(SLOTS, '--json', 'table'))[SLOT]['steamid']
SAVE = pathlib.Path(os.environ['USERPROFILE']) / 'AppData/LocalLow/TVGS/Schedule I/Saves' / steamid / 'SaveGame_5'


def key_of(value, index):
    """NPCs, objects and vehicles keep their own id; the order of a list changes from save to save."""
    if isinstance(value, dict):
        for text in (value.get('BaseData'), value.get('DataString'), value):
            try:
                d = json.loads(text) if isinstance(text, str) else text
            except ValueError:
                continue
            if isinstance(d, dict):
                found = d.get('ID') or d.get('GUID')
                if found:
                    return found
    return index


def walk(node, path, out):
    """Collects every item list, also the ones kept as JSON text inside another file, and every placed object."""
    if isinstance(node, dict):
        for key, value in node.items():
            if key == 'Items' and isinstance(value, list) and all(isinstance(v, str) for v in value):
                out['lists'][path + '/Items'] = [item(v) for v in value]
            elif key == 'ItemIDs' and isinstance(value, list) and value:
                out['filters'].append([path, value])
            elif key == 'ItemString' and isinstance(value, str):
                out['objects'].append(item(value)[0])
            else:
                walk(value, f'{path}/{key}', out)
    elif isinstance(node, list):
        for i, value in enumerate(node):
            walk(value, f'{path}/{key_of(value, i)}', out)
    elif isinstance(node, str) and node[:1] in '{[':
        try:
            walk(json.loads(node), path, out)
        except ValueError:
            pass


def item(text):
    try:
        d = json.loads(text)
    except ValueError:
        return ['?', text]
    return [d.get('ID', ''), {k: v for k, v in d.items() if k not in ('ID', 'DataType', 'DataVersion', 'GameVersion')}]


def snapshot():
    out = {'lists': {}, 'objects': [], 'quests': '', 'modded': [], 'filters': []}
    for f in sorted(SAVE.rglob('*')):
        if not f.is_file():
            continue
        name = f.relative_to(SAVE).as_posix()
        if name.startswith('Modded/'):
            out['modded'].append(name)
        try:
            walk(json.loads(f.read_text(encoding='utf-8-sig')), name, out)
        except ValueError:
            pass
    out['quests'] = (SAVE / 'Quests.json').read_text(encoding='utf-8-sig')
    return out


def mine(entry): return entry[0].startswith('wc_')


def save():
    before = (SAVE / 'Time.json').stat().st_mtime
    s1('run', 'save')
    for _ in range(60):
        time.sleep(1)
        if (SAVE / 'Time.json').stat().st_mtime > before:
            time.sleep(5)
            return True
    return False


def errors():
    log = s1('log', '-n', '4000')
    return [line for line in log.splitlines() if re.search(r'Exception|\[ERROR\]|Failed to (find|load)|wc_', line)]


def inject():
    """Puts mod items into free slots of the vehicle trunk, placed storage and world storage, as the game writes them."""
    def entry(item_id, quantity):
        return json.dumps({'DataType': 'ItemData', 'DataVersion': 0, 'GameVersion': '0.4.7f12', 'ID': item_id, 'Quantity': quantity}, separators=(',', ':'))

    made = []
    wanted = [('wc_rocket', 4), ('wc_letter_doodesch', 1), ('wc_snowball', 7)]

    def fill(node, where):
        if isinstance(node, dict):
            for key, value in node.items():
                if key == 'Items' and isinstance(value, list) and all(isinstance(v, str) for v in value):
                    empty = [i for i, v in enumerate(value) if item(v)[0] == '']
                    used = [v for v in value if item(v)[0] not in ('', 'cash')]
                    if used and empty and wanted and where not in made:
                        item_id, quantity = wanted.pop(0)
                        value[empty[0]] = entry(item_id, quantity)
                        made.append(where)
                        filters = node.get('SlotFilters')
                        if item_id == 'wc_snowball' and filters and len(empty) > 1 and filters[empty[1]]:
                            filters[empty[1]].update(Type=1, ItemIDs=['wc_snowball'])
                else:
                    node[key] = fill(value, where)
        elif isinstance(node, list):
            return [fill(v, where) for v in node]
        elif isinstance(node, str) and node[:1] == '{' and '"Items"' in node:
            return json.dumps(fill(json.loads(node), where), separators=(',', ':'))
        return node

    files = [SAVE / 'OwnedVehicles.json', *sorted((SAVE / 'Properties').rglob('*.json')), SAVE / 'WorldStorageEntities.json']
    for f in files:
        if not wanted:
            break
        data = json.loads(f.read_text(encoding='utf-8-sig'))
        before = len(made)
        data = fill(data, f.relative_to(SAVE).as_posix())
        if len(made) > before:
            f.write_text(json.dumps(data, indent=4), encoding='utf8')
    return made


def compare(before, after):
    changed, gone, left = [], [], []
    # People carry things around and stations use them up while the game runs: their mod items still count, their
    # other items do not. A slot that was empty may fill.
    busy = ('NPCs', 'Employees', '/InputContents/', '/Ingredients/', '/Output/')
    for path, entries in before['lists'].items():
        lively = any(part in path for part in busy)
        now = after['lists'].get(path)
        if now is None:
            if not lively and any(e[0] and not mine(e) for e in entries):
                changed.append(f'{path}: list is gone')
            continue
        for i, old in enumerate(entries):
            new = now[i] if i < len(now) else ['', {}]
            if mine(old):
                gone.append(old[0])
                if mine(new):
                    left.append(f'{path}[{i}] {new[0]}')
            elif not lively and old[0] and (old[0] != new[0] or old[1] != new[1]):
                changed.append(f'{path}[{i}]: {old} -> {new}')
    filled = sum(1 for path, e in before['lists'].items() if not any(part in path for part in busy) for i in e if i[0] and not mine(i))
    check(f'all {filled} other stored items are where they were', not changed, changed[:8] or 'no differences')
    check('the mod items are dropped, their slots are empty', gone and not left, f'{len(gone)} dropped: {sorted(set(gone))}, left: {left[:5]}')
    kept = sorted(o for o in before['objects'] if not o.startswith('wc_'))
    now = sorted(o for o in after['objects'] if not o.startswith('wc_'))
    check(f'all {len(kept)} placed objects of the game are still there', kept == now, f'{len(kept)} -> {len(now)}')
    check('no hung letter is left in the save', not any(o.startswith('wc_') for o in after['objects']), [o for o in after['objects'] if o.startswith('wc_')])


if PHASE == 'with':
    s1('run', 'clearinventory')
    for command in ('wc winter on', 'give cuke 5', 'give banana 3', 'give wc_snowball 5', 'give wc_rocket 3', 'give wc_bell 1',
                    'give wc_letter_doodesch 1', 'wc gifttest 3', 'wc hang doodesch'):
        print(command, '->', ' '.join(s1('run', command).split())[-200:])
        time.sleep(1)
    time.sleep(8)
    known = s1('run', 'wc item cuke wc_snowball wc_snowball_yellow wc_rocket wc_fountain wc_battery wc_bell wc_sparkler wc_cracker '
               'wc_spinner wc_candle wc_crate wc_desert wc_m320 wc_orb wc_dragon wc_komodo wc_letter_doodesch')
    offered = re.findall(r'(wc_\w+): [^\[\n]+?, a storage filter', known)
    hidden = re.findall(r'(wc_\w+): [^\[\n]+?, no storage filter', known)
    check('no item of the mod can be picked as a storage filter', len(hidden) == 17 and not offered and 'cuke: Cuke, a storage filter' in known,
          f'{len(hidden)} hidden, offered {offered}')
    print(' '.join(s1('run', 'wc quests').split())[-200:])
    check('the game saved', save())
    made = inject()
    state = snapshot()
    STATE.parent.mkdir(exist_ok=True)
    STATE.write_text(json.dumps(state), encoding='utf8')
    mods = [e[0] for l in state['lists'].values() for e in l if mine(e)]
    check('mod items are in the inventory and in storage', len(mods) >= 6, f'{sorted(mods)} storage: {made}')
    check('a letter hangs', any(o.startswith('wc_letter') for o in state['objects']), [o for o in state['objects'] if o.startswith('wc_')])
    check('quest pages and mod data are in the save', 'Tannenbaum' in state['quests'] and any('WhiteChristmas' in m for m in state['modded']), state['modded'])
else:
    before = json.loads(STATE.read_text(encoding='utf8'))
    check('the save loaded and saved again', save())
    after = snapshot()
    compare(before, after)
    money = lambda s: {p: l for p, l in s['lists'].items() if 'cash' in str(l)}
    check('cash in containers is unchanged', money(before).keys() <= money(after).keys(), len(money(after)))
    print('slot filters that name a mod item: before', [f for f in before['filters'] if 'wc_' in str(f)], 'now', [f for f in after['filters'] if 'wc_' in str(f)])
    lines = errors()
    print('LOG', len(lines), 'lines that name a problem or a mod item:')
    for line in lines[:60]:
        print('   ', line[:260])

sys.exit(1 if failed else 0)
