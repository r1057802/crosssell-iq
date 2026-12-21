# CrossSellIQ

CrossSellIQ predicts which product types and which products an existing H&M customer is likely to buy in the next 7 days. A product type is for example Sneakers, Hoodie, or Bikini top; a product is one item in all its colours (`product_code`). Repeat purchases count: a type or product the customer bought before can be recommended again. The project consists of a Python and DuckDB data pipeline, a scikit-learn model, an ASP.NET Core API, and a web page served by that API.

**Live:** https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/

Recommendations have two levels: the top 5 product types and the top 12 products. Two methods are available side by side:

- **Personalized** (default on the web page): a model per level ranks the product types and the products for each customer.
- **Baseline**: the product types and products most customers bought in the last 7 days. Every customer gets the same list.

An AI assistant on the same page can filter and explain the recommendations, using only data from the API.

School project for Cloud & Ops and Artificial Intelligence, Thomas More (2026-2027).

## How it works

```
data/raw/*.csv  ->  pipeline (Python + DuckDB)  ->  ml (scikit-learn)  ->  data/crossselliq.duckdb  ->  API (C#)  ->  web page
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
| Free disk space | about 7 GB | raw CSV files (3.7 GB) and the database (about 3 GB) |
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

A second successful run prints `Model is up to date with the Silver data: nothing to do.`; use `--force` to train again. The steps can also run on their own: `ml\train.py` (train and evaluate) and `ml\score.py` (score every customer).

| Command | Purpose |
|---|---|
| `.venv\Scripts\python.exe pipeline\check_quality.py` | Validate an existing database without changing it |
| `.venv\Scripts\python.exe pipeline\raw_to_bronze.py` | Run one layer (also `bronze_to_silver.py`, `silver_to_gold.py`) |
| `.venv\Scripts\python.exe pipeline\run_pipeline.py --full-refresh` | Rebuild everything from the raw files |
| `.venv\Scripts\python.exe pipeline\export_gold.py` | Write the Gold tables the API reads (including the model tables) to `data/crossselliq_gold.duckdb`, the copy used in Azure |

DuckDB allows only one writer at a time. Close notebook kernels that have the database open before running the pipeline. A running API does not block the pipeline: it opens a read-only connection per request and closes it right away.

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

For a live check, ask the assistant to show only personalized recommendations with a score of at least 0.99. Compare the returned names and scores with both tabs for the same customer. The automated tests use simulated Gemini responses.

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
| `deploy` | `main` | Logs in to Azure with OIDC (no password), deploys the new image, and checks `/health` |

Each job only starts when the previous one succeeded. The tests use a fake repository and the Docker builds exclude `data`, so the workflow needs no Kaggle CSV files. Details are in [docs/deployment.md](docs/deployment.md).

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

All responses are JSON. Errors use the standard [problem details](https://www.rfc-editor.org/rfc/rfc9457) format with a `title` and `detail`.

### `GET /api/recommendations/{customerId}`

Recommendations for one customer.

| Parameter | Where | Rules |
|---|---|---|
| `customerId` | path | 64-character hexadecimal hash; surrounding spaces and uppercase letters are accepted |
| `limit` | query, optional | Number of product types, 1 to 20, default 5. The personalized model stores at most 5 product types per customer. The product list always has up to 12 products. |
| `mode` | query, optional | `baseline` (default) or `personalized`. The response field `mode` says which method was used: when the model has no result for a customer, the baseline is returned with a `message`. |
| `requirePrediction` | query, optional | Defaults to `false`. The web page sets this to `true` in both modes to require personalized results at both levels. |

Example: `GET /api/recommendations/00000dbacae5abe5e23885899a1fa44253a17956c6d1c3d25f88aa139fdfc657?limit=2&mode=personalized`

```json
{
  "customerId": "00000dbacae5abe5e23885899a1fa44253a17956c6d1c3d25f88aa139fdfc657",
  "recommendations": [
    {
      "category": "Sweater",
      "score": 0.9834,
      "reason": "Customers who buy the same product types often buy this one",
      "products": [
        { "productCode": "0924243", "name": "Ohlsson", "type": "Sweater", "score": 1 },
        { "productCode": "0915529", "name": "Liliana", "type": "Sweater", "score": 0.8094 }
      ]
    },
    {
      "category": "Trousers",
      "score": 0.9577,
      "reason": "Customers who buy the same product types often buy this one",
      "products": [
        { "productCode": "0751471", "name": "Pluto RW slacks (1)", "type": "Trousers", "score": 1 },
        { "productCode": "0573085", "name": "Madison skinny HW", "type": "Trousers", "score": 0.8166 }
      ]
    }
  ],
  "products": [
    {
      "rank": 1,
      "productCode": "0568601",
      "name": "Mariette",
      "type": "Blazer",
      "score": 0.9931,
      "reason": "This customer bought it before, and repeat purchases are common"
    },
    {
      "rank": 2,
      "productCode": "0573085",
      "name": "Madison skinny HW",
      "type": "Trousers",
      "score": 0.9684,
      "reason": "Bought by many customers of the same age group in the last 7 days"
    }
  ],
  "purchasedCategories": ["Blazer", "Dress", "Gloves", "Hoodie", "Jacket", "Jumpsuit/Playsuit", "Shirt", "Skirt", "Sweater", "T-shirt", "Top", "Trousers", "Vest top"],
  "message": null,
  "mode": "personalized"
}
```

The example is shortened: the API returns up to five top products per product type and twelve products in `products`. Sweater and Trousers are recommended even though the customer bought them before: repeat purchases count. In personalized mode the score is a ranking score between 0 and 1, not a purchase probability (see The personalized model).

| Situation | Status | Response |
|---|---|---|
| Customer found | `200` | Product types and products, highest score first |
| Customer has no purchases in a recommendable product type and `requirePrediction=false` | `200` | The baseline, with a `message` |
| Either personal ranking is missing and `requirePrediction=true` | `404` | Prediction unavailable |
| Customer ID is empty or not a 64-character hash, `limit` is out of range, or `mode` is unknown | `400` | Problem details |
| Customer ID is valid but not in the dataset | `404` | Problem details |
| Database unavailable | `503` | Problem details; the cause is only written to the server log |

### `GET /api/example-customers`

Returns the examples in `gold.example_customers` that also occur in both personal ranking tables. The local export of 21 December 2026 has 9 eligible examples out of 12. The list is empty if either model table is missing or the local run is incomplete.

```json
[
  { "customerId": "00058ecf091cea1bba9d800cabac6ed1ae284202cdab68bec5c8429eb3271c0c", "purchasedCategoryCount": 0 }
]
```

### `GET /api/model-evaluation`

The validation and test results of the baseline and the models, from `gold.model_evaluation` (see The personalized model). Empty when the model has not been trained yet.

### `POST /api/agent`

Ask the AI assistant a question about a customer's recommendations. Body: `{ "message": "only sneakers and bags", "customerId": "<64-character hash>" }` (`customerId` required for customer functions, optional for evaluation). The response contains the `reply` and the `toolCalls` the assistant made.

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

## The question and the baseline

The question is: **which product types and which products will an existing customer buy in the next 7 days?** A purchase event is any purchase of a recommendable product type or product in the 7 days from the reference date on. Repeat purchases count. This replaced the first question of the project (the first purchase in a product type the customer never bought, within 30 days): with that question, popularity alone already ranked almost every new purchase correctly, so a model could add little.

The **baseline** answers the same question without looking at the customer: what most customers bought in the last 7 days of the data, the same list for everyone.

- Product types: `gold.category_popularity.popularity_score` is the number of distinct buyers of the type in the last 7 days (`recent_buyers`) divided by that of the most bought type. It ranges from 0 to 1. `unique_buyers` keeps the number of buyers over all data.
- Products: `gold.top_products` holds the 12 products with the most distinct buyers in the last 7 days, with the same kind of score.
- Inside every recommended product type, `gold.category_top_products` lists its five most bought products of the last 7 days.

The scores show popularity. They are **not** predicted probabilities that this customer will buy.

Three data rules decide which product types exist (`gold.article_categories` maps every article to its type):

- The type is `product_type_name`. The product group (`product_group_name`, for example "Shoes") was used first, but with about 14 groups it was too coarse.
- Duplicate type names are merged into the more common name, for example "Earrings" into "Earring", "Flat shoes" into "Flat shoe", and "Beanie" into "Hat/beanie" (the full list is `TYPE_MERGES` in `pipeline/silver_to_gold.py`).
- Only types with at least 5,000 distinct buyers are recommendable: 73 types. Rarer types (for example "Dog Wear") and `Unknown` are never recommended.

A product is a `product_code`: all colours of one item count as one product. Customers without a purchase in a recommendable type get the baseline, with a message.

## The personalized model

There is one model per level (`ml/`): one ranks the eligible product types for every customer, the other ranks candidate products.

**Historical eligibility.** Each reference date uses types with at least 5,000 distinct buyers strictly before that date. The full Gold mapping is a superset because distinct buyer counts only increase. The filtered mapping applies to features, candidates and targets at both levels. The first training week (2020-06-24) has 69 types and scoring (2020-09-23) has 73. Customer and article attributes come from a single snapshot, so historical attribute changes cannot be reconstructed.

**Candidates (products only).** Scoring all 47,000 products for every customer is too large, so every customer first gets about 77 candidates (`ml/product_features.py`): the products the customer bought in the last 16 weeks, the 50 most bought products of the last 7 days, the 30 most bought in the customer's age group, and the 10 most bought in each of the customer's 3 favourite types. In the test week, about 22% of the purchased products were among the candidates. A purchase outside the candidates can never be recommended and counts as missed in the evaluation, so this is the ceiling for recall.

**Features.** Every feature only uses data from before the reference date.

| Level | Features |
|---|---|
| Product types (`ml/features.py`) | how often and how recently the customer bought the type (`t_count`, `t_recent`, `t_days_since`); buyers in the last 7 days and the trend against the week before (`cat_pop7`, `cat_trend`); share of the type in the same week one year earlier (`cat_season_share`); how often owners of the customer's other types also own this one (`co_max`); match with the customer's index groups, age, and price level (`group_affinity`, `age_gap`, `price_gap`); number of types the customer bought (`n_cats`) |
| Products (`ml/product_features.py`) | how often and how recently the customer bought the product (`p_count`, `p_days_since`); buyers in the last 7 days, overall and in the customer's age group, and the trend (`p_pop7`, `p_age_group_pop7`, `p_trend`); days since the product was first sold (`p_new_days`); share and recency of the product's type for this customer (`type_share`, `type_days_since`); match with the customer's age and price level (`age_gap`, `price_gap`) |

**Models.** Three classifiers from scikit-learn: logistic regression, a decision tree (depth 8), and gradient boosting (`HistGradientBoostingClassifier`, 150 small trees), plus their ensemble (the average of each model's percentile). No neural network: the data is tabular, boosted trees are strong and fast on such data, and the reasons must be explainable.

**Walk-forward cross-validation.** Ordinary k-fold would train on weeks after the week it predicts, so the split follows time:

| Step | Weeks (reference dates, each starts a 7-day target window) | Used for |
|---|---|---|
| 4 folds | each trains on 8 weeks and is evaluated on the next week: validation weeks 2020-08-19, 08-26, 09-02, and 09-09 | choosing the model: highest mean MAP@k over the 4 folds |
| Final model | trains on the 8 weeks 2020-07-22 to 2020-09-09 | the model that scores all customers |
| Test | 2020-09-16 (ends on the last day of the data) | reporting only, never used to choose |

**Sample.** All buyers of 13 weeks with about 70 candidates each do not fit in memory. Every week uses a fixed sample of customers by the first character of their hashed ID: an eighth for the training and validation weeks, half for the test week. The IDs are hashes, so this is a random but reproducible sample.

**Metrics.** Over the customers who bought something in the target week:

- precision@k: share of the top k that the customer bought;
- recall@k: share of the customer's purchases that are in the top k (for products, divided by all purchased products, also those outside the candidates);
- MAP@k: like recall, but hits higher in the list count more (MAP@12 is the metric of the H&M Kaggle competition).

**Local run of 21 December 2026.** The corrected eligibility rule counts buyers before each reference date. Cross-validation selected gradient boosting at both levels. The test covered 31,485 customers who purchased during 16–22 September 2020.

| Measure | Baseline | Personalized (gradient boosting) | Gain (95% bootstrap interval) |
|---|---|---|---|
| Product types, precision@1 | 0.2940 | 0.3343 | +0.0403 (+0.0355 to +0.0449) |
| Product types, recall@5 | 0.4620 | 0.5077 | +0.0458 (+0.0430 to +0.0487) |
| Product types, MAP@5 | 0.3010 | 0.3353 | +0.0343 (+0.0321 to +0.0364) |
| Products, recall@12 | 0.0577 | 0.1138 | +0.0560 (+0.0531 to +0.0589) |
| Products, MAP@12 | 0.0181 | 0.0550 | +0.0369 (+0.0352 to +0.0387) |

Gradient boosting beat popularity on MAP in all four validation weeks. Mean MAP@5 for product types was 0.3183 versus 0.2840. Mean MAP@12 for products was 0.0518 versus 0.0186. On the test week, product MAP@12 was about three times the baseline, while the top 12 still covered only 11.38% of purchases on average.

The intervals use 1,000 paired bootstrap samples of the test customers. Gains use unrounded scores. Precision@1 equals MAP@1, so they share the same interval. The local tables `gold.model_evaluation` and `gold.model_significance` contain the measurements. The export includes only the former.

The absolute values are low, as for every recommendation task with thousands of items. They are not directly comparable with the Kaggle leaderboard: the competition predicted the exact article (colour included), while this project predicts the product, and it evaluates on customers with purchase history.

**Scores and reasons.** The items are ranked by the chosen model's output. The personalized `score` is the percentile of that output among all candidate rows of the last validation week (0 to 1; 0.95 means higher than 95% of the candidates): a ranking score, **not** a purchase probability. The `reason` is the feature that adds most to the logistic regression score compared with the customer's other candidates, so it explains the ranking in plain words; it is an approximation of why the boosting model ranks the item high.

**Limitations.** Of the 1,360,868 customers with predictions, 92.5% had Sweater or Trousers in first place. For 90.4%, the first product type had the same explanation about similar customers. For individual products, the most common explanations were age-group popularity and repeat purchases. The model uses a static snapshot. New transactions require running the pipeline and `ml/run_ml.py` again.

## Configuration

The API reads the database path from `Database:Path` in `src/CrossSellIQ.Api/appsettings.json`. A relative path is resolved from the API project folder. The default is `../../data/crossselliq.duckdb`.

Override it with an environment variable, for example:

```powershell
$env:Database__Path = "D:\data\crossselliq.duckdb"
dotnet run --project src/CrossSellIQ.Api --launch-profile http
```

The API stops at startup when the path is empty. When the file is missing or locked, the API still starts, but `/health` and the recommendation endpoints return `503`.

The Docker image sets `Database__Path=/data/crossselliq.duckdb`. In Azure, the Container App overrides it with `/data/crossselliq_gold.duckdb`, the gold-only copy on the mounted file share.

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
├── deploy/                    # Azure Container App configuration template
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
| Personalized mode always shows the baseline | The model tables do not exist yet: run `ml\run_ml.py` (and, for Azure, export and upload the database again). |
| The assistant says it is not available | `GEMINI_API_KEY` is not set for the API (see Configuration). |
| The assistant says the free usage limit is reached | The Gemini free tier allows only a few requests per minute and per day. Wait a minute, or check the limits in Google AI Studio. |
