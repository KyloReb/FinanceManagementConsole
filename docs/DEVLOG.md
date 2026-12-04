# FMC Development Log

One section per task/day. The `Commit message:` block is ready to paste into `git commit`.

## 2026-12-04 — Task A: Restore LAN/cross-device access

- **Changed files (all gitignored local config):**
  - `FMC.Api/appsettings.json` — `CorsSettings:AllowedOrigins` now includes `http://172.31.0.152:7031`, `http://172.31.0.152:7032`, `https://172.31.0.152:7031` (plus localhost entries).
  - `FMC/FMC/FMC/appsettings.Development.json` — `ApiSettings:BaseUrl = http://172.31.0.152:7027/`.
  - `FMC/FMC/FMC/appsettings.json` — `ApiSettings:BaseUrl = http://172.31.0.152:7027/`.
  - `FMC/FMC/FMC.Client/wwwroot/appsettings.json` — `ApiSettings:BaseUrl = http://172.31.0.152:7027/`.
- **Actions:** API restarted on all interfaces with `dotnet run --project FMC.Api --no-launch-profile --urls "http://0.0.0.0:7026;http://0.0.0.0:7027"`; UI restarted with `--urls "https://0.0.0.0:7031;http://0.0.0.0:7032"` so it picks up the new base URL.
- **Verification:** listeners on `0.0.0.0:7026/7027/7031/7032`; `http://172.31.0.152:7032/` → 200; `/health/live` → 200 Healthy; Windows Firewall inbound rules `FMC API 7027` and `FMC Frontend 7032` enabled for TCP.
- **Decisions/open items:** LAN IP is `172.31.0.152`; no CSP change because the UI runs in Development (only Blazor's default headers); use the HTTP UI origin to avoid mixed-content blocking; port 7026 is now HTTP per the requested `--urls`.
- **Commit message:** No commit needed — only gitignored local config was changed.

## 2026-12-04 — Task B: Redis Unhealthy incident triage

- **Changed files:** none.
- **Diagnosis:** the incident `CRITICAL INFRASTRUCTURE DEGRADATION: One or more core systems are offline. (11:39 am)` with `redis 3031ms Unhealthy` comes from `Infrastructure Health Pulse` (`FMC/FMC/Components/Admin/SystemHealthPanel.razor` lines 19, 101–111). The `3031ms` is the health-check execution duration from `SystemHealthService.cs` lines 45–51, not ping RTT. `Unhealthy` means `ConnectionStrings:RedisConnection` is configured but the connection failed within the 3-second cap (`RedisHealthCheck.cs`, registered in `FMC.Api/Program.cs` line 308, tags `ready`/`cache`).
- **Verification:** `ConnectionStrings:RedisConnection = localhost:6379` (no env override); `Test-NetConnection localhost -Port 6379` → `TcpTestSucceeded=False`; no listener on 6379; `redis-cli` not installed. Live `/health/ready` → 503 with `redis: Unhealthy ("Redis is unreachable")` while `self`, `database`, `hangfire` are Healthy.
- **Decisions/open items:** Proposed fix (not applied): clear/remove `RedisConnection` in gitignored `FMC.Api/appsettings.json` so the check reports `Healthy ("Redis is not configured…")` and Development uses memory cache; alternatively install/start Redis on `localhost:6379` if required. No code change was made to skip the check in Development (needs explicit approval). Alerting still needs a real monitoring target; `docs/RUNBOOK.md` covers triage only.
- **Commit message:** No commit needed — diagnosis only.

## 2026-12-04 — Task C: Eliminate the 42 NuGet audit warnings + persistent DEVLOG

- **Changed files (tracked):**
  - `FMC.Api/FMC.Api.csproj` — all `Microsoft.AspNetCore.*`/EF refs → 10.0.15; `Swashbuckle.AspNetCore` 10.1.5 → 10.3.1.
  - `FMC.Application/FMC.Application.csproj`, `FMC.Benchmarks/FMC.Benchmarks.csproj`, `FMC.Tests.Api/FMC.Tests.Api.csproj`, `FMC.Tests.Unit/FMC.Tests.Unit.csproj`, `TestApp/TestApp.csproj` — 10.0.5 → 10.0.15.
  - `FMC.Infrastructure/FMC.Infrastructure.csproj` — 10.0.5 → 10.0.15; `MailKit` 4.16.0 → 4.18.2.
  - `FMC/FMC.Client/FMC.Client.csproj` — WebAssembly 10.0.5 → 10.0.15.
  - `FMC/FMC/FMC/FMC.csproj` — WebAssembly.Server/JwtBearer 10.0.5 → 10.0.15; `MailKit` → 4.18.2.
  - `FMC.Infrastructure/Authentication/IdentityService.cs` — null guards on `request.NewPassword` before `ResetPasswordAsync` (two call sites).
  - `FMC/FMC/FMC/Components/Layout/MainLayout.razor` — `AriaLabel` → `aria-label` on two `MudIconButton`s.
  - `docs/DEVLOG.md` — new file (this log).
- **Changed file (outside repo, with explicit approval):** `C:\Users\Administrator\.claude\CLAUDE.md` — standing rule to append to `docs/DEVLOG.md` after every task in this repo, so the habit survives new sessions.
- **Verification:**
  - `dotnet list FMC.slnx package --vulnerable --include-transitive` → all 11 projects report **no vulnerable packages**.
  - `dotnet build FMC.slnx -c Release -v q` → **Build succeeded, 0 warnings, 0 errors** (42 NU1902/NU1903 gone; 3 latent CS8604/MUD0002 warnings surfaced by the full rebuild were also fixed).
  - `dotnet test FMC.slnx --no-build -c Release --verbosity minimal` → **55 passed, 7 skipped, 0 failed**.
  - `git diff --check` → no errors (only pre-existing CRLF warnings).
  - Dev servers restarted after the package changes: listeners on `0.0.0.0:7026/7027/7031/7032`; UI `http://172.31.0.152:7032/` → 200; `/health/live` → 200.
- **Decisions/open items:** no `NuGetAudit=false` or `NoWarn` suppression was used. Local/CI runtime is still **10.0.12**; a patched **.NET 10.0.15+ SDK/runtime** must be installed locally and on CI/deploy agents (package bumps clear audit warnings but framework-dependent apps still run on the old runtime). Redis fix from Task B remains unapplied pending approval. `FMC.Tests.E2E` was not restored.
- **Commit message:**
  ```
  chore: remediate NuGet audit warnings and add daily task log

  - upgrade Microsoft.AspNetCore.*/EF/JwtBearer 10.0.5 -> 10.0.15 across solution
  - bump Swashbuckle.AspNetCore to 10.3.1 to resolve Microsoft.OpenApi advisory
  - bump MailKit to 4.18.2 to pull patched System.Security.Cryptography.Pkcs
  - guard null new passwords and fix MudBlazor aria-label attributes
  - add docs/DEVLOG.md for per-task summaries and commit-message blocks

  Verification: 0 build warnings, 0 vulnerable packages, 55 tests passed / 7 skipped
  ```

## 2026-12-04 — Task D: Rename AI map to CODE_MAP.md + page/component inventory

- **Changed files:** `CODE_MAP.md` (renamed from the gitignored local `AI_MAP.md`, now a new untracked repo-root file); `C:\Users\Administrator\.claude\CLAUDE.md` (fast-lookup pointer and CODE_MAP sync rule); `docs/DEVLOG.md` (this entry).
- **Details:** refreshed the map title/usage note, corrected MudBlazor 7 → 9.2.0 and the OpenTelemetry claim, expanded §3 to all current `@page` routes, and added §6 Page/Component Inventory (page → cards/sections → dialogs) plus a dialog/modal file index. §6 paths are relative to `FMC/FMC/Components/`.
- **Verification:** `grep CODE_MAP.md` for `SystemHealthPanel` and `PendingDetailDialog` resolves directly to their §6 entries; no `AI_MAP` references remain except the stale ignore rule in `.gitignore`; `git diff --check` → no errors.
- **Decisions/open items:** one map at repo root (no second `docs/CODE_MAP.md`); CLAUDE.md directs future sessions to grep it before broad source scans; DEVLOG rule now requires updating §6 when a page/modal/card changes. Line numbers are snapshots and should be confirmed with a targeted read before editing.
- **Commit message:**
  ```
  docs: add code map with page/component inventory

  - rename local AI_MAP.md to repo-root CODE_MAP.md
  - refresh MudBlazor version and OpenTelemetry note
  - expand route table to all current @page routes
  - add page -> cards/dialogs inventory and dialog file index
  - point CLAUDE.md at CODE_MAP.md for fast location lookups
  ```

## 2026-12-04 — Task E: Port-conflict diagnosis and LAN-only decision

- **Changed files:** none.
- **Issue:** launching from Visual Studio threw `System.IO.IOException` / `AddressInUseException` binding `https://0.0.0.0:7031`. Root cause is not code: the detached dev servers started earlier still own the ports — UI PID 14056 (launcher 13764), API PID 22832 (launcher 11832).
- **Verification (read-only):** listeners on `0.0.0.0:7026/7027/7031/7032`; firewall inbound Allow rules enabled for 7026, 7027, 7032; `http://172.31.0.152:7032/` → 200; `http://172.31.0.152:7027/health/live` → 200.
- **Decisions/open items:** keep the LAN-only setup — do not stop the detached servers and do not edit the tracked API launch profile. Phone on the same Wi-Fi uses `http://172.31.0.152:7032`; API health at `http://172.31.0.152:7027/health/live`. Avoid the HTTPS UI (`7031`) because of the untrusted dev cert and mixed-content blocking. Off-Wi-Fi testing (VPN/tunnel/deploy) is deferred. If VS debugging is needed later, stop the detached servers first; note that the VS API launch profile binds localhost only, so phone-side API calls would fail unless it is changed to bind `0.0.0.0`.
- **Commit message:** No commit needed — no files changed.

## 2026-12-04 — Task F: Fix VS port conflict while keeping phone access

- **Changed files:** `FMC.Api/Properties/launchSettings.json` (tracked) — `applicationUrl` changed from `https://localhost:7026;http://localhost:7027` to `http://0.0.0.0:7026;http://0.0.0.0:7027`; `docs/DEVLOG.md` (this entry).
- **Actions:** stopped the detached UI (`FMC.exe` PID 14056, launcher 13764) and API (`FMC.Api.exe` PID 22832, launcher 11832) that were holding the ports.
- **Verification:** after stopping, no process listens on 7026/7027/7031/7032, so Visual Studio can bind them. The UI launch profile already binds `https://0.0.0.0:7031;http://0.0.0.0:7032`; firewall inbound Allow rules exist for 7026/7027/7032. JSON syntax of the edited launchSettings was confirmed valid.
- **Decisions/open items:** port 7026 changed from HTTPS to HTTP to match the earlier `--urls "http://0.0.0.0:7026;http://0.0.0.0:7027"` command and avoid dev-cert issues; the phone uses `http://172.31.0.152:7032` and API health `http://172.31.0.152:7027/health/live`. No secrets are in the tracked launch profile. VS was not started by this task; the user can now launch both projects.
- **Commit message:**
  ```
  fix: let VS run API on all interfaces for LAN device testing

  - bind API launch profile to http://0.0.0.0:7026 and http://0.0.0.0:7027
  - stop detached dev servers that blocked VS ports
  - keep phone access at http://172.31.0.152:7032
  ```

## 2026-12-04 — Task G: Production readiness hardening + consolidated commit

- **Changed files (tracked, 22):** `.github/workflows/ci.yml`; `.gitignore`; `FMC.Api/Program.cs` and `FMC.Api/FMC.Api.csproj`; `FMC.Api/Properties/launchSettings.json`; `FMC.Application/FMC.Application.csproj`; `FMC.Infrastructure/Authentication/IdentityService.cs` and `FMC.Infrastructure/FMC.Infrastructure.csproj`; `FMC.Benchmarks/{FMC.Benchmarks.csproj,FinanceBenchmarks.cs,Program.cs}`; `FMC.Tests.Integration/{FMC.Tests.Integration.csproj,FinanceServiceTests.cs,TestDatabaseFixture.cs}` plus deleted `UnitTest1.cs`; `FMC.slnx`; `FMC/FMC.Client/FMC.Client.csproj`; `FMC/FMC/Authentication/AuthenticationHeaderHandler.cs`; `FMC/FMC/Components/Layout/MainLayout.razor`; `FMC/FMC/FMC.csproj`; `FMC/FMC/Program.cs`; `TestApp/TestApp.csproj`.
- **Changed files (new):** API/UI `Dockerfile`s, `.dockerignore`, placeholder `appsettings.Production.json`/`appsettings.Test.json` for API and UI, `FMC.Api/Filters/SuperAdminDashboardAuthorizationFilter.cs`, `FMC.Infrastructure/Diagnostics/{RedisHealthCheck.cs,HangfireHealthCheck.cs}`; test projects `FMC.Tests.Unit/`, `FMC.Tests.Component/`, `FMC.Tests.Api/`, `FMC.Tests.E2E/`, and integration additions `IntegrationFactAttribute.cs`, `OrganizationNotificationHandlerTests.cs`, `TenantIsolationTests.cs`; workflows `deploy-prod.yml`, `deploy-test.yml`, `load-tests.yml`, `rollback.yml`, `security.yml`; `load/{README.md,k6-smoke.js}`, `start-local-dev.ps1`; docs `DEPLOYMENT.md`, `ENVIRONMENTS.md`, `RUNBOOK.md`, `SECRETS.md`, `TEST_STRATEGY.md`, `sql/fmc-migrations.sql`, plus repo-root `CODE_MAP.md`, `PRODUCT.md`, `DESIGN.md`; agent tooling under `.github/{agents,skills,hooks}/`, `.opencode/`, `.impeccable/`.
- **Details:** API adds OpenTelemetry tracing/metrics (OTLP when configured, opt-in console), structured JSON logs outside Development, correlation-ID middleware, config-driven CORS that fails fast, JWT lifetime/key/clock-skew hardening with token debug logging removed, `/health/live` vs `/health/ready` (DB, Redis, Hangfire) with JSON response, SuperAdmin authorization on the Hangfire dashboard, and seeding gated behind Development + `SeedOnStartup=true`. UI removes API port probing, requires `ApiSettings:BaseUrl`, makes CSP connect sources configurable, and reads `JwtSettings:Key`. Package bumps clear the NuGet audit warnings (see Task C). New placeholder config templates contain no secrets — all real values come from environment variables.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal` → **Build succeeded, 0 warnings, 0 errors**; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → **55 passed, 0 failed** (Unit 31, API 12, Component 10, Integration 2). Reviewed all new `appsettings.*.json` and deploy workflows — placeholders only, no secrets. `CODE_MAP.md` §6 needs no change: the only UI component touched is the `MainLayout` layout (`AriaLabel` → `aria-label`), not a page/modal/card.
- **Decisions/open items:** deploy/rollback/migration workflows are explicit placeholders that fail closed until a cloud target and secrets are configured (see `docs/DEPLOYMENT.md`); gitleaks and ZAP scans are opt-in via repository variables; `FMC.Tests.E2E` is not in `FMC.slnx` and needs a running app; local runtime is .NET 10.0.12 while patched 10.0.15+ is required on CI/deploy agents; Redis is not installed locally so `/health/ready` will report Redis unhealthy until configured. `docs/sql/fmc-migrations.sql` has not been applied to any database.
- **Commit message:**
  ```
  chore: production-readiness hardening, observability and deploy scaffolding

  - API: OpenTelemetry traces/metrics (OTLP or opt-in console), JSON console logs, correlation-ID middleware
  - API: split /health/live and /health/ready with DB/Redis/Hangfire checks and JSON response; SuperAdmin-only Hangfire dashboard
  - Security: fail-fast CORS origins, JWT lifetime/key/clock skew, remove token debug logging, config-driven CSP, no port probing, opt-in dev seeding
  - NuGet: bump Microsoft.AspNetCore.*/EF/JwtBearer to 10.0.15, Swashbuckle to 10.3.1, MailKit to 4.18.2
  - Tests: add unit, component, API-contract and E2E suites plus expanded integration coverage; remove placeholder UnitTest1
  - Deploy: add API/UI Dockerfiles, placeholder Production/Test config templates, CI/security/load/deploy/rollback workflows and k6 load script
  - Docs: add CODE_MAP, PRODUCT, DESIGN and deployment/runbook/environment/secrets/test-strategy guides

  Verification: build 0 warnings/0 errors; 55 tests passed, 0 failed (Category!=Integration)
  ```
