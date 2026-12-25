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
MODEL_NAMES = ("logreg", "boosting")


def fit_models(X: pd.DataFrame, y) -> dict:
    """Fit the two classifiers.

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
    return {"logreg": logreg.fit(X, y), "boosting": boosting.fit(X, y)}


def build_bundle(models: dict, reference: pd.DataFrame, features: list[str], reason_features: dict, chosen: str) -> dict:
    """Use one fixed reference distribution for the selected model across all scoring chunks."""
    return {
        "features": list(features),
        "reason_features": dict(reason_features),
        "models": models,
        "reference": {chosen: np.sort(models[chosen].predict_proba(reference[features])[:, 1])},
        "chosen": chosen,
    }


def percentile(sorted_reference: np.ndarray, values: np.ndarray) -> np.ndarray:
    return np.searchsorted(sorted_reference, values, side="right") / len(sorted_reference)


def ranking_scores(bundle: dict, frame: pd.DataFrame) -> np.ndarray:
    """Score only the model selected by walk-forward validation."""
    chosen = bundle["chosen"]
    if chosen not in MODEL_NAMES:
        raise ValueError("Unsupported saved model. Run python ml/run_ml.py --force.")
    return bundle["models"][chosen].predict_proba(frame[bundle["features"]])[:, 1]


def display_scores(bundle: dict, values: np.ndarray) -> np.ndarray:
    """Convert raw scores to reference percentiles for display."""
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
