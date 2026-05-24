from __future__ import annotations

import json
import random
from datetime import datetime, timedelta, timezone
from pathlib import Path

OUTPUT_DIR = Path("data/sample")
TRACK_COUNT = 5000
EMBEDDING_DIM = 128
USER_COUNT = 3
EVENTS_PER_USER = 20000
DAYS_SPAN = 365
SEED = 1337

GENRES = [
    "pop",
    "hip hop",
    "rock",
    "r and b",
    "electronic",
    "country",
    "latin",
    "indie",
    "jazz",
]


def _iso(dt: datetime) -> str:
    return dt.astimezone(timezone.utc).isoformat().replace("+00:00", "Z")


def _unit_vector(rng: random.Random, dim: int) -> list[float]:
    values = [rng.uniform(-1.0, 1.0) for _ in range(dim)]
    norm = sum(v * v for v in values) ** 0.5
    if norm <= 0.0:
        return values
    return [v / norm for v in values]


def main() -> None:
    rng = random.Random(SEED)
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    artists = [f"Artist {idx:03d}" for idx in range(1, 201)]
    albums = [f"Album {idx:03d}" for idx in range(1, 501)]

    tracks: list[dict[str, object]] = []
    embeddings: dict[str, list[float]] = {}

    now = datetime.now(timezone.utc)

    for idx in range(1, TRACK_COUNT + 1):
        track_id = f"track-{idx:05d}"
        artist = rng.choice(artists)
        album = rng.choice(albums)
        album_id = album.lower().replace(" ", "-")
        duration = rng.randint(140, 320)
        release_date = now - timedelta(days=rng.randint(0, 2500))
        genre_count = rng.randint(1, 2)
        track_genres = rng.sample(GENRES, genre_count)

        tracks.append(
            {
                "trackId": track_id,
                "title": f"Song {idx:05d}",
                "artist": artist,
                "album": album,
                "albumId": album_id,
                "durationSeconds": duration,
                "releaseDateUtc": _iso(release_date),
                "genres": track_genres,
            }
        )

        embeddings[track_id] = _unit_vector(rng, EMBEDDING_DIM)

    play_events: list[dict[str, object]] = []
    for user_index in range(1, USER_COUNT + 1):
        user_id = f"user-{user_index}"
        for _ in range(EVENTS_PER_USER):
            track = rng.choice(tracks)
            timestamp = now - timedelta(
                days=rng.randint(0, DAYS_SPAN - 1),
                seconds=rng.randint(0, 24 * 3600 - 1),
            )
            duration = int(track["durationSeconds"])
            completion_ratio = rng.random() ** 0.35
            played_seconds = max(1, int(duration * completion_ratio))
            completed = played_seconds >= int(duration * 0.9)
            skipped = played_seconds <= int(duration * 0.3)

            play_events.append(
                {
                    "userId": user_id,
                    "trackId": track["trackId"],
                    "timestampUtc": _iso(timestamp),
                    "playedSeconds": played_seconds,
                    "trackDurationSeconds": duration,
                    "completed": completed,
                    "skipped": skipped,
                }
            )

    (OUTPUT_DIR / "tracks.json").write_text(
        json.dumps(tracks, indent=2), encoding="utf-8"
    )
    (OUTPUT_DIR / "embeddings.json").write_text(
        json.dumps(embeddings, indent=2), encoding="utf-8"
    )
    (OUTPUT_DIR / "play_events.json").write_text(
        json.dumps(play_events, indent=2), encoding="utf-8"
    )

    print(f"Wrote {len(tracks)} tracks to {OUTPUT_DIR / 'tracks.json'}")
    print(f"Wrote {len(embeddings)} embeddings to {OUTPUT_DIR / 'embeddings.json'}")
    print(f"Wrote {len(play_events)} play events to {OUTPUT_DIR / 'play_events.json'}")


if __name__ == "__main__":
    main()
