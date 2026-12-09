"""Cozy interface sounds for Astro Blitz, synthesized (no samples).

All notes come from G major pentatonic (G A B D E), the key of the menu
music (Background.ogg, estimated by chroma: G 44 %, B 18 %, D 10 %), so any
sound plays in tune with the music and with any other sound of the set.

Two timbres:
  kalimba - a metal tine: round fundamental, a soft inharmonic overtone,
            medium ring.
  madeira - a wooden bar (marimba-like): a short "tok", the 4th partial
            gives the wood, very little ring.

Usage: python synth_cozy_ui.py <preview folder> [<game folder>]
Writes <timbre>/<Sound>.wav (44.1 kHz, mono, 16 bit, peak -3 dBFS) and
preview_<timbre>.wav with every sound in a row into the preview folder.
With a game folder, also writes the chosen set (MIX: wood for the everyday
touches, kalimba for what matters) there as Cozy_<Sound>.wav. The game uses
Assets/AstroCrawler/Audio/UI/Cozy; the volumes live in
AstroCrawlerSoundBuilder, since these files are louder than the old clicks.

Chosen by the user on 08/12/2026 from the three previews: "misto".
"""

import math
import os
import random
import struct
import sys
import wave

SR = 44100
PEAK = 10 ** (-3 / 20)


def note(name):
    """Frequency of a note like 'G4' (A4 = 440 Hz)."""
    steps = {"C": -9, "D": -7, "E": -5, "F": -4, "G": -2, "A": 0, "B": 2}
    pitch, octave = name[:-1], int(name[-1])
    semis = steps[pitch[0]] + (1 if "#" in pitch else 0) + (octave - 4) * 12
    return 440.0 * 2 ** (semis / 12)


TIMBRES = {
    # (partial ratio, amplitude, decay seconds)
    "kalimba": dict(partials=[(1.0, 1.0, 0.32), (2.0, 0.10, 0.12), (5.4, 0.12, 0.05)],
                    attack=0.003, click=0.10),
    "madeira": dict(partials=[(1.0, 1.0, 0.09), (4.0, 0.35, 0.025), (9.9, 0.10, 0.008)],
                    attack=0.0015, click=0.22),
}


def strike(buf, start, freq, timbre, gain=1.0, ring=1.0, rng=None):
    """Adds one struck note to buf (a list of floats) at sample start."""
    spec = TIMBRES[timbre]
    longest = max(p[2] for p in spec["partials"]) * ring
    length = int(SR * min(longest * 7, 2.5))
    attack = max(1, int(SR * spec["attack"]))
    need = start + length
    if len(buf) < need:
        buf.extend([0.0] * (need - len(buf)))
    for i in range(length):
        t = i / SR
        env_a = min(1.0, i / attack)
        v = 0.0
        for ratio, amp, decay in spec["partials"]:
            f = freq * ratio
            if f > SR * 0.45:
                continue
            v += amp * math.exp(-t / (decay * ring)) * math.sin(2 * math.pi * f * t)
        buf[start + i] += gain * env_a * v
    # The mallet: a few ms of soft, low-passed noise for the "touch".
    if spec["click"] > 0:
        rng = rng or random.Random(1)
        prev = 0.0
        for i in range(int(SR * 0.004)):
            prev = prev * 0.7 + rng.uniform(-1, 1) * 0.3
            buf[start + i] += gain * spec["click"] * prev * (1 - i / (SR * 0.004))


def soft_swell(buf, start, freqs, seconds, gain):
    """A quiet sustained chord that fades in and out (sine, slightly detuned)."""
    length = int(SR * seconds)
    need = start + length
    if len(buf) < need:
        buf.extend([0.0] * (need - len(buf)))
    for i in range(length):
        t = i / SR
        env = math.sin(math.pi * min(1.0, t / seconds)) ** 2
        v = sum(math.sin(2 * math.pi * f * t) + 0.5 * math.sin(2 * math.pi * f * 1.003 * t) for f in freqs)
        buf[start + i] += gain * env * v / len(freqs)


