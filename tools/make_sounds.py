#!/usr/bin/env python3
"""Synthesises AVARampart's sound effects and tunes into ../src/AVARampart/Sounds as 16-bit mono WAV.

Nothing is sampled: every effect is built here from square, triangle and
noise voices, and the tunes are new compositions. Run it from anywhere:
    python3 tools/make_sounds.py
"""
import math
import os
import random
import struct
import wave

RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "AVARampart", "Sounds")
RNG = random.Random(2026)


def write(name, samples, volume=0.7):
    peak = max(1e-9, max(abs(s) for s in samples))
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(s / peak * volume * 32767)) for s in samples))


def voice(kind, phase):
    p = phase % 1.0
    if kind == "square":
        return 1.0 if p < 0.5 else -1.0
    if kind == "pulse":
        return 1.0 if p < 0.25 else -1.0
    if kind == "tri":
        return 4 * p - 1 if p < 0.5 else 3 - 4 * p
    if kind == "saw":
        return 2 * p - 1
    return RNG.uniform(-1, 1)


def tone(seconds, f0, f1=None, kind="square", attack=0.004, release=1.0, vibrato=0.0, vib_rate=8.0, gain=1.0):
    """A note gliding from f0 to f1 (exponentially), with a short attack and a shaped decay."""
    n = int(RATE * seconds)
    f1 = f1 or f0
    out, phase, held = [], 0.0, 0.0
    for i in range(n):
        t = i / RATE
        f = f0 * (f1 / f0) ** (i / max(1, n - 1))
        if vibrato:
            f *= 1 + vibrato * math.sin(2 * math.pi * vib_rate * t)
        phase += f / RATE
        if kind == "noise":
            # Noise re-sampled at the voice's rate: a lower 'pitch' sounds rougher.
            if int(phase) != int(phase - f / RATE):
                held = RNG.uniform(-1, 1)
            s = held
        else:
            s = voice(kind, phase)
        env = min(1.0, t / attack) * (1 - i / n) ** release
        out.append(s * env * gain)
    return out


def silence(seconds):
    return [0.0] * int(RATE * seconds)


def cat(*parts):
    out = []
    for p in parts:
        out.extend(p)
    return out


def mix(*parts):
    n = max(len(p) for p in parts)
    out = [0.0] * n
    for p in parts:
        for i, v in enumerate(p):
            out[i] += v
    return out


NOTES = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def hz(note):
    n = NOTES[note[0]]
    rest = note[1:]
    while rest and rest[0] in "#b":
        n += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 440.0 * 2 ** ((12 * (int(rest) + 1) + n - 69) / 12)


def tune(bpm, lead, bass, kind="pulse"):
    """Two voices: a lead and a bass line, as (note, beats) lists; '-' is a rest."""
    beat = 60.0 / bpm

    def line(notes, k, gain, release):
        out = []
        for note, beats in notes:
            d = beats * beat
            out.extend(silence(d) if note == "-" else tone(d, hz(note), kind=k, release=release, gain=gain))
        return out

    return mix(line(lead, kind, 0.55, 0.6), line(bass, "tri", 0.6, 0.3))


