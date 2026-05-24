# music-algo

Recommendation engine core for Jellyfin integration. This repo does not download or distribute audio. Provide your own licensed audio library.

What is here:
- C# core library with ingestion, matching, and recommendation scaffolding.
- Billboard metadata preparation script (metadata only).
- Billboard metadata fetch script (open source dataset, metadata only).
- Synthetic sample data generator for quick local testing.
- Jellyfin adapter layer and integration notes.
- Jellyfin plugin skeleton (version-locked to Jellyfin 10.9.11 packages).
- Docker Compose file to run Jellyfin locally.
- Kaggle dataset fetch script for open-source music metadata.

Quick start:
1. Run tools/billboard_fetch.py to download metadata (or place CSV/JSON in data/source/).
2. Run tools/billboard_prepare.py to produce data/billboard/hot_100_2024_2025.json.
3. (Optional) Run tools/kaggle_fetch.py to download an open Kaggle dataset.
4. (Optional) Run tools/sample_data_generate.py to create sample tracks, embeddings, and play events.
5. (Optional) Run the sample app: tools/dotnet8.sh run --project src/MusicAlgo.Recs.Sample
6. Use MusicAlgo.Recs.Core to match Billboard entries to your library.
7. Run Jellyfin locally: docker compose up -d
8. Install the dev plugin into the local Jellyfin config: tools/jellyfin_plugin_install.sh

Notes:
- .NET 8 is required for the net8.0 projects. If dotnet points to 10.x, use tools/dotnet8.sh.
- Docker Desktop must be running before `docker compose up -d` will work.

Next steps: wire a Jellyfin plugin and playback events once the target Jellyfin version is pinned.
See docs/jellyfin-integration.md for the integration plan.
