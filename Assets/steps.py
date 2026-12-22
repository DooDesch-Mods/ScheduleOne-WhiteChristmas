"""Cuts the steps in snow out of a recording and writes crunch1.wav to crunch8.wav.

Needs ffmpeg and the recording "footsteps snow crunchy close" by lwdickens, CC0, https://freesound.org/s/261222/

python -I Assets/steps.py <recording>"""
import array
import math
import pathlib
import random
import subprocess
import sys

RATE, OUT = 44100, pathlib.Path(__file__).resolve().parent / 'sounds'
# Start of each step in the recording, and the end of what belongs to it, in seconds.
STEPS = ((0.52, 1.02), (6.70, 7.03), (8.96, 9.45), (10.12, 10.58), (14.11, 14.47), (16.85, 17.33), (18.40, 18.81), (24.65, 24.93))


def load(path):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', str(path), '-ac', '1', '-ar', str(RATE), '-af', 'highpass=f=90,afftdn=nr=12:nf=-46', '-f', 's16le', '-'],
                         check=True, capture_output=True).stdout
    return [x / 32768 for x in array.array('h', raw)]


def rms(s):
    return math.sqrt(sum(x * x for x in s) / len(s))


def level(s, target):
    r = rms(s)
    return [x * target / r for x in s]


def low(s, f):
    k, y, out = 1 - math.exp(-2 * math.pi * f / RATE), 0, []
    for x in s:
        y += k * (x - y)
        out.append(y)
    return out


def cut(take, start, end):
    s = take[int((start - 0.03) * RATE):int((end + 0.06) * RATE)]
    up, down, n = 0.02 * RATE, 0.12 * RATE, len(s)
    s = [x * min(1, i / up) * min(1, (n - i) / down) for i, x in enumerate(s)]
    top = rms(s) * 4  # single clicks stay close to the body of the step
    return [math.tanh(x / top) * top for x in s]


def shape(s, rng):
    """Heel and ball of a foot: a quick press, a short dip, a longer softer press."""
    n, w = int(0.4 * RATE), int(0.12 * RATE)
    best = max(range(0, len(s) - n, RATE // 200), key=lambda i: rms(s[i:i + w])) if len(s) > n else 0
    s, toe, out = (s[best:] + [0.0] * n)[:n], rng.uniform(0.1, 0.13), []
    for i, x in enumerate(s):
        t = i / RATE
        heel = min(1, t / 0.012) * math.exp(-max(0, t - 0.05) / 0.055)
        ball = 0 if t < toe else 0.8 * math.sin(min(1, (t - toe) / 0.07) * math.pi / 2) ** 2 * math.exp(-max(0, t - toe - 0.08) / 0.07)
        out.append(x * max(heel, ball, 0.1 * math.exp(-t / 0.12)) * min(1, (n - i) / (0.05 * RATE)))
    return out


def press(rng, n):
    """The dull weight of the foot under the grains."""
    s = low(low([rng.uniform(-1, 1) for _ in range(n)], 150), 150)
    s = [x - y for x, y in zip(s, low(s, 45))]
    return [x * min(1, i / (0.018 * RATE)) * math.exp(-max(0, i / RATE - 0.018) / 0.07) for i, x in enumerate(s)]


def main():
    rng, take = random.Random(5), load(sys.argv[1])
    for i, (start, end) in enumerate(STEPS, 1):
        s = level(shape(low(low(cut(take, start, end), 2600), 3640), rng), 0.1)
        s = [x + y for x, y in zip(s, level(press(rng, len(s)), 0.05))]
        s = level(s, 0.11)
        raw = array.array('h', (int(max(-1, min(1, x)) * 32767) for x in s)).tobytes()
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', '1', '-i', '-', '-ar', '32000', '-map_metadata', '-1',
                        '-fflags', '+bitexact', '-flags:a', '+bitexact', '-c:a', 'pcm_s16le', str(OUT / f'crunch{i}.wav')], input=raw, check=True)
        print(f'crunch{i}.wav {len(s) / RATE:.2f} s, peak {max(map(abs, s)):.2f}')


main()