def finish(buf, tail=0.02):
    """Normalizes to the target peak and fades the last samples."""
    peak = max(abs(v) for v in buf) or 1.0
    out = [v * PEAK / peak for v in buf]
    fade = int(SR * tail)
    for i in range(min(fade, len(out))):
        out[-1 - i] *= i / fade
    return out


def write(path, samples):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, v)) * 32767)) for v in samples))


def at(seconds):
    return int(SR * seconds)


def build(timbre):
    """Returns {sound name: samples}. Names match the Sound enum."""
    s = {}

    # Tap: the plain touch. Mid register, short.
    b = []
    strike(b, 0, note("D5"), timbre, ring=0.6)
    s["Tap"] = finish(b)

    # Navigate (tabs, chips): lighter, a step up.
    b = []
    strike(b, 0, note("E5"), timbre, gain=0.8, ring=0.5)
    s["Navigate"] = finish(b)

    # Toggle: two quick notes, a third apart.
    b = []
    strike(b, 0, note("B4"), timbre, ring=0.5)
    strike(b, at(0.06), note("D5"), timbre, ring=0.6)
    s["Toggle"] = finish(b)

    # Back: lower than the tap, so "back" falls.
    b = []
    strike(b, 0, note("G4"), timbre, ring=0.6)
    s["Back"] = finish(b)

    # Select (ship, stage): the root an octave up, a little more ring. The
    # coins and the card knocks pitch this one up the scale, so it is one note.
    b = []
    strike(b, 0, note("G5"), timbre, ring=0.8)
    s["Select"] = finish(b)

    # Denied: low and muted, two notes falling (no error buzz).
    b = []
    strike(b, 0, note("D4"), timbre, gain=0.9, ring=0.35)
    strike(b, at(0.07), note("B3"), timbre, gain=0.9, ring=0.35)
    s["Denied"] = finish(b)

    # Play (start a stage): a rising G major arpeggio that settles on the
    # octave, over a quiet swell of the chord.
    b = []
    for i, n in enumerate(["G4", "B4", "D5", "G5"]):
        strike(b, at(0.07 * i), note(n), timbre, gain=0.9 if i < 3 else 1.0, ring=1.4 if i == 3 else 0.9)
    strike(b, at(0.21), note("D6"), timbre, gain=0.25, ring=1.2)
    soft_swell(b, 0, [note("G3"), note("D4"), note("B4")], 1.1, 0.18)
    s["Play"] = finish(b, tail=0.08)

    return s


def preview(sounds, order):
    gap = at(0.45)
    out = []
    for name in order:
        out.extend(sounds[name])
        out.extend([0.0] * gap)
    return out


MIX = {"Tap": "madeira", "Navigate": "madeira", "Toggle": "madeira", "Back": "madeira",
       "Denied": "madeira", "Select": "kalimba", "Play": "kalimba"}


def main():
    root = sys.argv[1]
    game = sys.argv[2] if len(sys.argv) > 2 else None
    order = ["Tap", "Navigate", "Toggle", "Back", "Select", "Denied", "Play"]
    built = {}
    for timbre in TIMBRES:
        sounds = build(timbre)
        built[timbre] = sounds
        for name, samples in sounds.items():
            write(os.path.join(root, timbre, name + ".wav"), samples)
        write(os.path.join(root, "preview_" + timbre + ".wav"), preview(sounds, order))
        print(timbre, ", ".join(f"{n} {len(v) / SR:.2f}s" for n, v in sounds.items()))
    mixed = {name: built[timbre][name] for name, timbre in MIX.items()}
    write(os.path.join(root, "preview_misto.wav"), preview(mixed, order))
    if game:
        for name, samples in mixed.items():
            write(os.path.join(game, "Cozy_" + name + ".wav"), samples)
        print("game set ->", game)


if __name__ == "__main__":
    main()
