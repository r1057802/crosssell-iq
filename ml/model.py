"""The next-purchase models: logistic regression, a decision tree and gradient boosting, and their ensemble.

The same model code is used at two levels: product types and products. Each level has its own
feature list and its own bundle.
"""

import numpy as np
import pandas as pd
from sklearn.ensemble import HistGradientBoostingClassifier
from sklearn.linear_model import LogisticRegression
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler
from sklearn.tree import DecisionTreeClassifier

SEED = 42
BASE_MODELS = ("logreg", "tree", "boosting")
MODEL_NAMES = (*BASE_MODELS, "ensemble")


def fit_models(X: pd.DataFrame, y) -> dict:
    """Fit the three classifiers.

    Logistic regression and the tree weight the rare positive rows as heavily as the negative ones.
    Gradient boosting (many small trees, each correcting the previous ones) can learn interactions, such as
    "bought this type recently and it is popular now", that a linear model cannot. Only the order of the
    scores matters for a ranking, so it needs no class weights. Logistic regression is always fitted,
    because the reasons are read from its coefficients.
    """
    logreg = make_pipeline(StandardScaler(), LogisticRegression(class_weight="balanced", max_iter=2000))
    tree = DecisionTreeClassifier(max_depth=8, min_samples_leaf=500, class_weight="balanced", random_state=SEED)
    # Large leaves keep boosting from memorizing the exact weekly values of one product type.
    boosting = HistGradientBoostingClassifier(max_iter=150, learning_rate=0.1, max_leaf_nodes=15,
                                              min_samples_leaf=2000, early_stopping=False, random_state=SEED)
    for model in (logreg, tree, boosting):
        model.fit(X, y)
    return {"logreg": logreg, "tree": tree, "boosting": boosting}


def build_bundle(models: dict, reference: pd.DataFrame, features: list[str], reason_features: dict) -> dict:
    """Everything needed to score later. The ensemble averages the percentile of each model's
    probability within a fixed reference set, so chunks of customers are scored the same way."""
    return {
        "features": list(features),
        "reason_features": dict(reason_features),
        "models": models,
        "reference": {name: np.sort(model.predict_proba(reference[features])[:, 1]) for name, model in models.items()},
        "chosen": "ensemble",
    }


def _percentile(sorted_reference: np.ndarray, values: np.ndarray) -> np.ndarray:
    return np.searchsorted(sorted_reference, values, side="right") / len(sorted_reference)


def model_scores(bundle: dict, frame: pd.DataFrame) -> dict:
    """The score of every model for every row; higher means more likely. Ensemble scores are in [0, 1]."""
    X = frame[bundle["features"]]
    probabilities = {name: model.predict_proba(X)[:, 1] for name, model in bundle["models"].items()}
    percentiles = {name: _percentile(bundle["reference"][name], p) for name, p in probabilities.items()}
    return {**probabilities, "ensemble": np.mean([percentiles[name] for name in BASE_MODELS], axis=0)}


def display_scores(bundle: dict, values: np.ndarray) -> np.ndarray:
    """The score shown to users: the percentile of the chosen model's output among the reference candidate rows
    (0 to 1). It keeps the order of the output, and the ensemble's score already is a percentile. A ranking
    score, not a purchase probability."""
    chosen = bundle["chosen"]
    return values if chosen == "ensemble" else _percentile(bundle["reference"][chosen], values)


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
