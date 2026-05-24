#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
DOTNET="${ROOT_DIR}/tools/dotnet8.sh"

PLUGIN_BIN="${ROOT_DIR}/src/MusicAlgo.Jellyfin.Plugin/bin/Debug/net8.0"
TARGET_DIR="${ROOT_DIR}/data/jellyfin/config/plugins/MusicAlgo"

"${DOTNET}" build "${ROOT_DIR}/src/MusicAlgo.Jellyfin.Plugin/MusicAlgo.Jellyfin.Plugin.csproj"

mkdir -p "${TARGET_DIR}"
cp -f "${PLUGIN_BIN}/MusicAlgo.Jellyfin.Plugin.dll" "${TARGET_DIR}/"
cp -f "${PLUGIN_BIN}/MusicAlgo.Jellyfin.Adapter.dll" "${TARGET_DIR}/" || true
cp -f "${PLUGIN_BIN}/MusicAlgo.Recs.Core.dll" "${TARGET_DIR}/" || true

printf "Installed plugin binaries to %s\n" "${TARGET_DIR}"
