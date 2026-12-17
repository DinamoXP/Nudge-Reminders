"""Synthesizes the 10 built-in notification sounds into Reminders/Assets/Sounds.

All sounds are generated here from sine waves and noise, so there are no
licensing questions. 22.05 kHz, 16-bit mono PCM WAV (what System.Media.SoundPlayer plays).

    python tools/make_sounds.py
"""
import os
import wave
import numpy as np

SR = 22050
OUT = os.path.join(os.path.dirname(__file__), "..", "Reminders", "Assets", "Sounds")


def t(sec):
    return np.arange(int(SR * sec)) / SR


def note(freq, dur, decay=6.0, partials=((1, 1.0),), attack=0.004):
    x = t(dur)
    s = sum(a * np.sin(2 * np.pi * freq * m * x) for m, a in partials)
    env = np.exp(-decay * x) * np.minimum(1, x / attack)
    return s * env


def place(track, sound, at):
    i = int(at * SR)
    end = min(len(track), i + len(sound))
    track[i:end] += sound[: end - i]


def canvas(dur):
    return np.zeros(int(SR * dur))


def finish(x, peak=0.7):
    x = x - np.mean(x)
    x = x / (np.max(np.abs(x)) + 1e-9) * peak
    fade = int(0.03 * SR)
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


BELL = ((1, 1.0), (2.76, 0.35), (5.4, 0.15), (8.93, 0.06))
WOOD = ((1, 1.0), (3.93, 0.25), (9.2, 0.05))
GLASS = ((1, 1.0), (2.32, 0.4), (4.25, 0.2), (6.63, 0.1))


def chime():
    c = canvas(1.4)
    place(c, note(1318.5, 1.1, 4.5, BELL), 0.0)   # E6
    place(c, note(1760.0, 1.1, 4.0, BELL), 0.16)  # A6
    return c


def bell():
    c = canvas(1.8)
    place(c, note(880.0, 1.8, 2.6, BELL), 0)
    place(c, note(883.0, 1.8, 2.6, ((1, 0.4),)), 0)  # slow beat for shimmer
    return c


def ding_dong():
    c = canvas(1.6)
    place(c, note(659.3, 0.9, 3.5, BELL), 0.0)   # E5
    place(c, note(523.3, 1.2, 3.0, BELL), 0.42)  # C5
    return c


def marimba():
    c = canvas(1.1)
    for i, f in enumerate((523.3, 659.3, 784.0)):  # C5 E5 G5
        place(c, note(f, 0.6, 9, WOOD, 0.002), i * 0.11)
    return c


def pop():
    x = t(0.18)
    f = 400 + 900 * np.exp(-x * 30)          # fast falling pitch
    phase = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(phase) * np.exp(-x * 28) * np.minimum(1, x / 0.002)
    c = canvas(0.5)
    place(c, s, 0)
    place(c, s * 0.6, 0.12)
    return c


def glass():
    c = canvas(1.5)
    place(c, note(2093.0, 1.5, 3.2, GLASS, 0.002), 0)   # C7
    place(c, note(2637.0, 1.2, 3.8, GLASS, 0.002), 0.09)  # E7
    return c


def pulse():
    c = canvas(0.6)
    beep = note(1046.5, 0.09, 8, ((1, 1.0), (3, 0.12)), 0.003)
    place(c, beep, 0.0)
    place(c, beep, 0.15)
    return c


def harp():
    def pluck(freq, dur):
        n = int(SR / freq)
        buf = np.random.default_rng(int(freq)).uniform(-1, 1, n)
        out = np.empty(int(SR * dur))
        for i in range(len(out)):
            out[i] = buf[i % n]
            buf[i % n] = 0.996 * 0.5 * (buf[i % n] + buf[(i + 1) % n])
        return out
    c = canvas(1.6)
    for i, f in enumerate((392.0, 493.9, 587.3, 784.0)):  # G4 B4 D5 G5
        place(c, pluck(f, 1.2), i * 0.09)
    return c


def breeze():
    x = t(1.6)
    env = np.sin(np.pi * np.minimum(1, x / 1.6)) ** 2
    s = sum(np.sin(2 * np.pi * f * x) * a for f, a in
            ((523.3, 1.0), (659.3, 0.7), (784.0, 0.6), (1046.5, 0.25)))
    s += 0.3 * np.sin(2 * np.pi * 1568.0 * x) * np.exp(-x * 2)
    return s * env


def alert():
    c = canvas(1.0)
    for rep in (0, 0.42):
        for i, f in enumerate((784.0, 987.8, 1318.5)):  # G5 B5 E6
            place(c, note(f, 0.22, 12, ((1, 1.0), (2, 0.2)), 0.002), rep + i * 0.08)
    return c


SOUNDS = {
    "chime": chime, "bell": bell, "dingdong": ding_dong, "marimba": marimba,
    "pop": pop, "glass": glass, "pulse": pulse, "harp": harp,
    "breeze": breeze, "alert": alert,
}


def write(name, x):
    data = (finish(x) * 32767).astype("<i2").tobytes()
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for name, fn in SOUNDS.items():
        write(name, fn())
        print(name, os.path.getsize(os.path.join(OUT, name + ".wav")), "bytes")
