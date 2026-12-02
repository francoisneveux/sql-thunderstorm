"""Synthesizes a click/keystroke soundtrack from events.json and muxes it into the demo video.

Usage: python sound.py <input.webm> <output-base>   (writes <output-base>.webm and <output-base>.mp4)
Pure stdlib for the audio; ffmpeg comes from imageio-ffmpeg (pip install -r requirements.txt --target pylib).
Reads out/events.json (record.js) and out/clicks_video.json (detect.py).
"""
import json
import math
import os
import random
import struct
import subprocess
import sys
import wave

sys.path.insert(0, os.path.join(os.path.dirname(__file__), "pylib"))
import imageio_ffmpeg  # noqa: E402

RATE = 48000
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")


def transient(freq, tau_ms, amp, noise_mix, length_ms, rng):
    """Short percussive sound: decaying sine + decaying noise."""
    n = int(RATE * length_ms / 1000)
    tau = RATE * tau_ms / 1000
    out = []
    for i in range(n):
        env = math.exp(-i / tau)
        tone = math.sin(2 * math.pi * freq * i / RATE)
        noise = rng.uniform(-1, 1)
        out.append(amp * env * ((1 - noise_mix) * tone + noise_mix * noise))
    return out


MUSIC_RATE = 24000
# Am - F - C - G (vi-IV-I-V), soft triads + bass, 4 s per chord
CHORDS = [
    [110.00, 220.00, 261.63, 329.63],
    [87.31, 174.61, 220.00, 261.63],
    [130.81, 196.00, 261.63, 329.63],
    [98.00, 196.00, 246.94, 293.66],
]
STEP = 4.0


def write_wav(path, samples, rate):
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1.0, min(1.0, v)) * 32767)) for v in samples))


def ambient_pad(duration):
    """Original generated pad: each chord fades in/out over 8 s (Hann windows overlapping by half,
    so the sum stays constant), slightly detuned sines, global fade in/out. Peak normalized to 1."""
    n = int(duration * MUSIC_RATE)
    out = [0.0] * n
    two_pi = 2 * math.pi
    k = 0
    while (k - 1) * STEP < duration:
        chord = CHORDS[k % len(CHORDS)]
        start, end = (k - 1) * STEP, (k + 1) * STEP
        i0, i1 = max(0, int(start * MUSIC_RATE)), min(n, int(end * MUSIC_RATE))
        voices = [(f, 0.55 if j == 0 else 0.35) for j, f in enumerate(chord)]
        for i in range(i0, i1):
            t = i / MUSIC_RATE
            window = math.sin(math.pi * (t - start) / (2 * STEP)) ** 2
            v = 0.0
            for f, a in voices:
                v += a * (math.sin(two_pi * f * t) + math.sin(two_pi * (f + 0.7) * t))
            out[i] += window * v
        k += 1
    fade_in, fade_out = 2.5 * MUSIC_RATE, 4.0 * MUSIC_RATE
    for i in range(n):
        g = min(1.0, i / fade_in, (n - i) / fade_out)
        out[i] *= g
    peak = max(1e-9, max(abs(v) for v in out))
    return [v / peak for v in out]


