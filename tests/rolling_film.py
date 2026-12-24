"""Films the rolling snowballs in five takes and cuts them to tests/shots/film/rolling.mp4. Needs a Debug build, a loaded save
and ffmpeg. Run: session.ps1 -Build <worktree> -NoApp -Full -Check tests/rolling_film.py. FILM_TAKES picks takes."""
import os
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parent
TOOLS = ROOT.parent.parent / 'Workspace' / 'tools'
SLOT = os.environ.get('S1_SLOT') or sys.argv[1]
OUT = ROOT / 'shots' / 'film'
OUT.mkdir(parents=True, exist_ok=True)
CALM = ['wc walk off', 'wc clearballs']
# name, seconds, console commands before the camera rolls, commands on the timeline
TAKES = [
    ('1kick', 14, CALM + ['!tp 45 1.5 51', 'wc face 90 -30'], [(0.6, 'wc throw 0.12'), (2.8, 'wc walk 70 51 2.6')]),
    ('2push', 9, CALM + ['!tp 45 1.5 53', 'wc face 90 -24', 'wc roll 0.42 1.6'], [(0.5, 'wc walk 60 53 2.4')]),
    ('3man', 16, CALM + ['!tp 38 1.5 22', 'wc face 90 -14', 'wc roll 0.55 6.4', 'wc roll 0.42 1.5'],
     [(0.5, 'wc walk 42.2 22 2.4'), (5.2, 'wc roll 0.3 1.2'), (6.0, 'wc walk 43 22 2'), (9.0, 'wc face 90 -2')]),
    ('4hit', 7, [], [(0.4, 'wc smash 25'), (1.3, 'wc smash 25'), (2.2, 'wc smash 60'), (3.2, 'wc smash 60'), (4.2, 'wc smash 90'), (5.2, 'wc smash 90')]),
    ('5giga', 13, CALM + ['!tp 45 1.5 49.5', 'wc face 90 -8', 'wc roll 1.45 2.5'], [(0.4, 'wc walk 66 49.5 2.6'), (9.6, 'wc walk off'), (10.6, 'wc smash 99999')]),
]


def s1(*args): return subprocess.run([sys.executable, '-I', str(TOOLS / 'bridge' / 's1.py'), '--slot', SLOT, *args], capture_output=True, text=True, encoding='utf8', errors='replace').stdout


s1('time', '1200')
s1('run', 'wc winter on')
time.sleep(25)
wanted = os.environ.get('FILM_TAKES', '').split()
bad = 0
for name, seconds, before, line in TAKES:
    if wanted and name not in wanted: continue
    args = [sys.executable, str(TOOLS / 'film' / 'film.py'), '--slot', SLOT, '--out', str(OUT), '--name', name, '--seconds', str(seconds)]
    for c in before:
        s1(*c[1:].split()) if c[0] == '!' else s1('run', c)
        time.sleep(0.8)
    time.sleep(1.5)
    for at, c in line: args += ['--at', str(at), c]
    p = subprocess.run(args, capture_output=True, text=True, encoding='utf8', errors='replace')
    bad += p.returncode != 0
    print('PASS' if p.returncode == 0 else 'FAIL', name, (p.stdout + p.stderr)[-600:], flush=True)
    print(s1('run', 'wc balls'), flush=True)
clips = [OUT / f'{t[0]}.mp4' for t in TAKES]
if all(c.exists() for c in clips):
    (OUT / 'list.txt').write_text(''.join(f"file '{c.name}'\n" for c in clips), encoding='utf8')
    p = subprocess.run(['ffmpeg', '-y', '-f', 'concat', '-safe', '0', '-i', 'list.txt', '-c:v', 'libx264', '-crf', '20', '-preset', 'medium', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-b:a', '160k', 'rolling.mp4'],
                       cwd=OUT, capture_output=True, text=True, encoding='utf8', errors='replace')
    bad += p.returncode != 0
    print('PASS' if p.returncode == 0 else 'FAIL', 'cut', p.stderr[-300:] if p.returncode else OUT / 'rolling.mp4')
sys.exit(1 if bad else 0)
