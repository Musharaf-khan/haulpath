# Runbook: messages piling up in the dead-letter queue

**Alert / symptom:** `haulpath.loads.deadlettered` rate above 0, loads posted but never matched,
or the error-rate / p95 alert fired on the API.

## 1. Confirm scope (2 min)
- Grafana (local) or App Insights → *Haulpath* dashboard: compare **posted** vs **matched** rate.
  Posted ≫ matched means the worker is failing or stopped.
- Is the worker running?
  - Azure: `az containerapp replica list -n haulpath-worker -g rg-haulpath-dev -o table`
  - Local: `docker compose ps worker`

## 2. Read why messages were dead-lettered
```bash
# Peek without removing. On Azure you can also use the portal: Service Bus → load-posted → Service Bus Explorer → Dead-letter
SERVICEBUS_CONNECTION_STRING=... dotnet run --project tools/dlq-replay -- --peek
```
| `DeadLetterReason` | Meaning | Action |
|---|---|---|
| `malformed` | Body is not a valid `LoadPosted` | Bug in the publisher. Fix it; **do not replay** these. |
| `MaxDeliveryCountExceeded` | Worker threw 5 times (DB down, bad deploy) | Fix the cause, then replay. |

## 3. Fix the cause
- DB unreachable: check SQL firewall / identity (`Login failed for user '<token-identified principal>'`).
- Bad deploy: roll back — `TARGET=azure make rollback` (shifts traffic to the previous revision, no rebuild).

## 4. Replay
```bash
SERVICEBUS_CONNECTION_STRING=... dotnet run --project tools/dlq-replay
```
Replay is safe to run twice: the worker is idempotent (unique index on `Matches.LoadId`),
so a load that was already matched is acknowledged as a duplicate, not matched again.

## 5. Verify and close
- Dead-letter count returns to 0; matched rate catches up with posted.
- Note the cause, the fix, and the number of replayed messages in the incident ticket.
