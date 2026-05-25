# Jellyfin Quickstart

This guide is the fastest way to run `music-algo` with Jellyfin locally.

## Prerequisites

- Docker Desktop (or Docker Engine + Compose plugin)
- Python 3
- .NET 8 SDK

## Quick Path (single command)

From repo root:

```bash
tools/jellyfin_quickstart.sh /absolute/path/to/your/music
```

If you skip the argument, it uses `./data/jellyfin/media`.

## What the script does

1. Verifies required tools (`docker`, `docker compose`, `python3`, `tools/dotnet8.sh`).
2. Generates sample data if not present.
3. Starts Jellyfin via `docker compose up -d`.
4. Builds and installs plugin DLLs into Jellyfin config.
5. Restarts Jellyfin so plugin changes are loaded.

## Manual Setup (if you prefer)

```bash
cp .env.example .env
# edit .env and set JELLYFIN_AUDIO_PATH=/absolute/path/to/your/music

python3 tools/sample_data_generate.py
docker compose up -d
tools/jellyfin_plugin_install.sh
docker compose restart jellyfin
```

## Verify It Works

Open Jellyfin:

- http://localhost:8096

Then:

1. Complete initial setup.
2. Add Music library path from:
   - `/media`
   - `/media/billboard_audio`
3. Play some tracks.
4. Confirm events are being captured:

```bash
tail -n 20 data/jellyfin/config/plugins/MusicAlgo.Jellyfin.Plugin/play_events.jsonl
```

## Train Baseline Model with 50k Data Points

Use real Jellyfin play logs plus simulation:

```bash
python3 tools/train_custom_model.py
```

Outputs are written to:

- `data/training/play_events_50000.json`
- `data/training/track_embeddings.json`
- `data/training/user_embeddings.json`
- `data/training/item_similarities.json`
- `data/training/training_stats.json`

## Troubleshooting

- Docker daemon not running:
  - Start Docker Desktop, then rerun the script.
- .NET 8 not found:
  - Install .NET 8 SDK and verify `tools/dotnet8.sh` works.
- Plugin changes not visible:
  - Run `tools/jellyfin_plugin_install.sh` and `docker compose restart jellyfin`.
