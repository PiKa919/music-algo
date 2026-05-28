from __future__ import annotations

import json
import os
import subprocess
import tempfile
from pathlib import Path


REPO_ROOT = Path(__file__).resolve().parents[2]


def test_evaluate_model_writes_json_and_html_report() -> None:
    with tempfile.TemporaryDirectory(prefix="music-algo-eval-") as tmpdir:
        out_dir = Path(tmpdir) / "training"
        report_dir = Path(tmpdir) / "metrics"
        env = os.environ.copy()
        env["TRAINING_TARGET_EVENTS"] = "400"
        env["TRAINING_OUTPUT_DIR"] = str(out_dir)
        env["EVAL_EVENTS_PATH"] = str(out_dir / "play_events_400.json")
        env["EVAL_SIMILARITIES_PATH"] = str(out_dir / "item_similarities.json")
        env["EVAL_REPORT_DIR"] = str(report_dir)

        subprocess.run(
            ["python3", "tools/train_custom_model.py"],
            cwd=REPO_ROOT,
            check=True,
            env=env,
        )

        subprocess.run(
            ["python3", "tools/evaluate_model.py"],
            cwd=REPO_ROOT,
            check=True,
            env=env,
        )

        json_path = report_dir / "latest_metrics.json"
        html_path = report_dir / "latest_metrics.html"
        assert json_path.exists()
        assert html_path.exists()

        payload = json.loads(json_path.read_text(encoding="utf-8"))
        assert payload["topK"] == 10
        assert payload["testedPairs"] >= 0
        assert 0.0 <= payload["precisionAtK"] <= 1.0
        assert 0.0 <= payload["recallAtK"] <= 1.0