def align(events, onsets):
    """Maps script-clock times onto the video timeline. The Playwright video runs on its own clock
    (stretched by a few %), so: fit video = a * script + b on the clicks detected in the frames
    (detect.py), use the detected time for each matched click, the fitted line for everything else."""
    clicks = [e["t"] / 1000 for e in events if e["type"] == "click"]
    a, b = (onsets[-1] - onsets[0]) / (clicks[-1] - clicks[0]), 0.0
    b = onsets[0] - a * clicks[0]
    pairs = []
    for _ in range(3):  # refine: match, refit
        pairs = []
        for t in clicks:
            guess = a * t + b
            best = min(onsets, key=lambda o: abs(o - guess))
            if abs(best - guess) < 0.35:
                pairs.append((t, best))
        n = len(pairs)
        mx = sum(p[0] for p in pairs) / n
        my = sum(p[1] for p in pairs) / n
        a = sum((p[0] - mx) * (p[1] - my) for p in pairs) / sum((p[0] - mx) ** 2 for p in pairs)
        b = my - a * mx
    matched = dict(pairs)
    residuals = sorted(abs(v - (a * k + b)) for k, v in pairs)
    print(f"video = {a:.4f} * script + {b:+.3f} s; {len(pairs)}/{len(clicks)} clicks matched; "
          f"residual median {residuals[len(residuals) // 2] * 1000:.0f} ms, max {residuals[-1] * 1000:.0f} ms")
    pairs.sort()

    def to_video(t):
        """Piecewise-linear through the matched clicks (the clock drift is not perfectly linear)."""
        before = [p for p in pairs if p[0] <= t]
        after = [p for p in pairs if p[0] > t]
        if before and after:
            (x0, y0), (x1, y1) = before[-1], after[0]
            result = y0 + (t - x0) * (y1 - y0) / (x1 - x0)
        elif before:
            result = before[-1][1] + a * (t - before[-1][0])
        else:
            result = after[0][1] - a * (after[0][0] - t)
        return result

    return [{**e, "t": 1000 * matched.get(e["t"] / 1000, to_video(e["t"] / 1000))} for e in events]


def mix(track, sound, start_s):
    start = int(start_s * RATE)
    for i, v in enumerate(sound):
        j = start + i
        if 0 <= j < len(track):
            track[j] += v


def main():
    src, out_base = sys.argv[1], sys.argv[2]
    events = json.load(open(os.path.join(OUT, "events.json"), encoding="utf-8"))
    onsets_path = os.path.join(OUT, "clicks_video.json")
    if os.path.exists(onsets_path):
        events = align(events, json.load(open(onsets_path, encoding="utf-8")))
    rng = random.Random(42)

    duration = max(e["t"] for e in events) / 1000 + 5
    track = [0.0] * int(duration * RATE)

    for e in events:
        t = e["t"] / 1000
        if e["type"] == "click":
            # mouse button down, then release ~80 ms later (as in the script)
            mix(track, transient(3200, 2.0, 0.55, 0.45, 25, rng), t)
            mix(track, transient(2600, 1.6, 0.30, 0.50, 20, rng), t + 0.08)
        else:
            freq = 1700 + rng.uniform(-150, 150)
            mix(track, transient(freq, 2.5, 0.22 + rng.uniform(-0.04, 0.04), 0.6, 30, rng), t)

    peak = max(1e-9, max(abs(v) for v in track))
    scale = min(1.0, 0.9 / peak)
    wav_path = os.path.join(OUT, "clicks.wav")
    write_wav(wav_path, [v * scale for v in track], RATE)

    music_path = os.path.join(OUT, "music.wav")
    write_wav(music_path, ambient_pad(duration), MUSIC_RATE)

    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    # Music ~20 dB under the clicks (volume=0.09), gently low-passed
    graph = "[1:a]apad[c];[2:a]aresample=48000,lowpass=f=1800,volume=0.09,apad[m];[c][m]amix=inputs=2:normalize=0[a]"
    common = [ffmpeg, "-y", "-hide_banner", "-loglevel", "error", "-i", src, "-i", wav_path, "-i", music_path,
              "-filter_complex", graph, "-map", "0:v", "-map", "[a]", "-shortest"]
    subprocess.run(common + ["-c:v", "copy", "-c:a", "libopus", "-b:a", "96k", f"{out_base}.webm"], check=True)
    subprocess.run(common + ["-c:v", "libx264", "-preset", "medium", "-crf", "20", "-pix_fmt", "yuv420p",
                             "-c:a", "aac", "-b:a", "128k", "-movflags", "+faststart", f"{out_base}.mp4"], check=True)
    print(f"{len(events)} events, {sum(e['type'] == 'click' for e in events)} clicks")


if __name__ == "__main__":
    main()
