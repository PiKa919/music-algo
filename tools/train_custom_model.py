#!/usr/bin/env python3
"""
Build a 50k-event training dataset and a baseline recommendation model.

- Reads Jellyfin playback logs (JSONL) if present.
- Falls back to sample data if logs are missing.
- Generates synthetic events to reach the target size.
- Trains simple item-item co-occurrence and user embeddings.
"""

from __future__ import annotations

import json
import hashlib
import math
import os
import random
from collections import defaultdict
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Tuple

TARGET_EVENTS = int(os.getenv("TRAINING_TARGET_EVENTS", "50000"))
MIN_USERS = 25
MAX_TRACKS_PER_USER = 50
TOP_K_SIMILAR = 20
RNG_SEED = 42

LOG_PATHS = [
    Path("data/jellyfin/config/plugins/MusicAlgo.Jellyfin.Plugin/play_events.jsonl"),
    Path("data/jellyfin/config/plugins/MusicAlgo/play_events.jsonl"),
]
SAMPLE_EVENTS_PATH = Path("data/sample/play_events.json")
SAMPLE_TRACKS_PATH = Path("data/sample/tracks.json")
SAMPLE_EMBEDDINGS_PATH = Path("data/sample/embeddings.json")

OUTPUT_DIR = Path(os.getenv("TRAINING_OUTPUT_DIR", "data/training"))
OUTPUT_EVENTS = OUTPUT_DIR / f"play_events_{TARGET_EVENTS}.json"
OUTPUT_USER_EMB = OUTPUT_DIR / "user_embeddings.json"
OUTPUT_TRACK_EMB = OUTPUT_DIR / "track_embeddings.json"
OUTPUT_ITEM_SIM = OUTPUT_DIR / "item_similarities.json"
OUTPUT_STATS = OUTPUT_DIR / "training_stats.json"


@dataclass(frozen=True)
class PlayEvent:
    user_id: str
    track_id: str
    timestamp_utc: datetime
    played_seconds: int
    track_duration_seconds: int
    completed: bool
    skipped: bool

    @property
    def completion_ratio(self) -> float:
        if self.track_duration_seconds <= 0:
            return 0.0
        return max(0.0, min(1.0, self.played_seconds / self.track_duration_seconds))


@dataclass(frozen=True)
class TrackMetadata:
    track_id: str
    duration_seconds: int


def main() -> None:
    random.seed(RNG_SEED)

    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    events = load_play_events()
    track_catalog = load_track_catalog()

    if not events:
        print("No Jellyfin log events found. Using sample data only.")

    events = build_dataset(events, track_catalog, TARGET_EVENTS)
    print(f"Dataset size: {len(events)} events")

    track_embeddings, embed_dim = load_or_build_track_embeddings(
        events, track_catalog
    )
    user_embeddings = build_user_embeddings(events, track_embeddings, embed_dim)
    item_similarities = build_item_similarities(events)

    write_outputs(events, track_embeddings, user_embeddings, item_similarities)
    print(f"Wrote dataset and model outputs to {OUTPUT_DIR}")


def load_play_events() -> List[PlayEvent]:
    for path in LOG_PATHS:
        if path.exists():
            return parse_events_jsonl(path)

    if SAMPLE_EVENTS_PATH.exists():
        return parse_events_json(SAMPLE_EVENTS_PATH)

    return []


def parse_events_jsonl(path: Path) -> List[PlayEvent]:
    events: List[PlayEvent] = []
    for line in path.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line:
            continue
        try:
            payload = json.loads(line)
        except json.JSONDecodeError:
            continue
        event = normalize_event(payload)
        if event is not None:
            events.append(event)
    return events


def parse_events_json(path: Path) -> List[PlayEvent]:
    try:
        payload = json.loads(path.read_text(encoding="utf-8"))
    except json.JSONDecodeError:
        return []

    if not isinstance(payload, list):
        return []

    events: List[PlayEvent] = []
    for item in payload:
        if not isinstance(item, dict):
            continue
        event = normalize_event(item)
        if event is not None:
            events.append(event)
    return events


def normalize_event(payload: dict) -> Optional[PlayEvent]:
    user_id = str(payload.get("userId") or payload.get("user_id") or "")
    track_id = str(payload.get("trackId") or payload.get("track_id") or "")
    if not user_id or not track_id:
        return None

    timestamp_raw = payload.get("timestampUtc") or payload.get("timestamp")
    timestamp = parse_timestamp(timestamp_raw)

    played = safe_int(payload.get("playedSeconds") or payload.get("played"))
    duration = safe_int(payload.get("trackDurationSeconds") or payload.get("durationSeconds"))
    completed = bool(payload.get("completed", False))
    skipped = bool(payload.get("skipped", False))

    if duration <= 0:
        duration = max(0, played)

    return PlayEvent(
        user_id=user_id,
        track_id=track_id,
        timestamp_utc=timestamp,
        played_seconds=played,
        track_duration_seconds=duration,
        completed=completed,
        skipped=skipped,
    )


