"""Train and evaluate the next-purchase models with walk-forward (time-series) cross-validation.

Question: which product types and which products will a customer buy in the next 7 days?
Repeat purchases count: a product type or product the customer bought before can be recommended.

Steps, for both levels (product types and products):
1. Build features and targets once per week (see features.reference_dates for the weeks).
2. Cross-validation: per fold, fit the models on 8 weeks and evaluate them on the following week.
   The model with the best mean MAP@k over the 4 folds is chosen. Ordinary k-fold is not used: it would
   train on weeks after the week it predicts.
3. Fit the final models on the 8 weeks before the test week and report every model and the popularity
   baseline on the test week, which is never used to choose. A bootstrap over the test customers gives a
   95% interval for the gain of the chosen model over the baseline.
4. Write gold.purchase_targets, the training datasets, gold.model_evaluation and gold.model_significance,
   and save the final models.

Run from the project root after the pipeline: python ml/train.py
"""

import sys
import time
from pathlib import Path
from uuid import uuid4

import duckdb
import joblib
import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parent))

from evaluation import bootstrap_difference, per_customer, summarize  # noqa: E402
from features import (  # noqa: E402
    FEATURES, REASON_FEATURES, feature_frame, last_transaction_date, prepare_reference, reference_dates,
    source_signature,
)
from model import (  # noqa: E402
    BLEND, MODEL_NAMES, TRAINING_VERSION, blend_scores, build_bundle, fit_models, grouped_week, predict, score_reference,
)
from product_features import (  # noqa: E402
    PRODUCT_FEATURES, PRODUCT_REASON_FEATURES, prepare_products, product_frame, relevant_products,
)

PROJECT_ROOT = Path(__file__).resolve().parent.parent
DB_PATH = PROJECT_ROOT / "data" / "crossselliq.duckdb"
MODEL_PATH = PROJECT_ROOT / "data" / "models" / "next_purchase_model.joblib"

# Per level: the features, the item column, the popularity baseline feature, the cut-offs k that are
# reported and the k used to choose the model. Five product types and twelve products are recommended
# (twelve as in the H&M Kaggle competition).
LEVELS = {
    "category": {"features": FEATURES, "reasons": REASON_FEATURES, "item": "category",
                 "baseline": "cat_pop7", "ks": (1, 3, 5), "select_k": 5},
    "product": {"features": PRODUCT_FEATURES, "reasons": PRODUCT_REASON_FEATURES, "item": "product_code",
                "baseline": "p_pop7", "ks": (5, 12), "select_k": 12},
}
# All buyers of 13 weeks do not fit in memory with about 70 candidates each. Every week uses a fixed sample
# of customers by the first character of their (hashed) ID: an eighth (still about 8,000 buyers per week,
# 65,000 over the 8 training weeks), and half for the test week. A quarter made the laptop swap to disk.
SAMPLE_PREFIXES = "01"
TEST_SAMPLE_PREFIXES = "01234567"


def compact(frame: pd.DataFrame, features: list[str], item: str) -> pd.DataFrame:
    """Smaller types: 13 weeks of frames hold tens of millions of rows."""
    frame[features] = frame[features].astype("float32")
    frame["target"] = frame["target"].astype("int8")
    for column in {"customer_id", "category", item}:
        frame[column] = frame[column].astype("category")
    return frame


def build_weeks(con, refs):
    """Features, targets and true purchase counts per week, computed once and reused by every fold.
    All target purchases go to the temp table all_targets (for gold.purchase_targets)."""
    dates = sorted({refs["test"], *refs["train"], *(d for f in refs["folds"] for d in (f["valid"], *f["train"]))})
    con.execute("""CREATE OR REPLACE TEMP TABLE all_targets (
                       reference_date DATE, customer_id VARCHAR, product_code VARCHAR, category VARCHAR)""")
    weeks = {}
    for ref in dates:
        started = time.perf_counter()
        prepare_reference(con, ref, with_targets=True)
        prepare_products(con, ref)
        sample = TEST_SAMPLE_PREFIXES if ref == refs["test"] else SAMPLE_PREFIXES
        weeks[ref] = {
            "category": compact(feature_frame(con, "buyers", sample_prefixes=sample), FEATURES, "category"),
            "product": compact(product_frame(con, "buyers", sample_prefixes=sample), PRODUCT_FEATURES, "product_code"),
        }
        weeks[ref]["relevant"] = relevant_products(con)  # the customers of the last product_frame call
        con.execute("INSERT INTO all_targets SELECT $ref, customer_id, product_code, category FROM target_products",
                    {"ref": ref})
        sizes = ", ".join(f"{level} {len(weeks[ref][level]):,} rows" for level in LEVELS)
        print(f"  week {ref}: {sizes} ({time.perf_counter() - started:.0f} s)", flush=True)
    return weeks


