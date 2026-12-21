"""Regression tests using synthetic data, isolated from the project database."""

import io
import sys
import unittest
from contextlib import redirect_stdout
from datetime import date, timedelta
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import duckdb
import pandas as pd

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT / "ml"), str(ROOT / "pipeline")]

import bronze_to_silver
import export_gold
import raw_to_bronze
import run_ml
import score
from evaluation import ranking_metrics
from features import prepare_categories, reference_dates


class PipelineTests(unittest.TestCase):
    def test_incremental_load_and_snapshot_update(self):
        with TemporaryDirectory() as tmp, redirect_stdout(io.StringIO()):
            root = Path(tmp)
            raw = root / "data/raw"
            raw.mkdir(parents=True)
            customer = "a" * 64
            header = "customer_id,FN,Active,club_member_status,fashion_news_frequency,age\n"
            (raw / "customers.csv").write_text(header + f"{customer},,,ACTIVE,None,30\n")
            (raw / "articles.csv").write_text(
                "article_id,product_code,prod_name,product_type_name,product_group_name,colour_group_name,"
                "department_name,index_group_name,section_name,garment_group_name\n"
                "0123456789,0123456,Test,Hat,Accessories,Blue,Test,Test,Test,Test\n")
            transaction = ("t_dat,customer_id,article_id,price,sales_channel_id\n"
                           f"2020-01-01,{customer},0123456789,0.15,1\n")
            (raw / "transactions.csv").write_text(transaction)
            with patch.object(raw_to_bronze, "__file__", str(root / "pipeline/raw_to_bronze.py")), \
                    patch.object(bronze_to_silver, "__file__", str(root / "pipeline/bronze_to_silver.py")):
                raw_to_bronze.main()
                bronze_to_silver.main()
                (raw / "customers_new.csv").write_text(header + f"{customer},,,ACTIVE,None,31\n")
                (raw / "transactions_new.csv").write_text(transaction)
                for _ in range(2):
                    raw_to_bronze.main()
                    bronze_to_silver.main()
            with duckdb.connect(str(root / "data/crossselliq.duckdb"), read_only=True) as db:
                self.assertEqual(db.sql("SELECT age FROM silver.customers LIMIT 2").fetchall(), [(31,)])
                self.assertEqual(db.sql("SELECT count(*), min(article_id) FROM silver.transactions").fetchone(),
                                 (2, "0123456789"))