def parse_timestamp(raw: Optional[str]) -> datetime:
    if not raw:
        return datetime.now(timezone.utc)

    try:
        raw = raw.replace("Z", "+00:00")
        parsed = datetime.fromisoformat(raw)
        if parsed.tzinfo is None:
            parsed = parsed.replace(tzinfo=timezone.utc)
        return parsed.astimezone(timezone.utc)
    except ValueError:
        return datetime.now(timezone.utc)


def safe_int(value: Optional[object]) -> int:
    try:
        return int(value) if value is not None else 0
    except (TypeError, ValueError):
        return 0


def load_track_catalog() -> Dict[str, TrackMetadata]:
    if not SAMPLE_TRACKS_PATH.exists():
        return {}

    try:
        payload = json.loads(SAMPLE_TRACKS_PATH.read_text(encoding="utf-8"))
    except json.JSONDecodeError:
        return {}

    tracks: Dict[str, TrackMetadata] = {}
    if not isinstance(payload, list):
        return tracks

    for item in payload:
        if not isinstance(item, dict):
            continue
        track_id = str(item.get("trackId") or "")
        if not track_id:
            continue
        duration = safe_int(item.get("durationSeconds"))
        tracks[track_id] = TrackMetadata(track_id=track_id, duration_seconds=duration)

    return tracks


def build_dataset(
    seed_events: List[PlayEvent],
    track_catalog: Dict[str, TrackMetadata],
    target_count: int,
) -> List[PlayEvent]:
    events = list(seed_events)

    if len(events) >= target_count:
        events.sort(key=lambda e: e.timestamp_utc, reverse=True)
        return list(reversed(events[:target_count]))

    user_ids = {event.user_id for event in events}
    if not user_ids:
        user_ids = {f"user-{i:03d}" for i in range(1, MIN_USERS + 1)}

    if len(user_ids) < MIN_USERS:
        current = len(user_ids)
        user_ids.update(f"user-sim-{i:03d}" for i in range(current + 1, MIN_USERS + 1))

    track_ids = {event.track_id for event in events}
    track_ids.update(track_catalog.keys())

    if not track_ids:
        raise SystemExit("No tracks available to generate data.")

    user_list = sorted(user_ids)
    track_list = sorted(track_ids)

    track_weights = build_track_weights(events, track_list)
    user_weights = build_user_weights(events, user_list)

    end_time = max((event.timestamp_utc for event in events), default=datetime.now(timezone.utc))
    window_seconds = 120 * 24 * 60 * 60

    while len(events) < target_count:
        user_id = random.choices(user_list, weights=user_weights, k=1)[0]
        track_id = random.choices(track_list, weights=track_weights, k=1)[0]
        timestamp = end_time - timedelta(seconds=random.uniform(0, window_seconds))

        duration = track_catalog.get(track_id, TrackMetadata(track_id, 0)).duration_seconds
        duration = duration if duration > 0 else random.randint(120, 360)

        played_seconds, completed, skipped = synth_playback(duration)

        events.append(
            PlayEvent(
                user_id=user_id,
                track_id=track_id,
                timestamp_utc=timestamp,
                played_seconds=played_seconds,
                track_duration_seconds=duration,
                completed=completed,
                skipped=skipped,
            )
        )

    events.sort(key=lambda e: e.timestamp_utc)
    return events


def build_track_weights(events: List[PlayEvent], track_list: List[str]) -> List[float]:
    counts = defaultdict(float)
    for event in events:
        counts[event.track_id] += 1.0 + event.completion_ratio

    return [max(0.1, counts.get(track_id, 0.5)) for track_id in track_list]


def build_user_weights(events: List[PlayEvent], user_list: List[str]) -> List[float]:
    counts = defaultdict(float)
    for event in events:
        counts[event.user_id] += 1.0 + event.completion_ratio

    return [max(0.1, counts.get(user_id, 0.5)) for user_id in user_list]


def synth_playback(duration: int) -> Tuple[int, bool, bool]:
    roll = random.random()
    if roll < 0.25:
        played = random.randint(1, min(30, duration))
        return played, False, True
    if roll < 0.75:
        played = int(duration * random.uniform(0.35, 0.85))
        return played, False, False

    played = int(duration * random.uniform(0.95, 1.0))
    return played, True, False


