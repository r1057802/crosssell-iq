# Deployment on Azure

CrossSellIQ runs on Azure Container Apps behind one public URL:

**https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/**

This document describes the deployment architecture, how a change reaches production, how the database in the cloud is updated, what it costs, and how to rebuild the Azure setup from scratch.

## Architecture

```
Local machine                         GitHub                               Azure (resource group rg-crossselliq, Germany West Central)
-------------                         ------                               ------------------------------------------------------------
data/raw/*.csv                        push or merge to main
      |                                     |
pipeline/run_pipeline.py                    v
      |                               GitHub Actions (ci.yml)
data/crossselliq.duckdb (~7.2 GB)       1. build-and-test
      | ml/run_ml.py                       |
      |                                 2. publish-image ----------> GitHub Container Registry
pipeline/export_gold.py                 3. deploy                      ghcr.io/r1057802/crossselliq-api:<commit SHA>
      |                                     |                                 |
data/crossselliq_gold.duckdb (~670 MB)      | OIDC login, no password         | image pull (public package)
      |                                     v                                 v
      |  deploy/Publish-Gold.ps1       Managed identity  -- Contributor --> Container App "crossselliq"
      |                                id-crossselliq-github  on rg only    (API + web page, port 8080)
      v                                                                       |
Storage account stcrossselliq1057                                             | read-only mount at /data
  file share gold-data  <-----------------------------------------------------+
  file selected by Database__Path                                             |
                                                                              v
                                                     https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/
```

| Component | Azure or GitHub resource | Role |
|---|---|---|
| Resource group | `rg-crossselliq` | Holds every Azure resource of the project, so costs are visible per project and everything can be removed at once |
| Region | `germanywestcentral` | Azure for Students only allows five regions; this is the closest one inside the EU that offers every service used |
| Container registry | GitHub Container Registry, package `crossselliq-api` | Stores the API image. Free, and GitHub Actions can push to it with the built-in `GITHUB_TOKEN` |
| Container Apps environment | `cae-crossselliq`, mode `WorkloadProfiles`, Consumption profile | Network and runtime for the container. Pay per use |
| Container App | `crossselliq` | Runs the API image. External HTTPS ingress on port 8080, scales between 0 and 1 replica |
| Storage account | `stcrossselliq1057`, `Standard_LRS`, TLS 1.2, no public blob access | Private storage for the database file |
| File share | `gold-data`, initially 1 GiB | Holds the Gold export, mounted read-only in the container |
| Managed identity | `id-crossselliq-github` | The identity GitHub Actions uses to deploy. Role `Contributor` on `rg-crossselliq` only |
| Log Analytics workspace | created automatically with the environment | Container logs, for troubleshooting |

### Why the pipeline does not run in the cloud

The local warehouse including training data is about 7.2 GB. The API reads nine Gold tables, including the precomputed recommendations. Raw Kaggle files, training matrices, model files and experiment reports stay on the local machine. The cloud only needs the private Gold export.

### The gold-only database

`pipeline/export_gold.py` copies the Gold tables the API reads into `data/crossselliq_gold.duckdb`:

- It copies the nine tables in `API_TABLES`, including the two personalized rankings and `model_evaluation`. The training tables stay local. One export is about 670 MB. Two such exports exceed the original 1 GiB quota.
- It opens the full database read-only and does not change it.
- It checks that every table has the same number of rows as the source, and stops with an error otherwise.
- It writes to a temporary file and only replaces the old file when every check passed.
- It is rebuilt from scratch on every run. The file is small and fully derived from Gold, so a full rebuild is simpler than an incremental update and can never keep stale rows. The pipeline itself stays incremental.
- The export sorts rows by key and omits primary key indexes. In an early baseline-only benchmark, the export was about 170 MB without indexes and 787 MB with them. A local customer lookup took about 4.5 ms without the indexes and 11.5 ms with them.

The deployed image never contains data. The container reads the database from the file share, and `Database__Path` points the API to it.

## From push to production

`.github/workflows/ci.yml` runs on every push. Each job only starts when the previous one succeeded, so a broken version never reaches production.

| Job | Runs on | What it does |
|---|---|---|
| `build-and-test` | every branch | Runs Python tests and a package audit, tests the .NET solution and builds both Docker images |
| `publish-image` | `main` only, including manual runs | Builds the API image and pushes it to GHCR with two tags: the commit SHA and `latest` |
| `deploy` | `main` only | Logs in with OIDC, deploys the commit image, waits for the new revision and checks health and evaluation results |

On a feature branch only `build-and-test` runs, so a pull request shows whether the change builds and passes the tests without changing production.

To see which commit is live:

```powershell
az containerapp show --name crossselliq --resource-group rg-crossselliq --query "properties.template.containers[0].image" --output tsv
```

The tag after `crossselliq-api:` is the commit SHA.

### Authentication without passwords

The `deploy` job logs in with OpenID Connect (OIDC). For every run, GitHub issues a short-lived token that states which repository and branch the workflow belongs to. Azure accepts it because the managed identity has a federated credential that trusts exactly that subject:

```
repo:r1057802@186014311/crosssell-iq@1400585094:ref:refs/heads/main
```

The numbers are the fixed IDs of the GitHub account and repository. A workflow from another repository or from a feature branch cannot log in.

GitHub stores three repository secrets: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID`. They identify the managed identity, the directory, and the subscription. None of them is a password, and no password exists anywhere in the setup.

The image is pushed with the built-in `GITHUB_TOKEN`, which GitHub creates per run. Only the `publish-image` job may write packages, and only the `deploy` job may request an OIDC token.

### Rolling back

Every deployed version is an image tagged with its commit SHA. To return to an earlier version, set the Container App to that tag:

```powershell
az containerapp update --name crossselliq --resource-group rg-crossselliq --image ghcr.io/r1057802/crossselliq-api:<earlier commit SHA>
```

The next merge to `main` deploys the newest commit again.

## Updating the database in the cloud

At Milestone 3, updates replaced the file on the share and restarted the revision. An interrupted upload once left the app reading an incomplete file. The procedure below keeps the active file available and verifies a separate copy before switching paths.

On 26 December 2026 the first versioned upload switched the public API from the December 21 export to the new rankings. Azure Files holds only the latest export. An identical copy of the previous export was verified locally before removing it from the share.

### Check the current version

Code and data have separate release paths. A merge to `main` publishes code automatically. For a code-only change, leave the current database in place. Run this read-only check from the project root in PowerShell. Use `az login` first if the session has expired.

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned
git ls-remote origin refs/heads/main
.\deploy\Publish-Gold.ps1
```

Compare the Git SHA with the image tag, then check the ready revision, health, demo count and selected test scores. At publication, [the workflow for `0996520`](https://github.com/r1057802/crosssell-iq/actions/runs/51867568657) deployed revision `crossselliq--0000017`. The data switch created `crossselliq--0000018` with the same image and the path `/data/crossselliq_gold-c35d23b2694ffa13.duckdb`. It returned nine demo customers, LambdaRank MAP@5 of 0.340246 and blend MAP@12 of 0.056291. Later code deployments can change the revision while keeping this data. See the [demo evidence](logbook.md#voorbereiding-op-de-demo).

### Publish new predictions

Skip this step for a documentation or code release. Choose one source for new predictions.

- **Default training.** After a successful pipeline run and `ml/run_ml.py`, use `.\deploy\Publish-Gold.ps1 -Publish`. This checks the default model bundle and rebuilds the export from the default database.
- **Isolated training.** After `ml/run_ml.py --isolated`, use the exact folder printed by that run. It already contains the export. Keep the matching warehouse alongside it. The following example is a read-only comparison for the December release.

```powershell
$run = 'retraining-20261225-182946'
.\deploy\Publish-Gold.ps1 -RunFolder $run
```

Check the selected models, MAP values and available space. The script checks the completed run, table list, row counts, exported columns and evaluation rows against the isolated warehouse. It requires the exact folder name and never falls back to the default export for this mode.

The share normally holds one export within 1 GiB. If the free space is insufficient for a second file, review available credit and costs before temporarily increasing the quota. The December upload required 2 GiB during the switch. Stored data, file operations and transfers can consume credit. Avoid concurrent releases.

For a **new**, reviewed isolated run, publish with the selected folder name. The December file is already live, so do not republish it.

```powershell
.\deploy\Publish-Gold.ps1 -RunFolder $run -Publish
```

The [publisher](../deploy/Publish-Gold.ps1) uses a filename derived from the SHA-256 digest. It rejects an existing name, downloads the new file to the ignored data directory, verifies the digest and switches `Database__Path` only after a successful check. It waits for the revision and checks health, example customers and selected metrics. For isolated runs it also compares the two live model names and MAP values with the export.

**Rollback and cleanup.** Before removing an old export, verify a local recovery copy against its cloud SHA-256, confirm the new revision serves all traffic and test both rankings and the assistant. If the switch fails, change `Database__Path` back to the previous path printed by the publisher. If that file has been removed, first upload and verify its local copy under the previous name. An image rollback alone cannot restore a missing file. Once the new version is confirmed, keep only the latest file on the share and restore the original 1 GiB quota if it fits. The publisher leaves cleanup and quota changes to the operator.

For schema changes, publish a backwards-compatible database before merging code that requires the new tables. Keep the existing API working throughout the transition.

Azure CLI references cover [share quotas](https://learn.microsoft.com/en-us/cli/azure/storage/share-rm?view=azure-cli-latest), [file transfers](https://learn.microsoft.com/en-us/cli/azure/storage/file?view=azure-cli-latest) and [Container App settings](https://learn.microsoft.com/en-us/cli/azure/containerapp?view=azure-cli-latest).

## The AI assistant's API key

The assistant (`POST /api/agent`) needs a Google Gemini API key from the free tier (created in Google AI Studio, no credit card). It is the project's first real secret, so it is stored as a **Container App secret** and passed to the app as an environment variable. It is never in Git, in the image, or in GitHub.

```powershell
$geminiKey = Read-Host "Gemini API key" -AsSecureString
$plain = [System.Net.NetworkCredential]::new("", $geminiKey).Password
az containerapp secret set --name crossselliq --resource-group rg-crossselliq --secrets "gemini-api-key=$plain"
az containerapp update --name crossselliq --resource-group rg-crossselliq --set-env-vars "GEMINI_API_KEY=secretref:gemini-api-key"
Remove-Variable plain, geminiKey
```

`Read-Host -AsSecureString` keeps the key off the screen and out of the command history. `secretref:` makes the app read the value from the secret, so the key does not appear in the app's configuration. A deploy from GitHub Actions only changes the image, so the secret and the variable stay in place.

The Gemini model is a plain environment variable on the Container App, not a secret:

```powershell
az containerapp update --name crossselliq --resource-group rg-crossselliq --set-env-vars "Agent__Model=gemini-3.5-flash-lite"
```

Google no longer offers `gemini-2.5-flash` to new API keys; with that model the assistant answered `502`, and the Container App log showed the cause. `gemini-3.5-flash-lite` supports function calling and is also the default in the code, so the variable is not required. It is set in Azure because it allows switching to another model without a new deploy.

Cost control for the assistant:

- The key belongs to a Google AI Studio project without billing, so it uses only the free tier and cannot generate costs. When the free quota is used up, Gemini answers `429` and the assistant tells the user to try again later. Do not enable billing on that project.
- The endpoint allows 3 requests per direct peer and 4 per instance per minute by default. Azure ingress may share one peer address across visitors. Each accepted question uses one Gemini request. Function results and the selected customer ID stay local.
- Without the secret, the endpoint returns `503` and the rest of the app works as before.

## Costs and cost control

The project uses [Azure for Students](https://azure.microsoft.com/en-us/free/students). The subscription's [spending limit](https://learn.microsoft.com/en-us/azure/billing/billing-spending-limit) was on at publication. Check remaining credit before increasing storage. Reaching the spending limit can interrupt service. Budget alerts only send notifications.

| Resource | What drives the cost | Cost control |
|---|---|---|
| Container App | vCPU-seconds and GiB-seconds while a replica runs, plus requests | `minReplicas: 0`: no replica runs while nobody uses the app. Small size: 0.5 vCPU and 1 GiB. `maxReplicas: 1` caps the cost under load |
| Azure Files | stored data, transfers and transactions | About 673 MB for the December 26 export. Check space for the new and rollback copies before publishing. |
| Gemini API (assistant) | none: free tier, project without billing | Rate limit in the API, one model call per question; above the free quota Gemini refuses instead of charging |
| Log Analytics | ingested log data | One small app with little traffic produces little log data |
| GitHub Container Registry | none | Free for public packages |
| GitHub Actions | none | Free for public repositories |

The Container Apps Consumption plan includes a monthly free grant per subscription. At the time of writing, the [Azure Container Apps pricing page](https://azure.microsoft.com/pricing/details/container-apps/) lists 180,000 vCPU-seconds, 360,000 GiB-seconds, and 2 million requests per month. With 0.5 vCPU and 1 GiB, one active hour uses 1,800 vCPU-seconds and 3,600 GiB-seconds, so the free grant covers about 100 active hours per month. Check the pricing page before relying on these numbers; they can change.

### Budget alert

A budget on the subscription sends an email when the actual costs reach a share of a monthly amount:

| Setting | Value |
|---|---|
| Name | `budget-crossselliq` |
| Scope | the Azure for Students subscription |
| Amount | 10 per month, in the billing currency of the subscription |
| Reset period | monthly |
| Alerts | actual costs at 50%, 80%, and 100% of the budget, sent by email |

How it works:

- Azure compares the actual costs of the subscription in the current month with the budget. When a threshold is crossed, it sends one email for that threshold. The budget starts again at zero every month.
- A budget only warns. It does not stop or delete any resource. The hard limit is the student credit: when it runs out, the resources stop and nothing is charged.
- Cost data in Azure arrives with a delay of several hours, so an alert is not instant. It is meant to catch a trend, such as an app that no longer scales to zero.
- The amount is far above the expected cost. Normal use stays within the free grant of Container Apps and costs a few cents for storage, so an alert means something changed and needs a look.

To check or change it: Azure Portal, Subscriptions, Azure for Students, Cost Management, Budgets.

### Cost analysis

Cost Management, Cost analysis, filtered on `rg-crossselliq`, shows the actual cost per resource and per day. Use it to explain where the money goes and to check that the app costs close to nothing while idle.

### Cold start

Because the app scales to zero, the first request after a quiet period starts a new replica. That request takes a few seconds longer. Open the URL shortly before a demo. To avoid cold starts during the exam, set the minimum to one replica temporarily and back to zero afterwards:

```powershell
az containerapp update --name crossselliq --resource-group rg-crossselliq --min-replicas 1
az containerapp update --name crossselliq --resource-group rg-crossselliq --min-replicas 0
```

A running replica uses the free grant continuously, so do not leave the minimum at one.

## Setting up Azure from scratch

These steps were run once to create the environment. Run them in PowerShell (not the classic command prompt, because some steps use PowerShell variables) with the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) installed.

### 1. Sign in and prepare the subscription

```powershell
az login
az account set --subscription "Azure for Students"
az provider register --namespace Microsoft.App
az provider register --namespace Microsoft.OperationalInsights
az provider register --namespace Microsoft.Storage
az provider register --namespace Microsoft.ManagedIdentity
az extension add --name containerapp --upgrade
```

A school account can also see a school subscription without rights to register services. Select the Azure for Students subscription explicitly.

Azure for Students only allows deployment in a few regions. Check which ones:

```powershell
az policy assignment list --query "[].{name:displayName, regions:parameters.listOfAllowedLocations.value}" --output json
```

### 2. Resource group and storage

Use the direct upload below only for the initial setup of an empty share, before the app starts. For an existing deployment, follow [Updating the database in the cloud](#updating-the-database-in-the-cloud).

```powershell
az group create --name rg-crossselliq --location germanywestcentral
az storage account create --name stcrossselliq1057 --resource-group rg-crossselliq --location germanywestcentral --sku Standard_LRS --kind StorageV2 --min-tls-version TLS1_2 --allow-blob-public-access false
az storage share-rm create --resource-group rg-crossselliq --storage-account stcrossselliq1057 --name gold-data --quota 1
.venv\Scripts\python.exe pipeline\export_gold.py
if ($LASTEXITCODE -ne 0) { throw 'Gold export failed' }
az storage file upload --account-name stcrossselliq1057 --share-name gold-data --source data\crossselliq_gold.duckdb
if ($LASTEXITCODE -ne 0) { throw 'Initial upload failed' }
```

Storage account names are global: another name may be needed when rebuilding.

### 3. Container Apps environment with the file share

```powershell
az containerapp env create --name cae-crossselliq --resource-group rg-crossselliq --location germanywestcentral --environment-mode WorkloadProfiles
$key = az storage account keys list --account-name stcrossselliq1057 --resource-group rg-crossselliq --query "[0].value" --output tsv
az containerapp env storage set --name cae-crossselliq --resource-group rg-crossselliq --storage-name golddata --azure-file-account-name stcrossselliq1057 --azure-file-account-key $key --azure-file-share-name gold-data --access-mode ReadOnly
```

`--environment-mode WorkloadProfiles` is required. Without it, the current Azure CLI extension creates an Express environment, which does not support mounted storage. The mode of an environment cannot be changed afterwards.

The storage key is only kept in the `$key` variable and stays inside Azure afterwards. It is never stored in the repository.

### 4. Container App

The configuration is in `deploy/containerapp.template.yaml`. The placeholder `__ENVIRONMENT_ID__` is filled in just before deployment, so the subscription ID stays out of Git.

```powershell
$envId = az containerapp env show --name cae-crossselliq --resource-group rg-crossselliq --query id --output tsv
(Get-Content deploy\containerapp.template.yaml) -replace '__ENVIRONMENT_ID__', $envId | Set-Content "$env:TEMP\containerapp.yaml" -Encoding ascii
az containerapp create --name crossselliq --resource-group rg-crossselliq --yaml "$env:TEMP\containerapp.yaml"
az containerapp show --name crossselliq --resource-group rg-crossselliq --query properties.configuration.ingress.fqdn --output tsv
```

The template sets the image, HTTPS ingress on port 8080, the read-only share at `/data`, `Database__Path=/data/crossselliq_gold.duckdb`, 0.5 vCPU and 1 GiB, a readiness probe on `/health`, and scaling between 0 and 1 replica.

The image must be public on GHCR (GitHub profile, Packages, `crossselliq-api`, Package settings, Change visibility), so Azure can pull it without credentials. The image contains only the application, no data or secrets.

### 5. Identity for GitHub Actions

```powershell
az identity create --name id-crossselliq-github --resource-group rg-crossselliq --location germanywestcentral
$principalId = az identity show --name id-crossselliq-github --resource-group rg-crossselliq --query principalId --output tsv
$rgId = az group show --name rg-crossselliq --query id --output tsv
az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal --role Contributor --scope $rgId
az identity federated-credential create --name github-main --identity-name id-crossselliq-github --resource-group rg-crossselliq --issuer https://token.actions.githubusercontent.com --subject "repo:r1057802@186014311/crosssell-iq@1400585094:ref:refs/heads/main" --audiences api://AzureADTokenExchange
```

A user-assigned managed identity lives in the resource group, so it needs no rights to register applications in the school directory.

GitHub shows the exact subject it sends in the log of the `Log in to Azure with OIDC` step ("subject claim"). The federated credential must match it exactly.

Then add three repository secrets in GitHub (Settings, Secrets and variables, Actions):

| Secret | Value |
|---|---|
| `AZURE_CLIENT_ID` | `clientId` of the managed identity (`az identity show --name id-crossselliq-github --resource-group rg-crossselliq --query clientId --output tsv`) |
| `AZURE_TENANT_ID` | `az account show --query tenantId --output tsv` |
| `AZURE_SUBSCRIPTION_ID` | `az account show --query id --output tsv` |

### Removing everything

```powershell
az group delete --name rg-crossselliq --yes
```

This deletes every Azure resource of the project, including the stored database. The GitHub package and secrets are removed separately on GitHub.

## Troubleshooting

| Problem | Cause and fix |
|---|---|
| `RequestDisallowedByAzure` when creating a resource | The region is not allowed for Azure for Students. List the allowed regions (step 1) and use one of them. |
| `AuthorizationFailed` on `az provider register` | The school subscription is selected. Run `az account set --subscription "Azure for Students"`. |
| `ExpressEnvironmentResourceNotSupported` when adding storage | The environment was created in Express mode. Delete it and create it again with `--environment-mode WorkloadProfiles`. |
| `AADSTS700213: No matching federated identity record found` in the `deploy` job | The federated credential subject does not match what GitHub sends. Copy the subject claim from the job log and update the credential with `az identity federated-credential update`. |
| `deploy` fails at the health check | The new version does not start or cannot read the database. Run `az containerapp logs show --name crossselliq --resource-group rg-crossselliq --tail 50` and roll back if needed. |
| `/health` returns `Unhealthy` in the cloud | Check the nine Gold tables and the selected test metrics at both levels. Verify the file exists on the share and matches `Database__Path`. Check with `az storage file list --account-name stcrossselliq1057 --share-name gold-data --output table`. |
| The first request is slow | Cold start after scaling to zero. See Cold start. |
