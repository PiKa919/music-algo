#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "${ROOT_DIR}"

AUDIO_PATH="${1:-${JELLYFIN_AUDIO_PATH:-}}"

if [[ -n "${AUDIO_PATH}" ]]; then
  export JELLYFIN_AUDIO_PATH="${AUDIO_PATH}"
  echo "Using audio path: ${JELLYFIN_AUDIO_PATH}"
else
  echo "No audio path provided. Using default: ./data/jellyfin/media"
fi

if ! command -v docker >/dev/null 2>&1; then
  echo "docker is required but not found."
  exit 1
fi

if ! docker compose version >/dev/null 2>&1; then
  echo "docker compose plugin is required but not found."
  exit 1
fi

if ! command -v python3 >/dev/null 2>&1; then
  echo "python3 is required but not found."
  exit 1
fi

if [[ ! -x "${ROOT_DIR}/tools/dotnet8.sh" ]]; then
  echo "tools/dotnet8.sh is missing or not executable."
  exit 1
fi

if [[ ! -f "${ROOT_DIR}/data/sample/tracks.json" || ! -f "${ROOT_DIR}/data/sample/embeddings.json" || ! -f "${ROOT_DIR}/data/sample/play_events.json" ]]; then
  echo "Generating sample dataset..."
  python3 tools/sample_data_generate.py
fi

echo "Starting Jellyfin..."
docker compose up -d

echo "Building and installing plugin..."
tools/jellyfin_plugin_install.sh

echo "Restarting Jellyfin to load plugin changes..."
docker compose restart jellyfin

echo
echo "Quickstart complete."
echo "Open: http://localhost:8096"
echo "In Jellyfin, add your Music library path from one of:"
echo "- /media"
echo "- /media/billboard_audio"
