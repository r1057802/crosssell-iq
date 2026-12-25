"""Features for the next-purchase model at product type level, computed in DuckDB SQL for one reference date.

A row is one customer and one recommendable product type. Every feature only uses data from before the
reference date. The target says whether the customer bought that type in the 7 days from the reference
date on; a repeat purchase of a type the customer already bought counts too.

Counts and ratios with a long tail (purchase counts, trends) are log-transformed, so a few extreme
values do not dominate the logistic regression.
"""

from datetime import date, timedelta

TARGET_DAYS = 7
TRAIN_WEEKS = 8         # weeks of targets per training set
FOLDS = 4               # validation weeks of the walk-forward cross-validation
RECENT_DAYS = 28        # "recent" purchases of the customer
MAX_DAYS_SINCE = 365    # days since the last purchase are capped; a type never bought gets this value

FEATURES = [
    "t_count",           # ln(1 + times the customer bought this type before the reference date)
    "t_recent",          # ln(1 + times the customer bought this type in the last 28 days)
    "t_days_since",      # days since the customer last bought this type (capped at 365; 365 if never)
    "cat_pop7",          # buyers of this type in the last 7 days, relative to the most bought type
    "cat_trend",         # ln of buyers in the last 7 days divided by buyers in the 7 days before (both + 1)
    "cat_season_share",  # share of this type among purchases in the same 7 days one year earlier
    "co_max",            # highest share of owners of one of the customer's other types who also own this one
    "group_affinity",    # match between the customer's index groups and the type's index groups
    "age_gap",           # distance between the customer's age and the average age of the type's recent buyers
    "price_gap",         # distance between the customer's price level and the type's price level
    "n_cats",            # number of types the customer has bought
]

# Features that explain why one type ranks above another for the same customer.
REASON_FEATURES = {
    "t_count": "bought_before",
    "t_recent": "bought_before",
    "t_days_since": "bought_before",
    "cat_pop7": "popular_now",
    "cat_trend": "popular_now",
    "cat_season_share": "seasonal",
    "co_max": "similar_customers",
    "group_affinity": "fits_profile",
    "age_gap": "fits_profile",
    "price_gap": "fits_profile",
}

# The five H&M index groups, used to describe what kind of customer someone is.
INDEX_GROUPS = ["Ladieswear", "Baby/Children", "Divided", "Menswear", "Sport"]


def last_transaction_date(con):
    return con.execute("SELECT max(transaction_date) FROM silver.transactions").fetchone()[0]


def source_signature(con) -> str:
    """The Silver load log and the recommendable categories identify the data a model was trained on.
    The categories are included so that a change in the category definition in Gold (for example from
    product group to product type) also triggers retraining."""
    rows = con.execute(
        "SELECT file_name, table_name, CAST(processed_at AS VARCHAR), row_count FROM silver.load_log ORDER BY ALL"
    ).fetchall()
    categories = con.execute(
        "SELECT string_agg(category, ',' ORDER BY category) FROM gold.category_popularity"
    ).fetchone()[0]
    return "|".join(",".join(map(str, row)) for row in rows) + f"|categories:{categories}"


def reference_dates(last_date: date):
    """Chronological walk-forward split in weeks. A reference date starts a 7-day target window.

    - test: the last week of the data, only used to report the final result;
    - folds: the FOLDS weeks before the test week; each fold trains on the TRAIN_WEEKS weeks before its
      validation week and is evaluated on that week (time-series cross-validation, used to choose the model);
    - train: the TRAIN_WEEKS weeks before the test week, for the final model;
    - score: the day after the last transaction, for the recommendations.
    A training week always ends before the week it is evaluated on, so no fold learns from its future.
    """
    week = timedelta(days=TARGET_DAYS)
    test = last_date - timedelta(days=TARGET_DAYS - 1)

    def weeks_before(ref):
        return [ref - week * n for n in range(TRAIN_WEEKS, 0, -1)]

    folds = [test - week * n for n in range(FOLDS, 0, -1)]
    return {
        "folds": [{"valid": valid, "train": weeks_before(valid)} for valid in folds],
        "test": test,
        "train": weeks_before(test),
        "score": last_date + timedelta(days=1),
    }


def sample_filter(column: str, sample_prefixes: str | None) -> tuple[str, dict]:
    """SQL filter for a fixed sample of customers: the IDs are hashes, so keeping the IDs that start with
    some characters is a reproducible random sample."""
    if not sample_prefixes:
        return "TRUE", {}
    return f"list_contains($sample, left({column}, 1))", {"sample": list(sample_prefixes)}


def prepare_categories(con, ref_date: date, min_buyers=5000):
    """Gold is a superset: distinct buyer counts can only increase over time."""
    con.execute("""
        CREATE OR REPLACE TEMP TABLE cats AS
        SELECT ac.category
        FROM silver.transactions t
        JOIN gold.article_categories ac USING (article_id)
        WHERE t.transaction_date < $ref
        GROUP BY ac.category
        HAVING count(DISTINCT t.customer_id) >= $minimum
    """, {"ref": ref_date, "minimum": min_buyers})
    con.execute("""
        CREATE OR REPLACE TEMP TABLE reference_articles AS
        SELECT article_id, category FROM gold.article_categories JOIN cats USING (category)
    """)


