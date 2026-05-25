# music-algo

Music recommendation engine + Jellyfin plugin scaffold.

This project focuses on the intelligence layer:
- collaborative filtering
- content-based similarity
- user/track embeddings

It does not download or distribute copyrighted audio. Bring your own licensed library.

## Minimal Jellyfin Integration (5 minutes)

### 1. Prerequisites
- Docker Desktop (or Docker Engine + Compose plugin)
- Python 3
- .NET 8 SDK

### 2. Clone and run quickstart

```bash
git clone <your-repo-url>
cd music-algo

# Option A: use default local media folder (./data/jellyfin/media)
tools/jellyfin_quickstart.sh

# Option B: point to your existing music folder
tools/jellyfin_quickstart.sh /absolute/path/to/your/music
```

### 3. Open Jellyfin
- URL: http://localhost:8096
- During setup, add a Music library path using:
	- `/media` or
	- `/media/billboard_audio`

### 4. Verify plugin output
After playing a few tracks, check generated play events:

```bash
tail -n 20 data/jellyfin/config/plugins/MusicAlgo.Jellyfin.Plugin/play_events.jsonl
```

### 5. Generate a larger training dataset (optional)

```bash
python3 tools/train_custom_model.py
```

This writes 50,000 training events and model artifacts to `data/training/`.

## What This Repo Contains

- `src/MusicAlgo.Recs.Core`: recommendation primitives and ranking logic
- `src/MusicAlgo.Jellyfin.Adapter`: adapter models/facade for Jellyfin integration
- `src/MusicAlgo.Jellyfin.Plugin`: Jellyfin plugin host integration
- `tools/sample_data_generate.py`: synthetic seed dataset generator
- `tools/train_custom_model.py`: 50k dataset + baseline model training artifacts
- `tools/jellyfin_plugin_install.sh`: build + install plugin binaries
- `tools/jellyfin_quickstart.sh`: one-command local setup

## Configuration

`docker-compose.yml` uses:

```bash
JELLYFIN_AUDIO_PATH
```

If not set, it defaults to `./data/jellyfin/media`.

You can create a local `.env` from `.env.example`:

```bash
cp .env.example .env
```

Then set your path and run:

```bash
docker compose up -d
```

## Common Commands

```bash
# Build all .NET projects (using repo helper)
tools/dotnet8.sh build MusicAlgo.sln

# Install plugin DLLs into local Jellyfin config
tools/jellyfin_plugin_install.sh

# Restart Jellyfin container
docker compose restart jellyfin

# Run sample recommendation app
tools/dotnet8.sh run --project src/MusicAlgo.Recs.Sample
```

## Architecture Notes

See:
- `docs/jellyfin-quickstart.md` for end-to-end integration steps
- `docs/jellyfin-integration.md` for architecture and plugin hooks

## Contributor and Agent Docs

- `AGENTS.md` for the canonical contributor/agent handbook
- `AGENTS.html` for the same handbook in HTML format

## Recommended Pretrained Models to Evaluate

For future upgrades beyond the baseline model in this repo, start with:
- OpenL3 (audio embeddings)
- CLAP / music-text audio embeddings
- MERT or related pretrained music representation transformers

Use these to initialize track vectors, then fine-tune ranking with your Jellyfin play logs.
