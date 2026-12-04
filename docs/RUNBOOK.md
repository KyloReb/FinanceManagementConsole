# FMC Operational Runbook

API host: `FMC.Api`. Blazor host: `FMC/FMC/FMC.csproj` (.NET 10, MudBlazor 9). Any step marked **pending target decision** cannot be executed yet because no cloud target exists — see `docs/DEPLOYMENT.md`.

## 1. Health check triage

```powershell
Invoke-RestMethod https://<api>/health/live; Invoke-RestMethod https://<api>/health/ready
```

| Endpoint | Tags | Meaning |
| --- | --- | --- |
| `/health/live` | `live` | `self` check only — the process is running. Failure → restart/orchestrator action. |
| `/health/ready` | `ready` | `self`, `database`, `redis` (`cache`), `hangfire` (`jobs`). Failure → do not send traffic. |
| `/health` | `ready` | Backwards-compatible alias of `/health/ready`. |

Triage order:

1. `live` down → process/container crash; check host logs and restart.
2. `ready` down, `database` unhealthy → SQL connectivity/credentials/firewall (`ConnectionStrings__DefaultConnection`); re-run the migration release step only if schema is the cause.
3. `ready` down, `redis` unhealthy → Redis outage (section 6).
4. `ready` down/degraded, `hangfire` degraded → more than 100 failed jobs or unreachable Hangfire storage (section 4).
5. In Development/Testing, absent Redis/SQL configuration makes the relevant check report Healthy by design — do not treat that as a Production pass.

## 2. Maintenance mode recovery

Maintenance state lives in the distributed cache; the **audit log is the source of truth** (`MAINTENANCE_ENABLED`, `MAINTENANCE_DISABLED`, `MAINTENANCE_SCHEDULED`). On API startup, if the newest `MAINTENANCE_ENABLED` is later than the newest `MAINTENANCE_DISABLED`, the cache keys (`maintenance:mode`, `:message`, `:activated_by`, `:activated_at`, `:blocked_count`, `:mode_type`) are rehydrated automatically.

Procedure:

1. Check state: `GET /api/system/maintenance` (anonymous) and `GET /api/system/maintenance/history` (SuperAdmin).
2. While active, non-admin API requests receive HTTP 503 with `Retry-After: 30`; `/health*`, `/api/system/maintenance`, login and password-reset paths remain reachable.
3. To disable, a SuperAdmin posts `{"isActive": false}` to `/api/system/maintenance` — this writes `MAINTENANCE_DISABLED` and schedules the auto-rollback health check (`MaintenanceJobService.CheckRollbackAsync`) for two minutes later, with a five-minute verification window.
4. If recovery did not happen after a restart, verify the audit log entries and Redis availability, then disable/re-enable via the endpoint. Do not hand-edit cache keys in Production.
5. If Redis was unavailable when maintenance was toggled, the cache write may have failed while the audit entry succeeded — confirm both sides.

## 3. Hangfire dashboard access

- Dashboard path: `/hangfire` on the API.
- Authorization: authenticated **SuperAdmin** role is always required (`SuperAdminDashboardAuthorizationFilter`).
- Optional IP allowlist via `Hangfire__AllowedIpAddresses__0`, `__1`, … — exact client IP matches. Empty list means no IP restriction (role check still applies). Do not expose the dashboard publicly without the allowlist.
- No cloud firewall or WAF rules are configured yet — **pending target decision**.

## 4. Stuck or failed jobs

1. Open `/hangfire` → **Failed** / **Processing** / **Scheduled** tabs.
2. Jobs persist in SQL Server storage, are retried automatically and survive restarts.
3. More than 100 failed jobs makes the `hangfire` readiness check **Degraded**; investigate the exception, fix the root cause, then retry or delete the failed jobs from the dashboard.
4. If processing jobs appear stuck, check SQL storage connectivity and the API host restart count (in-flight jobs are aborted and requeued by Hangfire).
5. Record the job IDs and action taken in the incident log.

## 5. High 5xx rate

