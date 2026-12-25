"""Next-purchase models for ranking candidates and explaining predictions.

The same model code is used at two levels: product types and products. Each level has its own
feature list and its own bundle.
"""

import numpy as np
import pandas as pd
from sklearn.ensemble import HistGradientBoostingClassifier
from sklearn.linear_model import LogisticRegression
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler

SEED = 42
BLEND = "blend_75_25"
MODEL_NAMES = ("logreg", "boosting", "lambdarank", BLEND)
TRAINING_VERSION = 2


def grouped_week(frame, features, item):
    """Keep each customer's candidates contiguous within this week."""
    ordered = frame.sort_values(["customer_id", item])
    sizes = ordered.groupby("customer_id", sort=False, observed=True).size().to_numpy(np.int32)
    return ordered[features].to_numpy(np.float32), ordered["target"].to_numpy(np.int8), sizes


def fit_lambdarank(X, y, group):
    from lightgbm import LGBMRanker

    ranker = LGBMRanker(objective="lambdarank", lambdarank_truncation_level=15,
                       n_estimators=150, learning_rate=0.1, num_leaves=15,
                       min_child_samples=2000, n_jobs=6, random_state=SEED,
                       deterministic=True, force_col_wise=True, verbosity=-1)
    ranker.fit(X, y, group=group)
    return ranker


def fit_models(X: pd.DataFrame, y, groups) -> dict:
    """Fit classifiers and a ranker with one group per customer per week.

    Logistic regression balances the rare positive rows against the negative ones.
    Gradient boosting (many small trees, each correcting the previous ones) can learn interactions, such as
    "bought this type recently and it is popular now", that a linear model cannot. Only the order of the
    scores matters for a ranking, so it needs no class weights. Logistic regression is always fitted,
    because the reasons are read from its coefficients.
    """
    logreg = make_pipeline(StandardScaler(), LogisticRegression(class_weight="balanced", max_iter=2000))
    # Large leaves keep boosting from memorizing the exact weekly values of one product type.
    boosting = HistGradientBoostingClassifier(max_iter=150, learning_rate=0.1, max_leaf_nodes=15,
                                              min_samples_leaf=2000, early_stopping=False, random_state=SEED)
    return {"logreg": logreg.fit(X, y), "boosting": boosting.fit(X, y),
            "lambdarank": fit_lambdarank(X, y, groups)}


def predict(models, name, X):
    if name == "lambdarank":
        return models[name].predict(X)
    return models[name].predict_proba(X)[:, 1]


def score_reference(models, X):
    """Fixed distributions from the last training week, never from test or scoring customers."""
    return {name: np.sort(predict(models, name, X)) for name in models}


def build_bundle(models: dict, reference: pd.DataFrame, features: list[str], reason_features: dict, chosen: str) -> dict:
    return {
        "features": list(features),
        "reason_features": dict(reason_features),
        "models": models,
        "reference": score_reference(models, reference[features]),
        "chosen": chosen,
    }


def percentile(sorted_reference: np.ndarray, values: np.ndarray) -> np.ndarray:
    return np.searchsorted(sorted_reference, values, side="right") / len(sorted_reference)


def blend_scores(boosting, lambdarank, reference):
    return (0.75 * percentile(reference["boosting"], boosting)
            + 0.25 * percentile(reference["lambdarank"], lambdarank))


def ranking_scores(bundle: dict, frame: pd.DataFrame) -> np.ndarray:
    """Use exactly the same raw scores and fixed blend as in evaluation."""
    chosen = bundle["chosen"]
    if chosen not in MODEL_NAMES:
        raise ValueError("Unsupported saved model. Run python ml/run_ml.py --force.")
    X = frame[bundle["features"]]
    models = bundle["models"]
    if chosen == BLEND:
        return blend_scores(predict(models, "boosting", X), predict(models, "lambdarank", X), bundle["reference"])
    return predict(models, chosen, X)


def display_scores(bundle: dict, values: np.ndarray) -> np.ndarray:
    """A blend is already on the percentile scale."""
    if bundle["chosen"] == BLEND:
        return values
    return percentile(bundle["reference"][bundle["chosen"]], values)


def reasons(bundle: dict, frame: pd.DataFrame) -> np.ndarray:
    """The main reason per row: the reason feature that adds most to the logistic regression score,
    compared with the customer's other candidates.

    A contribution is the coefficient times the standardized value. Subtracting the customer's average
    contribution per feature shows why this candidate ranks above the customer's other candidates;
    without it, a feature that is high for every candidate of a customer would explain everything.
    Call this on all candidates of a customer, not only the top rows.
    """
    features = bundle["features"]
    reason_features = bundle["reason_features"]
    scaler, logreg = bundle["models"]["logreg"].named_steps.values()
    columns = [features.index(name) for name in reason_features]
    contributions = scaler.transform(frame[features])[:, columns] * logreg.coef_[0][columns]
    centered = contributions - pd.DataFrame(contributions).groupby(frame["customer_id"].to_numpy()).transform("mean").to_numpy()
    labels = np.array([reason_features[features[i]] for i in columns])
    return labels[centered.argmax(axis=1)]
