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

## 2026-12-04 — Task H: Impeccable audit of login and forgot-password pages

- **Changed files:** `docs/DEVLOG.md` (this entry); generated report `.impeccable/audit/2026-12-04T06-24-50Z__omponents-pages-auth-forgotpassword-razor-8a59b74a.md`. No page, CSS or component files changed — audit only. `CODE_MAP.md` A§6 needs no update.
- **Details:** ran `impeccable context` and the `audit` playbook over `Login.razor(.css)` and `ForgotPassword.razor(.css)`. The bundled detector returned 0 primary findings and 19 advisory design-system findings (18 off-palette colors, one off-scale `14px` radius). Rendered both pages from a local dev UI (`http://127.0.0.1:5199`) at 1000x700, 1440x900 and 390x844 in light and dark themes; ran Lighthouse (a11y 0.94) and captured screenshots.
- **Verification:** Audit Health Score **9/20 (Poor)** — A11y 2, Perf 2, Theming 1, Responsive 3, Implementation Integrity 1; 0 P0 / 5 P1 / 10 P2 / 3 P3. Render-verified findings include: `Color.Secondary` text computes to `#CE93D8` on white = 2.39:1 (Lighthouse `color-contrast` failure); no `<main>` landmark; empty submit sets `aria-invalid` but no `aria-describedby`; ForgotPassword logo/adornments lack accessible names; link inline colors are overridden by MudBlazor; card is a generic solid white elevation-4 panel with Roboto heading and `backdrop-filter: none`. Report saved to `.impeccable/audit/` (temp report and meta files deleted).
- **Decisions/open items:** no fixes applied this task; recommended order is `/impeccable harden` → `colorize` → `clarify` → `bolder` → `optimize` → `adapt` → `typeset` → `distill` → `polish`. The configured API (`172.31.0.152:7027`) was unreachable during capture, so maintenance, rate-limit, OTP-sent and error-alert states were assessed from source, not rendered. Dev server was stopped after capture and the test browser theme preference restored to light.
- **Commit message:**
  ```
  docs: audit login and forgot-password UI (no code changes)

  - record Impeccable audit score 9/20 with 5 P1, 10 P2, 3 P3 findings
  - verify contrast, landmarks, aria wiring and 390px/desktop layouts in browser
  - save full audit report under .impeccable/audit/
  ```

## 2026-12-04 — Task I: Harden + colorize auth pages (P1 audit fixes)

- **Changed files:** `FMC/FMC/Components/Pages/Auth/Login.razor` + `Login.razor.css`; `FMC/FMC/Components/Pages/Auth/ForgotPassword.razor` + `ForgotPassword.razor.css`; `FMC/FMC/Services/Api/AuthService.cs`; `CODE_MAP.md` (§5 rate-limiting row and §6 Login/Forgot Password inventory); `docs/DEVLOG.md` (this entry).
- **Details:** added `role=alert`/`role=status` live regions for errors, rate limits and OTP-sent; sr-only `ValidationSummary` plus `HelperId` descriptions on all inputs; dynamic Show/Hide password labels, named logo, and a named Resend Code button replacing the countdown adornment; focus moves to the OTP field on step change; password minimum shown from the documented server rule; removed all client-side `Console.WriteLine` calls carrying identifiers, user IDs, emails or response bodies; replaced off-palette literals with `--mud-palette-*` tokens and `color-mix()` tints, removed gold outside nav, dropped the `prefers-color-scheme` override in favour of the app's `html.dark` theme, and replaced emoji maintenance icons with Mud icons.
- **Verification:** `dotnet build FMC.slnx --no-restore` 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build --filter "Category!=Integration"` 55 passed / 0 failed; `git diff --check` clean. Browser-verified at 1440×900 and 390×844 in both themes: helper text 5.74:1 light / 6.22:1 dark, error alert 15.93:1 light / 12.63:1 dark, validation messages announced via `role=alert`, `aria-describedby` present on all auth inputs, no console errors. Impeccable detector returned 0 findings for both source files and both URLs at 390×844. Dev server stopped after capture.
- **Decisions/open items:** kept the audit report and audit DEVLOG entry from Task H. API was unreachable, so rate-limit, maintenance and OTP-sent states were source-reviewed rather than rendered. Deliberately deferred to later passes: recovery-code vocabulary unification, Glass Vault restyle, preloader/asset perf, `<main>` landmark, global reduced-motion kill, touch-target sizing, emoji-free maintenance copy is done but the footer timestamp is still not mono.
- **Commit message:**
  ```
  fix(auth): harden and tokenize login and recovery UI

  - announce errors, validation and rate limits; wire input descriptions
  - name all icon controls, move focus to OTP step, show password rule
  - stop logging identifiers and response bodies to the browser console
  - replace off-palette literals with Mud tokens and theme-scoped tints
  - update CODE_MAP inventory for the new auth regions and controls
  ```

## 2026-12-04 — Task J: Redesign auth pages in the Glass Vault world

- **Changed files:** `FMC/FMC/Components/Layout/AuthShell.razor` + `AuthShell.razor.css` (new shared frame); `FMC/FMC/Components/Pages/Auth/Login.razor` + `.css`; `FMC/FMC/Components/Pages/Auth/ForgotPassword.razor` + `.css`; `CODE_MAP.md` (§6 Auth Shell row and auth page rows); `docs/DEVLOG.md` (this entry).
- **Details:** replaced the centered MudCard starter with a two-column auth frame — left brand panel carries the NLK logo, "Money moves only through governed workflows" in Outfit, three governed-access principles with Mud icons and a mono footer; right action panel is a blurred, translucent Glass Vault surface with a 2px indigo rule, Outfit heading, Roboto subline and indigo/audit-blue primary CTA. The recovery page uses the same frame with a mono `STEP 1 OF 2` / `STEP 2 OF 2` indicator. Unified the recovery vocabulary to "recovery code" and the login action to "Sign in"; text-secondary links and accessible dark-theme button text were corrected. Mobile collapses to one column with a compact brand header.
- **Verification:** build to a temp output path (`-p:OutputPath=...`) 0 warnings / 0 errors because Visual Studio holds the normal bin DLLs; `dotnet test FMC.slnx --no-build --filter "Category!=Integration"` 55 passed / 0 failed; `git diff --check` clean; Impeccable detector 0 findings for the three source files and both URLs at 390×844 after fixing the kicker-above-heading, undersized step label and straggler paragraphs. Browser-verified at 1000×800 light/dark and 390×844: no horizontal overflow, panel `backdrop-filter: blur(18px)`, radius 20px, Outfit headings, primary `#3f51b5` / `#90CAF9` button with `#ffffff` / `#121212` text.
- **Decisions/open items:** the API was unreachable and VS had the UI running, so verification used a separate temp build at `http://127.0.0.1:5199` with the API URL supplied via env var; that server was stopped. The global preloader still ghosts over the form for ~1.4 s on first load (noted in the earlier audit, deliberately deferred). The footer timestamp is still not mono.
- **Commit message:**
  ```
  feat(auth): rebuild login and recovery in the Glass Vault world

  - add shared AuthShell with governed-access brand panel and glass action panel
  - use Outfit/Roboto Mono ramp, indigo CTA and theme-aware button text
  - unify recovery vocabulary and login action label
  - update CODE_MAP inventory for the shared auth shell
  ```

