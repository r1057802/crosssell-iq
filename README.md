# CrossSellIQ

**Which five product types and which twelve products is an existing H&M customer most likely to buy in the next seven days?**

CrossSellIQ ranks likely purchases for customers with purchase history. A product type is a category such as *Sweater*. A product combines all colours of one item under its `product_code`. Repeat purchases count. We evaluate the rankings for customers who made a purchase in the target week.

[Open the live app](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/) · [Model status](#model-status) · [Test results](#test-results) · [Demo and screenshots](docs/logbook.md#voorbereiding-op-de-demo)

- **Personalized** ranks product types with LambdaRank and products with a weighted combination of gradient boosting and LambdaRank. This is the default view.
- **Baseline** shows the same list to everyone, ranked by distinct buyers in the previous seven days.
- **Ask assistant** filters or explains the existing results using the API. Gemini selects a function and the server builds the answer.

School project for Cloud & Ops and Artificial Intelligence, Thomas More (2026-2027).

## How it works

```
data/raw/*.csv  ->  pipeline (Python + DuckDB)  ->  ml (scikit-learn + LightGBM)  ->  data/crossselliq.duckdb  ->  API (C#)  ->  web page
                    bronze -> silver -> gold        train, evaluate,       gold tables only            read-only     + assistant
                                                    score
```

- The **pipeline** runs separately and in advance. It loads the Kaggle CSV files into DuckDB and builds small Gold tables for the API.
- The **model** (`ml/`) also runs in advance. It trains on past weeks, is tested on a later week, and writes each customer's top 5 product types and top 12 products to Gold.
- The **API** only reads the Gold tables, in read-only mode. It never runs the pipeline and never reads the full transactions.
- The **web page** is plain HTML, CSS, and JavaScript in `src/CrossSellIQ.Api/wwwroot`, served by the API. Its footer links to a Privacy Policy (`privacy.html`) and Terms and Conditions (`terms.html`). Both describe the application as it works today and state that they have not been reviewed by a legal expert.

In the cloud, the API runs on Azure Container Apps. The pipeline still runs locally; only a small copy of the Gold tables is uploaded to private Azure storage, which the container mounts read-only. Every merge to `main` builds, tests, publishes, and deploys the API automatically. See [docs/deployment.md](docs/deployment.md) for the architecture, the CI/CD flow, costs, and the Azure setup.

## Requirements

| Tool | Version used | Needed for |
|---|---|---|
| Windows with PowerShell | Windows 11 | the commands below |
| Python | 3.14 | the data pipeline |
| .NET SDK | 10.0 | the API, web page, and tests |
| Kaggle account and Kaggle CLI | | downloading the data |
| Free disk space | allow at least 15 GB | About 3.7 GB raw, 7.2 GB local warehouse, 665 MB per export, plus temporary files. Actual peak usage varies. |
| Docker Desktop | 29 | optional: running the stack in containers |
| Azure CLI | | only for deploying or updating the cloud version |

The data and the database are not in Git. Every setup downloads the data and builds the database locally.

## 1. Get the code and set up Python

From the folder where you want the project:

```powershell
git clone https://github.com/r1057802/crosssell-iq.git
cd crosssell-iq
python -m venv .venv
.venv\Scripts\python.exe -m pip install -r requirements.txt
```

To run the notebooks in `notebooks/` as well, install the development packages:

```powershell
.venv\Scripts\python.exe -m pip install -r requirements-dev.txt
```

## 2. Download the data

The data comes from the Kaggle competition [H&M Personalized Fashion Recommendations](https://www.kaggle.com/competitions/h-and-m-personalized-fashion-recommendations). Only three files are used; the product images are not needed.

1. Sign in on Kaggle and accept the competition rules on the competition page (Data tab). Downloads fail until you do.
2. Install the Kaggle CLI and sign in:

   ```powershell
   .venv\Scripts\python.exe -m pip install kaggle
   .venv\Scripts\kaggle.exe auth login
   ```

3. Download the three files into `data/raw`:

   ```powershell
   foreach ($file in "articles.csv", "customers.csv", "transactions_train.csv") {
       .venv\Scripts\kaggle.exe competitions download -c h-and-m-personalized-fashion-recommendations -f $file -p data\raw
   }
   ```

4. If Kaggle saved `.zip` files, extract them and remove the archives:

   ```powershell
   Get-ChildItem data\raw\*.zip | ForEach-Object {
       Expand-Archive $_.FullName -DestinationPath data\raw -Force
       Remove-Item $_.FullName
   }
   ```

`data/raw` must now contain `articles.csv`, `customers.csv`, and `transactions_train.csv`. Never edit these files: they are the raw source of the pipeline.

## 3. Build the database

```powershell
.venv\Scripts\python.exe pipeline\run_pipeline.py
```

This runs Bronze, Silver, and Gold in order and creates `data/crossselliq.duckdb`. The first run loads 31.8 million transactions and can take several minutes. Every layer runs its quality checks and stops with an error if one fails. The last lines should be:

```
No Silver changes: Gold is already up to date.    (or: Gold refreshed in ... s)
All 14 Gold checks passed.
```

The pipeline is incremental: a second run processes nothing new and changes nothing.

Then train, evaluate, and score the personalized model:

```powershell
.venv\Scripts\python.exe ml\run_ml.py
```

It prints the validation and test results of the baseline and the models for both levels, and ends with eleven `OK` checks on `gold.model_recommendations` and `gold.model_product_recommendations`. The local table `gold.ml_run` records a unique run ID shared with the model file. Refreshing Gold or starting training invalidates the run. Scoring checks both recommendation tables inside the transaction that marks the run complete. After an interruption, repeat `python ml/run_ml.py`. The export rejects incomplete runs. Existing databases without a run ID require one retraining before export.

A repeat run skips training when the Silver data, training version and completed run match. Use `--force` to replace the default run. To keep it intact, use the following command instead. It copies the local warehouse, retrains both levels and creates the model bundle and API export under a new `data/retraining-YYYYMMDD-HHMMSS/` folder. Allow disk space for the full copy and training files.

```powershell
.venv\Scripts\python.exe -B -u ml\run_ml.py --isolated
```

For an existing isolated run, skip training. To preview it locally, set the path in the same PowerShell session before step 4. Substitute the folder printed by your run. Remove the setting with `Remove-Item Env:Database__Path` when switching back to the default database.

```powershell
$env:Database__Path = (Resolve-Path .\data\retraining-20261225-182946\crossselliq_gold.duckdb).Path
```

| Command | Purpose |
|---|---|
| `.venv\Scripts\python.exe pipeline\check_quality.py` | Validate an existing database without changing it |
| `.venv\Scripts\python.exe pipeline\raw_to_bronze.py` | Run one layer (also `bronze_to_silver.py`, `silver_to_gold.py`) |
| `.venv\Scripts\python.exe pipeline\run_pipeline.py --full-refresh` | Rebuild everything from the raw files |
| `.venv\Scripts\python.exe pipeline\export_gold.py` | Write the Gold tables the API reads (including the model tables) to `data/crossselliq_gold.duckdb`, for the default run |

Close local API processes and notebook kernels before writing to DuckDB. An active read-only connection in another process can block a writer. After running notebooks, clear all outputs and save before staging. Keep Kaggle data and generated files out of Git.

### Run the data pipeline in Docker

The pipeline has its own image. Put `articles.csv`, `customers.csv`, and `transactions_train.csv` in `data/raw` first, as described in step 2. Then run from the project root:

```powershell
docker build -f Dockerfile.pipeline -t crossselliq-pipeline:milestone-2 .
docker run --rm --mount "type=bind,source=$((Get-Location).Path)\data,target=/app/data" crossselliq-pipeline:milestone-2
```

The container runs the same Bronze, Silver, and Gold scripts as the local Python command, followed by `ml/run_ml.py`. It writes `data/crossselliq.duckdb` and the model to the mounted local data directory. A second run processes no new files and skips the model training. This step does not download Kaggle data; a fresh clone needs the three CSV files before the container can run.

## 4. Run the API and the web page

```powershell
dotnet run --project src/CrossSellIQ.Api --launch-profile http
```

Then open:

- Web page: http://localhost:5168/
- Health check: http://localhost:5168/health (shows `Healthy`)

The page opens with an example customer who has personal rankings for both product types and products. Choose a different example, select **Shuffle**, or paste a customer ID and select **Get recommendations**. The page checks both rankings for pasted IDs too. Switch between **Personalized** and **Baseline** to compare the same customer. Expand a row for details. The clothing icons and banner are illustrations. Scores describe rank or popularity.

Open **Model performance** for the test results or **Ask assistant** for questions about the selected customer. Each question is independent. Selecting another customer clears the conversation. Stop the API with `Ctrl+C`.

To use the assistant locally, put your [Google AI Studio](https://aistudio.google.com/apikey) key in the ignored `.env` file as `GEMINI_API_KEY`. For a direct .NET launch, load that setting into the current PowerShell session before starting the API.

```powershell
$entry = Get-Content -LiteralPath .env | Where-Object { $_ -match '^\s*GEMINI_API_KEY\s*=' } | Select-Object -First 1
if (!$entry) { throw 'Set GEMINI_API_KEY in .env first.' }
$env:GEMINI_API_KEY = ($entry -split '=', 2)[1].Trim().Trim('"').Trim("'")
dotnet run --project src/CrossSellIQ.Api --launch-profile http
```

For the [live demo](docs/logbook.md#voorbereiding-op-de-demo), select **Customer 06** and ask “Toon alleen mijn persoonlijke aanbevelingen met een score van minstens 0,98.” On 26 December 2026 this filter retained only *Sweater* (0.9859) from the five types and twelve products. The automated tests use simulated Gemini responses.

### Run the local stack with Docker Compose

After putting the three CSV files in `data/raw`, run this command from the project root:

```powershell
docker compose up --build -d
```

Compose builds the Python and C# images, runs the pipeline and the model to completion, and then starts the API. For the assistant, put `GEMINI_API_KEY=<your key>` in a local `.env` file (copy `.env.example`); Compose passes it to the API. Open http://localhost:5168/ and check http://localhost:5168/health. Stop any separately running local API on port 5168 before starting Compose. To stop the containers, run `docker compose down`; the local `data` directory stays in place.

The API container receives only the DuckDB file as a read-only mount. The pipeline container can write to `data` while it builds the database. A fresh clone still needs the three Kaggle CSV files placed in `data/raw` before the Compose command; automatic data delivery is not part of this setup.

### Continuous integration and deployment

Every push runs `.github/workflows/ci.yml` on GitHub Actions:

| Job | Runs on | What it does |
|---|---|---|
| `build-and-test` | every branch | Runs Python tests and a package audit, tests the .NET solution and builds both Docker images |
| `publish-image` | `main` | Pushes the API image to GitHub Container Registry, tagged with the commit SHA and `latest` |
| `deploy` | `main` | Uses OIDC, waits for the expected image and ready revision, then checks health and selected test metrics at both levels |

Each job only starts when the previous one succeeded. The tests use a fake repository and the Docker builds exclude `data`, so the workflow needs no Kaggle CSV files. Details are in [docs/deployment.md](docs/deployment.md).

Run `.\deploy\Publish-Gold.ps1` to check Azure without changing it. The [Gold publication procedure](docs/deployment.md#updating-the-database-in-the-cloud) is only needed when the predictions or other Gold data change. Keep the full database, trained model bundle and experiment reports local.

## 5. Run the tests

```powershell
dotnet test
.venv\Scripts\python.exe -m unittest discover -s tests -p "test_*.py"
```

Python tests cover incremental ingestion, snapshot replacement, historical eligibility, chronological splits, ranking metrics and recovery after failed scoring. They use synthetic inputs in temporary databases.

The .NET tests use a fake repository and temporary DuckDB files for readiness checks. They check that:

- a valid customer gets recommendations;
- an unknown customer returns `404`, and invalid input returns `400`;
- product types the customer bought before can be recommended again (repeat purchases count);
- recommendations are sorted by score, and the baseline products are the overall top products in rank order;
- products belong to their product type and are sorted by rank;
- personalized mode follows the models' ranking for product types and products, and falls back to the baseline when the model has no result;
- an unknown `mode` returns `400`;
- the assistant's functions filter and explain only real data, and return errors for unknown customers, missing arguments, and unknown functions;
- the assistant executes allowed functions locally, ignores unsupported model text and handles blocked prompts and rate limits;
- the assistant endpoint returns `503` without an API key and `400` for an empty or too long message. A Kestrel test checks that request bodies over 16 KiB return `413`.
- the example list and manual lookup in the web page require both personal rankings. Direct API callers can still use the baseline fallback.
- an unavailable database returns `503` without internal details.

## API

The `/api` endpoints return JSON. API errors use [problem details](https://www.rfc-editor.org/rfc/rfc9457). The health check returns plain text.

### `GET /api/recommendations/{customerId}`

Recommendations for one customer.

| Parameter | Where | Rules |
|---|---|---|
| `customerId` | path | 64-character hexadecimal hash; surrounding spaces and uppercase letters are accepted |
| `limit` | query, optional | Number of product types, 1 to 20, default 5. The personalized model stores at most 5 product types per customer. The product list always has up to 12 products. |
| `mode` | query, optional | `baseline` (default) or `personalized`. The response field `mode` says which method was used: when the model has no result for a customer, the baseline is returned with a `message`. |
| `requirePrediction` | query, optional | Defaults to `false`. The web page sets this to `true` in both modes to require personalized results at both levels. |

The following PowerShell example uses the eighth eligible customer from the running local API. It keeps the customer ID out of the displayed output.

```powershell
$base = 'http://localhost:5168/api'
$examples = Invoke-RestMethod "$base/example-customers"
$id = $examples[7].customerId
$result = Invoke-RestMethod "$base/recommendations/${id}?mode=personalized&limit=2&requirePrediction=true"
$result.recommendations | Select-Object category, score, reason
$result.products | Select-Object -First 2 rank, type, score, reason
```

Anonymized excerpt for **Customer 08**, checked on Azure on 26 December 2026. Customer and product identifiers, product names, purchase history and nested product lists are omitted.

```json
{
  "mode": "personalized",
  "recommendations": [
    {
      "category": "Sweater",
      "score": 0.9782,
      "reason": "Customers who buy the same product types often buy this one"
    },
    {
      "category": "Blazer",
      "score": 0.9644,
      "reason": "This customer bought it before, and repeat purchases are common"
    }
  ],
  "products": [
    {
      "rank": 1,
      "type": "Blazer",
      "score": 0.9928,
      "reason": "This customer bought it before, and repeat purchases are common"
    },
    {
      "rank": 2,
      "type": "Sweater",
      "score": 0.9666,
      "reason": "Bought by many customers of the same age group in the last 7 days"
    }
  ],
  "message": null
}
```

`limit=2` restricts the type list. The separate product ranking still contains up to twelve items. Here a blazer ranks first among products and Blazer ranks second among types. Each type also includes up to five popular products within that type.

| Situation | Status | Response |
|---|---|---|
| Customer found | `200` | Product types and products, highest score first |
| Customer has no purchases in a recommendable product type and `requirePrediction=false` | `200` | The baseline, with a `message` |
| Either personal ranking is missing and `requirePrediction=true` | `404` | Prediction unavailable |
| Customer ID is empty or not a 64-character hash, `limit` is out of range, or `mode` is unknown | `400` | Problem details |
| Customer ID is valid but not in the dataset | `404` | Problem details |
| Database unavailable | `503` | Problem details; the cause is only written to the server log |

### `GET /api/example-customers`

The endpoint includes only examples with personal rankings at both levels. Of the twelve examples in Gold, nine were eligible on 26 December 2026. The app opened with Customer 06. The two entries below are excerpts from that list. The labels replace the actual 64-character IDs.

```json
[
  { "customerId": "<customer-06>", "purchasedCategoryCount": 3 },
  { "customerId": "<customer-08>", "purchasedCategoryCount": 13 }
]
```

The list is empty if either model table is missing or the local run is incomplete.

### `GET /api/model-evaluation`

Returns metrics for popularity, logistic regression, gradient boosting and each selected model. The local `gold.model_evaluation` table also includes the other candidates. The page highlights the selected models and popularity on the test week. See [model status](#model-status).

### `POST /api/agent`

Example request body for the demo filter is `{ "message": "Toon alleen mijn persoonlijke aanbevelingen met een score van minstens 0,98.", "customerId": "<64-character hash>" }`. Customer functions require a customer ID. Evaluation questions can omit it. The response includes `reply` and `toolCalls`.

| Situation | Status |
|---|---|
| Answer | `200` |
| Empty message, more than 1000 characters, or invalid customer ID | `400` |
| Entire request body exceeds 16,384 bytes, including JSON formatting | `413` |
| Over 3 requests per minute per direct peer, over 4 in total per instance, or provider quota exceeded | `429` |
| The AI service failed | `502`; details only in the server log |
| No `GEMINI_API_KEY` configured | `503` |

### `GET /health`

Returns `Healthy` (`200`) when all nine API tables contain data and both selected test results exist (category at 5 and product at 12). An incomplete local ML run or missing data returns `Unhealthy` (`503`).

## Prediction target and baseline

The target window starts on the reference date and includes the next six days. For the test week, purchases through 15 September 2020 informed the rankings for 16–22 September. The app shows forecasts for 23–29 September 2020. The dataset ends on 22 September, so those forecasts have no observed outcomes in this dataset.

The baseline counts distinct buyers in the seven days immediately before each reference date.

- Product types: `gold.category_popularity.popularity_score` is the number of distinct buyers of the type in the last 7 days (`recent_buyers`) divided by that of the most bought type. It ranges from 0 to 1. `unique_buyers` keeps the number of buyers over all data.
- Products: `gold.top_products` holds the 12 products with the most distinct buyers in the last 7 days, with the same kind of score.
- Inside every recommended product type, `gold.category_top_products` lists its five most bought products of the last 7 days.

The baseline score measures relative popularity. Three rules determine which types appear in `gold.article_categories`.

- The API field `category` represents `product_type_name`.
- Duplicate type names are merged into the more common name, for example "Earrings" into "Earring", "Flat shoes" into "Flat shoe", and "Beanie" into "Hat/beanie" (the full list is `TYPE_MERGES` in `pipeline/silver_to_gold.py`).
- Only types with at least 5,000 distinct buyers are recommendable: 73 types. Rarer types (for example "Dog Wear") and `Unknown` are never recommended.

The [recommendations endpoint](#api) supports a baseline fallback. The web page requires both personalized rankings even when displaying the baseline.

## The personalized model

### Model status

The full run completed on 26 December 2026. The [live performance page](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/#performance) was verified against its Gold export that day. Each column shows mean MAP over the same four validation weeks. The highest mean at each level determines which model supplies the personalized ranking.

| Method | Types, MAP@5 | Products, MAP@12 | Role in the app |
|---|---:|---:|---|
| Popularity | 0.283988 | 0.018628 | Baseline at both levels |
| Logistic regression | 0.299584 | 0.048185 | Approximate explanations |
| Histogram gradient boosting | 0.314044 | 0.051372 | 75% of the product score |
| LambdaRank | **0.323600** | 0.051326 | Type ranking and 25% of the product score |
| Weighted blend | 0.317498 | **0.051666** | Product ranking |

The API identifies the winners as `lambdarank` and `blend_75_25`. The [candidate and feature experiments](#validation-experiments-on-25-december-2026) remain separate.

### Features and training

**Historical eligibility.** Each reference date uses types with at least 5,000 distinct buyers strictly before that date. The full Gold mapping is a superset because distinct buyer counts only increase. The filtered mapping applies to features, candidates and targets at both levels. The first training week (2020-06-24) has 69 types and scoring (2020-09-23) has 73. Customer and article attributes come from a single snapshot, so historical attribute changes cannot be reconstructed.

**Candidates (products only).** Scoring all 47,000 products for every customer is too large, so every customer first gets about 77 candidates (`ml/product_features.py`): the products the customer bought in the last 16 weeks, the 50 most bought products of the last 7 days, the 30 most bought in the customer's age group, and the 10 most bought in each of the customer's 3 favourite types. In the test week, about 22% of the purchased products were among the candidates. A purchase outside the candidates can never be recommended and counts as missed in the evaluation, so this is the ceiling for recall.

**Features.** Transaction features use purchases strictly before the reference date. Customer age comes from the single available customer snapshot.

| Level | Features |
|---|---|
| Product types (`ml/features.py`) | how often and how recently the customer bought the type (`t_count`, `t_recent`, `t_days_since`); buyers in the last 7 days and the trend against the week before (`cat_pop7`, `cat_trend`); share of the type in the same week one year earlier (`cat_season_share`); how often owners of the customer's other types also own this one (`co_max`); match with the customer's index groups, age, and price level (`group_affinity`, `age_gap`, `price_gap`); number of types the customer bought (`n_cats`) |
| Products (`ml/product_features.py`) | how often and how recently the customer bought the product (`p_count`, `p_days_since`); buyers in the last 7 days, overall and in the customer's age group, and the trend (`p_pop7`, `p_age_group_pop7`, `p_trend`); days since the product was first sold (`p_new_days`); share and recency of the product's type for this customer (`type_share`, `type_days_since`); match with the customer's age and price level (`age_gap`, `price_gap`) |

Regular training compares four rankings at each level. Logistic regression and histogram gradient boosting classify each candidate. LightGBM LambdaRank learns the order within each customer's list for a given week. The fourth ranking combines the boosting and LambdaRank percentiles with fixed weights of 75% and 25%. Each fold uses its last training week as the percentile reference.

**Walk-forward cross-validation.** Ordinary k-fold would train on weeks after the week it predicts, so the split follows time:

| Step | Weeks (reference dates, each starts a 7-day target window) | Used for |
|---|---|---|
| 4 folds | each trains on 8 weeks and is evaluated on the next week: validation weeks 2020-08-19, 08-26, 09-02, and 09-09 | choosing the model: highest mean MAP@k over the 4 folds |
| Final model | trains on the 8 weeks 2020-07-22 to 2020-09-09 | the model that scores all customers |
| Test | 2020-09-16 (ends on the last day of the data) | reporting only, never used to choose |

**Sample.** All buyers of 13 weeks with about 70 candidates each do not fit in memory. Every week uses a fixed sample of customers by the first character of their hashed ID: an eighth for the training and validation weeks, half for the test week. The IDs are hashes, so this is a random but reproducible sample.

Metrics are averaged over customers who bought eligible items in the target week.

- **Precision@k** measures the fraction of the first k recommendations the customer bought.
- **Recall@k** measures the fraction of distinct purchases found in the first k recommendations. Purchases outside the candidate list count as misses.
- **MAP@k** rewards hits near the top. For each customer, sum the precision at each hit and divide by the smaller of k and the number of distinct purchases. Average those results across customers.

### Test results

The final evaluation covered 31,485 buyers during 16–22 September 2020. The selection rule uses validation weeks only. Earlier experiments examined this same historical test week, so another period would help assess how well small differences generalize.

| Measure | Popularity | Personalized | Gain over popularity (95% bootstrap interval) |
|---|---|---|---|
| Product types, precision@1 | 0.2940 | 0.3404 | +0.0464 (+0.0411 to +0.0513) |
| Product types, recall@5 | 0.4620 | 0.5125 | +0.0506 (+0.0474 to +0.0537) |
| Product types, MAP@5 | 0.3010 | 0.3402 | +0.0392 (+0.0367 to +0.0418) |
| Products, recall@12 | 0.0577 | 0.1151 | +0.0574 (+0.0547 to +0.0600) |
| Products, MAP@12 | 0.0181 | 0.0563 | +0.0382 (+0.0363 to +0.0400) |

The top twelve covered 11.51% of purchases per buyer on average. Product MAP@12 was about three times the popularity baseline. The [separate comparison with boosting](#optional-local-lambdarank-comparison) found a much smaller difference.

The intervals use 1,000 paired bootstrap samples of the test customers. Gains use unrounded scores. Precision@1 equals MAP@1, so they share the same interval. The local tables `gold.model_evaluation` and `gold.model_significance` contain the measurements. The export includes only the former.

The Kaggle competition evaluated individual articles including colour. CrossSellIQ groups colours and evaluates customers with purchase history, so the scores cannot be compared directly with the leaderboard.

**Scores and reasons.** The final reference week starts on 9 September 2020. A type score of 0.95 puts the item above roughly 95% of reference candidates. A product score combines two percentiles. Neither score estimates the probability of purchase. The displayed reason uses the largest positive contribution relative to the customer's other candidates in logistic regression. It approximates the ranking and cannot explain the exact decisions of the selected models.

**Limitations.** For the prediction window of 23–29 September 2020, 87.5% of the 1,360,868 scored customers had Sweater or Trousers in first place. For 89.5%, the leading type had the same reason about similar customers. The data ends on 22 September, so purchases in the prediction window are unknown. New transactions require a pipeline run, retraining and a fresh Gold publication.

### Optional local LambdaRank comparison

The standalone product experiment below predates the integrated comparison. It uses the default local database and model. LightGBM is part of `requirements.txt`.

```powershell
.venv\Scripts\python.exe -B -u ml\compare_rankers.py
```

The script opens DuckDB read-only and groups candidates by customer and week. Each fold refits gradient boosting and LambdaRank on the same features. The blend weights their percentile scores by 75% and 25% respectively. The four validation weeks select the winner by mean MAP@12. The final comparison uses the last validation week as the percentile reference and evaluates the same historical test week as above.

| Product ranking | Mean validation MAP@12 | Test MAP@12 |
|---|---:|---:|
| Gradient boosting refit | 0.051372 | 0.056031 |
| LambdaRank | 0.051326 | 0.054960 |
| 75/25 blend | 0.051598 | 0.056291 |

Compare these results within this experiment because the models were fitted again. The blend gained 0.000259 MAP@12 over the refitted boosting model. The paired 95% bootstrap interval spans −0.000070 to +0.000597 across 31,485 buyers. Recall@12 fell from 11.54% to 11.51%. This experiment did not change the app. The later integrated run used a fixed training reference per fold for the blend and selected it on validation MAP@12. A new time period would help test whether the small gain persists.

The script writes `validation.csv`, `selection.json` and `comparison.csv` under the private `data/ranker_comparison/<run_id>/` directory. It recomputes the four earlier training weeks in memory on every run.

### Validation experiments on 25 December 2026

These read-only experiments require the completed local ML run and LightGBM 4.7.0. They write aggregate CSV reports to `data/validation/<run_id>/`. Their four-week training windows are shorter than the eight weeks used by the app. Neither command changes the selected models, scoring tables or Azure export.

```powershell
.venv\Scripts\python.exe -B -u ml\validate_changes.py
.venv\Scripts\python.exe -B -u ml\validate_changes.py --category-folds
```

The first command compares the same 8,228 buyers on 9 September after training on 12 August through 2 September. Each date starts a seven-day window. The standard sample uses customer ID prefixes 0 and 1. Adding prefix 2 increased the mean training buyers per week from 8,701 to 12,999. The validation sample stayed fixed.

| Variant | Type MAP@5 | Product MAP@12 |
|---|---:|---:|
| Original features and candidates, 12.5% training sample | 0.341231 | 0.054458 |
| Extra type shares or age-specific candidates, 12.5% | 0.344720 | 0.054418 |
| Same enhancements, 18.75% | 0.343172 | 0.055085 |

The extra features measure each type's share of the customer's lifetime and last 28 days of eligible purchases. The two most common first choices together rose from 82.12% to 86.16% of these buyers. The MAP gain therefore came with greater concentration. The separate product experiment adds up to five popular products per favourite type within the customer's age group. Candidate coverage rose from 21.78% to 21.89% of purchased customer-product pairs. The larger variant's MAP@12 gain over the original was 0.000626 with a paired 95% interval of −0.000465 to +0.001649. The regular training defaults stay unchanged.

**Permutation importance.** On 500 validation buyers per level, the script shuffles one feature across candidate rows three times and measures the average MAP loss for the original four-week boosting fit. Type popularity in the previous week (0.11849) and purchase count (0.05956) led for types. Days since the last product purchase (0.04154) and product purchase count (0.00913) led for products. The results describe these models on this sample. Correlated features can share information, and these losses do not establish causal effects.

**Four rolling validations for product types.** The second command reuses eight stored weeks. Each model trains on the four weeks immediately before each validation date. Training groups for LambdaRank are separate per customer and week.

| Model | Mean MAP@5 | Mean recall@5 | Share of first positions held by the two most frequent types |
|---|---:|---:|---:|
| Gradient boosting | 0.319233 | 48.51% | 82.10% |
| LambdaRank | 0.324378 | 48.91% | 80.72% |
| 75% boosting and 25% LambdaRank | 0.321046 | 48.69% | 82.40% |

LambdaRank led on MAP@5 in each week. The concentration column averages the two most frequent first choices within each validation week among sampled buyers. The [full comparison](#model-status) subsequently confirmed the lead using eight training weeks per fold.

## Configuration

The API reads the database path from `Database:Path` in `src/CrossSellIQ.Api/appsettings.json`. A relative path is resolved from the API project folder. The default is `../../data/crossselliq.duckdb`.

Override it with an environment variable, for example:

```powershell
$env:Database__Path = "D:\data\crossselliq.duckdb"
dotnet run --project src/CrossSellIQ.Api --launch-profile http
```

The API stops at startup when the path is empty. When the file is missing or locked, the API still starts, but `/health` and the recommendation endpoints return `503`.

The Docker image sets `Database__Path=/data/crossselliq.duckdb`. Azure overrides it with the mounted Gold export, initially `/data/crossselliq_gold.duckdb`. Versioned uploads use a filename containing a digest prefix.

The only secret is the optional `GEMINI_API_KEY` for the AI assistant. The assistant uses the free tier of the Google Gemini API: no credit card, but a limited number of requests per minute and per day (see the rate limits in Google AI Studio). Gemini receives the question with 64-character hexadecimal IDs masked. It selects up to three functions in one request. The API binds the selected customer locally and formats responses from tool results. The server sends neither that selection nor tool results to Google. English and Dutch labels are supported, with source reasons in English. A question may still be misinterpreted. Avoid personal information in free text. Without it, `POST /api/agent` returns `503` and everything else works. Set it as an environment variable, or for Docker Compose in a local `.env` file (copy `.env.example`; `.env` is in `.gitignore`). In Azure it is a secret of the Container App (see [docs/deployment.md](docs/deployment.md)). Optional settings: `Agent__Model` (default `gemini-3.5-flash-lite`, must support function calling; `gemini-2.5-flash` is no longer available for new API keys), `Agent__PeerRequestsPerMinute` (default 3) and `Agent__RequestsPerMinute` (default 4 per instance). A proxy can share its peer limit across multiple visitors. The app does not trust arbitrary forwarding headers.

The deployment uses three GitHub repository secrets that identify the Azure identity, directory, and subscription; none of them is a password.

## Project structure

```
crosssell-iq/
├── .github/workflows/ci.yml   # CI/CD: build and test, publish the image, deploy to Azure
├── src/CrossSellIQ.Api/       # ASP.NET Core API: Controllers -> Services -> Repositories -> DuckDB; web page in wwwroot
├── tests/CrossSellIQ.Api.Tests/  # xUnit tests with a fake repository
├── pipeline/                  # raw -> bronze -> silver -> gold scripts, quality checks, and the gold-only export
├── ml/                        # personalized model: features, training and evaluation, scoring (run_ml.py)
├── notebooks/                 # the same pipeline built step by step, plus exploration
├── data/                      # raw CSV files and the DuckDB databases (not in Git)
├── deploy/                    # Azure Container App template and Gold publication script
├── docs/                      # assignment, deployment guide, and logbook
├── Dockerfile                 # API image
├── Dockerfile.pipeline        # pipeline image
├── compose.yaml               # local stack: pipeline, then API
├── CrossSellIQ.slnx           # .NET solution: API and tests
├── .env.example               # name of the optional GEMINI_API_KEY, without a value
├── requirements.txt           # Python packages for the pipeline and the model
└── requirements-dev.txt       # extra packages for the notebooks
```

## Troubleshooting

| Problem | Cause and fix |
|---|---|
| `IO Error: Cannot open file "...crossselliq.duckdb"` (the file is used by another process) when running the pipeline | Another process has the database open, usually a notebook kernel or the DuckDB UI. Close it and run the pipeline again. |
| `/health` shows `Unhealthy` | Check the configured path, run the pipeline and complete `python ml/run_ml.py` (step 3). The API console shows the cause. |
| `No raw file found for: [...]` | A CSV file is missing in `data/raw` (see step 2). |
| `kaggle` returns `403 Forbidden` | Accept the competition rules on the Kaggle website first. |
| No examples appear or a customer has no prediction | Check `/health` and the [example list](#api). The web page requires both rankings. Complete `ml\run_ml.py` locally. For cloud data updates, follow the [Gold publication procedure](docs/deployment.md#updating-the-database-in-the-cloud). |
| The assistant says it is not available | `GEMINI_API_KEY` is not set for the API (see Configuration). |
| The assistant says the free usage limit is reached | The Gemini free tier allows only a few requests per minute and per day. Wait a minute, or check the limits in Google AI Studio. |
