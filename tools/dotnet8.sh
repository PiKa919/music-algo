#!/usr/bin/env bash
set -euo pipefail

export DOTNET_ROOT="/opt/homebrew/opt/dotnet@8/libexec"
export PATH="${DOTNET_ROOT}:$PATH"

exec "${DOTNET_ROOT}/dotnet" "$@"