1. Confirm `/health/live` and `/health/ready`; if either fails, follow section 1.
2. Correlate with the most recent release tag — an unpromoted/rebuilt artifact is not supported; roll back per section 7.
3. Inspect API structured logs and the global exception handler output (`AddExceptionHandler` / problem details). Do not log token contents or connection strings.
4. Check SQL saturation, Redis latency and Hangfire backlog. Rate-limited requests are HTTP 429, not 5xx — if you see 429s, that is the sliding-window limiter, not a fault.
5. If maintenance mode is active, confirm the 503 responses are expected (section 2).
6. Escalate to the contact in section 9 with the failing endpoint, status codes and time window.

## 6. Redis outage

- Production API uses `AddStackExchangeRedisCache` with `ConnectionStrings__RedisConnection`; there is **no in-process fallback** in `RedisCacheService`, so cache-backed operations (including maintenance state) fail while Redis is down.
- `/health/ready` reports `redis` Unhealthy (2 s connect timeout, 3 s overall); high ping latency (>500 ms) is Degraded.
- Response: restore Redis connectivity/endpoint and credentials, re-probe `/health/ready`, then re-check maintenance state from the audit log.
- Development uses memory cache and reports Healthy when Redis is unconfigured — that is not a Production mitigation.

## 7. Rollback (procedure pending target decision)

Intended steps only: stop traffic to the bad slot, re-point the route/slot to the previous known-good image tag, confirm `/health/live` and `/health/ready` on the restored version, then verify a smoke request. `.github/workflows/deploy-prod.yml` currently fails its rollback placeholder, and `.github/workflows/rollback.yml` is only a scaffold that reports "nothing was rolled back" until a cloud target is chosen; **automatic rollback is not implemented**. Until a target is chosen, perform a manual restart/redeploy of the previous artifact if one is available. **Do not reverse `docs/sql/fmc-migrations.sql` as a rollback** — see section 11.

## 8. Backup / restore drill

**Frequency:** monthly, plus immediately before any migration release and before major data operations. **Owner:** placeholder — assign during target decision.

Steps:

1. Take a full backup of the FMC SQL database (production source) to the approved backup location.
2. Restore that backup into an **isolated** database (never over production) using the same SQL Server version.
3. Run the verification query below against the restored copy.
4. Start the API against the restored copy with test-only configuration and probe `/health/ready`; spot-check login, one ledger page and one audit-log page.
5. Record the result in the drill log (section 10), including restore duration and any discrepancy.
6. Delete the isolated copy when finished.

Verification query:

```sql
SELECT COUNT(*) AS MigrationRows FROM __EFMigrationsHistory;
SELECT COUNT(*) AS AuditLogs FROM AuditLogs;
SELECT COUNT(*) AS Accounts FROM Accounts;
```

A drill passes only if all counts are non-zero where production data is expected, `/health/ready` is Healthy, and the restore completes inside the agreed RTO (target to be set with the cloud decision).

## 9. Who to contact

| Role | Contact |
| --- | --- |
| Application owner | **PLACEHOLDER — assign** |
| Database / DBA | **PLACEHOLDER — assign** |
| Cloud / platform | **PLACEHOLDER — no cloud target yet** |
| Security incident | **PLACEHOLDER — assign** |

## 10. Drill results log (template)

| Date | Type | Backup taken | Restore target | Verification result | Duration | Operator | Notes |
| --- | --- | --- | --- | --- | --- | --- | --- |
| — | Backup/restore | — | — | — | — | — | No drill recorded yet. |

## 11. Migration rollback

**Restore point:** before applying `docs/sql/fmc-migrations.sql`, take a full database backup and record its timestamp, the git SHA of the script, the current `__EFMigrationsHistory` rows and the deployed API image tag.

Procedure:

1. Stop writes / drain traffic (or enter maintenance mode) before changing schema.
2. Restore the pre-migration backup into an isolated database first and verify with the section 8 query.
3. Only then decide whether to restore over production or redeploy the previously known-good artifact against the restored database — **pending target decision**; no automated slot swap exists.
4. Verify `/health/ready`, `__EFMigrationsHistory` contents and a smoke test after the restore.
5. Log the outcome in section 10.

**Caveats:** the generated script is idempotent and forward-only; there is **no EF Core down-migration**. Restoring a backup loses every write made after the backup. Coordinate schema and application versions — an older app must not run against a newer schema. Any cloud-hosted snapshot/restore step is **pending target decision**.