def prepare_reference(con, ref_date: date, with_targets: bool):
    """Build the temporary tables for one reference date: purchase history per customer and type,
    customer and type statistics, co-occurrence, index-group profiles and, for past dates, the targets."""
    params = {"ref": ref_date}
    prepare_categories(con, ref_date)
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE hist_types AS
        SELECT
            t.customer_id,
            ac.category,
            count(*) AS n,
            count(*) FILTER (WHERE t.transaction_date >= $ref::DATE - INTERVAL {RECENT_DAYS} DAY) AS n_recent,
            date_diff('day', max(t.transaction_date), $ref::DATE) AS days_since
        FROM silver.transactions t
        JOIN reference_articles ac USING (article_id)
        WHERE t.transaction_date < $ref
        GROUP BY t.customer_id, ac.category
        """,
        params,
    )
    con.execute(
        """
        CREATE OR REPLACE TEMP TABLE cust_feat AS
        WITH prices AS (
            SELECT t.customer_id, avg(t.price) AS avg_price
            FROM silver.transactions t
            JOIN reference_articles ac USING (article_id)
            WHERE t.transaction_date < $ref
            GROUP BY t.customer_id
        ),
        types AS (SELECT customer_id, count(*) AS n_cats, sum(n) AS n_total, sum(n_recent) AS recent_total
                  FROM hist_types GROUP BY customer_id),
        median_age AS (SELECT median(age) AS m FROM silver.customers)
        SELECT
            p.customer_id,
            p.avg_price,
            ty.n_cats,
            ty.n_total,
            ty.recent_total,
            coalesce(c.age, (SELECT m FROM median_age)) AS age
        FROM prices p
        JOIN types ty USING (customer_id)
        LEFT JOIN silver.customers c USING (customer_id)
        """,
        params,
    )
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE cat_feat AS
        WITH weeks AS (
            SELECT
                ac.category,
                count(DISTINCT t.customer_id) FILTER (WHERE t.transaction_date >= $ref::DATE - INTERVAL 7 DAY) AS b7,
                count(DISTINCT t.customer_id) FILTER (WHERE t.transaction_date < $ref::DATE - INTERVAL 7 DAY) AS b_prev
            FROM silver.transactions t
            JOIN reference_articles ac USING (article_id)
            WHERE t.transaction_date >= $ref::DATE - INTERVAL 14 DAY AND t.transaction_date < $ref
            GROUP BY ac.category
        ),
        season AS (
            -- 364 days is 52 weeks, so the same weekdays one year earlier.
            SELECT ac.category, count(*) AS n
            FROM silver.transactions t
            JOIN reference_articles ac USING (article_id)
            WHERE t.transaction_date >= $ref::DATE - INTERVAL 364 DAY
              AND t.transaction_date < $ref::DATE - INTERVAL 357 DAY
            GROUP BY ac.category
        ),
        recent AS (
            SELECT ac.category, avg(c.age) AS age, avg(t.price) AS price
            FROM silver.transactions t
            JOIN reference_articles ac USING (article_id)
            LEFT JOIN silver.customers c USING (customer_id)
            WHERE t.transaction_date >= $ref::DATE - INTERVAL {RECENT_DAYS} DAY AND t.transaction_date < $ref
            GROUP BY ac.category
        ),
        joined AS (
            SELECT
                c.category,
                coalesce(w.b7, 0)::DOUBLE AS b7,
                coalesce(w.b_prev, 0)::DOUBLE AS b_prev,
                coalesce(s.n, 0)::DOUBLE AS season,
                r.age,
                r.price
            FROM cats c
            LEFT JOIN weeks w USING (category)
            LEFT JOIN season s USING (category)
            LEFT JOIN recent r USING (category)
        )
        SELECT
            category,
            coalesce(b7 / nullif(max(b7) OVER (), 0), 0) AS cat_pop7,
            ln((b7 + 1) / (b_prev + 1)) AS cat_trend,
            coalesce(season / nullif(sum(season) OVER (), 0), 0) AS cat_season_share,
            coalesce(age, avg(age) OVER ()) AS cat_age,
            coalesce(price, avg(price) OVER ()) AS cat_price
        FROM joined
        """,
        params,
    )
    # Co-occurrence a -> b: of the customers who own a, the share that also owns b.
    con.execute(
        """
        CREATE OR REPLACE TEMP TABLE cooc AS
        WITH owners AS (SELECT category AS a, count(*) AS n FROM hist_types GROUP BY category),
        both_owned AS (
            SELECT x.category AS a, y.category AS b, count(*) AS n
            FROM hist_types x JOIN hist_types y USING (customer_id)
            WHERE x.category <> y.category
            GROUP BY x.category, y.category
        )
        SELECT bo.a, bo.b, bo.n::DOUBLE / o.n AS cooc
        FROM both_owned bo JOIN owners o USING (a)
        """
    )
    # Index-group profile: the share of a customer's purchases per index group, and the share of a
    # type's recent purchases per index group. Their dot product says how well they match.
    shares = ",\n".join(
        f"avg(CASE WHEN a.index_group_name = '{group}' THEN 1.0 ELSE 0.0 END) AS g{i}"
        for i, group in enumerate(INDEX_GROUPS)
    )
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE cust_groups AS
        SELECT t.customer_id, {shares}
        FROM silver.transactions t JOIN silver.articles a USING (article_id)
        WHERE t.transaction_date < $ref AND t.customer_id IN (SELECT customer_id FROM cust_feat)
        GROUP BY t.customer_id
        """,
        params,
    )
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE cat_groups AS
        SELECT ac.category, {shares}
        FROM silver.transactions t
        JOIN silver.articles a USING (article_id)
        JOIN reference_articles ac USING (article_id)
        WHERE t.transaction_date >= $ref::DATE - INTERVAL 180 DAY AND t.transaction_date < $ref
        GROUP BY ac.category
        """,
        params,
    )
    if with_targets:
        # Every type and product the customer bought in the target week, repeat purchases included.
        con.execute(
            f"""
            CREATE OR REPLACE TEMP TABLE target_products AS
            SELECT DISTINCT t.customer_id, a.product_code, ac.category
            FROM silver.transactions t
            JOIN silver.articles a USING (article_id)
            JOIN reference_articles ac USING (article_id)
            WHERE t.transaction_date >= $ref AND t.transaction_date < $ref::DATE + INTERVAL {TARGET_DAYS} DAY
              AND t.customer_id IN (SELECT customer_id FROM cust_feat)
            """,
            params,
        )
    else:
        con.execute(
            "CREATE OR REPLACE TEMP TABLE target_products (customer_id VARCHAR, product_code VARCHAR, category VARCHAR)"
        )
    con.execute("CREATE OR REPLACE TEMP TABLE targets AS SELECT DISTINCT customer_id, category FROM target_products")