def fit_on(weeks, dates, level):
    features = LEVELS[level]["features"]
    # Sorting and counting within each week keeps returning buyers in separate ranking groups.
    batches = [grouped_week(weeks[d][level], features, LEVELS[level]["item"]) for d in dates]
    X = pd.DataFrame(np.concatenate([batch[0] for batch in batches]), columns=features)
    targets = np.concatenate([batch[1] for batch in batches])
    groups = np.concatenate([batch[2] for batch in batches])
    del batches
    return fit_models(X, targets, groups)


def evaluate(level, week, models, reference, split, ref):
    """Metric rows for the baseline and every model on one week, and the per-customer results."""
    settings = LEVELS[level]
    frame = week[level]
    X = frame[settings["features"]]
    scores = {name: predict(models, name, X) for name in models}
    scores[BLEND] = blend_scores(scores["boosting"], scores["lambdarank"], reference)
    scored = frame[["customer_id", settings["item"], "target"]].assign(baseline=frame[settings["baseline"]], **scores)
    relevant = week["relevant"] if level == "product" else None
    rows, customers = [], {}
    for name in ("baseline", *MODEL_NAMES):
        for k in settings["ks"]:
            customers[name, k] = per_customer(scored, name, k, settings["item"], relevant)
            rows.append({"split": split, "reference_date": ref, "level": level, "model": name, "k": k,
                         **summarize(customers[name, k], k), "chosen": False})
    return rows, customers


def print_metrics(rows, split, level):
    table = pd.DataFrame([r for r in rows if r["split"] == split and r["level"] == level])
    table = table.groupby(["model", "k"], sort=False)[["precision_at_k", "recall_at_k", "map_at_k"]].mean().reset_index()
    print(f"{split} {level}{' (mean over folds)' if split == 'validation' else ''}:")
    for name, group in table.groupby("model", sort=False):
        cells = " | ".join(f"P@{r.k} {r.precision_at_k:.4f} R@{r.k} {r.recall_at_k:.4f} MAP@{r.k} {r.map_at_k:.4f}"
                           for r in group.itertuples())
        print(f"  {name:9s} {cells}")


def train_level(level, weeks, refs):
    settings = LEVELS[level]
    rows = []
    for fold in refs["folds"]:
        started = time.perf_counter()
        models = fit_on(weeks, fold["train"], level)
        reference = score_reference(models, weeks[fold["train"][-1]][level][settings["features"]])
        rows += evaluate(level, weeks[fold["valid"]], models, reference, "validation", fold["valid"])[0]
        del models, reference
        print(f"  {level} fold {fold['valid']} ({time.perf_counter() - started:.0f} s)", flush=True)
    selection = pd.DataFrame([r for r in rows if r["model"] in MODEL_NAMES and r["k"] == settings["select_k"]])
    best = selection.groupby("model")["map_at_k"].mean().idxmax()

    models = fit_on(weeks, refs["train"], level)
    bundle = build_bundle(models, weeks[refs["train"][-1]][level],
                          settings["features"], settings["reasons"], best)
    test_rows, customers = evaluate(level, weeks[refs["test"]], models, bundle["reference"], "test", refs["test"])
    rows += test_rows
    for r in rows:
        r["chosen"] = r["model"] == best
    print_metrics(rows, "validation", level)
    print_metrics(rows, "test", level)
    print(f"Chosen on the cross-validation (mean MAP@{settings['select_k']}): {best}")

    significance = []
    for k in settings["ks"]:
        for metric, column in (("map_at_k", "ap"), ("recall_at_k", "recall")):
            result = bootstrap_difference(customers[best, k][column], customers["baseline", k][column])
            significance.append({"level": level, "model": best, "k": k, "metric": metric, **result})
            print(f"  test {metric.replace('_at_k', '')}@{k}: {best} - baseline = {result['difference']:+.4f} "
                  f"(95% interval {result['ci_low']:+.4f} to {result['ci_high']:+.4f})")
    return bundle, rows, significance