def main():
    os.makedirs(OUT, exist_ok=True)
    # Choosing and building: a click, a refusal, a stone set down, a turn, a cannon dropped into place.
    write("Select.wav", tone(0.035, 1400, 1300, "pulse", release=1.2), 0.3)
    write("Denied.wav", tone(0.16, 140, 120, "square", release=0.4), 0.35)
    write("Place.wav", cat(tone(0.04, 260, 160, "noise", release=1.5), tone(0.1, 180, 120, "tri", release=1.3)), 0.6)
    write("Rotate.wav", tone(0.04, 700, 900, "pulse", release=1.0), 0.25)
    write("CannonSet.wav", cat(tone(0.06, 200, 120, "noise", release=1.2), tone(0.08, 330, 330, "square", release=0.8, gain=0.6), tone(0.12, 440, 440, "tri", release=0.9)), 0.55)
    # The guns: the player's heavy boom, the ships' distant pop, and where the balls come down.
    write("Fire.wav", mix(tone(0.35, 220, 40, "noise", release=1.0), tone(0.25, 110, 45, "tri", release=1.0, gain=0.8)), 0.8)
    write("EnemyFire.wav", mix(tone(0.2, 600, 150, "noise", release=1.4), tone(0.15, 160, 90, "tri", release=1.2, gain=0.5)), 0.45)
    write("Splash.wav", mix(tone(0.45, 3000, 800, "noise", attack=0.01, release=0.9), tone(0.2, 400, 200, "tri", release=1.5, gain=0.3)), 0.4)
    write("Thud.wav", mix(tone(0.25, 300, 60, "noise", release=1.2), tone(0.2, 80, 45, "tri", release=1.0)), 0.5)
    write("WallHit.wav", cat(mix(tone(0.12, 900, 200, "noise", release=0.8), tone(0.1, 120, 60, "tri")), *[tone(0.03, RNG.uniform(400, 1200), None, "noise", release=0.7, gain=0.6) for _ in range(6)]), 0.65)
    write("CannonLost.wav", mix(tone(1.0, 600, 30, "noise", release=0.7), tone(0.9, 180, 30, "saw", release=0.9, gain=0.5)), 0.85)
    # Ships: a timber crack when hit, and going down with a long gurgle.
    write("ShipHit.wav", cat(tone(0.05, 1800, 600, "noise", release=0.6), tone(0.18, 140, 90, "square", release=1.1, gain=0.6)), 0.6)
    write("Sink.wav", cat(mix(tone(0.3, 700, 100, "noise", release=0.8), tone(0.3, 160, 60, "saw", release=1.0, gain=0.5)),
                          *[tone(0.06, f, f * 1.6, "tri", release=0.8, gain=0.5) for f in (300, 260, 340, 220, 280, 200, 240)]), 0.7)
    # Raiders: a horn as they land, a cry as they fall, the axe on stone.
    write("RaiderLand.wav", cat(tone(0.25, hz("D4"), hz("D4"), "saw", attack=0.03, release=0.4, vibrato=0.01), tone(0.4, hz("A3"), hz("A3"), "saw", attack=0.02, release=0.6, vibrato=0.01)), 0.5)
    write("RaiderDie.wav", tone(0.18, 900, 300, "square", release=1.4), 0.35)
    write("Hack.wav", cat(tone(0.03, 2500, 1500, "noise", release=0.8), tone(0.08, 500, 300, "square", release=1.5, gain=0.5)), 0.5)
    # A keep walled in: a bright chord. The clock running out: a tick.
    write("Enclose.wav", cat(*[tone(0.07, hz(n), kind="pulse", release=0.5) for n in ["C5", "E5", "G5"]], mix(tone(0.45, hz("C6"), kind="tri", release=0.9), tone(0.45, hz("G5"), kind="tri", release=0.9, gain=0.6))), 0.5)
    write("Tick.wav", tone(0.03, 1800, 1700, "square", release=1.5), 0.25)
    write("FleetSunk.wav", cat(*[tone(0.08, hz(n), kind="pulse", release=0.5) for n in ["G5", "C6", "E6", "G6"]], tone(0.35, hz("C7"), kind="tri", release=0.9)), 0.45)

    # Tunes, written for this game. The battle: a drum roll and a call to the guns, in D.
    drums = cat(*[tone(0.08, 180, 90, "noise", release=1.5) for _ in range(6)], silence(0.05))
    call = tune(144,
        [("D4", 0.5), ("D4", 0.25), ("D4", 0.25), ("A4", 0.75), ("F#4", 0.25), ("A4", 0.5), ("D5", 1.5), ("-", 0.5)],
        [("D2", 1), ("A2", 1), ("D2", 1), ("A2", 1)], kind="square")
    write("BattleStart.wav", cat(drums, call), 0.65)
    # The repair: a busy little work song with hammer knocks.
    work = tune(160,
        [("G4", 0.5), ("B4", 0.5), ("D5", 0.5), ("B4", 0.5), ("C5", 0.5), ("A4", 0.5), ("G4", 1)],
        [("G2", 1), ("D3", 1), ("C3", 1), ("G2", 1)], kind="pulse")
    knocks = cat(*[cat(tone(0.04, 400, 200, "noise", release=1.5), silence(0.335)) for _ in range(8)])
    write("RepairStart.wav", mix(work, [k * 0.5 for k in knocks]), 0.6)
    # A flag lost: a slow fall.
    write("FlagLost.wav", tune(76,
        [("A4", 1), ("F4", 1), ("E4", 1), ("C#4", 2)],
        [("D3", 2), ("A2", 3)], kind="tri"), 0.6)
    # The coast is lost: longer, lower, in D minor.
    write("GameOver.wav", tune(70,
        [("D5", 1), ("C5", 1), ("A4", 1), ("Bb4", 1), ("G4", 1), ("E4", 1), ("D4", 2)],
        [("D2", 2), ("F2", 2), ("G2", 2), ("D2", 2)], kind="square"), 0.6)
    print("sounds written to", os.path.normpath(OUT))


if __name__ == "__main__":
    main()
