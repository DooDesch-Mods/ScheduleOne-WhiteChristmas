"""Synthesises the sounds of the mod into Assets/sounds/*.wav, except the steps and the voice of Santa (mono, 16 bit, 32 kHz). Same seed, same files.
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


def handbell(rng):
    """A small brass bell, swung five times."""
    s = silence(1.9)
    for i, at in enumerate((0.0, 0.17, 0.35, 0.52, 0.71)):
        f = 2050 * rng.uniform(0.995, 1.005) * (1 if i % 2 else 0.985)
        ring = silence(1.1)
        for k, (part, gain, decay) in enumerate(((1, 1.0, 4.0), (2.01, 0.55, 6.0), (2.77, 0.4, 8.0), (4.1, 0.22, 13.0), (5.43, 0.15, 18.0))):
            for n in range(len(ring)):
                t = n / RATE
                ring[n] += gain * math.sin(2 * math.pi * f * part * t + k) * math.exp(-t * decay) * min(1.0, t * 1500)
        add(s, ring, at, rng.uniform(0.75, 1.0))
    return s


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


def resonate(samples, freq, width):
    """One formant: a two-pole filter."""
    r = math.exp(-math.pi * width / RATE)
    a, b = 2 * r * math.cos(2 * math.pi * freq / RATE), -r * r
    y1 = y2 = 0.0
    out = []
    for x in samples:
        y = (1 - r) * x + a * y1 + b * y2
        y2, y1 = y1, y
        out.append(y)
    return out


def hall(samples, seconds=0.9):
    """Echo off the houses."""
    out = samples + silence(seconds)
    for at, gain in ((0.083, 0.3), (0.137, 0.22), (0.211, 0.17), (0.34, 0.11), (0.52, 0.07)):
        add(out, band(samples, 120, 2200), at, gain)
    return out


def gallop(rng, seconds, beats):
    """Harness bells in time with the hooves; the tail wraps around, so it loops."""
    s, n = silence(seconds), int(seconds * RATE)
    for b in range(beats):
        for swing, loud in ((0.0, 1.0), (0.31, 0.45), (0.62, 0.7)):
            at = int((b + swing) * seconds / beats * RATE)
            for _ in range(4):
                for k, v in enumerate(bell(rng.uniform(2200, 4100), 0.4, JINGLE)):
                    s[(at + k) % n] += v * loud * 0.4
    return s


def rip(rng):
    s = silence(1.1)
    t = 0.0
    while t < 0.6:
        add(s, grain(rng, 500, rng.uniform(1800, 5200), rng.uniform(0.004, 0.012)), t, rng.uniform(0.4, 1.0) * (0.4 + t))
        t += rng.expovariate(1 / 0.0035)
    add(s, shaped(band(noise(rng, 0.4), 60, 500), 0.002, 0.09), 0.55, 3.0)
    return s


def far(samples, seconds, depth):
    """The rolling echo of a bang over the hills."""
    rng = random.Random(len(samples))
    out = samples + silence(seconds)
    dull = band(samples, 40, 700)
    t = 0.09
    while t < seconds:
        add(out, dull, t, depth * math.exp(-t * 2.4) * rng.uniform(0.4, 1.0))
        t += rng.uniform(0.05, 0.16)
    return out


def boom(rng, pitch):
    s = silence(0.7)
    phase = 0.0
    for i in range(len(s)):
        t = i / RATE
        phase += 2 * math.pi * (pitch * (0.45 + 1.4 * math.exp(-t * 16))) / RATE
        s[i] += math.sin(phase) * math.exp(-t * 7.5) * min(1.0, t * 900)
    add(s, shaped(band(noise(rng, 0.5), 50, 900), 0.001, 0.12), 0, 1.6)
    add(s, shaped(band(noise(rng, 0.12), 700, 6000), 0.0004, 0.016), 0, 0.8)
    return far(s, 1.9, 0.5)


def bang(rng, pitch):
    s = silence(0.35)
    add(s, shaped(band(noise(rng, 0.3), 120, 2600), 0.0006, 0.05), 0, 2.0)
    add(s, shaped(band(noise(rng, 0.08), 1500, 9000), 0.0003, 0.008), 0, 0.9)
    for i in range(len(s)):
        t = i / RATE
        s[i] += 0.7 * math.sin(2 * math.pi * pitch * t * (1 - t)) * math.exp(-t * 18)
    return far(s, 0.9, 0.4)


def crackle(rng, seconds):
    s = silence(seconds)
    t = 0.0
    while t < seconds - 0.05:
        add(s, grain(rng, 900, rng.uniform(3500, 9500), rng.uniform(0.002, 0.006)), t, rng.uniform(0.3, 1.0) * math.sin(math.pi * min(1, (t + 0.12) / seconds)))
        t += rng.expovariate(1 / 0.011)
    return s


def rocket(rng):
    """The hiss of the start and the whistle that climbs with it."""
    n = 1.45
    s = shaped(band(noise(rng, n), 500, 5200), 0.02, 0.5)
    phase = 0.0
    for i in range(len(s)):
        t = i / RATE
        f = 1500 + 1900 * (1 - math.exp(-t * 1.9)) + 45 * math.sin(2 * math.pi * 24 * t)
        phase += 2 * math.pi * f / RATE
        s[i] = s[i] * 0.9 + (math.sin(phase) + 0.25 * math.sin(2 * phase)) * 0.16 * min(1, t * 9) * min(1, (n - t) * 5)
    return s


def mortar(rng):
    s = shaped(band(noise(rng, 0.4), 60, 700), 0.001, 0.05)
    for i in range(len(s)):
        t = i / RATE
        s[i] = s[i] * 2 + math.sin(2 * math.pi * 88 * t * (1 - 0.6 * t)) * math.exp(-t * 17)
    return far(add(s, band(noise(rng, 0.3), 900, 4000), 0.02, 0.05), 0.5, 0.3)


def looped(rng, seconds, low, high, spits):
    """Hissing sparks whose end runs into the start."""
    over = 0.25
    s = band(noise(rng, seconds + over), low, high)
    for _ in range(int(seconds * spits)):
        add(s, grain(rng, 1200, rng.uniform(4000, 9000), rng.uniform(0.002, 0.005)), rng.uniform(0, seconds), rng.uniform(0.3, 1.2))
    n, k = int(seconds * RATE), int(over * RATE)
    for i in range(k):
        s[i] = s[i] * (i / k) + s[n + i] * (1 - i / k)
    return s[:n]


def burning(rng, seconds, low, high, spits):
    """A long loop that never burns evenly: it swells, sags and spits in bursts, so nobody hears where it starts again."""
    s = looped(rng, seconds, low, high, spits)
    waves = [(rng.randint(2, int(seconds * 3)), rng.uniform(0, 6.28), rng.uniform(0.05, 0.12)) for _ in range(9)]
    for i in range(len(s)):
        u = 2 * math.pi * i / len(s)
        s[i] *= 1 + sum(g * math.sin(k * u + p) for k, p, g in waves)
    return s


def lighter(rng):
    """The wheel of a lighter, then the flame catches the fuse."""
    s = silence(0.42)
    for at, gain in ((0.0, 1.0), (0.035, 0.7), (0.06, 0.5)):
        add(s, shaped(band(noise(rng, 0.03), 2500, 9000), 0.0003, 0.005), at, gain * 1.6)
    whoosh_ = band(noise(rng, 0.33), 300, 5200)
    for i, v in enumerate(whoosh_):
        t = i / RATE
        whoosh_[i] = v * min(1, t / 0.03) * math.exp(-t * 9) * 1.5
    return add(s, whoosh_, 0.09)


def thud(rng):
    """Something lands in the snow: a dull knock and the crunch under it."""
    s = shaped(band(noise(rng, 0.3), 50, 420), 0.001, 0.05)
    for i in range(len(s)):
        t = i / RATE
        s[i] = s[i] * 2.2 + math.sin(2 * math.pi * 74 * t * (1 - 0.7 * t)) * math.exp(-t * 26)
    return add(s, shaped(band(noise(rng, 0.2), 700, 3600), 0.002, 0.04), 0.012, 0.8)


def launch(rng):
    """A rocket leaves: a punch, then a jet that tears away upwards."""
    seconds = 1.9
    s = shaped(band(noise(rng, seconds), 40, 500), 0.001, 0.12)
    jet, y = noise(rng, seconds), 0.0
    for i in range(len(s)):
        t = i / RATE
        k = 1 - math.exp(-2 * math.pi * (5200 * math.exp(-t * 1.5) + 500) / RATE)
        y += k * (jet[i] - y)
        s[i] = s[i] * 3 + math.sin(2 * math.pi * 62 * t * (1 - 0.3 * t)) * math.exp(-t * 13) * 1.4 + y * 1.1 * min(1, t / 0.02) * math.exp(-t * 2.1)
    return far(s, 0.5, 0.25)


def snap(rng):
    s = silence(0.12)
    add(s, shaped(band(noise(rng, 0.1), 300, 5200), 0.0004, 0.014), 0, 2.0)
    add(s, shaped(band(noise(rng, 0.05), 2500, 11000), 0.0002, 0.004), 0, 1.2)
    return far(s, 0.45, 0.35)


def whirr(rng, seconds):
    """A wheel of sparks: hiss that throbs with the turns, and a hum on top. Loops, because every tone fits in whole."""
    s = looped(rng, seconds, 500, 6000, 30)
    turns = round(17 * seconds) / seconds
    tones = [(round(f * seconds) / seconds, g) for f, g in ((410, 0.10), (822, 0.05), (1236, 0.03))]
    for i in range(len(s)):
        t = i / RATE
        throb = 0.55 + 0.45 * math.sin(2 * math.pi * turns * t)
        s[i] = s[i] * throb + sum(g * math.sin(2 * math.pi * f * t) for f, g in tones) * (0.5 + 0.5 * throb)
    return s


def kaboom(rng, pitch, seconds):
    """A blast close by: the crack, a punch in the stomach, and thunder that rolls away over the hills."""
    s = silence(1.4)
    phase = 0.0
    for i in range(len(s)):
        t = i / RATE
        phase += 2 * math.pi * pitch * (0.5 + 1.8 * math.exp(-t * 11)) / RATE
        s[i] += math.tanh(2.4 * math.sin(phase)) * math.exp(-t * 3.4) * min(1.0, t * 1200)
    add(s, shaped(band(noise(rng, 1.3), 35, 600), 0.001, 0.3), 0, 2.4)
    add(s, shaped(band(noise(rng, 0.3), 500, 8000), 0.0003, 0.03), 0, 1.3)
    out = far(s, seconds, 0.6)
    roll = band(noise(rng, seconds), 30, 190)
    for i, v in enumerate(roll):
        t = i / RATE
        roll[i] = v * 2.2 * min(1, t * 2) * math.exp(-t * 2.6 / seconds) * (0.6 + 0.4 * math.sin(t * 5.1) * math.sin(t * 2.3))
    return add(out, roll, 0.1)


def choir(rng, seconds):
    """Four voices sing one long ah."""
    n = int(seconds * RATE)
    s = [0.0] * n
    for pitch in (130.8, 196.0, 261.6, 329.6, 392.0):
        for _ in range(3):
            f0, sway, beat, phase = pitch * rng.uniform(0.994, 1.006), rng.uniform(4.6, 5.8), rng.uniform(0, 6), rng.random()
            for i in range(n):
                t = i / RATE
                phase = (phase + f0 * (1 + 0.007 * math.sin(2 * math.pi * sway * t + beat)) / RATE) % 1.0
                s[i] += ((phase / 0.6) ** 2 * (1 - phase / 0.6) * 6.75 if phase < 0.6 else 0.0) - 0.33
    out = silence(seconds)
    for freq, width, gain in ((740, 110, 1.0), (1180, 130, 0.7), (2700, 240, 0.25), (3500, 300, 0.12)):
        add(out, resonate(s, freq, width), 0, gain)
    for i in range(n):
        t = i / n
        out[i] *= min(1, t / 0.12) * min(1, (1 - t) / 0.06)
    return hall(hall(out, 0.7), 0.7)


def roar(rng):
    """A throat the size of a barn: rough low voice through moving formants, with fire in the breath."""
    seconds = 2.2
    n = int(seconds * RATE)
    s, phase, wobble = [], 0.0, 0.0
    for i in range(n):
        t = i / n
        wobble += (rng.uniform(-1, 1) - wobble) * 0.02
        f = (58 + 60 * math.sin(math.pi * min(1, t * 1.25)) ** 1.5) * (1 + 0.9 * wobble)
        phase = (phase + f / RATE) % 1.0
        growl = 0.6 + 0.4 * math.sin(2 * math.pi * 27 * i / RATE)
        s.append(((phase * 2 - 1) * growl + rng.uniform(-1, 1) * 0.35) * min(1, t / 0.08) * (1 - t) ** 0.8)
    out = silence(seconds)
    for freq, width, gain in ((330, 120, 1.0), (640, 160, 0.9), (1500, 420, 0.35), (2600, 700, 0.18)):
        add(out, resonate(s, freq, width), 0, gain)
    top = max(abs(v) for v in out)
    return far([math.tanh(2.2 * v / top) for v in out], 1.2, 0.3)


def wing(rng):
    n = 0.55
    s = band(noise(rng, n), 70, 900)
    return [v * math.sin(math.pi * i / len(s)) ** 2 * (1 + math.sin(2 * math.pi * 19 * i / RATE) * 0.3) for i, v in enumerate(s)]


def ringing(seconds):
    n = int(seconds * RATE)
    return [(math.sin(2 * math.pi * 5200 * i / RATE) + 0.6 * math.sin(2 * math.pi * 5227 * i / RATE)) * min(1, i / RATE / 0.05) * (1 - i / n) ** 1.6 for i in range(n)]


def save(name, samples, peak, loops=False):
    top = max(abs(v) for v in samples) or 1
    fade = int(0.01 * RATE)
    n = len(samples)
    data = bytearray()
    for i, v in enumerate(samples):
        k = 1.0 if loops else min(1.0, (n - i) / fade)
        data += struct.pack("<h", int(max(-1, min(1, v / top * peak * k)) * 32767))
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(bytes(data))
    print(f"{name}.wav {n / RATE:.2f} s {len(data) // 1024} KB")


def main():
    OUT.mkdir(exist_ok=True)
    rng = random.Random(1224)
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
    save("sleigh", gallop(rng, 2.1, 4), 0.6, loops=True)
    save("rip", rip(rng), 0.9)
    for i, pitch in enumerate((62, 54, 70), 1):
        save(f"boom{i}", boom(rng, pitch), 0.95)
    for i, pitch in enumerate((150, 175, 132), 1):
        save(f"bang{i}", bang(rng, pitch), 0.9)
    save("crackle", crackle(rng, 1.5), 0.8)
    save("rocket", rocket(rng), 0.8)
    save("handbell", handbell(rng), 0.7)
    save("mortar", mortar(rng), 0.9)
    looped(rng, 1.8, 900, 6500, 40)
    looped(rng, 1.2, 2200, 8000, 60)
    save("fountain", burning(random.Random(1), 7.0, 900, 6500, 40), 0.6, loops=True)
    save("fuse", burning(random.Random(2), 5.0, 2200, 8000, 60), 0.5, loops=True)
    save("sparkler", burning(random.Random(3), 9.0, 2600, 9500, 85), 0.5, loops=True)
    save("lighter", lighter(random.Random(4)), 0.8)
    save("thud", thud(random.Random(5)), 0.9)
    save("launch", launch(random.Random(6)), 0.95)
    save("snap", snap(rng), 0.9)
    save("whirr", whirr(rng, 1.5), 0.6, loops=True)
    save("kaboom", kaboom(rng, 46, 2.6), 0.97)
    save("komodo", kaboom(rng, 31, 6.0), 0.98)
    save("choir", choir(rng, 2.2), 0.8)
    save("roar", roar(rng), 0.95)
    save("wing", wing(rng), 0.8)
    save("ringing", ringing(3.2), 0.35)


main()