def write_training_dataset(con, table, weeks, dates, level, columns):
    con.execute(f"DROP TABLE IF EXISTS gold.{table}")
    for i, ref in enumerate(dates):
        frame = weeks[ref][level][columns]
        con.register("week_df", frame)
        # Categorical columns arrive in DuckDB as an ENUM of that week's values only, so later weeks would not
        # fit: they are written as text.
        select_list = ", ".join(
            f"CAST({c} AS VARCHAR) AS {c}" if isinstance(frame[c].dtype, pd.CategoricalDtype) else c for c in columns)
        select = f"SELECT CAST($ref AS DATE) AS reference_date, {select_list} FROM week_df"
        con.execute(f"CREATE TABLE gold.{table} AS {select}" if i == 0 else f"INSERT INTO gold.{table} {select}",
                    {"ref": ref})
        con.unregister("week_df")


def write_tables(con, weeks, refs, evaluation, significance):
    con.register("evaluation_df", pd.DataFrame(evaluation))
    con.register("significance_df", pd.DataFrame(significance))
    con.begin()
    try:
        # Tables of the earlier cross-sell question, replaced by the tables below.
        for old in ("cross_sell_targets", "training_dataset", "segment_top_products"):
            con.execute(f"DROP TABLE IF EXISTS gold.{old}")
        con.execute("CREATE OR REPLACE TABLE gold.purchase_targets AS SELECT * FROM all_targets ORDER BY ALL")
        write_training_dataset(con, "category_training_dataset", weeks, refs["train"], "category",
                               ["customer_id", "category", "target", *FEATURES])
        write_training_dataset(con, "product_training_dataset", weeks, refs["train"], "product",
                               ["customer_id", "product_code", "category", "target", *PRODUCT_FEATURES])
        con.execute(
            """
            CREATE OR REPLACE TABLE gold.model_evaluation AS
            SELECT split, CAST(reference_date AS DATE) AS reference_date, level, model, k::INTEGER AS k,
                   customers::BIGINT AS customers, precision_at_k, recall_at_k, hit_rate_at_k, map_at_k, chosen
            FROM evaluation_df
            """
        )
        con.execute(
            """
            CREATE OR REPLACE TABLE gold.model_significance AS
            SELECT level, model, k::INTEGER AS k, metric, difference, ci_low, ci_high FROM significance_df
            """
        )
        con.commit()
    except Exception:
        con.rollback()
        raise


def main(db_path=DB_PATH, model_path=MODEL_PATH):
    if not db_path.exists():
        raise FileNotFoundError(f"Database not found: {db_path}. Run python pipeline/run_pipeline.py first.")
    con = duckdb.connect(str(db_path))
    try:
        con.execute("SET enable_progress_bar = false")
        # DuckDB keeps up to 80% of the RAM as cache by default; the models need that memory. Larger queries
        # spill to disk instead.
        con.execute("SET memory_limit = '3GB'")
        refs = reference_dates(last_transaction_date(con))
        print(f"Validation weeks: {', '.join(str(f['valid']) for f in refs['folds'])}; test week: {refs['test']}")

        # Invalidate even a forced rerun on unchanged data before replacing any artifacts.
        con.execute("CREATE OR REPLACE TABLE gold.ml_run (run_id VARCHAR, completed BOOLEAN)")
        weeks = build_weeks(con, refs)
        bundles, evaluation, significance = {}, [], []
        for level in LEVELS:
            bundles[level], rows, level_significance = train_level(level, weeks, refs)
            evaluation += rows
            significance += level_significance

        # The models are saved first, so a problem while writing the tables does not lose the training.
        bundles["training_version"] = TRAINING_VERSION
        bundles["run_id"] = uuid4().hex
        bundles["source_signature"] = source_signature(con)  # the Silver data these models were trained on
        model_path.parent.mkdir(parents=True, exist_ok=True)
        joblib.dump(bundles, model_path)
        print(f"Models saved: {model_path}")
        write_tables(con, weeks, refs, evaluation, significance)
        con.execute("INSERT INTO gold.ml_run VALUES (?, false)", [bundles["run_id"]])
        print("Gold tables written: purchase_targets, category_training_dataset, product_training_dataset, "
              "model_evaluation, model_significance")
    finally:
        con.close()


if __name__ == "__main__":
    main()
