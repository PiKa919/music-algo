#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "${ROOT_DIR}"

EVENT_FILE="data/jellyfin/config/plugins/MusicAlgo.Jellyfin.Plugin/play_events.jsonl"

if ! command -v docker >/dev/null 2>&1; then
  echo "docker is required but not found"
  exit 1
fi

if ! docker compose version >/dev/null 2>&1; then
  echo "docker compose plugin is required but not found"
  exit 1
fi

echo "Bringing up jellyfin via docker compose..."
docker compose up -d jellyfin

echo "Installing plugin binaries..."
bash tools/jellyfin_plugin_install.sh

echo "Restarting jellyfin to load plugin..."
docker compose restart jellyfin

mkdir -p "$(dirname "${EVENT_FILE}")"
if [[ ! -f "${EVENT_FILE}" ]]; then
  : > "${EVENT_FILE}"
fi

echo "Validating play_events.jsonl is writable..."
echo "{\"userId\":\"e2e-smoke\",\"trackId\":\"e2e-track\",\"timestampUtc\":\"$(date -u +%Y-%m-%dT%H:%M:%SZ)\",\"playedSeconds\":5,\"trackDurationSeconds\":10,\"completed\":false,\"skipped\":true}" >> "${EVENT_FILE}"

tail -n 1 "${EVENT_FILE}"
echo "E2E smoke check passed."
