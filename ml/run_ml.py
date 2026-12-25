"""Train, evaluate and score the next-purchase models with one command.

Skips the work when the models were already trained on the current Silver data and its tables exist,
so running it twice changes nothing the second time. Use --force to train and score again.

Run from the project root after the pipeline: python ml/run_ml.py
"""

import argparse
import shutil
import sys
from datetime import datetime
from pathlib import Path

import duckdb
import joblib

sys.path.insert(0, str(Path(__file__).resolve().parent))

import score  # noqa: E402
import train  # noqa: E402
from features import source_signature  # noqa: E402
from model import MODEL_NAMES, TRAINING_VERSION  # noqa: E402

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
        if bundle.get("training_version") != TRAINING_VERSION:
            return False
        if any(bundle.get(level, {}).get("chosen") not in MODEL_NAMES for level in train.LEVELS):
            return False
        return bundle.get("run_id") == run[0] and bundle.get("source_signature") == source_signature(con)
    finally:
        con.close()


def isolated_run():
    """Train and export beside the current run, keeping all existing artifacts intact."""
    sys.path.insert(0, str(train.PROJECT_ROOT / "pipeline"))
    import export_gold

    root = train.DB_PATH.parent / datetime.now().strftime("retraining-%Y%m%d-%H%M%S")
    root.mkdir(exist_ok=False)
    db_path = root / train.DB_PATH.name
    model_path = root / "models" / train.MODEL_PATH.name
    target = root / "crossselliq_gold.duckdb"
    print(f"Isolated run: {root}", flush=True)
    # A read-only connection excludes writers during the snapshot.
    with duckdb.connect(str(train.DB_PATH), read_only=True):
        if train.DB_PATH.with_suffix(".duckdb.wal").exists():
            raise RuntimeError("The source database has a pending write log. Close the writer first.")
        shutil.copyfile(train.DB_PATH, db_path)
    train.main(db_path, model_path)
    score.main(db_path, model_path)
    export_gold.export(db_path, target, target.with_suffix(".duckdb.tmp"))
    print("Isolated training, scoring and export complete.", flush=True)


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
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--isolated", action="store_true", help="Retrain and export in a new private data folder.")
    mode.add_argument("--force", action="store_true", help="Train and score again, even when up to date")
    args = parser.parse_args()
    if args.isolated:
        isolated_run()
    else:
        main(force=args.force)
