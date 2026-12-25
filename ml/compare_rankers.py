"""Compare product rankers locally. Install LightGBM 4.7.0 and run python ml/compare_rankers.py."""

import json
import os
import time

if __name__ == "__main__":
    os.environ.setdefault("OMP_NUM_THREADS", "6")

import duckdb
import joblib
import numpy as np
import pandas as pd
from sklearn.base import clone

from evaluation import bootstrap_difference, per_customer, summarize
from features import last_transaction_date, prepare_reference, reference_dates, source_signature
from model import percentile
from product_features import prepare_products, product_frame, relevant_products
import train


FEATURES = train.LEVELS["product"]["features"]
MODELS = ("boosting", "lambdarank", "ensemble")
K = 12


def build_week(db, day, sample):
    prepare_reference(db, day, with_targets=True)
    prepare_products(db, day)
    frame = product_frame(db, "buyers", sample_prefixes=sample)
    return train.compact(frame, FEATURES, "product_code"), relevant_products(db)


def grouped_week(frame, features=FEATURES, item="product_code"):
    """Keep each customer's candidates contiguous within this week."""
    ordered = frame.sort_values(["customer_id", item])
    sizes = ordered.groupby("customer_id", sort=False, observed=True).size().to_numpy(np.int32)
    return ordered[features].to_numpy(np.float32), ordered["target"].to_numpy(np.int8), sizes


def fit_lambdarank(X, y, group):
    from lightgbm import LGBMRanker

    ranker = LGBMRanker(objective="lambdarank", lambdarank_truncation_level=15,
                       n_estimators=150, learning_rate=0.1, num_leaves=15,
                       min_child_samples=2000, n_jobs=6, random_state=42,
                       deterministic=True, force_col_wise=True, verbosity=-1)
    ranker.fit(X, y, group=group)
    return ranker


def fit_rankers(boosting_template, training, dates):
    matrices, targets, groups = zip(*(training[day] for day in dates))
    X = pd.DataFrame(np.concatenate(matrices), columns=FEATURES)
    y = np.concatenate(targets)
    # Appending group sizes week by week keeps repeat customers in separate queries.
    group = np.concatenate(groups)
    return clone(boosting_template).fit(X, y), fit_lambdarank(X, y, group)


def raw_scores(models, frame):
    boosting, ranker = models
    X = frame[FEATURES]
    return boosting.predict_proba(X)[:, 1], ranker.predict(X)


def evaluate(models, frame, relevant, reference=None):
    boosting, lambdarank = raw_scores(models, frame)
    ref_boost, ref_rank = (boosting, lambdarank) if reference is None else reference
    boost_percentile = percentile(np.sort(ref_boost), boosting)
    rank_percentile = percentile(np.sort(ref_rank), lambdarank)
    blend = 0.75 * boost_percentile + 0.25 * rank_percentile
    scored = frame[["customer_id", "product_code", "target"]].assign(
        boosting=boosting, lambdarank=lambdarank, ensemble=blend)
    customers = {name: per_customer(scored, name, K, "product_code", relevant) for name in MODELS}
    return {name: summarize(result, K) for name, result in customers.items()}, customers


def load_training(db, refs):
    dates = sorted({day for fold in refs["folds"] for day in fold["train"]} | set(refs["train"]))
    validation_days = {fold["valid"] for fold in refs["folds"]}
    training, validation = {}, {}
    for day in dates:
        if day in refs["train"]:
            columns = ", ".join(["customer_id", "product_code", "target", *FEATURES])
            frame = db.execute(f"SELECT {columns} FROM gold.product_training_dataset WHERE reference_date = ?",
                               [day]).df()
        else:
            print(f"Preparing product history for {day}", flush=True)
            frame, _ = build_week(db, day, train.SAMPLE_PREFIXES)
        training[day] = grouped_week(frame)
        if day in validation_days:
            relevant = db.execute("""
                SELECT customer_id, count(DISTINCT product_code) AS n
                FROM gold.purchase_targets
                WHERE reference_date = ? AND list_contains(?, left(customer_id, 1))
                GROUP BY customer_id
            """, [day, list(train.SAMPLE_PREFIXES)]).df().set_index("customer_id")["n"]
            validation[day] = (frame, relevant)
    return training, validation


def main():
    import lightgbm

    with duckdb.connect(str(train.DB_PATH), read_only=True) as db:
        db.execute("SET memory_limit = '3GB'")
        db.execute("SET threads = 6")
        bundle = joblib.load(train.MODEL_PATH)
        run_id = db.execute("SELECT run_id FROM gold.ml_run WHERE completed").fetchone()
        if run_id != (bundle["run_id"],) or bundle["source_signature"] != source_signature(db):
            raise RuntimeError("The completed database and saved model must match.")
        refs = reference_dates(last_transaction_date(db))
        stored = db.execute("SELECT DISTINCT reference_date FROM gold.product_training_dataset ORDER BY 1").fetchall()
        if [row[0] for row in stored] != refs["train"] or bundle["product"]["features"] != FEATURES:
            raise RuntimeError("The stored training weeks and features must match the regular ML run.")
        boosting_template = clone(bundle["product"]["models"]["boosting"])
        del bundle
        run = train.DB_PATH.parent / "ranker_comparison" / run_id[0]
        run.mkdir(parents=True, exist_ok=True)
        print(f"Local report directory: {run}", flush=True)
        training, validation = load_training(db, refs)
        rows = []
        for fold in refs["folds"]:
            day = fold["valid"]
            started = time.monotonic()
            print(f"Fitting both rankers for {day}", flush=True)
            metrics, _ = evaluate(fit_rankers(boosting_template, training, fold["train"]), *validation[day])
            rows.extend({"week": str(day), "model": name, **values} for name, values in metrics.items())
            print(f"{day} MAP@12: { {name: round(values['map_at_k'], 6) for name, values in metrics.items()} } "
                  f"({time.monotonic() - started:.0f}s)", flush=True)
        table = pd.DataFrame(rows)
        table.to_csv(run / "validation.csv", index=False)
        means = table.groupby("model")["map_at_k"].mean()
        winner = max(MODELS, key=means.__getitem__)
        (run / "selection.json").write_text(json.dumps({"winner": winner, "validation_map12": means.to_dict(),
                                                       "lightgbm": lightgbm.__version__}, indent=2), encoding="utf-8")
        print(f"Selected on validation: {winner}. Refitting on all eight training weeks.", flush=True)
        models = fit_rankers(boosting_template, training, refs["train"])
        reference = raw_scores(models, validation[refs["folds"][-1]["valid"]][0])
        del training, validation
        print(f"Building the held-out test week {refs['test']}", flush=True)
        frame, relevant = build_week(db, refs["test"], train.TEST_SAMPLE_PREFIXES)
        metrics, customers = evaluate(models, frame, relevant, reference)
        results = pd.DataFrame({"week": str(refs["test"]), "model": name, "chosen": name == winner,
                                **values, **bootstrap_difference(customers[name]["ap"], customers["boosting"]["ap"])}
                               for name, values in metrics.items())
        temp = run / f"comparison.{os.getpid()}.tmp"
        results.to_csv(temp, index=False)
        temp.replace(run / "comparison.csv")
        print(results.to_string(index=False), flush=True)


if __name__ == "__main__":
    main()
