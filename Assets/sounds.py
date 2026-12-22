"""Synthesises every sound of the mod into Assets/sounds/*.wav (mono, 16 bit, 32 kHz). Same seed, same files.
usage: python -I Assets/sounds.py"""
import math
import pathlib
import random
import struct
import wave

RATE = 32000
OUT = pathlib.Path(__file__).resolve().parent / "sounds"


def silence(seconds):
    return [0.0] * int(seconds * RATE)


def band(samples, low, high):
    """One-pole high pass at low and two one-pole low passes at high."""
    a, b = math.exp(-2 * math.pi * low / RATE), math.exp(-2 * math.pi * high / RATE)
    y = p = l1 = l2 = 0.0
    out = []
    for x in samples:
        y = a * (y + x - p)
        p = x
        l1 = (1 - b) * y + b * l1
        l2 = (1 - b) * l1 + b * l2
        out.append(l2)
    return out


def noise(rng, seconds):
    return [rng.uniform(-1, 1) for _ in range(int(seconds * RATE))]


def add(into, what, at=0.0, gain=1.0):
    i = int(at * RATE)
    for k, v in enumerate(what):
        if i + k < len(into):
            into[i + k] += v * gain
    return into


def shaped(samples, attack, decay, power=1.0):
    out = []
    for i, s in enumerate(samples):
        t = i / RATE
        out.append(s * min(1.0, t / max(attack, 1e-4)) * math.exp(-max(0.0, t - attack) / decay) ** power)
    return out


def grain(rng, low, high, decay):
    return shaped(band(noise(rng, decay * 6), low, high), 0.0006, decay)


def bell(freq, seconds, partials):
    out = silence(seconds)
    for ratio, gain, decay in partials:
        w = 2 * math.pi * freq * ratio / RATE
        if freq * ratio > RATE * 0.45:
            continue
        for i in range(len(out)):
            out[i] += gain * math.sin(w * i) * math.exp(-i / RATE / decay)
    return out


JINGLE = [(1, 0.6, 0.14), (1.51, 0.5, 0.1), (2.13, 0.35, 0.07), (2.76, 0.3, 0.05)]
CHIME = [(1, 1, 0.9), (2.0, 0.35, 0.5), (2.76, 0.3, 0.35), (5.4, 0.12, 0.12)]


def crunch(rng):
    """A step in packed snow: the heel presses in, the ball of the foot follows. The grains stick and slip against each
    other many times a second, which is the low creak; there is little above 3 kHz."""
    s = silence(0.5)
    second = rng.uniform(0.14, 0.18)
    for at, gain, length in ((0.0, 1.0, rng.uniform(0.16, 0.2)), (second, 0.62, rng.uniform(0.19, 0.25))):
        fast, slow = rng.uniform(200, 260), rng.uniform(95, 130)
        tone = rng.uniform(0.85, 1.2)
        t = 0.0
        while t < length:
            u = t / length
            env = math.sin(math.pi * u ** 0.62) ** 1.3 * gain
            for f, g in ((430, 1.0), (980, 0.75), (1900, 0.32)):
                f *= tone * (1 - 0.28 * u) * rng.uniform(0.85, 1.15)
                add(s, grain(rng, f * 0.7, f * 1.25, rng.uniform(0.003, 0.0075)), at + t, env * g * rng.uniform(0.35, 1.0))
            t += rng.uniform(0.55, 1.5) / (fast + (slow - fast) * u)
        add(s, shaped(band(noise(rng, length * 1.5), 220, 1500), 0.035, 0.06), at, 0.7 * gain)
    add(s, shaped(band(noise(rng, 0.16), 45, 150), 0.012, 0.04), 0, 2.2)
    return band(s, 40, 3400)


def splat(rng):
    s = silence(0.55)
    add(s, shaped(band(noise(rng, 0.2), 70, 420), 0.001, 0.032), 0, 3.2)
    add(s, shaped(band(noise(rng, 0.25), 600, 4200), 0.001, 0.04), 0, 1.5)
    t = 0.03
    while t < 0.42:
        add(s, grain(rng, 1500, rng.uniform(4000, 9000), rng.uniform(0.002, 0.006)), t, rng.uniform(0.1, 0.5) * (1 - t / 0.45) ** 1.5)
        t += rng.expovariate(1 / 0.011)
    return s


