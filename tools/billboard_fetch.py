from __future__ import annotations

import csv
import json
import time
import urllib.error
import urllib.request
from pathlib import Path

BASE_URL = "https://raw.githubusercontent.com/mhollingshead/billboard-hot-100/main"
VALID_DATES_URL = f"{BASE_URL}/valid_dates.json"

DATA_DIR = Path("data/source")
WEEKLY_JSON_DIR = DATA_DIR / "weekly_json"
OUTPUT_CSV = DATA_DIR / "billboard_hot_100.csv"
OUTPUT_JSON = DATA_DIR / "billboard_hot_100.json"

START_YEAR = 2024
END_YEAR = 2025


def fetch_url(url: str, retries: int = 3, delay: float = 2.0) -> str:
    for attempt in range(retries):
        try:
            request = urllib.request.Request(
                url,
                headers={"User-Agent": "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)"},
            )
            with urllib.request.urlopen(request) as response:
                return response.read().decode("utf-8")
        except urllib.error.URLError as exc:
            if attempt >= retries - 1:
                raise exc
            time.sleep(delay)
    raise RuntimeError(f"Failed to fetch {url}")


def main() -> None:
    print("=== Billboard Hot 100 Fetch (2024-2025) ===")
    DATA_DIR.mkdir(parents=True, exist_ok=True)
    WEEKLY_JSON_DIR.mkdir(parents=True, exist_ok=True)

    print("Fetching valid chart dates...")
    dates_json = fetch_url(VALID_DATES_URL)
    valid_dates = json.loads(dates_json)

    target_dates = [
        date for date in valid_dates
        if str(date).startswith("2024-") or str(date).startswith("2025-")
    ]
    target_dates.sort()

    if not target_dates:
        raise SystemExit("No chart dates found for 2024-2025.")

    records: list[dict[str, object]] = []
    total = len(target_dates)

    for idx, date_str in enumerate(target_dates, 1):
        local_path = WEEKLY_JSON_DIR / f"{date_str}.json"
        if local_path.exists():
            chart_data = json.loads(local_path.read_text(encoding="utf-8"))
            print(f"[{idx}/{total}] Loaded {date_str} (cached)")
        else:
            chart_url = f"{BASE_URL}/date/{date_str}.json"
            chart_data = json.loads(fetch_url(chart_url))
            local_path.write_text(json.dumps(chart_data, indent=2), encoding="utf-8")
            print(f"[{idx}/{total}] Downloaded {date_str}")
            time.sleep(0.1)

        if isinstance(chart_data, dict) and "data" in chart_data:
            songs = chart_data["data"]
        elif isinstance(chart_data, list):
            songs = chart_data
        else:
            continue

        for song in songs:
            records.append(
                {
                    "date": date_str,
                    "rank": song.get("this_week"),
                    "song": song.get("song"),
                    "artist": song.get("artist"),
                    "last_week": song.get("last_week"),
                    "peak_position": song.get("peak_position"),
                    "weeks_on_chart": song.get("weeks_on_chart"),
                }
            )

    if not records:
        raise SystemExit("No records fetched.")

    print(f"Writing CSV: {OUTPUT_CSV}")
    headers = [
        "date",
        "rank",
        "song",
        "artist",
        "last_week",
        "peak_position",
        "weeks_on_chart",
    ]
    with OUTPUT_CSV.open("w", newline="", encoding="utf-8") as handle:
        writer = csv.DictWriter(handle, fieldnames=headers)
        writer.writeheader()
        writer.writerows(records)

    print(f"Writing JSON: {OUTPUT_JSON}")
    OUTPUT_JSON.write_text(json.dumps(records, indent=2), encoding="utf-8")

    print(f"Fetched {len(records)} records across {len(target_dates)} weeks.")


if __name__ == "__main__":
    main()
