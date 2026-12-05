"""Makes the silent animated preview shown at the top of the main README from the start of a finished video.

Usage: python preview.py <video.mp4> <output.gif>
"""
import os, subprocess, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "pylib"))
import imageio_ffmpeg

# The first 44 s (two executions, on two groups), 1.8 times faster
START, LENGTH, SPEED = "1.5", "44", 1.8
graph = (f"setpts=PTS/{SPEED},fps=10,scale=960:-1:flags=lanczos,split[a][b];"
         "[a]palettegen=max_colors=96:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle")
subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-loglevel", "error", "-ss", START, "-t", LENGTH,
                "-i", sys.argv[1], "-vf", graph, "-loop", "0", sys.argv[2]], check=True)
