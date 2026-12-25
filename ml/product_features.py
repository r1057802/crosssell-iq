"""Features for the next-purchase model at product level (product_code), computed in DuckDB SQL.

Scoring every product for every customer is too large (about 47,000 products), so each customer first
gets a short list of candidate products, and the model only ranks those candidates:
- repurchase: the products the customer bought in the last 16 weeks;
- popular: the 50 products with the most buyers in the last 7 days;
- age group: the 30 most bought products of the last 7 days within the customer's age group;
- favourite types: the 10 most bought products of the last 7 days in each of the customer's 3 favourite
  product types.
A purchase outside the candidates can never be recommended; the evaluation still counts it as missed.

Run prepare_reference() from features.py first: this module reuses its temporary tables (cust_feat,
hist_types, cat_feat and target_products).
"""

from datetime import date

REPURCHASE_DAYS = 112   # 16 weeks of product history per customer
MAX_NEW_DAYS = 365      # days since a product was first sold, capped
TOP_POPULAR = 50
TOP_AGE_GROUP = 30
TOP_PER_TYPE = 10
FAVOURITE_TYPES = 3
TOP_AGE_PER_TYPE = 5

PRODUCT_FEATURES = [
    "p_count",           # ln(1 + times the customer bought this product in the last 16 weeks)
    "p_days_since",      # days since the customer last bought this product (112 if not in the last 16 weeks)
    "p_pop7",            # buyers of this product in the last 7 days, relative to the most bought product
    "p_trend",           # ln of buyers in the last 7 days divided by buyers in the 7 days before (both + 1)
    "p_new_days",        # days since the product was first sold (capped at 365)
    "p_age_group_pop7",  # buyers in the customer's age group in the last 7 days, relative to that group's top product
    "type_share",        # share of the customer's purchases in this product's type
    "type_days_since",   # days since the customer last bought this product's type (capped at 365)
    "age_gap",           # distance between the customer's age and the average age of the product's recent buyers
    "price_gap",         # distance between the customer's price level and the product's price
]

PRODUCT_REASON_FEATURES = {
    "p_count": "bought_before",
    "p_days_since": "bought_before",
    "p_pop7": "popular_now",
    "p_trend": "popular_now",
    "p_new_days": "new_product",
    "p_age_group_pop7": "popular_in_age_group",
    "type_share": "favourite_type",
    "type_days_since": "favourite_type",
    "age_gap": "fits_profile",
    "price_gap": "fits_profile",
}

# Age groups; a customer without a known age gets the median age (see cust_feat).
AGE_GROUP_SQL = """
    CASE
        WHEN age < 25 THEN 'under_25'
        WHEN age < 35 THEN '25_34'
        WHEN age < 50 THEN '35_49'
        ELSE '50_plus'
    END
"""


