"""Regression tests using synthetic data, isolated from the project database."""

import io
import sys
import unittest
from contextlib import redirect_stdout
from datetime import date, timedelta
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import Mock, patch

import duckdb
import numpy as np
import pandas as pd
from threadpoolctl import threadpool_limits

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT / "ml"), str(ROOT / "pipeline")]

import bronze_to_silver
import compare_rankers
import export_gold
import model
import raw_to_bronze
import run_ml
import score
from evaluation import bootstrap_difference, ranking_metrics
from features import feature_frame, prepare_categories, prepare_reference, reference_dates
from product_features import prepare_products, product_frame, relevant_products
import validate_changes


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
    def test_isolated_run_keeps_the_existing_model_and_database(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            path = root / "source.duckdb"
            saved = root / "models" / "model.joblib"
            with duckdb.connect(str(path)) as db:
                db.execute("CREATE TABLE original AS SELECT 1 AS id")
            with patch.multiple(run_ml.train, DB_PATH=path, MODEL_PATH=saved), \
                    patch.object(run_ml.train, "main") as fit, patch.object(score, "main") as scoring, \
                    patch.object(export_gold, "export") as export, redirect_stdout(io.StringIO()):
                run_ml.isolated_run()
            copy, model_path = fit.call_args.args
            self.assertNotEqual(copy, path)
            self.assertEqual(copy.read_bytes(), path.read_bytes())
            self.assertEqual(model_path, copy.parent / "models" / saved.name)
            scoring.assert_called_once_with(copy, model_path)
            source, target, temp = export.call_args.args
            self.assertEqual(source, copy)
            self.assertEqual(target.parent, copy.parent)
            self.assertEqual(temp.parent, copy.parent)

    def test_model_selection_uses_validation_even_when_test_winner_changes(self):
        # Identical candidate sets. Only the test target reverses the order.
        refs = reference_dates(date(2020, 9, 22))
        settings = run_ml.train.LEVELS["category"]
        weeks = {}
        for day in {refs["test"], *refs["train"], *(d for fold in refs["folds"] for d in fold["train"])}:
            frame = pd.DataFrame({name: [1., 0.] for name in settings["features"]})
            frame["customer_id"] = "customer"
            frame["category"] = ["A", "B"]
            frame["target"] = [0, 1] if day == refs["test"] else [1, 0]
            weeks[day] = {"category": frame}
        classifier, ranker = Mock(), Mock()
        classifier.predict_proba.return_value = np.array([[.9, .1], [.1, .9]])
        ranker.predict.return_value = np.array([3., -2.])
        models = {"logreg": classifier, "boosting": classifier, "lambdarank": ranker}
        with patch.object(run_ml.train, "fit_on", return_value=models), redirect_stdout(io.StringIO()):
            bundle, rows, _ = run_ml.train.train_level("category", weeks, refs)
        self.assertEqual(bundle["chosen"], "lambdarank")
        test = {r["model"]: r for r in rows if r["split"] == "test" and r["k"] == 5}
        self.assertEqual(set(test), {"baseline", *model.MODEL_NAMES})
        self.assertTrue(test["lambdarank"]["chosen"])
        self.assertLess(test["lambdarank"]["map_at_k"], test["boosting"]["map_at_k"])
        self.assertFalse(test["boosting"]["chosen"])

    def test_history_shares_and_extra_candidates_exclude_future_sales(self):
        with duckdb.connect() as db:
            db.execute("""
                CREATE SCHEMA silver;
                CREATE SCHEMA gold;
                CREATE TABLE silver.articles AS
                SELECT i::VARCHAR article_id, i::VARCHAR product_code, 'Item' prod_name, 'Menswear' index_group_name
                FROM range(1, 15) t(i);
                CREATE TABLE gold.article_categories AS
                SELECT article_id, CASE WHEN article_id = '14' THEN 'Bag' ELSE 'Hat' END AS category
                FROM silver.articles;
                CREATE TABLE silver.customers AS
                SELECT i::VARCHAR customer_id, CASE WHEN i = 0 THEN 20 ELSE 45 END age FROM range(0, 25) t(i);
                CREATE TABLE silver.transactions AS
                SELECT customer_id, article_id, DATE '2020-03-30' transaction_date, 0.1 price
                FROM silver.customers CROSS JOIN silver.articles
                WHERE customer_id <> '0' AND article_id::INT <= 10;
                INSERT INTO silver.customers VALUES ('young', 21);
                INSERT INTO silver.transactions VALUES
                    ('0', '1', '2020-03-31', 0.1), ('0', '14', '2020-01-01', 0.1),
                    ('young', '11', '2020-03-31', 0.1), ('0', '11', '2020-04-01', 0.1),
                    ('0', '13', '2020-04-02', 0.1);
            """)
            with patch("features.prepare_categories", side_effect=lambda con, day: prepare_categories(con, day, 1)):
                prepare_reference(db, date(2020, 4, 1), with_targets=True)
            prepare_products(db, date(2020, 4, 1))
            self.assertNotIn("t_share", feature_frame(db, "buyers").columns)
            types = feature_frame(db, "buyers", include_shares=True).set_index("category")
            self.assertEqual(types.loc["Hat", "t_share"], .5)
            self.assertEqual(types.loc["Hat", "t_recent_share"], 1.)
            self.assertEqual(types.loc["Bag", "t_recent_share"], 0.)
            # Keep the age-specific product outside both generic candidate pools.
            with patch("product_features.TOP_AGE_GROUP", 0):
                db.execute("DELETE FROM popular_top WHERE product_code = '11'")
                original = product_frame(db, "buyers", expand_candidates=False)
                expanded = product_frame(db, "buyers", expand_candidates=True)
                self.assertEqual(set(expanded.product_code) - set(original.product_code), {"11"})
                self.assertNotIn("13", expanded.product_code.tolist())
                self.assertFalse(expanded.duplicated(["customer_id", "product_code"]).any())
                self.assertEqual(relevant_products(db).loc["0"], 2)
                self.assertEqual(expanded.target.sum(), 1)
                scored = product_frame(db, "score", prefixes=["0"], expand_candidates=True)
                self.assertEqual(set(scored.product_code), set(expanded.product_code))

    def test_coverage_counts_purchases_outside_the_pool(self):
        frame = pd.DataFrame({"customer_id": ["0", "0"], "product_code": ["a", "b"], "target": [1, 0]})
        metrics, _ = validate_changes.measure(frame, [1., 0.], "product", pd.Series({"0": 2}))
        self.assertEqual(metrics["purchase_coverage"], .5)
        self.assertEqual(metrics["candidates_per_customer"], 2)

    def test_scoring_uses_selected_model_and_retains_reasons(self):
        frame = pd.DataFrame({"customer_id": ["a", "a", "b", "b"], "x": [1., 2., 3., 4.]})
        with threadpool_limits(limits=1):
            models = model.fit_models(frame[["x"]], [0, 1, 1, 0], np.array([2, 2]))
            self.assertEqual(set(models), {"logreg", "boosting", "lambdarank"})
            for name in models:
                bundle = model.build_bundle(models, frame, ["x"], {"x": "recent"}, name)
                expected = (models[name].predict(frame[["x"]]) if name == "lambdarank"
                            else models[name].predict_proba(frame[["x"]])[:, 1])
                scores = model.ranking_scores(bundle, frame)
                np.testing.assert_array_equal(scores, expected)
                np.testing.assert_array_equal(model.display_scores(bundle, scores),
                                              pd.Series(expected).rank(method="max", pct=True))
                self.assertEqual(model.reasons(bundle, frame).tolist(), ["recent"] * 4)

    def test_production_blend_uses_fixed_references_across_chunks(self):
        frame = pd.DataFrame({"x": [0.2, 0.7, 0.8]})
        boosting, ranker = Mock(), Mock()
        boosting.predict_proba.side_effect = lambda X: np.column_stack((1 - X.x, X.x))
        ranker.predict.side_effect = lambda X: -X.x.to_numpy()
        bundle = model.build_bundle({"boosting": boosting, "lambdarank": ranker}, frame, ["x"], {}, model.BLEND)
        all_scores = model.ranking_scores(bundle, frame)
        np.testing.assert_allclose(all_scores, [.5, 2/3, 5/6])
        pieces = [model.ranking_scores(bundle, part) for part in (frame.iloc[:2], frame.iloc[2:])]
        np.testing.assert_array_equal(np.concatenate(pieces), all_scores)
        np.testing.assert_array_equal(model.display_scores(bundle, all_scores), all_scores)

    def test_ranker_groups_keep_each_customer_week_separate(self):
        frame = pd.DataFrame({"customer_id": ["b", "a", "a"], "product_code": ["x", "z", "y"],
                              "x": [3., 2., 1.], "target": [0, 1, 0]})
        X, y, groups = model.grouped_week(frame, ["x"], "product_code")
        second = model.grouped_week(frame.iloc[1:], ["x"], "product_code")
        self.assertEqual(X[:, 0].tolist(), [1., 2., 3.])
        self.assertEqual(y.tolist(), [0, 1, 0])
        self.assertEqual(np.concatenate([groups, second[2]]).tolist(), [2, 1, 2])

    def test_ranker_blend_uses_percentiles_and_fixed_reference(self):
        frame = pd.DataFrame({"customer_id": ["a", "a"], "product_code": ["x", "y"], "target": [1, 0]})
        boosting, ranker = Mock(), Mock()
        boosting.predict_proba.return_value = np.array([[.4, .6], [.5, .5]])
        ranker.predict.return_value = np.array([-100., 100.])
        reference = (np.array([.1, .2, .3, .4, .6]), np.array([-1., 0., 1.]))
        with patch.object(compare_rankers, "FEATURES", []):
            metrics, _ = compare_rankers.evaluate((boosting, ranker), frame, pd.Series({"a": 1}))
            fixed, _ = compare_rankers.evaluate((boosting, ranker), frame, pd.Series({"a": 1}), reference)
        self.assertEqual(metrics["boosting"]["map_at_k"], 1.)
        self.assertEqual(metrics["lambdarank"]["map_at_k"], .5)
        self.assertEqual(metrics["ensemble"]["map_at_k"], 1.)
        self.assertEqual(fixed["ensemble"]["map_at_k"], .5)

    def test_bootstrap_pairs_the_same_customers(self):
        gain = bootstrap_difference(pd.Series({"a": .25, "b": .75}), pd.Series({"b": .5, "a": 0.}))
        self.assertEqual(gain, {"difference": .25, "ci_low": .25, "ci_high": .25})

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
            bundle = {"run_id": "new", "source_signature": "snapshot",
                      "category": {"chosen": "boosting"}, "product": {"chosen": "logreg"}}
            with patch.object(run_ml.train, "DB_PATH", db_path), patch.object(run_ml.train, "MODEL_PATH", model_path), \
                    patch.object(run_ml, "source_signature", return_value="snapshot"), \
                    patch.object(run_ml.joblib, "load", return_value=bundle):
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
                self.assertFalse(run_ml.up_to_date())
                bundle["training_version"] = model.TRAINING_VERSION
                self.assertTrue(run_ml.up_to_date())
                bundle["product"]["chosen"] = "retired"
                self.assertFalse(run_ml.up_to_date())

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
