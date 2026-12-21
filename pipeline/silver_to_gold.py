"""Build the gold layer from the reviewed 03_gold.ipynb logic."""

import argparse
import time
from pathlib import Path

import duckdb

from check_quality import check_gold

# The baseline answers the same question as the model: what will a customer buy in the next 7 days?
# Its answer is what most customers bought in the last 7 days of the data.
RECENT_DAYS = 7
TOP_PRODUCTS_PER_CATEGORY = 5
TOP_PRODUCTS = 12

# The recommendation category is the product type (product_type_name), for example Sneakers or Hoodie.
# A product group such as "Shoes" was too coarse: most customers already own the large groups, so
# popularity alone ranked almost every group correctly.
# Only types with at least this many distinct buyers are recommendable; rarer types (for example
# "Dog Wear") have too little data. The threshold uses all transactions, so the list of
# recommendable types is fixed for the whole data set.
MIN_TYPE_BUYERS = 5000

# Cleaning rule: some product types appear under two names for the same product. The less used
# name is mapped to the more used one. Doubtful pairs (for example "Hair clip" and "Hair ties")
# stay separate.
TYPE_MERGES = {
    "Earrings": "Earring",
    "Flat shoes": "Flat shoe",
    "Beanie": "Hat/beanie",
    "Cap": "Cap/peaked",
    "Alice band": "Hair/alice band",
    "Hairband": "Hair/alice band",
    "Headband": "Hair/alice band",
    "Dog wear": "Dog Wear",
    "Sleep Bag": "Sleeping sack",
}


