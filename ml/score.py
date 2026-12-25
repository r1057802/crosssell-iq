"""Score every customer with the trained models and write the personalized recommendations.

Writes:
- gold.model_recommendations: per customer the top 5 product types for the next 7 days, with score,
  rank and main reason;
- gold.model_product_recommendations: per customer the top 12 products (product_code) for the next
  7 days, with name, product type, score, rank and main reason.

The score date is the day after the last transaction, so the features use all available data.
Customers are scored in chunks (by the first characters of their ID) to keep memory small.

Run from the project root after ml/train.py: python ml/score.py
"""

import sys
import time
from pathlib import Path

import duckdb
import joblib

sys.path.insert(0, str(Path(__file__).resolve().parent))

from evaluation import top_k  # noqa: E402
from features import source_signature, feature_frame, last_transaction_date, prepare_reference, reference_dates  # noqa: E402
from model import display_scores, ranking_scores, reasons  # noqa: E402
from product_features import prepare_products, product_frame  # noqa: E402

PROJECT_ROOT = Path(__file__).resolve().parent.parent
DB_PATH = PROJECT_ROOT / "data" / "crossselliq.duckdb"
MODEL_PATH = PROJECT_ROOT / "data" / "models" / "next_purchase_model.joblib"
HEX = "0123456789abcdef"
TOP_CATEGORIES = 5
TOP_PRODUCTS = 12
# Product candidates are about five times as many rows as product types, so they use 32 chunks
# (first character, then the first or second half of the second character) instead of 16.
CATEGORY_CHUNKS = [[c] for c in HEX]
PRODUCT_CHUNKS = [[c + d for d in half] for c in HEX for half in (HEX[:8], HEX[8:])]


def score_level(con, bundle, chunks, make_frame, item, k, table):
    for chunk in chunks:
        started = time.perf_counter()
        frame = make_frame(chunk)
        # Ranked by the chosen model's output, as in the evaluation; the stored score is its percentile.
        frame["model_score"] = ranking_scores(bundle, frame)
        frame["score"] = display_scores(bundle, frame["model_score"].to_numpy())
        frame["reason"] = reasons(bundle, frame)  # on all candidates: reasons compare within a customer
        top = top_k(frame, "model_score", k, item)
        con.register("chunk_df", top[["customer_id", item, "rank", "score", "reason"]])
        con.execute(f"INSERT INTO {table} SELECT customer_id, {item}, rank, score, reason FROM chunk_df")
        con.unregister("chunk_df")
        print(f"  {item} chunk {chunk[0][0]}{'' if len(chunk) == 1 else '-' + chunk[0][1]}: "
              f"{top['customer_id'].nunique():,} customers ({time.perf_counter() - started:.0f} s)")


def score_customers(con, bundles):
    con.execute("""CREATE OR REPLACE TEMP TABLE cat_recs (
                       customer_id VARCHAR, category VARCHAR, recommendation_rank INTEGER, score DOUBLE, reason VARCHAR)""")
    con.execute("""CREATE OR REPLACE TEMP TABLE prod_recs (
                       customer_id VARCHAR, product_code VARCHAR, recommendation_rank INTEGER, score DOUBLE, reason VARCHAR)""")
    score_level(con, bundles["category"], CATEGORY_CHUNKS,
                lambda chunk: feature_frame(con, "score", prefix=chunk[0]), "category", TOP_CATEGORIES, "cat_recs")
    score_level(con, bundles["product"], PRODUCT_CHUNKS,
                lambda chunk: product_frame(con, "score", prefixes=chunk), "product_code", TOP_PRODUCTS, "prod_recs")


def write_tables(con, bundles):
    con.begin()
    try:
        con.execute(
            """
            CREATE OR REPLACE TABLE gold.model_recommendations AS
            SELECT customer_id, category, recommendation_rank, score, reason
            FROM cat_recs ORDER BY customer_id, recommendation_rank
            """
        )
        con.execute(
            """
            CREATE OR REPLACE TABLE gold.model_product_recommendations AS
            SELECT r.customer_id, r.product_code, p.product_name, p.category, r.recommendation_rank, r.score, r.reason
            FROM prod_recs r JOIN prod_cat p USING (product_code)
            ORDER BY r.customer_id, r.recommendation_rank
            """
        )
        check(con, bundles)
        con.execute("UPDATE gold.ml_run SET completed = true WHERE run_id = ?", [bundles["run_id"]])
        con.commit()
    except Exception:
        con.rollback()
        raise


