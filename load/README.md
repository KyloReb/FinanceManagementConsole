# Load testing (k6)

`k6-smoke.js` exercises the FMC API with three GETs per iteration:

- `/health/live` — liveness probe
- `/health/ready` — readiness probe (DB, Redis, Hangfire)
- `/api/transactions/recent?count=50` — representative authenticated endpoint

The run is a smoke test followed by a short ramp (1 VU → 5 → 10 → 0 over ~30s).

## Required configuration

### Repository variables (GitHub Actions)

| Variable | Purpose |
| --- | --- |
| `LOAD_TEST_API_URL` | Base URL of the API to test, e.g. `https://api-test.example.com` (no trailing slash needed). Preferred. |
| `TEST_API_URL` | Fallback base URL used when `LOAD_TEST_API_URL` is empty. |

If neither variable is set, the workflow prints `NOT RUN — k6 load test was NOT performed: no target URL configured.` and does **not** run k6. No success is claimed in that case.

### Repository secret

| Secret | Purpose |
| --- | --- |
| `K6_AUTH_TOKEN` | Bearer token for `/api/transactions/recent`. The controller is `[Authorize]`, without a token that check will fail (401). The header is attached **only** when this secret is set; health probes do not need it. |

The workflow maps these to environment variables for the script:

| Env var | Source | Notes |
| --- | --- | --- |
| `BASE_URL` | `vars.LOAD_TEST_API_URL \|\| vars.TEST_API_URL` | Local runs can set this directly; script default is `http://localhost:5000`. |
| `K6_AUTH_TOKEN` | `secrets.K6_AUTH_TOKEN` | Optional; omit for unauthenticated endpoints. |

## Running locally

```powershell
$env:BASE_URL = "https://api-test.example.com";
$env:K6_AUTH_TOKEN = "<bearer-token>";
k6 run load/k6-smoke.js --summary-export=load/k6-summary.json;
```

The workflow installs k6 with `grafana/setup-k6-action@v1`, runs the script with `--summary-export=load/k6-summary.json`, and uploads `k6-summary.json` as an artifact.

## Budgets enforced

- **API:** `http_req_duration` p95 **< 300 ms** — enforced as a k6 threshold (`p(95)<300`).
- **Checks:** **> 99%** pass rate — enforced as a k6 threshold (`rate>0.99`).
- **Dashboard interactive:** **< 2.5 s** — tracked by Playwright/E2E, **not** by k6.

These are budgets to enforce, not results. Nothing here claims they are met; a run against the configured target is required to verify them.
