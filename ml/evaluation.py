"""Ranking metrics for the top-k recommendations of each customer, and a bootstrap for their differences."""

import numpy as np
import pandas as pd

SEED = 42


def top_k(frame: pd.DataFrame, score_column: str, k: int, item_column: str) -> pd.DataFrame:
    """The k highest-scoring rows per customer; ties are broken by item for a stable order."""
    ranked = frame.sort_values(["customer_id", score_column, item_column], ascending=[True, False, True])
    ranked = ranked.assign(rank=ranked.groupby("customer_id", observed=True).cumcount() + 1)
    return ranked[ranked["rank"] <= k]


def per_customer(frame: pd.DataFrame, score_column: str, k: int, item_column: str,
                 relevant: pd.Series | None = None) -> pd.DataFrame:
    """Per customer who bought something: hits in the top k, number bought, recall and average precision.

    relevant is the number of items each customer really bought. It is needed when the frame only holds
    candidates (products): a purchase outside the candidates still counts in recall and MAP. Without it,
    the number of positive rows in the frame is used (product types: every type is a candidate).
    Average precision divides by min(bought, k), as in the H&M Kaggle competition (MAP@12).
    """
    if relevant is None:
        relevant = frame.groupby("customer_id", observed=True)["target"].sum()
    relevant = relevant[relevant > 0]
    relevant.index = relevant.index.astype(str)
    top = top_k(frame, score_column, k, item_column)
    customers = top["customer_id"].astype(str).to_numpy()
    keep = pd.Index(customers).isin(relevant.index)
    customers, hit = customers[keep], top["target"].to_numpy()[keep]
    rank = top["rank"].to_numpy()[keep]
    cumulative = pd.Series(hit).groupby(customers).cumsum().to_numpy()
    precision_at_hit = np.where(hit == 1, cumulative / rank, 0.0)
    hits = pd.Series(hit, index=customers).groupby(level=0).sum().reindex(relevant.index, fill_value=0)
    sum_precision = pd.Series(precision_at_hit, index=customers).groupby(level=0).sum().reindex(relevant.index, fill_value=0.0)
    n = relevant.to_numpy()
    return pd.DataFrame({
        "hits": hits.to_numpy(),
        "bought": n,
        "recall": hits.to_numpy() / n,
        "ap": sum_precision.to_numpy() / np.minimum(n, k),
    }, index=relevant.index)


def summarize(customers: pd.DataFrame, k: int) -> dict:
    return {
        "customers": int(len(customers)),
        "precision_at_k": float((customers["hits"] / k).mean()),
        "recall_at_k": float(customers["recall"].mean()),
        "hit_rate_at_k": float((customers["hits"] > 0).mean()),
        "map_at_k": float(customers["ap"].mean()),
    }


def ranking_metrics(frame: pd.DataFrame, score_column: str, k: int, item_column: str,
                    relevant: pd.Series | None = None) -> dict:
    """precision@k, recall@k, hit rate@k and MAP@k over the customers who bought something."""
    return summarize(per_customer(frame, score_column, k, item_column, relevant), k)


def bootstrap_difference(model: pd.Series, baseline: pd.Series, resamples: int = 1000) -> dict:
    """Mean difference model - baseline over the same customers, with a 95% bootstrap interval.

    Customers are drawn with replacement; when the whole interval is above zero, the gain is unlikely to be
    an accident of which customers happened to be in the test week.
    """
    difference = (model - baseline.reindex(model.index)).to_numpy()
    rng = np.random.default_rng(SEED)
    means = np.array([difference[rng.integers(0, len(difference), len(difference))].mean() for _ in range(resamples)])
    return {"difference": float(difference.mean()),
            "ci_low": float(np.percentile(means, 2.5)), "ci_high": float(np.percentile(means, 97.5))}