def check(con, bundles):
    def scalar(sql):
        return con.execute(sql).fetchone()[0]

    def known(level):
        return ", ".join(f"'{r}'" for r in sorted(set(bundles[level]["reason_features"].values())))

    checks = {}
    for table, k, level in (("model_recommendations", TOP_CATEGORIES, "category"),
                            ("model_product_recommendations", TOP_PRODUCTS, "product")):
        checks[f"{table}: recommendations exist"] = scalar(f"SELECT EXISTS (SELECT 1 FROM gold.{table})")
        checks[f"{table}: at most {k} rows per customer, ranks 1..n without gaps"] = scalar(
            f"""SELECT count(*) FROM (
                  SELECT customer_id, count(*) AS n, max(recommendation_rank) AS m, count(DISTINCT recommendation_rank) AS d
                  FROM gold.{table} GROUP BY customer_id)
                WHERE n > {k} OR m <> n OR d <> n""") == 0
        checks[f"{table}: every customer exists and every product type is recommendable"] = (
            scalar(f"SELECT count(*) FROM gold.{table} ANTI JOIN gold.customers USING (customer_id)") == 0
            and scalar(f"SELECT count(*) FROM gold.{table} ANTI JOIN gold.category_popularity USING (category)") == 0)
        checks[f"{table}: scores in [0, 1] and known reasons"] = scalar(
            f"""SELECT count(*) FROM gold.{table}
                WHERE score IS NULL OR reason IS NULL OR score < 0 OR score > 1 OR reason NOT IN ({known(level)})""") == 0
        checks[f"{table}: scores sorted by rank"] = scalar(
            f"""SELECT count(*) FROM (
                  SELECT score, lag(score) OVER (PARTITION BY customer_id ORDER BY recommendation_rank) AS previous
                  FROM gold.{table}) WHERE score > previous""") == 0
    checks["model_product_recommendations: every product exists"] = scalar(
        """SELECT count(*) FROM gold.model_product_recommendations r
           WHERE NOT EXISTS (SELECT 1 FROM silver.articles a WHERE a.product_code = r.product_code)""") == 0
    for name, passed in checks.items():
        print(f"  {'OK  ' if passed else 'FAIL'} {name}")
    failed = [name for name, passed in checks.items() if not passed]
    if failed:
        raise AssertionError(f"{len(failed)} model check(s) failed: {failed}")


def main(db_path=DB_PATH, model_path=MODEL_PATH):
    if not model_path.exists():
        raise FileNotFoundError(f"Model not found: {model_path}. Run python ml/train.py first.")
    bundles = joblib.load(model_path)
    con = duckdb.connect(str(db_path))
    try:
        con.execute("SET enable_progress_bar = false")
        # DuckDB keeps up to 80% of the RAM as cache by default; the models need that memory. Larger queries
        # spill to disk instead.
        con.execute("SET memory_limit = '3GB'")
        run = con.execute("SELECT run_id FROM gold.ml_run").fetchone()
        if not run or run[0] != bundles.get("run_id") or source_signature(con) != bundles.get("source_signature"):
            raise RuntimeError("Training data or model changed. Run python ml/run_ml.py --force.")
        score_date = reference_dates(last_transaction_date(con))["score"]
        print(f"Score date: {score_date}, models: product types {bundles['category']['chosen']}, "
              f"products {bundles['product']['chosen']}")
        prepare_reference(con, score_date, with_targets=False)
        prepare_products(con, score_date)
        score_customers(con, bundles)
        write_tables(con, bundles)
        for table in ("model_recommendations", "model_product_recommendations"):
            customers, rows = con.execute(f"SELECT count(DISTINCT customer_id), count(*) FROM gold.{table}").fetchone()
            print(f"gold.{table}: {customers:,} customers, {rows:,} rows")
    finally:
        con.close()


if __name__ == "__main__":
    main()
