# Jellyfin integration plan

This repo provides a Jellyfin adapter layer and a core recommendation engine. A real plugin
should bind these to Jellyfin server APIs for library access, playback events, and playlists.

## Expected Jellyfin hooks

- Playback events: capture start/stop and progress to build play events.
- Library access: read track metadata and album/grouping data.
- Playlist APIs: create or update playlists for Billboard outputs.
- Home sections: expose recommendation sections (Next Up, Discovery, Latest).

## Data flow

1. Ingest playback events into a local store.
2. Build/update user embeddings daily (scheduled task).
3. Query the core engine to produce recommendation candidates.
4. Surface results in home sections and radio/next-up queues.
5. Use Billboard metadata to build playlists after fuzzy matching.

## Configuration

Suggested settings to expose in the plugin configuration:
- Embeddings path (JSON file with trackId -> vector)
- Billboard metadata path (data/billboard/hot_100_2024_2025.json)
- Candidate count and result count
- Billboard match threshold
- Daily refresh time

## Notes

The adapter layer in src/MusicAlgo.Jellyfin.Adapter is dependency-free. The actual
plugin will need to reference Jellyfin server assemblies and map these operations to
Jellyfin's plugin interfaces.

For local development, use tools/jellyfin_plugin_install.sh to copy the plugin
DLLs into data/jellyfin/config/plugins/MusicAlgo, then restart Jellyfin.

The plugin skeleton in src/MusicAlgo.Jellyfin.Plugin targets Jellyfin 10.9.11 packages.
Adjust package versions if your server version differs.
