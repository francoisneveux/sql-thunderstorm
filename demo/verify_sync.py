"""Checks the final video: compares click moments seen in the frames with clicks heard in the audio."""
import os, subprocess, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "pylib"))
import numpy as np, imageio_ffmpeg
src = sys.argv[1]; ff = imageio_ffmpeg.get_ffmpeg_exe()
W, H, FPS = 640, 380, 25
raw = subprocess.run([ff, "-loglevel", "error", "-i", src, "-vf", f"fps={FPS},scale={W}:{H}", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"], capture_output=True, check=True).stdout
fr = np.frombuffer(raw, np.uint8).reshape(-1, H, W, 3).astype(np.int16)
area = ((fr[..., 0] > 225) & (fr[..., 1] > 165) & (fr[..., 1] < 225) & (fr[..., 2] < 90)).sum(axis=(1, 2))
pressed = area > np.median(area[area > 0]) * 1.45
vid = [i / FPS for i in range(1, len(pressed)) if pressed[i] and not pressed[i - 1]]
pcm = np.frombuffer(subprocess.run([ff, "-loglevel", "error", "-i", src, "-vn", "-ac", "1", "-ar", "48000", "-f", "s16le", "-"], capture_output=True, check=True).stdout, np.int16) / 32768
loud = np.abs(pcm) > 0.3
aud, last = [], -1.0
for i in np.flatnonzero(loud):
    t = i / 48000
    if t - last > 0.3:
        aud.append(t)
    last = t
d = [min((a - v for a in aud), key=abs) for v in vid]
d = [x for x in d if abs(x) < 0.5]
print(f"video clicks={len(vid)} audio clicks={len(aud)} matched={len(d)}")
print(f"audio - image (ms): median {np.median(d)*1000:+.0f}, max |x| {np.max(np.abs(d))*1000:.0f}, within 60 ms: {sum(abs(x) <= 0.06 for x in d)}/{len(d)}")
