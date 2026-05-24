from __future__ import annotations

import csv
import json
from datetime import datetime
from pathlib import Path

SOURCE_CSV_CANDIDATES = [
    Path("data/source/billboard_hot_100.csv"),
    Path("data/source/billboard_hot_100_2024_2025.csv"),
]
SOURCE_JSON_CANDIDATES = [
    Path("data/source/billboard_hot_100.json"),
    Path("data/source/billboard_hot_100_2024_2025.json"),
]
OUTPUT_JSON = Path("data/billboard/hot_100_2024_2025.json")
START_YEAR = 2024
END_YEAR = 2025

DATE_COLUMNS = ["chart_date", "date", "week", "chart_week"]
RANK_COLUMNS = ["rank", "position", "chart_rank"]
TITLE_COLUMNS = ["title", "song", "track", "song_title"]
ARTIST_COLUMNS = ["artist", "performer", "artist_name"]


def _pick_column(row: dict[str, str], candidates: list[str]) -> str | None:
    for name in candidates:
        if name in row and row[name].strip():
            return row[name]
    return None


def _parse_date(value: str) -> datetime | None:
    value = value.strip()
    for fmt in ("%Y-%m-%d", "%Y/%m/%d", "%Y%m%d"):
        try:
            return datetime.strptime(value, fmt)
        except ValueError:
            continue
    return None


def _pick_source(candidates: list[Path]) -> Path | None:
    for path in candidates:
        if path.exists():
            return path
    return None


def _load_from_csv(path: Path) -> list[dict[str, str]]:
    with path.open("r", encoding="utf-8") as handle:
        reader = csv.DictReader(handle)
        return list(reader)


def _load_from_json(path: Path) -> list[dict[str, str]]:
    data = json.loads(path.read_text(encoding="utf-8"))
    if isinstance(data, list):
        return [_normalize_row(row) for row in data if isinstance(row, dict)]
    if isinstance(data, dict):
        return _flatten_date_map(data)
    return []


def _flatten_date_map(data: dict) -> list[dict[str, str]]:
    rows: list[dict[str, str]] = []
    for date_key, entries in data.items():
        if not isinstance(entries, list):
            continue
        for entry in entries:
            if not isinstance(entry, dict):
                continue
            normalized = _normalize_row(entry)
            normalized.setdefault("date", str(date_key))
            rows.append(normalized)
    return rows


def _normalize_row(row: dict) -> dict[str, str]:
    normalized: dict[str, str] = {}
    for key, value in row.items():
        if value is None:
            continue
        normalized[str(key)] = str(value)
    return normalized


def main() -> None:
    rows: list[dict[str, str]] = []
    source_csv = _pick_source(SOURCE_CSV_CANDIDATES)
    source_json = _pick_source(SOURCE_JSON_CANDIDATES)
    if source_csv is not None:
        rows = _load_from_csv(source_csv)
    elif source_json is not None:
        rows = _load_from_json(source_json)
    else:
        raise SystemExit(
            "Missing input: place a CSV or JSON file in data/source/ "
            "(billboard_hot_100.csv or billboard_hot_100_2024_2025.csv)."
        )

    output: list[dict[str, object]] = []
    for row in rows:
        date_value = _pick_column(row, DATE_COLUMNS)
        rank_value = _pick_column(row, RANK_COLUMNS)
        title_value = _pick_column(row, TITLE_COLUMNS)
        artist_value = _pick_column(row, ARTIST_COLUMNS)

        if not date_value or not rank_value or not title_value or not artist_value:
            continue

        parsed_date = _parse_date(date_value)
        if not parsed_date:
            continue

        if not (START_YEAR <= parsed_date.year <= END_YEAR):
            continue

        try:
            rank = int(rank_value)
        except ValueError:
            continue

        output.append(
            {
                "chartDate": parsed_date.strftime("%Y-%m-%d"),
                "rank": rank,
                "title": title_value.strip(),
                "artist": artist_value.strip(),
            }
        )

    OUTPUT_JSON.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT_JSON.write_text(json.dumps(output, indent=2), encoding="utf-8")
    print(f"Wrote {len(output)} entries to {OUTPUT_JSON}")


if __name__ == "__main__":
    main()
