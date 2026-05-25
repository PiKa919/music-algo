# AGENTS Guide for music-algo

This document is for humans and coding agents working in this repository.

It explains:
- what this repo does
- how to run it quickly
- architecture and boundaries
- what to change carefully
- what not to change without a migration plan
- quality checks before merging

## 1. Repo Purpose

`music-algo` is a Jellyfin-oriented recommendation engine scaffold.

Main goals:
- capture playback signals
- build track and user representations
- produce recommendation candidates
- integrate with Jellyfin plugin workflows

This repo is the recommendation intelligence layer, not a full media hosting platform.

## 2. Quick Use (Local)

Prerequisites:
- Docker + Compose plugin
- Python 3
- .NET 8 SDK

Recommended bootstrap:

```bash
tools/jellyfin_quickstart.sh /absolute/path/to/your/music
```

Then open:
- `http://localhost:8096`

Verify event capture:

```bash
tail -n 20 data/jellyfin/config/plugins/MusicAlgo.Jellyfin.Plugin/play_events.jsonl
```

Train baseline artifacts:

```bash
python3 tools/train_custom_model.py
```

## 3. High-Level Architecture

Code areas:
- `src/MusicAlgo.Recs.Core`: model logic, ranking, similarity, matching
- `src/MusicAlgo.Jellyfin.Adapter`: adapter/facade between plugin and core
- `src/MusicAlgo.Jellyfin.Plugin`: plugin hosting, event capture, Jellyfin wiring
- `tests/MusicAlgo.Recs.Core.Tests`: regression unit tests
- `tools/`: scripts for setup, data generation, training, install
- `data/`: local data and generated artifacts

Primary flow:
1. Jellyfin playback events are captured in plugin storage.
2. Training script consumes real or sample events.
3. Synthetic expansion creates larger datasets when needed.
4. Artifacts are written to `data/training` (or env-configured output path).
5. Recommendation core consumes embeddings/events to rank candidates.

## 4. Data and Model Artifact Locations

Default model/training output directory:
- `data/training`

Expected artifacts:
- `play_events_<N>.json`
- `track_embeddings.json`
- `user_embeddings.json`
- `item_similarities.json`
- `training_stats.json`

Runtime overrides for training script:
- `TRAINING_TARGET_EVENTS`
- `TRAINING_OUTPUT_DIR`

Docker media path override:
- `JELLYFIN_AUDIO_PATH`

## 5. Safe-Change Rules

Safe to change with tests:
- scoring weights and thresholds in recommendation logic
- synthetic data generation distributions
- matching heuristics and normalization logic
- plugin service wiring additions
- docs and onboarding scripts

Change carefully (must include tests + validation):
- interfaces in `MusicAlgo.Recs.Core` (`IEmbeddingStore`, `IPlayEventStore`, `ITrackLibrary`)
- serialization formats for event/model JSON outputs
- plugin event handling and path resolution
- recommendation mode semantics (`NextTrack`, `Discovery`, `LatestPlaylist`, `RandomAlbum`)

Do not change casually:
- target framework (`net8.0`) without full solution migration plan
- output file contracts consumed by scripts/tests without backward compatibility handling
- default plugin data paths without updating docs/scripts/tests

## 6. Known Limitations

Current limitations to keep in mind:
- baseline training is heuristic/synthetic expansion, not deep model training
- ANN implementation is brute-force and may not scale to very large catalogs
- plugin integration is still evolving toward deeper Jellyfin UX hooks
- generated artifacts can be large and may not belong in production commits

## 7. Required Validation Before Merge

Run these from repo root:

```bash
tools/dotnet8.sh build MusicAlgo.sln
tools/dotnet8.sh test tests/MusicAlgo.Recs.Core.Tests/MusicAlgo.Recs.Core.Tests.csproj
```

If plugin/service changes were made:

```bash
tools/jellyfin_plugin_install.sh
docker compose restart jellyfin
```

If training logic changed:

```bash
python3 tools/train_custom_model.py
```

## 8. Change Workflow for Contributors and Agents

1. Read this file and `README.md` first.
2. Keep edits small and scoped to one concern.
3. Add or update tests for behavior changes.
4. Verify build + tests locally.
5. Update docs if any command/path/contract changes.
6. Commit in logical chunks (`feat`, `fix`, `test`, `docs`, `refactor`).

## 9. Definition of Done

A change is done only when:
- code compiles
- relevant tests pass
- no broken quickstart paths
- docs reflect behavior
- output contracts are preserved or intentionally migrated

## 10. Notes for Agent Authors

When creating automation around this repo:
- prefer deterministic seeds in synthetic data/evaluation tests
- isolate temp output in tests to avoid polluting `data/training`
- do not assume absolute machine-specific paths
- avoid destructive git operations and do not revert unrelated local changes