def prepare_products(con, ref_date: date):
    """Temporary tables for one reference date: product names and types, product statistics,
    the customers' recent product history, age-group popularity and the fixed candidate lists."""
    params = {"ref": ref_date}
    # A few product codes have articles in two types; the alphabetically first type is used.
    con.execute(
        """
        CREATE OR REPLACE TEMP TABLE prod_cat AS
        SELECT a.product_code, min(ac.category) AS category, min(a.prod_name) AS product_name
        FROM silver.articles a
        JOIN reference_articles ac USING (article_id)
        GROUP BY a.product_code
        """
    )
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE prod_feat AS
        WITH sales AS (
            SELECT
                a.product_code,
                min(t.transaction_date) AS first_sale,
                count(DISTINCT t.customer_id) FILTER (WHERE t.transaction_date >= $ref::DATE - INTERVAL 7 DAY) AS b7,
                count(DISTINCT t.customer_id) FILTER (WHERE t.transaction_date >= $ref::DATE - INTERVAL 14 DAY
                                                        AND t.transaction_date < $ref::DATE - INTERVAL 7 DAY) AS b_prev,
                avg(t.price) FILTER (WHERE t.transaction_date >= $ref::DATE - INTERVAL 28 DAY) AS price_recent,
                avg(t.price) AS price_all
            FROM silver.transactions t
            JOIN silver.articles a USING (article_id)
            WHERE t.transaction_date < $ref
            GROUP BY a.product_code
        ),
        ages AS (
            SELECT a.product_code, avg(c.age) AS age
            FROM silver.transactions t
            JOIN silver.articles a USING (article_id)
            JOIN silver.customers c USING (customer_id)
            WHERE t.transaction_date >= $ref::DATE - INTERVAL 28 DAY AND t.transaction_date < $ref
            GROUP BY a.product_code
        )
        SELECT
            s.product_code,
            pc.category,
            s.b7,
            coalesce(s.b7 / nullif(max(s.b7) OVER (), 0), 0)::DOUBLE AS p_pop7,
            ln((s.b7 + 1) / (s.b_prev + 1)) AS p_trend,
            least(date_diff('day', s.first_sale, $ref::DATE), {MAX_NEW_DAYS})::DOUBLE AS p_new_days,
            coalesce(ag.age, cf.cat_age) AS p_age,
            coalesce(s.price_recent, s.price_all) AS p_price
        FROM sales s
        JOIN prod_cat pc USING (product_code)
        JOIN cat_feat cf USING (category)
        LEFT JOIN ages ag USING (product_code)
        """,
        params,
    )
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE p_hist AS
        SELECT t.customer_id, a.product_code, count(*) AS n,
               date_diff('day', max(t.transaction_date), $ref::DATE) AS days_since
        FROM silver.transactions t
        JOIN silver.articles a USING (article_id)
        WHERE t.transaction_date >= $ref::DATE - INTERVAL {REPURCHASE_DAYS} DAY AND t.transaction_date < $ref
          AND a.product_code IN (SELECT product_code FROM prod_cat)
        GROUP BY t.customer_id, a.product_code
        """,
        params,
    )
    con.execute(f"CREATE OR REPLACE TEMP TABLE cust_age_group AS SELECT customer_id, {AGE_GROUP_SQL} AS age_group FROM cust_feat")
    con.execute(
        """
        CREATE OR REPLACE TEMP TABLE age_group_prod AS
        WITH buyers AS (
            SELECT g.age_group, a.product_code, count(DISTINCT t.customer_id) AS b7
            FROM silver.transactions t
            JOIN silver.articles a USING (article_id)
            JOIN cust_age_group g USING (customer_id)
            WHERE t.transaction_date >= $ref::DATE - INTERVAL 7 DAY AND t.transaction_date < $ref
              AND a.product_code IN (SELECT product_code FROM prod_cat)
            GROUP BY g.age_group, a.product_code
        )
        SELECT age_group, product_code,
               b7::DOUBLE / max(b7) OVER (PARTITION BY age_group) AS p_age_group_pop7,
               row_number() OVER (PARTITION BY age_group ORDER BY b7 DESC, product_code) AS age_group_rank
        FROM buyers
        """,
        params,
    )
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE popular_top AS
        SELECT product_code FROM prod_feat WHERE b7 > 0
        ORDER BY b7 DESC, product_code LIMIT {TOP_POPULAR}
        """
    )
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE type_top AS
        SELECT category, product_code FROM prod_feat WHERE b7 > 0
        QUALIFY row_number() OVER (PARTITION BY category ORDER BY b7 DESC, product_code) <= {TOP_PER_TYPE}
        """
    )


