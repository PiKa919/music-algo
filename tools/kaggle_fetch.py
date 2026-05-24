from __future__ import annotations

import os
import subprocess
from pathlib import Path

DEFAULT_DATASET = "thedevastator/spotify-tracks-genre-dataset"
OUTPUT_DIR = Path("data/kaggle")


def main() -> None:
    dataset = os.environ.get("KAGGLE_DATASET", DEFAULT_DATASET)
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    command = [
        "kaggle",
        "datasets",
        "download",
        "-d",
        dataset,
        "-p",
        str(OUTPUT_DIR),
        "--unzip",
    ]

    print(f"Downloading Kaggle dataset: {dataset}")
    try:
        subprocess.run(command, check=True)
    except FileNotFoundError:
        raise SystemExit(
            "Kaggle CLI not found. Install with: pip install kaggle and add ~/.kaggle/kaggle.json"
        )


if __name__ == "__main__":
    main()