def whoosh(rng, seconds):
    n = int(seconds * RATE)
    s, y1, y2 = [], 0.0, 0.0
    for i in range(n):
        t = i / n
        env = math.sin(math.pi * t) ** 2
        f = 350 + 1500 * math.sin(math.pi * min(1, t * 1.15))
        k = 1 - math.exp(-2 * math.pi * f / RATE)
        y1 += k * (rng.uniform(-1, 1) - y1)
        y2 += k * 0.25 * (y1 - y2)
        s.append((y1 - y2) * env)
    return s


def scoop(rng):
    s = silence(0.6)
    t = 0.0
    while t < 0.42:
        add(s, grain(rng, 700, rng.uniform(2500, 6500), rng.uniform(0.004, 0.014)), t, rng.uniform(0.2, 0.9) * math.sin(math.pi * min(1, t / 0.42 + 0.12)))
        t += rng.expovariate(1 / 0.0042)
    return s


def pack(rng):
    """Snow pressed into a ball: short squeaks."""
    s = silence(0.34)
    for at in (0.0, 0.15):
        f0 = rng.uniform(620, 760)
        n = int(0.11 * RATE)
        phase, out = 0.0, []
        for i in range(n):
            t = i / n
            phase += 2 * math.pi * (f0 + 380 * t + 60 * rng.uniform(-1, 1)) / RATE
            out.append(math.sin(phase) * 0.3 * math.sin(math.pi * t) + rng.uniform(-1, 1) * 0.5 * math.sin(math.pi * t))
        add(s, band(out, 500, 4200), at, 1.2)
    return s


def jingles(rng, seconds, rate):
    s = silence(seconds)
    t = 0.0
    while t < seconds - 0.35:
        for _ in range(3):
            add(s, bell(rng.uniform(2300, 3900), 0.32, JINGLE), t + rng.uniform(0, 0.03), rng.uniform(0.25, 0.6))
        t += rate * rng.uniform(0.92, 1.08)
    return s


def gift(rng):
    s = silence(2.6)
    for i, f in enumerate((784, 988, 1175, 1568, 1976, 2349)):
        add(s, bell(f, 1.8, CHIME), i * 0.07, 0.45)
    add(s, jingles(rng, 1.4, 0.12), 0.1, 0.35)
    add(s, shaped(band(noise(rng, 0.3), 900, 6000), 0.004, 0.06), 0, 0.8)
    return s


def rustle(rng):
    s = silence(0.7)
    t = 0.0
    while t < 0.55:
        add(s, grain(rng, 2500, rng.uniform(5000, 11000), rng.uniform(0.003, 0.012)), t, rng.uniform(0.1, 0.8))
        t += rng.expovariate(1 / 0.009)
    return s


def carol():
    """The opening of Jingle Bells (1857, public domain) on small bells."""
    beat = 0.27
    notes = [(4, 1), (4, 1), (4, 2), (4, 1), (4, 1), (4, 2), (4, 1), (7, 1), (0, 1.5), (2, 0.5), (4, 4)]
    s = silence(sum(n[1] for n in notes) * beat + 1.6)
    t = 0.0
    for step, length in notes:
        add(s, bell(1046.5 * 2 ** (step / 12), 1.4, CHIME), t, 0.6)
        add(s, bell(523.25 * 2 ** (step / 12), 1.4, CHIME), t, 0.35)
        t += length * beat
    return s


def save(name, samples, peak):
    top = max(abs(v) for v in samples) or 1
    fade = int(0.01 * RATE)
    n = len(samples)
    data = bytearray()
    for i, v in enumerate(samples):
        k = min(1.0, (n - i) / fade)
        data += struct.pack("<h", int(max(-1, min(1, v / top * peak * k)) * 32767))
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(bytes(data))
    print(f"{name}.wav {n / RATE:.2f} s {len(data) // 1024} KB")


def main():
    OUT.mkdir(exist_ok=True)
    steps, rng = random.Random(2412), random.Random(1224)
    for i in range(1, 6):
        save(f"crunch{i}", crunch(steps), 0.7)
    for i in range(1, 4):
        save(f"splat{i}", splat(rng), 0.95)
    save("whoosh1", whoosh(rng, 0.32), 0.7)
    save("whoosh2", whoosh(rng, 0.42), 0.7)
    save("scoop", scoop(rng), 0.7)
    save("pack", pack(rng), 0.6)
    save("jingle", jingles(rng, 1.5, 0.19), 0.6)
    save("gift", gift(rng), 0.8)
    save("rustle", rustle(rng), 0.6)
    save("ding", bell(1568, 1.3, CHIME), 0.6)
    save("carol", carol(), 0.6)


main()
