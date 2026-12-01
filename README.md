# BailScale

Local Rocket League replay analysis for Windows. Import demos, compare players, rank which stats line up with wins, and get on-device coaching notes. Nothing is uploaded.

## Features

- Replay library with groups
- Per-replay and group stats (core, boost, positioning, movement, heatmaps, and more)
- Analysis scores and outliers across selected games
- AI analysis: local feature ranking + written notes from a bundled small LLM
- Coach mode (Settings): raw searchable stats, custom feature equations, local tendency training
- Replay folder watcher for automatic import

## Requirements

- Windows 10/11
- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build from source
- [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (included with Windows 11)
- Optional for coaching notes: Qwen2.5-1.5B-Instruct GGUF (`qwen2.5-1.5b-instruct-q4_k_m.gguf`, ~1 GB) in `backend/Data/models/`

## Quick start (from source)

```powershell
# optional: put the GGUF model in backend\Data\models\
cd backend
dotnet run
```

The app starts the API and UI. In development it also launches the Blazor frontend.

## Package for friends (no SDK needed)

```powershell
.\package.ps1
```

That writes a self-contained folder to `publish\` (~1.2 GB with the model). Zip it and share. Recipients unzip and run **BailScale.exe**.

Their library starts empty. Your replays and settings are not included.

## Discord / sharing tips

- Share the GitHub link for source, or the `publish` zip for a ready-to-run build
- Do **not** commit the `.gguf` model or `bailscale.db` (they are gitignored)
- First coaching run can take a minute while the model loads

## Project layout

| Path | Role |
|------|------|
| `backend/` | Windows host, API, parser, ranking, local LLM coach |
| `frontend/` | Blazor WASM UI |
| `package.ps1` | Release packager → `publish/` |
| `backend/Data/models/` | Local GGUF + license notice |

## Privacy

Replays, notes, ranking, and the language model stay on the machine. BailScale does not send analysis to a server.

## License notes

- App code: use and share as you like for this project’s community distribution
- Bundled coaching weights: Qwen2.5 under Apache 2.0 — see `backend/Data/models/NOTICE.txt`
