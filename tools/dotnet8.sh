#!/usr/bin/env bash
set -euo pipefail

if [[ -x "/opt/homebrew/opt/dotnet@8/libexec/dotnet" ]]; then
	export DOTNET_ROOT="/opt/homebrew/opt/dotnet@8/libexec"
	export PATH="${DOTNET_ROOT}:$PATH"
	exec "${DOTNET_ROOT}/dotnet" "$@"
fi

if [[ -x "/usr/local/share/dotnet/dotnet" ]]; then
	if compgen -G "/usr/local/share/dotnet/shared/Microsoft.NETCore.App/8.*" >/dev/null; then
		export DOTNET_ROOT="/usr/local/share/dotnet"
		export PATH="${DOTNET_ROOT}:$PATH"
		exec "${DOTNET_ROOT}/dotnet" "$@"
	fi
fi

if command -v dotnet >/dev/null 2>&1; then
	exec dotnet "$@"
fi

if [[ -x "/usr/local/share/dotnet/dotnet" ]]; then
	export DOTNET_ROOT="/usr/local/share/dotnet"
	export PATH="${DOTNET_ROOT}:$PATH"
	exec "${DOTNET_ROOT}/dotnet" "$@"
fi

echo "dotnet SDK not found. Install .NET 8 SDK or add dotnet to PATH." >&2
exit 1