class ModelTests(unittest.TestCase):
    def test_threshold_ignores_repeat_and_future_buyers(self):
        with duckdb.connect() as db:
            db.execute("""
                CREATE SCHEMA silver;
                CREATE SCHEMA gold;
                CREATE TABLE gold.article_categories AS SELECT '01' article_id, 'Hat' category;
                CREATE TABLE silver.transactions AS SELECT '01' article_id, id customer_id, d transaction_date
                FROM (VALUES (1, DATE '2020-01-01'), (1, DATE '2020-01-02'), (2, DATE '2020-01-03')) t(id,d);
            """)
            for day, expected in [(3, 0), (4, 1)]:
                prepare_categories(db, date(2020, 1, day), min_buyers=2)
                self.assertEqual(db.sql("SELECT count(*) FROM reference_articles").fetchone()[0], expected)

    def test_temporal_splits(self):
        refs = reference_dates(date(2020, 9, 22))
        for fold in refs["folds"]:
            self.assertLessEqual(max(fold["train"]) + timedelta(days=7), fold["valid"])
            self.assertLessEqual(fold["valid"] + timedelta(days=7), refs["test"])
        self.assertEqual(max(refs["train"]) + timedelta(days=7), refs["test"])
        self.assertEqual(refs["test"] + timedelta(days=7), refs["score"])

    def test_missed_candidates_and_rank(self):
        frame = pd.DataFrame(dict(customer_id=["a", "a"], item=["x", "y"], score=[1., .5], target=[0, 1]))
        metrics = ranking_metrics(frame, "score", 2, "item", pd.Series({"a": 2, "b": 1}))
        self.assertEqual(metrics["precision_at_k"], .25)
        self.assertEqual(metrics["recall_at_k"], .25)
        self.assertEqual(metrics["map_at_k"], .125)

    def test_incomplete_run_preserves_previous_export(self):
        with TemporaryDirectory() as tmp:
            source = Path(tmp) / "local.duckdb"
            target = Path(tmp) / "published.duckdb"
            temp = Path(tmp) / "staging.duckdb"
            with duckdb.connect(str(source)) as db:
                db.execute("CREATE SCHEMA gold; CREATE TABLE gold.ml_run AS SELECT false completed")
            target.write_bytes(b"previous export")
            with patch.multiple(export_gold, SOURCE_PATH=source, TARGET_PATH=target, TEMP_PATH=temp):
                with self.assertRaisesRegex(RuntimeError, "No completed model run"):
                    export_gold.main()
            self.assertEqual(target.read_bytes(), b"previous export")
            self.assertFalse(temp.exists())

    def test_skip_requires_matching_completed_run(self):
        with TemporaryDirectory() as tmp:
            db_path = Path(tmp) / "test.duckdb"
            model_path = Path(tmp) / "model.joblib"
            model_path.touch()
            with patch.object(run_ml.train, "DB_PATH", db_path), patch.object(run_ml.train, "MODEL_PATH", model_path), \
                    patch.object(run_ml, "source_signature", return_value="snapshot"), \
                    patch.object(run_ml.joblib, "load", return_value={"run_id": "new", "source_signature": "snapshot"}):
                with duckdb.connect(str(db_path)) as db:
                    db.execute("CREATE SCHEMA gold")
                    for table in run_ml.MODEL_TABLES:
                        if table != "ml_run":
                            db.execute(f"CREATE TABLE gold.{table} (id INTEGER)")
                    db.execute("CREATE TABLE gold.ml_run AS SELECT 'old' run_id, true completed")
                self.assertFalse(run_ml.up_to_date())
                with duckdb.connect(str(db_path)) as db:
                    db.execute("UPDATE gold.ml_run SET run_id = 'new', completed = false")
                self.assertFalse(run_ml.up_to_date())
                with duckdb.connect(str(db_path)) as db:
                    db.execute("UPDATE gold.ml_run SET completed = true")
                self.assertTrue(run_ml.up_to_date())

    def test_failed_checks_roll_back_and_retry(self):
        with duckdb.connect() as db:
            db.execute("""
                CREATE SCHEMA gold;
                CREATE TABLE gold.ml_run AS SELECT 'new' run_id, false completed;
                CREATE TABLE gold.model_recommendations AS SELECT 'old' category;
                CREATE TEMP TABLE cat_recs AS SELECT 'a' customer_id, 'Hat' category,
                    1 recommendation_rank, .9 score, 'popular' reason;
                CREATE TEMP TABLE prod_recs AS SELECT 'a' customer_id, '01' product_code,
                    1 recommendation_rank, .9 score, 'popular' reason;
                CREATE TEMP TABLE prod_cat AS SELECT '01' product_code, 'Cap' product_name, 'Hat' category;
            """)
            with patch.object(score, "check", side_effect=AssertionError), self.assertRaises(AssertionError):
                score.write_tables(db, {"run_id": "new"})
            self.assertEqual(db.sql("SELECT category FROM gold.model_recommendations LIMIT 1").fetchone(), ("old",))
            self.assertFalse(db.sql("SELECT completed FROM gold.ml_run LIMIT 1").fetchone()[0])
            db.execute("""
                CREATE TABLE gold.customers AS SELECT 'a' customer_id;
                CREATE TABLE gold.category_popularity AS SELECT 'Hat' category;
                CREATE SCHEMA silver;
                CREATE TABLE silver.articles AS SELECT '01' product_code;
            """)
            model = {"reason_features": {"x": "popular"}}
            score.write_tables(db, {"run_id": "new", "category": model, "product": model})
            self.assertTrue(db.sql("SELECT completed FROM gold.ml_run LIMIT 1").fetchone()[0])