## 2026-12-04 — Task K: Finish dashboard audit findings and redesign dashboard in Glass Vault

- **Changed files:** `FMC/FMC/Components/App.razor` (shared vault tokens, reduced-motion loading exception); `FMC/FMC/Components/Pages/Home.razor` + `Home.razor.css`; `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `AuditLogPanel.razor`, `PendingApprovalQueue.razor` + `.razor.css`, `FinancialVelocityChart.razor`, `OrganizationRepository.razor`, `ExecutiveAlertPanel.razor`, `WorkflowAlertPanel.razor`, `CeoAlertPanel.razor`, `PayrollSettlementPanel.razor`; `DESIGN.md` (mono frontmatter token); `CODE_MAP.md` (§6 Home and Dashboard inventory rows); `docs/DEVLOG.md` (this entry).
- **Details:** the Dec 3 dashboard audit report was stale — 4 of its 8 findings were already fixed in `a95eb48`. Applied the 4 that remained: stopped keydown bubbling from nested action buttons in the pending-transaction card, changed card wrappers from `role="button"` to `role="group"` to remove nested-interactive ARIA violations, renamed the Details control to "Open forensic event detail" with Escape dismissal preserved, and raised 44px target sizes for alert actions with lowercase `aria-label` on all previously unnamed `MudIconButton`s. Redesigned the visible dashboard surfaces: Outfit hero/heading with Roboto Mono `FMC · GOVERNED OPERATIONS` meta, translucent blurred KPI/main/audit/alert panels at 20px radius with the ambient-low shadow, tinted status actions instead of off-palette gradients, tokenized forensic tooltip/badges/chart series, corrected `.mud-dark` selectors to `html.dark`, replaced JetBrains Mono with Roboto Mono, and removed bounce easing.
- **Verification:** build to a temp output path (`-p:OutputPath=...`) 0 warnings / 0 errors after switching MudBlazor icon labels to lowercase `aria-label`; `dotnet test FMC.slnx --no-build --filter "Category!=Integration"` 55 passed / 0 failed (2 API, 10 component, 31 unit, 12 integration-not-filtered); Impeccable detector 0 findings on `/login` at 5199 and only the 4 known `side-tab` advisories in source (the pinned ledger bars from DESIGN.md) after adding the mono token; browser check at `/login` showed no console errors, vault tokens present (`--fmc-vault-radius: 20px`, blur 18px), 20px/18px auth panel, no horizontal overflow. Temp server stopped after capture.
- **Decisions/open items:** the authenticated dashboard itself could not be rendered for a screenshot because the API was unreachable and no session cookie was available; verification is build/test/detector plus loaded-CSS inspection. The 4 `side-tab` detector findings remain as known false positives on the pinned 3–4px ledger bar. Visual Studio still serves its old build until restarted. The global preloader ghosting and non-mono maintenance footer timestamp from the auth audit remain deferred.
- **Commit message:**
  ```
  feat(dashboard): redesign dashboard in Glass Vault and finish audit fixes

  - apply remaining audit findings: card semantics, alert targets, aria labels, detail copy
  - restyle Home and dashboard panels as translucent blurred Glass Vault surfaces
  - tokenize status colors, chart series, tooltips and badges; remove bounce easing
  - add shared vault tokens and reduced-motion loading feedback in App.razor
  - declare Roboto Mono in DESIGN.md and update CODE_MAP dashboard inventory
  ```