def product_frame(con, selection: str, prefixes: list[str] | None = None, sample_prefixes: str | None = None,
                  *, expand_candidates: bool = False):
    """Return the candidate products with features as a pandas DataFrame.

    selection:
      - "buyers": the customers who bought a recommendable product in the target week, optionally a
                  fixed sample of them (by the first character of the ID);
      - "score":  the customers whose ID starts with one of `prefixes`.
    """
    if selection == "buyers":
        where, params = "customer_id IN (SELECT customer_id FROM target_products)", {}
        if sample_prefixes:
            where += " AND list_contains($sample, left(customer_id, 1))"
            params["sample"] = list(sample_prefixes)
    elif selection == "score":
        where, params = f"list_contains($prefixes, left(customer_id, {len(prefixes[0])}))", {"prefixes": list(prefixes)}
    else:
        raise ValueError(f"Unknown selection: {selection}")

    con.execute(f"CREATE OR REPLACE TEMP TABLE sel AS SELECT customer_id FROM cust_feat WHERE {where}", params)
    # Intersect two personal signals. Only past buyers contribute to the age-group ranks.
    extra = f"""
        UNION ALL
        SELECT f.customer_id, t.product_code
        FROM favourite f JOIN cust_age_group c USING (customer_id)
        JOIN (
            SELECT g.age_group, p.category, g.product_code
            FROM age_group_prod g JOIN prod_feat p USING (product_code)
            QUALIFY row_number() OVER (PARTITION BY g.age_group, p.category ORDER BY g.age_group_rank)
                    <= {TOP_AGE_PER_TYPE}
        ) t ON t.age_group = c.age_group AND t.category = f.category
    """ if expand_candidates else ""
    con.execute(
        f"""
        CREATE OR REPLACE TEMP TABLE pcand AS
        WITH favourite AS (
            SELECT customer_id, category FROM hist_types
            WHERE customer_id IN (SELECT customer_id FROM sel)
            QUALIFY row_number() OVER (PARTITION BY customer_id
                                       ORDER BY n_recent DESC, n DESC, days_since, category) <= {FAVOURITE_TYPES}
        )
        SELECT DISTINCT customer_id, product_code FROM (
            SELECT customer_id, product_code FROM p_hist WHERE customer_id IN (SELECT customer_id FROM sel)
            UNION ALL
            SELECT s.customer_id, p.product_code FROM sel s CROSS JOIN popular_top p
            UNION ALL
            SELECT s.customer_id, g.product_code
            FROM sel s JOIN cust_age_group c USING (customer_id)
            JOIN age_group_prod g ON g.age_group = c.age_group AND g.age_group_rank <= {TOP_AGE_GROUP}
            UNION ALL
            SELECT f.customer_id, t.product_code FROM favourite f JOIN type_top t USING (category)
            {extra}
        )
        """
    )
    return con.execute(
        f"""
        WITH bought AS (SELECT DISTINCT customer_id, product_code FROM target_products)
        SELECT
            k.customer_id,
            k.product_code,
            pf.category,
            CASE WHEN b.customer_id IS NULL THEN 0 ELSE 1 END AS target,
            ln(1 + coalesce(h.n, 0)) AS p_count,
            least(coalesce(h.days_since, {REPURCHASE_DAYS}), {REPURCHASE_DAYS})::DOUBLE AS p_days_since,
            pf.p_pop7,
            pf.p_trend,
            pf.p_new_days,
            coalesce(g.p_age_group_pop7, 0) AS p_age_group_pop7,
            (coalesce(ht.n, 0)::DOUBLE / cf.n_total) AS type_share,
            least(coalesce(ht.days_since, 365), 365)::DOUBLE AS type_days_since,
            abs(cf.age - pf.p_age) AS age_gap,
            abs(ln(greatest(cf.avg_price, 1e-9) / greatest(pf.p_price, 1e-9))) AS price_gap
        FROM pcand k
        JOIN cust_feat cf USING (customer_id)
        JOIN prod_feat pf USING (product_code)
        LEFT JOIN p_hist h USING (customer_id, product_code)
        LEFT JOIN hist_types ht ON ht.customer_id = k.customer_id AND ht.category = pf.category
        LEFT JOIN cust_age_group c ON c.customer_id = k.customer_id
        LEFT JOIN age_group_prod g ON g.age_group = c.age_group AND g.product_code = k.product_code
        LEFT JOIN bought b ON b.customer_id = k.customer_id AND b.product_code = k.product_code
        """
    ).df()


def relevant_products(con):
    """Number of distinct products each customer of the last product_frame() call bought in the target
    week, whether or not they were candidates. Recall and MAP divide by this number."""
    return con.execute(
        """
        SELECT customer_id, count(DISTINCT product_code) AS n
        FROM target_products WHERE customer_id IN (SELECT customer_id FROM sel)
        GROUP BY customer_id
        """
    ).df().set_index("customer_id")["n"]