def main(full_refresh=False):
    con = None
    try:
        PROJECT_ROOT = Path(__file__).resolve().parent.parent
        DB_PATH = PROJECT_ROOT / "data" / "crossselliq.duckdb"
        if not DB_PATH.exists():
            raise FileNotFoundError(f"Database not found: {DB_PATH}. Run python pipeline/raw_to_bronze.py first.")

        con = duckdb.connect(str(DB_PATH))

        def table_exists(schema, table):
            return con.execute(
                "SELECT count(*) FROM information_schema.tables WHERE table_schema = $schema AND table_name = $table",
                {"schema": schema, "table": table},
            ).fetchone()[0] == 1

        required = ("customers", "articles", "transactions", "load_log")
        missing = [name for name in required if not table_exists("silver", name)]
        if missing:
            raise RuntimeError(f"Missing Silver tables: {missing}. Run python pipeline/bronze_to_silver.py first.")

        print(f"Database: {DB_PATH}")

        con.execute("CREATE SCHEMA IF NOT EXISTS gold")

        DDL = {
            "article_categories": """
                CREATE TABLE IF NOT EXISTS gold.article_categories (
                    article_id VARCHAR PRIMARY KEY,
                    category VARCHAR NOT NULL
                )""",
            "customers": """
                CREATE TABLE IF NOT EXISTS gold.customers (
                    customer_id VARCHAR PRIMARY KEY
                )""",
            "customer_categories": """
                CREATE TABLE IF NOT EXISTS gold.customer_categories (
                    customer_id VARCHAR NOT NULL,
                    category VARCHAR NOT NULL,
                    first_purchase_date DATE NOT NULL,
                    purchase_count BIGINT NOT NULL,
                    PRIMARY KEY (customer_id, category)
                )""",
            "category_popularity": """
                CREATE TABLE IF NOT EXISTS gold.category_popularity (
                    category VARCHAR PRIMARY KEY,
                    unique_buyers BIGINT NOT NULL,
                    recent_buyers BIGINT NOT NULL,
                    popularity_score DOUBLE NOT NULL
                )""",
            "example_customers": """
                CREATE TABLE IF NOT EXISTS gold.example_customers (
                    customer_id VARCHAR PRIMARY KEY,
                    purchased_category_count BIGINT NOT NULL
                )""",
            "category_top_products": """
                CREATE TABLE IF NOT EXISTS gold.category_top_products (
                    category VARCHAR NOT NULL,
                    product_code VARCHAR NOT NULL,
                    product_name VARCHAR NOT NULL,
                    product_type VARCHAR NOT NULL,
                    recent_buyers BIGINT NOT NULL,
                    product_score DOUBLE NOT NULL,
                    product_rank BIGINT NOT NULL,
                    PRIMARY KEY (category, product_code)
                )""",
            "top_products": """
                CREATE TABLE IF NOT EXISTS gold.top_products (
                    product_code VARCHAR PRIMARY KEY,
                    product_name VARCHAR NOT NULL,
                    category VARCHAR NOT NULL,
                    recent_buyers BIGINT NOT NULL,
                    product_score DOUBLE NOT NULL,
                    product_rank BIGINT NOT NULL
                )""",
            "source_log": """
                CREATE TABLE IF NOT EXISTS gold.source_log (
                    file_name VARCHAR PRIMARY KEY,
                    table_name VARCHAR NOT NULL,
                    silver_processed_at TIMESTAMP NOT NULL,
                    row_count BIGINT NOT NULL
                )""",
        }
        for ddl in DDL.values():
            con.execute(ddl)
        # Gold tables built before recent_buyers existed get the column; the refresh below fills it.
        con.execute("ALTER TABLE gold.category_popularity ADD COLUMN IF NOT EXISTS recent_buyers BIGINT DEFAULT 0")

        source_difference = con.execute("""
            SELECT count(*) FROM (
                (SELECT file_name, table_name, processed_at, row_count FROM silver.load_log
                 EXCEPT
                 SELECT file_name, table_name, silver_processed_at, row_count FROM gold.source_log)
                UNION ALL
                (SELECT file_name, table_name, silver_processed_at, row_count FROM gold.source_log
                 EXCEPT
                 SELECT file_name, table_name, processed_at, row_count FROM silver.load_log)
            )
        """).fetchone()[0]
        gold_empty = any(con.execute(f"SELECT count(*) FROM gold.{name}").fetchone()[0] == 0
                         for name in ("article_categories", "customers", "customer_categories", "category_popularity",
                                      "example_customers", "category_top_products", "top_products"))
        refresh_needed = full_refresh or source_difference > 0 or gold_empty
        print(f"Silver/Gold source-log differences: {source_difference}")
        print(f"Gold refresh needed: {refresh_needed}")

        if refresh_needed:
            started = time.perf_counter()
            con.begin()
            try:
                merges = ", ".join(f"('{source}', '{target}')" for source, target in TYPE_MERGES.items())
                con.execute(f"""
                    CREATE OR REPLACE TEMP TABLE stage_article_categories AS
                    WITH typed AS (
                        SELECT a.article_id, coalesce(m.target, a.product_type_name) AS category
                        FROM silver.articles a
                        LEFT JOIN (VALUES {merges}) AS m(source, target) ON m.source = a.product_type_name
                        WHERE a.product_type_name IS NOT NULL
                          AND trim(a.product_type_name) <> ''
                          AND a.product_type_name <> 'Unknown'
                    ),
                    buyers AS (
                        SELECT typed.category, count(DISTINCT t.customer_id) AS unique_buyers
                        FROM silver.transactions t
                        JOIN typed USING (article_id)
                        GROUP BY typed.category
                    )
                    SELECT typed.article_id, typed.category
                    FROM typed
                    JOIN buyers USING (category)
                    WHERE buyers.unique_buyers >= {MIN_TYPE_BUYERS}
                """)
                con.execute("""
                    CREATE OR REPLACE TEMP TABLE stage_customers AS
                    SELECT customer_id FROM silver.customers
                """)
                con.execute("""
                    CREATE OR REPLACE TEMP TABLE stage_customer_categories AS
                    SELECT
                        t.customer_id,
                        ac.category,
                        min(t.transaction_date) AS first_purchase_date,
                        count(*) AS purchase_count
                    FROM silver.transactions t
                    JOIN stage_article_categories ac USING (article_id)
                    GROUP BY t.customer_id, ac.category
                """)
                # unique_buyers counts all buyers ever; the popularity score uses only the buyers of the
                # last 7 days, because the baseline predicts the next 7 days and fashion is seasonal.
                con.execute(f"""
                    CREATE OR REPLACE TEMP TABLE stage_category_popularity AS
                    WITH categories AS (
                        SELECT DISTINCT category FROM stage_article_categories
                    ),
                    buyers AS (
                        SELECT category, count(*) AS unique_buyers
                        FROM stage_customer_categories
                        GROUP BY category
                    ),
                    recent AS (
                        SELECT ac.category, count(DISTINCT t.customer_id) AS recent_buyers
                        FROM silver.transactions t
                        JOIN stage_article_categories ac USING (article_id)
                        WHERE t.transaction_date > (SELECT max(transaction_date) FROM silver.transactions)
                                                   - INTERVAL {RECENT_DAYS} DAY
                        GROUP BY ac.category
                    ),
                    counts AS (
                        SELECT c.category, coalesce(b.unique_buyers, 0) AS unique_buyers,
                               coalesce(r.recent_buyers, 0) AS recent_buyers
                        FROM categories c
                        LEFT JOIN buyers b USING (category)
                        LEFT JOIN recent r USING (category)
                    )
                    SELECT
                        category,
                        unique_buyers,
                        recent_buyers,
                        CASE WHEN max(recent_buyers) OVER () = 0 THEN 0.0
                             ELSE recent_buyers::DOUBLE / max(recent_buyers) OVER ()
                        END AS popularity_score
                    FROM counts
                """)
                con.execute("""
                    CREATE OR REPLACE TEMP TABLE stage_example_customers AS
                    WITH counts AS (
                        SELECT c.customer_id, coalesce(b.purchased_category_count, 0) AS purchased_category_count
                        FROM stage_customers c
                        LEFT JOIN (
                            SELECT customer_id, count(*) AS purchased_category_count
                            FROM stage_customer_categories
                            GROUP BY customer_id
                        ) b USING (customer_id)
                    )
                    SELECT customer_id, purchased_category_count
                    FROM counts
                    QUALIFY row_number() OVER (
                        PARTITION BY CASE
                            WHEN purchased_category_count = 0 THEN 0
                            WHEN purchased_category_count = 1 THEN 1
                            WHEN purchased_category_count <= 3 THEN 2
                            ELSE 3
                        END
                        ORDER BY customer_id
                    ) <= 3
                """)
                # The most bought products inside each category. A product is a product_code (all
                # colours of one item). Only the last 7 days are counted, like the category popularity.
                con.execute(f"""
                    CREATE OR REPLACE TEMP TABLE stage_category_top_products AS
                    WITH recent AS (
                        SELECT t.customer_id, ac.category, a.product_code
                        FROM silver.transactions t
                        JOIN silver.articles a USING (article_id)
                        JOIN stage_article_categories ac USING (article_id)
                        WHERE t.transaction_date > (SELECT max(transaction_date) FROM silver.transactions)
                                                   - INTERVAL {RECENT_DAYS} DAY
                    ),
                    buyers AS (
                        SELECT category, product_code, count(DISTINCT customer_id) AS recent_buyers
                        FROM recent
                        GROUP BY category, product_code
                    ),
                    names AS (
                        SELECT ac.category, a.product_code,
                               min(a.prod_name) AS product_name, min(a.product_type_name) AS product_type
                        FROM silver.articles a
                        JOIN stage_article_categories ac USING (article_id)
                        GROUP BY ac.category, a.product_code
                    ),
                    ranked AS (
                        SELECT b.category, b.product_code, n.product_name, n.product_type, b.recent_buyers,
                               b.recent_buyers::DOUBLE / max(b.recent_buyers) OVER (PARTITION BY b.category)
                                   AS product_score,
                               row_number() OVER (PARTITION BY b.category
                                                  ORDER BY b.recent_buyers DESC, b.product_code) AS product_rank
                        FROM buyers b
                        JOIN names n USING (category, product_code)
                        JOIN stage_category_popularity c USING (category)
                    )
                    SELECT category, product_code, product_name, product_type, recent_buyers,
                           product_score, product_rank
                    FROM ranked
                    WHERE product_rank <= {TOP_PRODUCTS_PER_CATEGORY}
                """)
                # The product baseline: the most bought products of the last 7 days, the same for everyone.
                con.execute(f"""
                    CREATE OR REPLACE TEMP TABLE stage_top_products AS
                    WITH buyers AS (
                        SELECT a.product_code, count(DISTINCT t.customer_id) AS recent_buyers
                        FROM silver.transactions t
                        JOIN silver.articles a USING (article_id)
                        JOIN stage_article_categories ac USING (article_id)
                        WHERE t.transaction_date > (SELECT max(transaction_date) FROM silver.transactions)
                                                   - INTERVAL {RECENT_DAYS} DAY
                        GROUP BY a.product_code
                    ),
                    names AS (
                        SELECT a.product_code, min(a.prod_name) AS product_name, min(ac.category) AS category
                        FROM silver.articles a
                        JOIN stage_article_categories ac USING (article_id)
                        GROUP BY a.product_code
                    ),
                    ranked AS (
                        SELECT b.product_code, n.product_name, n.category, b.recent_buyers,
                               b.recent_buyers::DOUBLE / max(b.recent_buyers) OVER () AS product_score,
                               row_number() OVER (ORDER BY b.recent_buyers DESC, b.product_code) AS product_rank
                        FROM buyers b
                        JOIN names n USING (product_code)
                    )
                    SELECT product_code, product_name, category, recent_buyers, product_score, product_rank
                    FROM ranked
                    WHERE product_rank <= {TOP_PRODUCTS}
                """)
                for name in ("top_products", "category_top_products", "example_customers", "customer_categories",
                             "category_popularity", "customers", "article_categories"):
                    con.execute(f"DELETE FROM gold.{name}")
                for name, key in (
                    ("article_categories", "target.article_id = source.article_id"),
                    ("customers", "target.customer_id = source.customer_id"),
                    ("customer_categories", "target.customer_id = source.customer_id AND target.category = source.category"),
                    ("category_popularity", "target.category = source.category"),
                    ("example_customers", "target.customer_id = source.customer_id"),
                    ("category_top_products",
                     "target.category = source.category AND target.product_code = source.product_code"),
                    ("top_products", "target.product_code = source.product_code"),
                ):
                    con.execute(f"""
                        MERGE INTO gold.{name} AS target
                        USING stage_{name} AS source
                        ON {key}
                        WHEN MATCHED THEN UPDATE BY NAME
                        WHEN NOT MATCHED THEN INSERT BY NAME
                    """)
                con.execute("CREATE OR REPLACE TABLE gold.ml_run (run_id VARCHAR, completed BOOLEAN)")
                con.execute("DELETE FROM gold.source_log")
                con.execute("""
                    INSERT INTO gold.source_log (file_name, table_name, silver_processed_at, row_count)
                    SELECT file_name, table_name, processed_at, row_count
                    FROM silver.load_log
                """)
                con.commit()
            except Exception:
                con.rollback()
                raise
            print(f"Gold refreshed in {time.perf_counter() - started:.1f} s")
        else:
            print("No Silver changes: Gold is already up to date.")

        check_gold(con)
    finally:
        if con is not None:
            con.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--full-refresh", action="store_true", help="Rebuild this layer from scratch")
    args = parser.parse_args()
    main(full_refresh=args.full_refresh)