def feature_frame(con, selection: str, prefix: str | None = None, sample_prefixes: str | None = None,
                  *, include_shares: bool = False):
    """Return the candidate rows (every recommendable type) with features as a pandas DataFrame.

    selection:
      - "buyers": the customers who bought something in the target week (used to train and to evaluate:
                  given that a customer buys, which types?), optionally a fixed sample of them;
      - "score":  the customers whose ID starts with `prefix`.
    """
    if selection == "buyers":
        sample, params = sample_filter("cf.customer_id", sample_prefixes)
        where = f"cf.customer_id IN (SELECT customer_id FROM targets) AND {sample}"
    elif selection == "score":
        where, params = "left(cf.customer_id, 1) = $prefix", {"prefix": prefix}
    else:
        raise ValueError(f"Unknown selection: {selection}")

    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE candidates AS
        SELECT
            cf.customer_id,
            c.category,
            CASE WHEN t.customer_id IS NULL THEN 0 ELSE 1 END AS target
        FROM cust_feat cf
        CROSS JOIN cats c
        LEFT JOIN targets t ON t.customer_id = cf.customer_id AND t.category = c.category
        WHERE {where}
        """,
        params,
    )
    affinity = " + ".join(f"cg.g{i} * kg.g{i}" for i in range(len(INDEX_GROUPS)))
    # Keep the optional validation columns out of the regular thirteen-week training frames.
    shares = """
            coalesce(h.n / cf.n_total, 0) AS t_share,
            coalesce(h.n_recent / nullif(cf.recent_total, 0), 0) AS t_recent_share,
    """ if include_shares else ""
    return con.execute(
        f"""
        WITH co AS (
            SELECT k.customer_id, k.category, max(c.cooc) AS co_max
            FROM candidates k
            JOIN hist_types o USING (customer_id)
            JOIN cooc c ON c.a = o.category AND c.b = k.category
            GROUP BY k.customer_id, k.category
        )
        SELECT
            k.customer_id,
            k.category,
            k.target,
            ln(1 + coalesce(h.n, 0)) AS t_count,
            ln(1 + coalesce(h.n_recent, 0)) AS t_recent,
            {shares}
            least(coalesce(h.days_since, {MAX_DAYS_SINCE}), {MAX_DAYS_SINCE})::DOUBLE AS t_days_since,
            ct.cat_pop7,
            ct.cat_trend,
            ct.cat_season_share,
            coalesce(co.co_max, 0) AS co_max,
            coalesce({affinity}, 0) AS group_affinity,
            abs(cf.age - ct.cat_age) AS age_gap,
            abs(ln(greatest(cf.avg_price, 1e-9) / greatest(ct.cat_price, 1e-9))) AS price_gap,
            cf.n_cats::DOUBLE AS n_cats
        FROM candidates k
        JOIN cust_feat cf USING (customer_id)
        JOIN cat_feat ct USING (category)
        LEFT JOIN hist_types h USING (customer_id, category)
        LEFT JOIN co USING (customer_id, category)
        LEFT JOIN cust_groups cg ON cg.customer_id = k.customer_id
        LEFT JOIN cat_groups kg ON kg.category = k.category
        """
    ).df()
