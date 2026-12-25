"""Screen ranking changes on the last validation week without touching the final test or app."""

import argparse
import os

if __name__ == "__main__":
    os.environ.setdefault("OMP_NUM_THREADS", "6")

import duckdb
import joblib
import numpy as np
import pandas as pd
from sklearn.base import clone

import train
from compare_rankers import fit_lambdarank, grouped_week
from evaluation import bootstrap_difference, per_customer, summarize
from features import feature_frame, last_transaction_date, prepare_reference, reference_dates, source_signature
from model import SEED, percentile
from product_features import prepare_products, product_frame, relevant_products

SHARES = ["t_share", "t_recent_share"]
SMALL = "01"
LARGE = "012"


def build_sample(db, day, sample):
    prepare_reference(db, day, with_targets=True)
    prepare_products(db, day)
    types = feature_frame(db, "buyers", sample_prefixes=sample, include_shares=True)
    products = product_frame(db, "buyers", sample_prefixes=sample, expand_candidates=False)
    expanded = product_frame(db, "buyers", sample_prefixes=sample, expand_candidates=True)
    return {
        "category": train.compact(types, [*train.FEATURES, *SHARES], "category"),
        "original": train.compact(products, train.PRODUCT_FEATURES, "product_code"),
        "expanded": train.compact(expanded, train.PRODUCT_FEATURES, "product_code"),
    }, relevant_products(db)


def measure(frame, scores, level, relevant):
    settings = train.LEVELS[level]
    item, k = settings["item"], settings["select_k"]
    ranked = frame[["customer_id", item, "target"]].assign(score=scores)
    customers = per_customer(ranked, "score", k, item, relevant)
    metrics = summarize(customers, k)
    if level == "category":
        first = ranked.sort_values(["score", item], ascending=[False, True]).drop_duplicates("customer_id")
        metrics["top_two_share"] = first[item].value_counts(normalize=True).nlargest(2).sum()
    else:
        metrics["candidates_per_customer"] = len(frame) / len(relevant)
        metrics["purchase_coverage"] = frame["target"].sum() / relevant.sum()
    return metrics, customers["ap"]


def importance(model, frame, level, relevant):
    """Mean validation MAP loss when one feature is shuffled across candidate rows."""
    rng = np.random.default_rng(SEED)
    buyers = frame["customer_id"].unique()
    ids = rng.choice(buyers, min(500, len(buyers)), replace=False)
    subset = frame[frame["customer_id"].isin(ids)]
    counts = relevant.loc[ids] if relevant is not None else None
    X = subset[list(model.feature_names_in_)].copy()

    def score():
        return measure(subset, model.predict_proba(X)[:, 1], level, counts)[0]["map_at_k"]

    base = score()
    for column in X:
        original = X[column].to_numpy(copy=True)
        losses = []
        for _ in range(3):
            X[column] = rng.permutation(original)
            losses.append(base - score())
        X[column] = original
        yield {"level": level, "feature": column, "map_loss": np.mean(losses), "customers": len(ids)}


def compare(level, template, training, validation, relevant, week):
    item = train.LEVELS[level]["item"]
    rows, effects = [], []
    baseline = None
    for variant, sample in (("original", SMALL), ("enhanced", SMALL), ("larger", LARGE)):
        key = "category" if level == "category" else ("original" if variant == "original" else "expanded")
        features = list(template.feature_names_in_)
        if level == "category" and variant != "original":
            features.extend(SHARES)
        batches = []
        for frames in training:
            data = frames[key]
            if sample == SMALL:
                data = data[data["customer_id"].str.startswith(tuple(SMALL))]
            batches.append(grouped_week(data, features, item))
        arrays, targets, groups = zip(*batches)
        X = pd.DataFrame(np.concatenate(arrays), columns=features)
        y = np.concatenate(targets)
        group = np.concatenate(groups)
        del batches, arrays, targets, groups
        frame = validation[key]
        fitted = clone(template).fit(X, y)
        scores = {variant: fitted.predict_proba(frame[features])[:, 1]}
        if level == "category" and variant == "original":
            scores["lambdarank"] = fit_lambdarank(X, y, group).predict(frame[features])
        del X, y
        for name, predictions in scores.items():
            metrics, ap = measure(frame, predictions, level, relevant)
            if baseline is None:
                baseline = ap
            if not ap.index.sort_values().equals(baseline.index.sort_values()):
                raise ValueError("Validation customers differ between variants.")
            rows.append({"week": week, "level": level, "variant": name, "training_buyers_per_week": len(group) / len(training),
                         **metrics, **bootstrap_difference(ap, baseline)})
            print(level, name, metrics, flush=True)
        if variant == "original":
            effects.extend(importance(fitted, frame, level, relevant))
    return rows, effects


