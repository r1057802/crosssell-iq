"""Train, evaluate and score the next-purchase models with one command.

Skips the work when the models were already trained on the current Silver data and its tables exist,
so running it twice changes nothing the second time. Use --force to train and score again.

Run from the project root after the pipeline: python ml/run_ml.py
"""

import argparse
import sys
from pathlib import Path

import duckdb
import joblib

sys.path.insert(0, str(Path(__file__).resolve().parent))

import score  # noqa: E402
import train  # noqa: E402
from features import source_signature  # noqa: E402
from model import MODEL_NAMES  # noqa: E402

MODEL_TABLES = ("model_recommendations", "model_product_recommendations", "model_evaluation",
                "model_significance", "purchase_targets", "category_training_dataset",
                "product_training_dataset", "ml_run")


def up_to_date() -> bool:
    if not train.MODEL_PATH.exists():
        return False
    con = duckdb.connect(str(train.DB_PATH), read_only=True)
    try:
        existing = {row[0] for row in con.execute(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'gold'").fetchall()}
        if not set(MODEL_TABLES) <= existing:
            return False
        run = con.execute("SELECT run_id FROM gold.ml_run WHERE completed").fetchone()
        if not run:
            return False
        bundle = joblib.load(train.MODEL_PATH)
        if any(bundle.get(level, {}).get("chosen") not in MODEL_NAMES for level in train.LEVELS):
            return False
        return bundle.get("run_id") == run[0] and bundle.get("source_signature") == source_signature(con)
    finally:
        con.close()


def main(force: bool = False):
    if not train.DB_PATH.exists():
        raise FileNotFoundError(f"Database not found: {train.DB_PATH}. Run python pipeline/run_pipeline.py first.")
    if not force and up_to_date():
        print("Model is up to date with the Silver data: nothing to do.")
        return
    train.main()
    score.main()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--force", action="store_true", help="Train and score again, even when up to date")
    main(force=parser.parse_args().force)
