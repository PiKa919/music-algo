#!/usr/bin/env python3
"""Evaluate top-K next-track retrieval and emit JSON + HTML metrics report."""

from __future__ import annotations

import json
import os
from collections import defaultdict
from datetime import datetime, timezone
from pathlib import Path
from typing import Dict, List, Tuple

TRAINING_DIR = Path(os.getenv("TRAINING_OUTPUT_DIR", "data/training"))
EVENTS_PATH = Path(os.getenv("EVAL_EVENTS_PATH", str(TRAINING_DIR / "play_events_50000.json")))
SIMILARITIES_PATH = Path(os.getenv("EVAL_SIMILARITIES_PATH", str(TRAINING_DIR / "item_similarities.json")))
REPORT_DIR = Path(os.getenv("EVAL_REPORT_DIR", "docs/metrics"))
TOP_K = int(os.getenv("EVAL_TOP_K", "10"))
MIN_SEQUENCE_LEN = int(os.getenv("EVAL_MIN_SEQUENCE_LEN", "4"))


def main() -> None:
    events = load_json_list(EVENTS_PATH)
    similarities = load_json_object(SIMILARITIES_PATH)

    if not events:
        raise SystemExit(f"No events found at {EVENTS_PATH}")

    if not similarities:
        raise SystemExit(f"No item similarities found at {SIMILARITIES_PATH}")

    precision, recall, tested_pairs = evaluate(events, similarities, TOP_K)

    REPORT_DIR.mkdir(parents=True, exist_ok=True)
    payload = {
        "generatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "eventsPath": str(EVENTS_PATH),
        "similaritiesPath": str(SIMILARITIES_PATH),
        "topK": TOP_K,
        "testedPairs": tested_pairs,
        "precisionAtK": round(precision, 6),
        "recallAtK": round(recall, 6),
    }

    json_path = REPORT_DIR / "latest_metrics.json"
    html_path = REPORT_DIR / "latest_metrics.html"

    json_path.write_text(json.dumps(payload, indent=2), encoding="utf-8")
    html_path.write_text(render_html(payload), encoding="utf-8")

    print(f"Wrote metrics JSON to {json_path}")
    print(f"Wrote metrics HTML to {html_path}")


def load_json_list(path: Path) -> List[dict]:
    if not path.exists():
        return []
    data = json.loads(path.read_text(encoding="utf-8"))
    if isinstance(data, list):
        return [item for item in data if isinstance(item, dict)]
    return []


def load_json_object(path: Path) -> Dict[str, list]:
    if not path.exists():
        return {}
    data = json.loads(path.read_text(encoding="utf-8"))
    if isinstance(data, dict):
        return data
    return {}


def evaluate(events: List[dict], similarities: Dict[str, list], top_k: int) -> Tuple[float, float, int]:
    by_user: Dict[str, List[dict]] = defaultdict(list)

    for event in events:
        user_id = str(event.get("userId") or "")
        track_id = str(event.get("trackId") or "")
        ts = str(event.get("timestampUtc") or "")
        if user_id and track_id and ts:
            by_user[user_id].append(event)

    true_positives = 0
    total_predictions = 0
    total_truth = 0

    for user_events in by_user.values():
        user_events.sort(key=lambda e: str(e.get("timestampUtc")))
        if len(user_events) < MIN_SEQUENCE_LEN:
            continue

        split = max(1, int(len(user_events) * 0.8))
        history = user_events[:split]
        holdout = user_events[split:]
        if not history or not holdout:
            continue

        previous_track = str(history[-1].get("trackId"))

        for target_event in holdout:
            target_track = str(target_event.get("trackId") or "")
            if not target_track:
                continue

            predictions = top_predictions(similarities, previous_track, top_k)
            total_predictions += len(predictions)
            total_truth += 1
            if target_track in predictions:
                true_positives += 1

            previous_track = target_track

    precision = (true_positives / total_predictions) if total_predictions else 0.0
    recall = (true_positives / total_truth) if total_truth else 0.0
    return precision, recall, total_truth


def top_predictions(similarities: Dict[str, list], seed_track: str, top_k: int) -> List[str]:
    candidates = similarities.get(seed_track)
    if not isinstance(candidates, list):
        return []

    track_ids: List[str] = []
    for item in candidates[:top_k]:
        if not isinstance(item, dict):
            continue
        track_id = str(item.get("trackId") or "")
        if track_id:
            track_ids.append(track_id)
    return track_ids


def render_html(payload: dict) -> str:
    rows = "\n".join(
        [
            f"<tr><th>Generated At (UTC)</th><td>{payload['generatedAtUtc']}</td></tr>",
            f"<tr><th>Events File</th><td>{payload['eventsPath']}</td></tr>",
            f"<tr><th>Similarities File</th><td>{payload['similaritiesPath']}</td></tr>",
            f"<tr><th>Top K</th><td>{payload['topK']}</td></tr>",
            f"<tr><th>Evaluated Pairs</th><td>{payload['testedPairs']}</td></tr>",
            f"<tr><th>Precision@K</th><td>{payload['precisionAtK']}</td></tr>",
            f"<tr><th>Recall@K</th><td>{payload['recallAtK']}</td></tr>",
        ]
    )

    return f"""<!doctype html>
<html lang=\"en\">
<head>
  <meta charset=\"utf-8\" />
  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />
  <title>MusicAlgo Metrics</title>
  <style>
    body {{ font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', sans-serif; background: #f4f7fb; color: #152238; margin: 0; }}
    main {{ max-width: 760px; margin: 48px auto; padding: 24px; background: white; border-radius: 12px; box-shadow: 0 8px 24px rgba(21, 34, 56, 0.08); }}
    h1 {{ margin-top: 0; }}
    table {{ width: 100%; border-collapse: collapse; }}
    th, td {{ text-align: left; border-bottom: 1px solid #e4e8ef; padding: 10px 8px; vertical-align: top; }}
    th {{ width: 220px; color: #304260; }}
  </style>
</head>
<body>
  <main>
    <h1>MusicAlgo Evaluation Report</h1>
    <p>Offline next-track retrieval metrics produced from generated training artifacts.</p>
    <table>
      {rows}
    </table>
  </main>
</body>
</html>
"""


if __name__ == "__main__":
    main()
