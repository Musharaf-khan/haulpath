# Haulpath

**A freight load-posting service, and the small internal platform that builds, ships and operates it.**

Shippers post loads to an API. A worker matches each load to a carrier. Underneath, the repo is a
"golden path": one Terraform module, one GitHub Actions workflow and one Helm chart that any new
service reuses. `./platform/new-service <name>` puts a second service on the platform in one command.

![Grafana dashboard](docs/img/grafana-dashboard.jpg)

```mermaid
flowchart LR
  client([Shipper]) -->|POST /loads| api[API<br/>ASP.NET Core]
  api -->|LoadPosted| q[(Service Bus<br/>queue: load-posted)]
  q --> worker[Worker]
  q -. 5 failed deliveries .-> dlq[(Dead-letter queue)]
  dlq -. dlq-replay .-> q
  worker -->|unique LoadId| sql[(Azure SQL<br/>Matches)]
  api & worker -. OpenTelemetry .-> obs[App Insights /<br/>Grafana + Jaeger]
  kv[(Key Vault)] -. managed identity .-> api & worker
```

## What it shows

| Skill | Where | Proof |
|---|---|---|
| **Terraform** | `platform/terraform/modules/{platform,service}`, remote state with blob-lease locking | `validate`, `tflint`, `checkov` pass locally and are wired into the PR workflow |
| **Azure** | Container Apps, Service Bus, Azure SQL, Key Vault, App Insights, all with **managed identity** (Service Bus keys disabled, SQL Entra-only auth) | `infra/envs/dev` |
| **CI/CD** | Test → build → push to GHCR → `plan` comment on PRs → `apply` on merge via **OIDC** (no stored cloud secrets) → smoke test | `.github/workflows/` |
| **Event-driven** | At-least-once delivery, idempotent consumer, retries, DLQ after 5 attempts, replay tool | `make chaos` (below) |
| **C# / .NET** | ASP.NET Core 11 API, worker service, EF Core | 30 unit tests + 3 end-to-end tests |
| **Kubernetes** | Helm chart with readiness/liveness probes and HPA | Scaled 1 → 5 pods under load on kind |
| **Observability** | OpenTelemetry traces across API → bus → worker, metrics, dashboard, 2 alerts, runbook | `docs/runbook-dlq.md` |
| **Reusable tooling** | `platform/new-service` scaffolds app + Dockerfile + CI + Terraform + Helm values | `platform/test-new-service.sh` passes locally; wired into CI |

## Run it locally (free)

Needs Docker (Colima or Docker Desktop) and the .NET 11 SDK.

```bash
make up        # API, worker, SQL Server, Service Bus emulator, OTel collector, Prometheus, Jaeger, Grafana
make test      # unit tests (matcher tests start a real SQL Server via Testcontainers)
make e2e       # end-to-end against the running stack
```

- API: `curl -X POST localhost:8080/loads -H 'content-type: application/json' -d '{"region":"TX","equipment":"reefer","weightLbs":42000}'`
- Grafana: <http://localhost:3000/d/haulpath> · Jaeger traces: <http://localhost:16686>

## The demos

### Kill the worker mid-processing — nothing lost, nothing doubled
```text
$ make chaos
matched before crash: 72 / 200
restarting worker (in-flight messages come back after the 30s lock expires)
matched after recovery: 200 / 200, duplicate rows: 0
PASS: every load matched exactly once despite the crash
```
The worker completes a message only **after** writing the match, so a crash means redelivery
(at-least-once). Redelivered loads hit the unique index on `Matches.LoadId` and are acknowledged
as duplicates instead of matched twice. Idempotency comes from the database constraint, not from
a check-then-insert, so two workers racing on the same message also produce one row
(`Concurrent_double_delivery_yields_one_row`).

### Roll back a bad deploy
```bash
make rollback                 # kind: helm rollback to the previous release
TARGET=azure make rollback    # Azure: reactivate the previous Container Apps revision
```
Tested by shipping a broken image: readiness probes kept the old pods serving, and the rollback
restored the release (`docs/img/chaos.txt`).

### Autoscaling on Kubernetes
```bash
make kind-up kind-deploy
```
Under 8 parallel load loops the HPA scaled the API from 1 to 5 replicas (`docs/img/hpa.txt`).

### Golden path: a new service in one command
```bash
./platform/new-service invoice-api
```
Creates `services/invoice-api/` (app + Dockerfile), `.github/workflows/invoice-api.yml` (calls the
shared `service-ci.yml`), `infra/envs/dev/invoice-api.tf` (calls `modules/service`: identity,
Key Vault access, Container App) and Helm values for `charts/service`. CI runs
`platform/test-new-service.sh` so the templates can't rot.

## Deploy to Azure (one time-boxed run, then destroy)

1. Create an Azure free account. In **Cost Management → Budgets**, add a **$10 monthly budget** with an email alert.
2. Push this repo to GitHub (public, for free Actions minutes) and make the two GHCR packages public after the first CI run.
   In **Settings → Environments**, create `dev` and add yourself as a required reviewer, so every apply waits for your click.
