"""Puts a gift under the tree, opens one, saves. Run with a loaded save: python -I tests/gifts.py <slot>
After loading that save again: python -I tests/gifts.py <slot> after"""
import re
import subprocess
import sys
import time
import pathlib

ROOT = pathlib.Path(__file__).resolve().parent
S1 = ROOT.parent.parent / 'Workspace' / 'tools' / 'bridge' / 's1.py'
SLOT = sys.argv[1] if len(sys.argv) > 1 else 'mptest3'
MEMO = ROOT / 'gifts.log'
failed = 0


def run(command):
    p = subprocess.run([sys.executable, '-I', str(S1), '--slot', SLOT, 'run', command], capture_output=True, text=True, encoding='utf8', errors='replace')
    return p.stdout + p.stderr


def check(name, ok, evidence):
    global failed
    failed += not ok
    print('PASS' if ok else 'FAIL', name, '-', ' '.join(str(evidence).split())[:300])


def gifts(): return sorted(set(re.findall(r'\d+: (\w+ from [^\n]+)', run('wc gifts'))))


if 'after' in sys.argv:
    now, then = gifts(), MEMO.read_text(encoding='utf8').splitlines()
    check('the same gifts lie there after loading', now == then, f'{now} / {then}')
    sys.exit(1 if failed else 0)

run('give ogkush 5')
run('wc hold ogkush')
time.sleep(1)
print(run('packageproduct baggie')[-200:].strip())
time.sleep(0.5)
before = gifts()
out = run('wc giftput')
time.sleep(1.5)
after = gifts()
check('a held product becomes a gift', len(after) == len(before) + 1 and any(g.startswith('Player') for g in after), after)
opened = run('wc giftopen 0')
time.sleep(4)
left = gifts()
check('an opened gift is gone', len(left) == len(after) - 1, f'{opened} {left}')
run('save')
time.sleep(4)
MEMO.write_text('\n'.join(gifts()), encoding='utf8')
print('saved with', gifts())
sys.exit(1 if failed else 0)
