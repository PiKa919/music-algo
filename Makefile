SHELL := /bin/bash

.PHONY: build test train eval dev lint pack

build:
	tools/dotnet8.sh build MusicAlgo.sln

test:
	tools/dotnet8.sh test tests/MusicAlgo.Recs.Core.Tests/MusicAlgo.Recs.Core.Tests.csproj
	python3 -m pytest

train:
	python3 tools/train_custom_model.py

eval:
	python3 tools/evaluate_model.py

dev:
	docker compose up -d
	tools/jellyfin_plugin_install.sh
	docker compose restart jellyfin

lint:
	tools/dotnet8.sh format MusicAlgo.sln --verify-no-changes --severity warn
	python3 -m ruff check tools tests/python

pack:
	tools/dotnet8.sh pack src/MusicAlgo.Jellyfin.Plugin/MusicAlgo.Jellyfin.Plugin.csproj -c Release -o artifacts
