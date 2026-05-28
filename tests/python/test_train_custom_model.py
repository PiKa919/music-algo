from __future__ import annotations

import json
import os
import subprocess
import tempfile
from pathlib import Path


REPO_ROOT = Path(__file__).resolve().parents[2]


def test_train_custom_model_emits_expected_files() -> None:
    with tempfile.TemporaryDirectory(prefix="music-algo-train-") as tmpdir:
        out_dir = Path(tmpdir)
        env = os.environ.copy()
        env["TRAINING_TARGET_EVENTS"] = "500"
        env["TRAINING_OUTPUT_DIR"] = str(out_dir)

        subprocess.run(
            ["python3", "tools/train_custom_model.py"],
            cwd=REPO_ROOT,
            check=True,
            env=env,
        )

        stats_path = out_dir / "training_stats.json"
        events_path = out_dir / "play_events_500.json"
        assert stats_path.exists()
        assert events_path.exists()

        stats = json.loads(stats_path.read_text(encoding="utf-8"))
        assert stats["eventCount"] == 500
        assert stats["rngSeed"] == 42
