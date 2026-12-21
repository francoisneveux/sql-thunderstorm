# SQL Thunderstorm demo video

Scripted, reproducible demo: Playwright drives the app and records the screen, then a click /
keystroke soundtrack and a soft generated music bed are added. Output:
`sql-thunderstorm-demo.mp4` in this folder. The `.mp4` and its `.gif` preview are committed (shown at the top of the
main README): re-record only when the demo really changes, each version stays in the git history.

| File | Role |
|---|---|
| `record.js` | Scenario (captions in English): Home, executions, History, Settings, accounts and passkeys, languages. Writes `out/video/*.webm` and `out/events.json` (click/key times) |
| `detect.py` | Finds the clicks in the recorded frames (the yellow demo cursor grows while pressed) → `out/clicks_video.json` |
| `sound.py` | Synthesizes clicks/keys aligned on those frames + the music, muxes them into the `.mp4` |
| `verify_sync.py` | Checks audio/image sync of a finished video |
| `preview.py` | Makes the silent `.gif` preview of the main README from the `.mp4` |

## Prerequisites (once)

```bash
cd demo
npm install
npx playwright install chromium
pip install -r requirements.txt --target pylib   # numpy + imageio-ffmpeg (bundles ffmpeg)
```

The dev SQL Servers must be running: `docker compose up -d` at the repository root.

## Record

The version number of the header is hidden in the video, so it does not go out of date at each release.

The scenario creates the first account and a passkey (Chromium's virtual authenticator, so no system dialog
shows), then signs in with each. Record against a **fresh** app instance, without any account, so the sign-in is
still off and the History page only shows the executions of the demo (no volume: configuration seeded from `appsettings.Development.json`, empty history):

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
python preview.py sql-thunderstorm-demo.mp4 sql-thunderstorm-demo.gif

docker stop sql-thunderstorm-demo
```

The demo edits data in the dev databases (`UPDATE`, then creates and drops an index), and every
run adds 10 to the stock of `Product A`.
