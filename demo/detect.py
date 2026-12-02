"""Finds mouse-down moments in the recorded video: the demo cursor (yellow dot) grows from 18 to 26 px
while the button is pressed. Prints the onset times (s) and writes them to clicks_video.json."""
import json, os, subprocess, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "pylib"))
import numpy as np, imageio_ffmpeg

src = sys.argv[1]
W, H, FPS = 640, 380, 25
cmd = [imageio_ffmpeg.get_ffmpeg_exe(), "-loglevel", "error", "-i", src, "-vf", f"fps={FPS},scale={W}:{H}", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"]
raw = subprocess.run(cmd, capture_output=True, check=True).stdout
frames = np.frombuffer(raw, np.uint8).reshape(-1, H, W, 3).astype(np.int16)
r, g, b = frames[..., 0], frames[..., 1], frames[..., 2]
area = ((r > 225) & (g > 165) & (g < 225) & (b < 90)).sum(axis=(1, 2))
base = np.median(area[area > 0])
pressed = area > base * 1.45
onsets = [i / FPS for i in range(1, len(pressed)) if pressed[i] and not pressed[i - 1]]
print(f"frames={len(area)} cursor_area_median={base:.0f} pressed_frames={pressed.sum()} onsets={len(onsets)}")
json.dump(onsets, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", "clicks_video.json"), "w"))
ev = [e["t"] / 1000 for e in json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", "events.json"))) if e["type"] == "click"]
d = [min((o - t for o in onsets), key=abs) for t in ev]
print("event->video offsets (s):", " ".join(f"{x:+.2f}" for x in d))