3. `az login && ./scripts/bootstrap-azure.sh <owner>/<repo>` creates state storage, the OIDC identity and the repo variables.
4. **Actions → deploy → Run workflow.** It applies Terraform and smoke-tests `/healthz` on the public URL.
5. When you're done: `TF_STATE_RG=... TF_STATE_ACCOUNT=... IMAGE_REPO=ghcr.io/<owner> ./scripts/teardown-azure.sh`.

### Cost

| Resource | Tier | Cost while it exists |
|---|---|---|
| Container Apps | Consumption; API scales to zero, worker keeps 1 replica | Free grant covers a demo day; the worker would use it up in ~1–2 weeks if left running |
| Service Bus | Basic | ~$0.05 per million operations |
| Azure SQL | Serverless GP, auto-pause after 60 min | Compute only while active + storage; a few dollars/month if left up |
| App Insights / Log Analytics | 0.1 GB/day cap | Free under 5 GB/month |
| Key Vault | Standard | ~$0.03 per 10k operations |
| Alerts (2 log queries) | — | ~$1/month, pro-rated to hours |
| Images | GHCR (not ACR, which has no free tier) | Free for public packages |

A demo day costs cents and fits in the free account credit. `teardown-azure.sh` removes everything, so the standing cost is $0. Leaving it up is what costs money.

## Design decisions (interview talking points)

- **Container Apps, not AKS, for the cloud target.** No cluster to run or pay for, scale-to-zero,
  revisions give instant rollback. AKS makes sense with many teams sharing a cluster or needing
  custom operators. The same Helm chart runs on any Kubernetes (shown on kind).
- **How Terraform state locking works.** The `azurerm` backend takes a lease on the state blob.
  A second `plan`/`apply` waits (`-lock-timeout=5m`) or fails rather than writing over it. The deploy
  workflow also uses a GitHub `concurrency` group and never cancels an apply halfway.
- **What happens when a consumer crashes.** Its message lock expires (30 s), and Service Bus
  redelivers to a healthy consumer. After 5 failed deliveries the message goes to the DLQ instead
  of blocking the queue. Malformed messages are dead-lettered immediately, since retrying won't fix them.
- **Rolling back.** Azure for Students only offers "express" Container Apps environments, which allow one
  active revision, so Terraform uses single-revision mode and rollback reactivates the previous revision
  (no rebuild). The next `terraform apply` deploys the image tag in Terraform again, so follow a rollback by
  reverting the bad commit. A standard environment would use multiple-revision mode and traffic weights for an
  instant shift. On Kubernetes it's `helm rollback`, and readiness probes stop a bad image from taking traffic
  in the first place.
- **Fork PRs can't deploy.** The deploy workflow runs only for pushes to this repo's `main`
  (it checks the triggering event and head repository), and the `dev` environment needs a
  reviewer. The deploy identity can grant only four data roles (an ABAC condition), so even a
  compromised workflow can't make itself Owner. Teardown deletes the identity.
- **First-apply RBAC races.** Role assignments take a minute or two to propagate, so Terraform
  waits (`time_sleep`) before writing the Key Vault secret and before apps read secret references.
- **No secrets.** GitHub → Azure via OIDC federation. Apps use managed identities for Service Bus,
  SQL and Key Vault. The App Insights connection string lives in Key Vault and is referenced, not copied.
- **Known trade-off: the worker uses the SQL Entra admin identity.** That lets it create the schema
  on first start with zero manual steps. In production you'd run once
  `CREATE USER [id-haulpath-worker] FROM EXTERNAL PROVIDER` with only `db_datareader`/`db_datawriter`,
  and run migrations from the pipeline instead.
- **Checkov skips are written down.** `.checkov.yaml` lists every skipped check and why. Each one
  needs a paid tier (private endpoints, Premium Service Bus) or conflicts with a destroyable dev env.

## Layout

```
src/Haulpath.{Api,Worker,Contracts}   services
tests/                                 unit (Testcontainers SQL) + end-to-end
tools/dlq-replay                       peek / replay dead letters
platform/terraform/modules             platform (shared) + service (per app)
platform/new-service, templates/       golden-path scaffold
infra/envs/dev                         the environment
charts/service                         Helm chart (probes, HPA)
deploy/                                compose configs, Grafana dashboard, kind values
scripts/                               chaos, rollback, Azure bootstrap/teardown
docs/                                  runbook, evidence
```

## Status

Verified in Azure on 2026-12-21. GitHub Actions deploy run `50873175825` applied the Terraform and
completed its smoke test. A separate live check confirmed `GET /healthz` returned `200`,
`POST /loads` returned `202`, and the worker ran with one healthy replica and inserted the resulting
match into Azure SQL. The environment is intentionally time-boxed and is torn down after validation,
so the public endpoint is not expected to stay online between demos.