def load_or_build_track_embeddings(
    events: List[PlayEvent],
    track_catalog: Dict[str, TrackMetadata],
) -> Tuple[Dict[str, List[float]], int]:
    embeddings: Dict[str, List[float]] = {}
    embed_dim = 64

    if SAMPLE_EMBEDDINGS_PATH.exists():
        try:
            payload = json.loads(SAMPLE_EMBEDDINGS_PATH.read_text(encoding="utf-8"))
            if isinstance(payload, dict) and payload:
                sample_vec = next(iter(payload.values()))
                if isinstance(sample_vec, list) and sample_vec:
                    embed_dim = len(sample_vec)
                embeddings.update({str(k): list(v) for k, v in payload.items()})
        except json.JSONDecodeError:
            pass

    for track_id in {event.track_id for event in events}:
        if track_id in embeddings:
            continue
        embeddings[track_id] = build_random_embedding(track_id, embed_dim)

    return embeddings, embed_dim


def build_random_embedding(track_id: str, dim: int) -> List[float]:
    digest = hashlib.sha256(track_id.encode("utf-8")).digest()
    seed = int.from_bytes(digest[:4], byteorder="big", signed=False)
    rng = random.Random(seed)
    return [rng.uniform(-0.2, 0.2) for _ in range(dim)]


def build_user_embeddings(
    events: List[PlayEvent],
    track_embeddings: Dict[str, List[float]],
    embed_dim: int,
) -> Dict[str, List[float]]:
    totals: Dict[str, List[float]] = defaultdict(lambda: [0.0] * embed_dim)
    weights: Dict[str, float] = defaultdict(float)

    for event in events:
        embedding = track_embeddings.get(event.track_id)
        if embedding is None:
            continue

        weight = 0.2 + 0.8 * event.completion_ratio
        for i in range(embed_dim):
            totals[event.user_id][i] += embedding[i] * weight
        weights[event.user_id] += weight

    user_embeddings: Dict[str, List[float]] = {}
    for user_id, vector in totals.items():
        weight = weights[user_id]
        if weight <= 0:
            user_embeddings[user_id] = vector
            continue
        user_embeddings[user_id] = [value / weight for value in vector]

    return user_embeddings


def build_item_similarities(events: List[PlayEvent]) -> Dict[str, List[dict]]:
    user_tracks: Dict[str, Dict[str, float]] = defaultdict(lambda: defaultdict(float))
    for event in events:
        user_tracks[event.user_id][event.track_id] += 0.5 + 0.5 * event.completion_ratio

    cooccurrence: Dict[str, Dict[str, float]] = defaultdict(lambda: defaultdict(float))

    for track_weights in user_tracks.values():
        tracks = sorted(track_weights.items(), key=lambda item: item[1], reverse=True)
        tracks = tracks[:MAX_TRACKS_PER_USER]

        for i in range(len(tracks)):
            track_i, weight_i = tracks[i]
            for j in range(i + 1, len(tracks)):
                track_j, weight_j = tracks[j]
                score = weight_i * weight_j
                cooccurrence[track_i][track_j] += score
                cooccurrence[track_j][track_i] += score

    topk: Dict[str, List[dict]] = {}
    for track_id, neighbors in cooccurrence.items():
        ranked = sorted(neighbors.items(), key=lambda item: item[1], reverse=True)
        topk[track_id] = [
            {"trackId": neighbor_id, "score": round(score, 6)}
            for neighbor_id, score in ranked[:TOP_K_SIMILAR]
        ]

    return topk


def write_outputs(
    events: List[PlayEvent],
    track_embeddings: Dict[str, List[float]],
    user_embeddings: Dict[str, List[float]],
    item_similarities: Dict[str, List[dict]],
) -> None:
    events_payload = [
        {
            "userId": event.user_id,
            "trackId": event.track_id,
            "timestampUtc": event.timestamp_utc.isoformat(),
            "playedSeconds": event.played_seconds,
            "trackDurationSeconds": event.track_duration_seconds,
            "completed": event.completed,
            "skipped": event.skipped,
            "completionRatio": round(event.completion_ratio, 6),
        }
        for event in events
    ]

    OUTPUT_EVENTS.write_text(json.dumps(events_payload, indent=2), encoding="utf-8")
    OUTPUT_TRACK_EMB.write_text(json.dumps(track_embeddings, indent=2), encoding="utf-8")
    OUTPUT_USER_EMB.write_text(json.dumps(user_embeddings, indent=2), encoding="utf-8")
    OUTPUT_ITEM_SIM.write_text(json.dumps(item_similarities, indent=2), encoding="utf-8")

    stats = {
        "eventCount": len(events_payload),
        "userCount": len({event.user_id for event in events}),
        "trackCount": len({event.track_id for event in events}),
        "targetEventCount": TARGET_EVENTS,
        "rngSeed": RNG_SEED,
        "generatedAtUtc": datetime.now(timezone.utc).isoformat(),
    }
    OUTPUT_STATS.write_text(json.dumps(stats, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
