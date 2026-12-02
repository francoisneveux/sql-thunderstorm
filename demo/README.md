# SQL Thunderstorm demo video

Scripted, reproducible demo: Playwright drives the app and records the screen, then a click /
keystroke soundtrack and a soft generated music bed are added. Output: `sql-thunderstorm-demo.webm` and
`sql-thunderstorm-demo.mp4` in this folder.

| File | Role |
|---|---|
| `record.js` | Scenario (captions in French): Home, executions, History, Settings. Writes `out/video/*.webm` and `out/events.json` (click/key times) |
| `detect.py` | Finds the clicks in the recorded frames (the yellow demo cursor grows while pressed) → `out/clicks_video.json` |
| `sound.py` | Synthesizes clicks/keys aligned on those frames + the music, muxes them into `.webm` and `.mp4` |
| `verify_sync.py` | Checks audio/image sync of a finished video |

## Prerequisites (once)

```bash
cd demo
npm install
npx playwright install chromium
pip install -r requirements.txt --target pylib   # numpy + imageio-ffmpeg (bundles ffmpeg)
```

The dev SQL Servers must be running: `docker compose up -d` at the repository root.

## Record

The scenario does not sign in: leave the optional authentication off (`SqlThunderstorm:Auth:Enabled`,
the default). Record against a **fresh** app instance, so the History page only shows the executions of the
demo (no volume: configuration seeded from `appsettings.Development.json`, empty history):

```bash
# from the repository root
docker build -t sql-thunderstorm-demo -f SqlThunderstorm.Web/Dockerfile .
docker run -d --rm --name sql-thunderstorm-demo --network sql-thunderstorm_default \
  -e ASPNETCORE_ENVIRONMENT=Development -p 18999:8080 sql-thunderstorm-demo

cd demo
node record.js http://localhost:18999
python detect.py out/video/<id>.webm
python sound.py out/video/<id>.webm sql-thunderstorm-demo
python verify_sync.py sql-thunderstorm-demo.mp4

docker stop sql-thunderstorm-demo
```

The demo edits data in the dev databases (`UPDATE`, then creates and drops an index), and every
run adds 10 to the stock of `Product A`.