def category_folds(db, template, refs):
    """Compare category rankers on four rolling splits using the eight stored weeks."""
    features = list(template.feature_names_in_)
    weeks = {}
    for day in refs["train"]:
        frame = db.execute(f"""
            SELECT customer_id, category, target, {", ".join(features)}
            FROM gold.category_training_dataset
            WHERE reference_date = ? AND list_contains(?, left(customer_id, 1))
            ORDER BY customer_id, category
        """, [day, list(SMALL)]).df()
        if frame.empty:
            raise RuntimeError("The stored training weeks do not match the validation period.")
        weeks[day] = train.compact(frame, features, "category")
    rows = []
    for fold in refs["folds"]:
        day = fold["valid"]
        print("Comparing category models for", day, flush=True)
        batches = [grouped_week(weeks[d], features, "category") for d in fold["train"][-4:]]
        arrays, targets, groups = zip(*batches)
        X = pd.DataFrame(np.concatenate(arrays), columns=features)
        y = np.concatenate(targets)
        validation = weeks[day]
        boosting = clone(template).fit(X, y).predict_proba(validation[features])[:, 1]
        ranker = fit_lambdarank(X, y, np.concatenate(groups)).predict(validation[features])
        blend = .75 * percentile(np.sort(boosting), boosting) + .25 * percentile(np.sort(ranker), ranker)
        for name, scores in zip(("boosting", "lambdarank", "ensemble"), (boosting, ranker, blend)):
            metrics, _ = measure(validation, scores, "category", None)
            rows.append({"week": day, "model": name, **metrics})
        print({r["model"]: round(r["map_at_k"], 6) for r in rows[-3:]}, flush=True)
    return pd.DataFrame(rows)


def main(category_only=False):
    bundle = joblib.load(train.MODEL_PATH)
    with duckdb.connect(str(train.DB_PATH), read_only=True) as db:
        db.execute("SET memory_limit = '3GB'")
        db.execute("SET threads = 6")
        db.execute("SET enable_progress_bar = false")
        run = db.execute("SELECT run_id FROM gold.ml_run WHERE completed").fetchone()
        if run != (bundle["run_id"],) or source_signature(db) != bundle["source_signature"]:
            raise RuntimeError("The completed database and saved models must match.")
        output = train.DB_PATH.parent / "validation" / bundle["run_id"]
        output.mkdir(parents=True, exist_ok=True)
        refs = reference_dates(last_transaction_date(db))
        if category_only:
            table = category_folds(db, bundle["category"]["models"]["boosting"], refs)
            table.to_csv(output / "category_folds.csv", index=False)
            print(table.groupby("model")["map_at_k"].mean())
            return
        fold = refs["folds"][-1]
        training = []
        for day in fold["train"][-4:]:
            print("Preparing training week", day, flush=True)
            training.append(build_sample(db, day, LARGE)[0])
        print("Preparing validation week", fold["valid"], flush=True)
        validation, totals = build_sample(db, fold["valid"], SMALL)

    rows, effects = [], []
    for level in train.LEVELS:
        results, losses = compare(level, bundle[level]["models"]["boosting"], training,
                                  validation, totals if level == "product" else None, fold["valid"])
        rows.extend(results)
        effects.extend(losses)
    pd.DataFrame(rows).to_csv(output / "comparison.csv", index=False)
    pd.DataFrame(effects).sort_values("map_loss", ascending=False).to_csv(output / "importance.csv", index=False)
    print("Saved validation reports in", output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--category-folds", action="store_true", help="Compare type rankers across four validation weeks.")
    main(parser.parse_args().category_folds)
