# FMC Environment Variable Contract

Configuration is read by two hosts: the API (`FMC.Api`) and the Blazor host (`FMC/FMC/FMC.csproj`). Both run on .NET 10. Every value that is secret or environment-specific must come from environment variables or a secret store — **never from a committed file**.

## Variables

Environment-variable names use `__` for each configuration section separator.

| Variable | Host | Required | Contract / notes |
| --- | --- | --- | --- |
| `ConnectionStrings__DefaultConnection` | API | Yes outside Development | SQL Server connection string. Also used as the Hangfire SQL storage connection. |
| `ConnectionStrings__RedisConnection` | API | Production (Test if Redis is used there) | `host:port` form. If omitted, Development uses memory cache and the Redis readiness check reports Healthy ("not configured"). |
| `JwtSettings__Key` | API and Blazor host | Yes in Test/Production | Shared HS256 signing key, at least 32 bytes. `JwtSettings__Secret` is accepted as a **legacy alias** (`JwtSettings:Key` wins when both are set). Both hosts must use the same value. |
| `SmtpSettings__Host` | API | Yes, for email | SMTP host (for example a provider relay). |
| `SmtpSettings__Port` | API | Yes, for email | SMTP port, commonly `587`. |
| `SmtpSettings__Username` | API | Yes, for authenticated relay | SMTP user. |
| `SmtpSettings__Password` | API | Yes, for authenticated relay | SMTP app password — secret. |
| `SmtpSettings__SenderEmail` | API | Yes, for email | Sender address read by `EmailService` (falls back to `no-reply@fmc.com`). The templates use this exact key. |
| `CorsSettings__AllowedOrigins__0`, `__1`, … | API | Yes in Test/Production | Exact Blazor host origins including scheme and port; `__0` is the first entry, `__1` the next. Credentials are allowed, so wildcard origins are not a valid substitute. |
| `ApiSettings__BaseUrl` | Blazor host | Yes, absolute URL | API base address. The host fails fast if missing or not absolute; there is no port probing fallback. |
| `AppBaseUrl` | Both | Set per deployment | External base URL used for generated links. Present in the committed templates but **not yet read by application code** — set it for forward compatibility. |
| `ASPNETCORE_ENVIRONMENT` | Both | Yes | `Development`, `Testing` (API contract tests) or `Production`. Controls Swagger, CORS defaults, caching, CSP enforcement and startup seeding. |
| `SecuritySettings__Csp__ConnectSources__0`, `__1`, … | Blazor host | Required in Production | CSP `connect-src` sources. `__0` is normally `'self'`; `__1` is the API origin. The host throws at startup if the section is empty outside Development. |
| `Hangfire__AllowedIpAddresses__0`, `__1`, … | API | Optional | Exact client IP addresses allowed to open `/hangfire`. If empty, there is no IP filter, but an authenticated SuperAdmin session is still required. |
| `SeedOnStartup` | API | Development only | `true` runs the legacy `DatabaseInitializer` (schema/seed) at startup. Ignored outside Development; do not set in Test/Production. |
| `JwtSettings__ValidateLifetime` | API | Optional, default `true` | Token lifetime validation switch. The Blazor host always validates lifetime. Keep `true` in all deployed environments. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | API | Optional | OTLP collector endpoint for traces/metrics. When unset, telemetry is collected but not exported. |
| `OTEL_CONSOLE_EXPORT` | API | Optional, default `false` | Set to `true` to print traces/metrics to the console (useful for debugging; noisy by default). |

## Placeholder templates are not configuration

`FMC.Api/appsettings.Production.json`, `FMC.Api/appsettings.Test.json`, `FMC/FMC/appsettings.Production.json` and `FMC/FMC/appsettings.Test.json` are **placeholder templates committed to git**. They contain `REPLACE_VIA_...` markers and no real values. Real values must be injected from environment variables or the deployment secret store. `.gitignore` excludes all other appsettings files; only these four templates are re-included. Never commit real connection strings, signing keys, SMTP passwords or IP allowlists.

Local `appsettings.json` / `appsettings.Development.json` files are ignored by git, but existing local copies in this checkout contain development credentials. Treat them as local-only and rotate anything that has ever been shared — see `docs/SECRETS.md`.

## Behaviour by environment

| Concern | Development | Testing (contract tests) | Production / Test deployment |
| --- | --- | --- | --- |
| Distributed cache | `AddDistributedMemoryCache()` — Redis not needed | Memory cache | Redis via `ConnectionStrings__RedisConnection` |
| Redis readiness | Healthy when Redis is not configured | Healthy when not configured | Ping-based; unhealthy when unreachable, degraded above 500 ms |
| Hangfire readiness | Healthy when no SQL connection is configured | — | Checks SQL storage; degraded when more than 100 jobs have failed |
| CORS | Empty `AllowedOrigins` is tolerated (`RequireConfiguredOrigins` defaults false) | Tolerated | `RequireConfiguredOrigins` defaults true; startup fails when no origins are configured |
| CSP headers | Not emitted | Not enforced | Config-driven `connect-src` required; missing sources fail startup |
| Swagger | Enabled | Disabled | Disabled |
| Startup migration / seeding | Only when `SeedOnStartup=true` | Skipped | **Skipped** — apply `docs/sql/fmc-migrations.sql` as a release step |
| Maintenance-state recovery from audit log | Runs | Skipped | Runs |

Development and contract-test environments deliberately skip Redis/Hangfire readiness failures: the corresponding checks return Healthy when their connection string is absent. Production does not skip them.

## Health endpoints (API)

| Endpoint | Tags | Checks |
| --- | --- | --- |
| `/health/live` | `live` | `self` — process is up |
| `/health/ready` | `ready` | `self`, `database`, `redis` (tag `cache`), `hangfire` (tag `jobs`) — external dependencies reachable |
| `/health` | `ready` | Backwards-compatible alias of `/health/ready` |

Responses are JSON with `status` plus per-check `name`, `status` and `description`. Use `/health/live` for restart probes and `/health/ready` for traffic/load-balancer probes. See `docs/RUNBOOK.md` for triage.

## Future cloud target (not implemented)

There is **no cloud target yet**. Recommended target: **Azure App Service + Azure SQL + Azure Cache for Redis**, deployed with OIDC federated credentials and secrets in Key Vault or GitHub Environments. A **GCP Cloud Run** alternative (Cloud Run + Cloud SQL + Memorystore) is a valid conceptual substitute. All cloud-specific configuration remains a decision, not an implemented deployment.
