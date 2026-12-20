# Haulpath — design

## Intent
One resume project for Platform Engineer roles (freight/logistics context): a small
freight load-posting service plus the internal "golden path" platform that builds,
ships and operates it. Goal is that a recruiter sees, in two minutes, real ownership of
IaC, CI/CD, event-driven design, Kubernetes and observability, not a tutorial clone.

## Goals
- API (ASP.NET Core) publishes `LoadPosted` to Service Bus; separate worker consumes it.
- Worker is idempotent (at-least-once delivery), retries with backoff, dead-letters after 5 tries, DLQ replay tool.
- Reusable Terraform module `modules/service` (resource group, Container App, managed identity,
  Key Vault, Azure SQL free offer, Service Bus, Log Analytics/App Insights) + remote state in Azure Storage.
- Reusable GitHub Actions workflow; `./new-service` scaffolds a second service from the platform in one command.
- CI: test, build, push to GHCR, `terraform validate/tflint/checkov` always; `plan` on PR and `apply` on merge once Azure is connected (OIDC, no stored secrets).
- Helm chart with probes + HPA, run on local `kind`.
- OpenTelemetry -> Application Insights (Azure) / Grafana stack (local); dashboard, 2 alerts (error rate, p95), one runbook.
- `make chaos`: kill worker mid-message, show redelivery with no duplicate match. `make rollback`: shift to previous revision.
- README with architecture diagram, cost table, and interview talking points (Container Apps vs AKS, state locking, consumer crash, rollback).

## Non-goals
- Real freight matching intelligence, auth/user management, UI beyond a minimal status page.
- Azure DevOps Pipelines (bonus; only if time remains).
- Production hardening beyond what the platform story needs.

## Anti-goals
- Any recurring Azure charge. Anything claimed on the resume that was not actually run.

## Constraints
- Zero cost: Azure free account ($200 credit, 30 days, no auto-upgrade), free tiers only,
  GHCR instead of ACR (ACR has no free tier), public GitHub repo for free Actions.
- Cloud apply is done once by the user, destroyed same day; everything else must run free locally
  (Docker Compose + Service Bus emulator + SQL container + OTel/Grafana, `kind` for Helm/HPA).
- Machine currently lacks dotnet, docker, terraform, kubectl, helm, az (kind and gh present):
  installing them (e.g. via Homebrew) is a setup step needing the user's OK.
- New repo `~/Downloads/haulpath`; VeriGate untouched.

## Approaches considered
1. Local-only with emulators, Azure code unvalidated — free, but weak claim. Rejected.
2. **Local-first plus one time-boxed real Azure deploy (chosen)** — all dev/test free locally;
   one `apply` within free credit gives a live URL and screenshots, then `destroy`.
3. Always-on Azure deployment — strongest demo but risks charges after the credit ends. Rejected.
Container Apps over AKS as primary target (cost, simplicity); AKS knowledge shown via Helm/HPA on kind.

## Decisions (user)
Free account allowed (card required, no charge unless upgraded). New repo. Free-only.

## Left to the builder
Matching rules (simple: region + equipment type), exact repo layout, Makefile targets,
dashboard/alert specifics, language for the scaffold script.
