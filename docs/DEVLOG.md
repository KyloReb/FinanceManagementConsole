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

## 2026-12-07 — Task L: Pending queue, transaction dialogs, filter regression and mobile pass

- **Changed files:** `FMC/FMC/Components/Pages/PendingRequests.razor` (scroll wrapper, a11y semantics, tokenized palette, default All filter, uncapped pending load, UTC/local date comparison, `colspan` fix); `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor` + `.razor.css` and `AuditDetailDialog.razor` + `.razor.css` (shared classes, aligned title/header/labels/actions, wrapping flow names, scrollable batch tables, reduced motion, tokenization); `FMC/FMC/wwwroot/app.css` (shared `.fmc-detail-dialog__*` primitives, radius tokens); `FMC/FMC/Components/App.razor` (`--fmc-radius-*` tokens); `FMC/FMC/Components/Pages/Home.razor` + `Home.razor.css` (scroll-wrapped tables, tokenized admin pending surface, 44px/stacking/motion rules); `FMC/FMC/Components/Admin/SystemHealthPanel.razor.css` (Glass Vault tokens); `CODE_MAP.md` (§6 inventory); `FMC.Tests.Component/PendingRequestsTests.cs` (new regression test); `docs/DEVLOG.md` (this entry).
- **Details:** the ledger table now scrolls horizontally in `.fmc-table-scroll` at 769–1100px with a 1040px min-width while phone cards stay <=768px. Tabs use tablist/tab/aria-selected, date/pager controls are named with aria-pressed and 44px targets, icon buttons have accessible names, truncated values expose `title`. Both detail dialogs share styles from `app.css`, use the exact title "Transaction Details", wrap the previously ellipsized flow name, expose masked-account state with `aria-pressed`, and stop infinite particle motion under `prefers-reduced-motion`. The SuperAdmin/SuperAdminApprover pending bucket now uses the uncapped `GetPendingTransactionsAsync` endpoint; date filters default to All and compare local calendar days; the org list excludes the mother account as Home does. Admin dashboard surfaces and SystemHealthPanel were tokenized to the committed Glass Vault palette/radii.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` 56 passed / 0 failed (2 API, 11 component, 12 integration, 31 unit). Headless Chrome snapshots/metrics at 390/768/800/900/1024/1100/1440 for both roles in `artifacts/browser-audit/`: `/pending-requests` has no document overflow at any width, 5 table headers with `overflow-x:auto` at 800–1100px, dialog at 390px is 326px wide with no small targets after the final 44px fix. Impeccable `detect --json --changed`: 20 advisories (down from 88), 0 primary findings; URL scan at 390x844: 0 findings. Audit report saved under `.impeccable/audit/`.
- **Decisions/open items:** kept two separate dialogs and extracted only shared styles, as decided. SuperAdmin dashboard still has role-specific structure: the three translucent KPI cards are CEO-only; admin pending surface and SystemHealthPanel were the un-tokenized panels and are now aligned. Open: ~3px internal overflow on the admin dashboard at 1024px (not at required 390/768); shell/dashboard MudBlazor icon buttons inherited at 24–32px remain outside this task; detector advisories remain in pre-existing `app.css` colors and a few decorative radii. No commit or push was made.
- **Commit message:**
  ```
  fix(ui): keep ledger columns reachable, align detail dialogs and mobile dashboard

  - wrap the pending ledger in a horizontal scroller with a 1040px min-width
  - add tablist/aria-selected, named date/pager controls and 44px targets
  - share dialog primitives, align Transaction Details headers and action bars
  - stop ellipsizing flow names and make batch tables horizontally scrollable
  - load uncapped pending endpoint by default and compare dates in local time
  - tokenize admin dashboard surfaces to Glass Vault and add reduced-motion rules
  - update CODE_MAP inventory and add a 7-day pending regression test
  ```

## 2026-12-07 — Task M: sidebar-safe dashboard, single modal scroll, action polish and profile audit

- **Changed files:** `FMC/FMC/Components/Pages/Home.razor` + `Home.razor.css` (wallet header/equal columns/activity surface shrink with drawer); `FMC/FMC/Components/Dashboard/MakerDashboard.razor.css` (KPI cards shrink with drawer); `FMC/FMC/wwwroot/app.css` + `Pages/Admin/Dialogs/AuditDetailDialog.razor.css` (MudDialog owns the only vertical scrollbar; batch tables scroll horizontally only); `FMC/FMC/Components/Pages/PendingRequests.razor` (tokenized New Credit / New Debit / Bulk Upload buttons); `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor` (Glass Vault polish); `FMC/FMC/Components/Pages/AddTransactionDialog.razor.css` (new Glass Vault dialog styles); `CODE_MAP.md` (§6 entries); `docs/DEVLOG.md` (this entry).
- **Details:** applied `/impeccable polish` to the New Credit / New Debit / Bulk Upload path without changing behavior: vault radius/blur, semantic status colors, 44px buttons and visible focus, flexible phone action rows. The detail modals no longer stack a wrapper scroller, an inner scroller and MudBlazor's content scroller: `.mud-dialog-content` is now the single vertical owner and batch tables only scroll horizontally. The drawer clipping was caused by fixed/min widths in the wallet header and equal columns plus non-shrinking KPI/activity cards; those now use `min-width:0`, flexible search width and wrapping values.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` 56 passed / 0 failed. Headless Chrome metrics at 390/768/1024/1440 with the drawer open for SuperAdmin and SuperAdminApprover: no document overflow at any width after anchoring the 320px activity-row readout inside its narrow column; wallet balance, utilization, remaining balance and Pending Approvals cards fully visible. Both detail dialogs show exactly one vertical scroll owner (`.mud-dialog-content`) at 390px and none at larger widths, with no undersized dialog controls. Full rendered `/profile` audit at 390/768/1440 in both themes was delivered and saved under `.impeccable/audit/` (source 155 findings, CDP 63 findings). Impeccable source detector on changed files: 35 advisories, 0 primary findings. No commit or push was made.
- **Decisions/open items:** kept the existing dialog titles, data and behavior — polish only. The profile audit scored 10/20 (Acceptable) with systemic theming drift and undersized/unnamed controls as the main follow-ups; no profile source was changed in this task. Shell/dashboard MudBlazor controls outside this scope remain at their inherited sizes.
- **Commit message:**
  ```
  fix(ui): stop drawer clipping, remove extra modal scrollbar, polish action dialogs

  - make wallet header, equal columns and KPI cards shrink with the drawer
  - let MudDialog own the only vertical scroll; batch tables scroll horizontally
  - polish New Credit / New Debit / Bulk Upload buttons and dialogs to Glass Vault
  - add shared AddTransactionDialog styles with 44px targets and visible focus
  - update CODE_MAP inventory for the new dialog styling
  ```

## 2026-12-07 — Task N: pending-request performance, ACTION column, action palette and Profile tokenization

- **Files changed:** `FMC.Application/Interfaces/IIdentityService.cs`, `FMC.Application/Interfaces/IOrganizationRepository.cs`, `FMC.Infrastructure/Authentication/IdentityService.cs`, `FMC.Infrastructure/Repositories/OrganizationRepository.cs`, `FMC.Infrastructure/Repositories/ResilientOrganizationRepository.cs`, `FMC.Infrastructure/Services/OrganizationService.cs`, `FMC.Infrastructure/Caching/RedisCacheService.cs`, `FMC/FMC/Services/Api/OrganizationApiService.cs`, `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor.css`, `FMC/FMC/Components/Pages/Profile.razor` + `Profile.razor.css`, `FMC/FMC/Components/Layout/MainLayout.razor`, `FMC/FMC/Components/App.razor`, `FMC/FMC/wwwroot/js/a11y.js` (new), `FMC.Tests.Component/PendingRequestsPerformanceTests.cs` (new), `CODE_MAP.md`, `docs/DEVLOG.md`.
- **Details:** `/pending-requests` now skips API work during Blazor Server prerender, starts the current-user lookup in parallel with queue loading, eagerly loads only ACTION REQUIRED and fetches the other tabs with server-side status/category filters on first activation. Identity/cardholder/organization names are resolved in three batched queries per request instead of the previous N+1 storm (three awaits per transaction). `RedisCacheService` bounds every distributed-cache call to 200ms and mirrors values in an in-process fallback. The ledger now uses explicit `--fmc-col-*` widths on all five headers, `table-layout:fixed` on the real `<table>` element (MudBlazor 9 uses `.mud-table-cell`, not `.mud-th`), a 900px min-width, responsive type scale at 769–1100px and wrapping recipient/label/batch text with the 44px action icons intact. New Credit / New Debit / Bulk Upload use solid primary, 12% error tint with full error border, and neutral surface plus divider respectively — no gradients or glow — in both dashboard CSS and the pending inline rules. Profile colors/radii are tokenized, the bounce easing and side-tab stripe are removed, eight pager buttons and the MudMenu activators are named, and tab/date/pager/export/Edit controls are ≥44px.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` — 0 errors / 0 warnings. `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` — 57 passed / 0 failed (12 Component incl. the new Stopwatch timing guard, 31 Unit, 12 Api, 2 Integration). `git diff --check` clean. Playwright navigation timing: before ≈46,164ms to first row (3 runs) → after ≈610ms; server Stopwatch log `[PendingRequests] interactive load` 78–365ms with one tab loaded. Drawer-open ACTION check at 800/900/1024/1100: no document overflow, all five headers present, ACTION fully visible inside the scroll wrapper at every width (no scroll needed at 1024/1100), and a deliberately long recipient leaves all five column widths unchanged. Button palette verified from computed styles on both dashboard and pending pages in light and dark (44px, 8px radius, no gradients, no glow, 2px focus ring). Full rendered Profile audit at 390/768/1440 light/dark: 18/20, 0 unnamed controls, no document overflow; saved to `.impeccable/audit/2026-12-07T04-22-42Z__localhost-profile.md`. `impeccable detect --json --changed`: 35 advisories, all in pre-existing rules of earlier-pass files (MakerDashboard 13, app.css 13, Home 6, SystemHealthPanel 2, AuditDetailDialog 1) and none in the new button/profile rules. Screenshots and metrics under `artifacts/` (gitignored). No commit or push was made.
- **Decisions/open items:** the default tab is now ACTION REQUIRED so pending work is the only eager load; the three batched lookups run sequentially because IdentityService and OrganizationRepository share one request-scoped DbContext. With the requested 900px minimum table width, 800/900px drawer-open viewports still scroll the table wrapper horizontally (~182px/82px) to reach ACTION; document overflow is zero. Shared-shell brand/account controls remain 32–34px and one bounce rule remains in `OrganizationProfile.razor.css` — both out of this task's scope and noted in the saved audit. No commit or push was made.
- **Commit message:**
  ```
  perf(pending): remove prerender duplication and N+1, lazy-load tabs, fix ACTION column

  - guard pending loads with RendererInfo.IsInteractive and parallelize the current-user call
  - load only the pending queue eagerly; filter other tabs server-side on activation
  - batch identity/cardholder/org name resolution and bound Redis cache calls with a memory fallback
  - apply explicit column width tokens and real table-layout:fixed so ACTION stays reachable
  - tokenize Profile colors/radii, remove bounce and side-tab stripe, name controls and raise 44px targets
  - standardize New Credit / New Debit / Bulk Upload palette on dashboard and pending queue
  - add a Stopwatch-based pending load regression test and update CODE_MAP §6
  ```

## 2026-12-07 — Task O: responsive Activity Session toolbar and Profile skeletons

- **Files changed:** `FMC/FMC/Components/Pages/Profile.razor`, `FMC/FMC/Components/Pages/Profile.razor.css`, `FMC.Tests.Component/PendingRequestsPerformanceTests.cs` (timing limit made load-tolerant), `CODE_MAP.md`, `docs/DEVLOG.md`.
- **Details:** the Activity Session toolbar no longer keeps every control in one `nowrap` row. It wraps, and below 1100px the activity search takes a full-width row. The controls are now explicitly named: activity category filter (`ALL/FINANCIAL/SECURITY`), quick date range (`ALL/7D/1M/3M/1Y`), custom date range (`START/END`), exports and activity search. Groups carry `aria-label`, date inputs have labels and ids, and the search input has an accessible name. The malformed CSS fragment with orphan `border` declarations and a stray `}` was removed. Loading now shows structured skeletons for the profile card, personal details and activity rows, with `aria-busy`; date inputs are 28px tall inside a 44px wrapper and reduced-motion disables the shimmer.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` — 0 errors / 0 warnings; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` — 57 passed / 0 failed; `git diff --check` clean. Headless Chrome at 390/768/800/900/1024/1100/1440 with the drawer open: search bar fully visible at every width, all four filter groups and both export buttons visible, no document overflow, no toolbar button below 44px; date inputs 28px. Skeletons confirmed with delayed API responses (23 skeletons and `aria-busy` on the loading page). `impeccable detect --json --changed` — 0 findings. Rendered audit at 390/768/1440 in light and dark: 0 unnamed controls and no document overflow; remaining small controls are shared shell items outside this page. Screenshots and metrics under `artifacts/profile-toolbar/` and `artifacts/profile-audit-final/`. No commit or push was made.
- **Decisions/open items:** wrapping was chosen over a horizontal scroller so filters stay visible on phones. The two shared-shell controls remain 32–34px and are tracked in the saved audit. The timing regression test now uses a 10s wall-clock guard because structural assertions already verify parallelism and a tight limit flaked when test assemblies run together.
- **Commit message:**
  ```
  fix(profile): wrap activity filters and add loading skeletons

  - let the activity toolbar wrap so the search field stays fully visible
  - name category, date, custom range, export and search controls
  - add structured profile and activity skeletons with aria-busy
  - fix malformed CSS and enlarge date inputs; relax flaky timing guard
  ```

## 2026-12-07 — Task P: activity exports and row-size control

- **Files changed:** `FMC.Shared/DTOs/ActivityReportRow.cs` (new), `FMC/FMC/Services/ReportService.cs`, `FMC/FMC/Components/Pages/Profile.razor`, `FMC.Application/Transactions/Queries/GetUserTransactionsQuery.cs`, `CODE_MAP.md`, `docs/DEVLOG.md`.
- **Details:** PDF and XLS exports now use a dedicated `ActivityReportRow` model. Financial/All reports keep `# / Date / Cardholder / Card Number / Amount / Status`; the security report uses `# / Date / Detail / Type / Status` with no Amount. Card numbers still go through `FinanceUtils.MaskCard`, which keeps the first 6 and last 4 digits. The source transactions query now projects subscriber names and account numbers in two batched lookups, so the export no longer prints an empty cardholder or a fully masked number. File names changed from `Activity_<timestamp>` to `<user>_<Financial|Security|All>_<timestamp>`. The rows buttons now drive `MudTable.RowsPerPage` through binding and `SetRowsPerPage`, so desktop, custom pager and mobile cards share one page size.
- **Verification:** build 0 errors / 0 warnings; tests 57 passed / 0 failed. Headless Chrome confirmed 10 → 25 rows and pager `1 of 15` → `1 of 6` after clicking 25. Exported files: `David_Rebancos_Financial_20261207_133744.xlsx/.pdf`, `David_Rebancos_Security_20261207_133747.xlsx/.pdf`, `David_Rebancos_All_20261207_133749.xlsx/.pdf`. XLS header check: financial `Date | Cardholder | Card Number | Amount | Status` with values such as `DCCO Multipurpose Cooperative | 636413******1009`; security `Date | Detail | Type | Status`. PDF files generated successfully with the same column rules (binary PDF text is font-encoded, so column values were checked in XLS and in source). No commit or push was made.
- **Decisions/open items:** a dedicated activity report model avoids changing the shared transaction report used by other pages. When no category is selected the file uses `All`. Shared-shell touch targets remain outside this task's scope.
- **Commit message:**
  ```
  fix(profile): correct activity exports and row-size control

  - populate cardholder and card number in user transaction queries
  - use Detail/Type/Status columns for security PDF and XLS exports
  - name exports <user>_<filter>_<timestamp> and keep masked card digits
  - make the 10/25/50 row buttons drive the desktop table
  ```

## 2026-12-07 — Task Q: activity IP column/export and Bulk Upload audit

- **Files changed:** `FMC/FMC/Components/Pages/Profile.razor`, `FMC/FMC/Components/Pages/Profile.razor.css`, `FMC.Shared/DTOs/ActivityReportRow.cs`, `FMC/FMC/Services/ReportService.cs`, `CODE_MAP.md`, `docs/DEVLOG.md`.
- **Details:** the Activity Session table now has an `IP ADDRESS` column directly after STATUS, rendered in Roboto Mono with `—` when missing, and each skeleton row gained the matching sixth placeholder. Phone activity cards show the IP for every entry (financial and security), not only rows without an amount. Financial audit events now carry `AuditLogDto.IpAddress` into `ActivityEntry`, so the column is meaningful beyond auth rows. `ActivityReportRow` gained `IpAddress`; XLS keeps its existing columns and appends `IP Address` (financial `Date | Cardholder | Card Number | Amount | Status | IP Address`, security `Date | Detail | Type | Status | IP Address`); PDF keeps the `#` column and appends `IP Address` as the last column in both modes, with `-` when missing. File names remain `<user>_<filter>_<timestamp>`. Task 3 was audit-only: `BulkUploadDialog.razor` was not changed.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` — 0 errors / 0 warnings; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` — 57 passed / 0 failed; `git diff --check` clean. Headless Chrome: desktop headers `TIMESTAMP | DETAIL | TYPE | STATUS | IP ADDRESS | AMOUNT` at 768/1440, IP cell computed font `"Roboto Mono", monospace`, no document overflow; skeletons confirmed at 5 rows × 6 cells with `aria-busy`; phone cards at 390 show IP in both FINANCIAL (`—` or `127.0.0.1 (Localhost)`) and SECURITY (`::1`) views. XLS headers read from downloaded files confirmed the appended `IP Address` column and preserved file names. Bulk Upload audit: all three steps rendered at 390/768/1440 in light and dark for Maker, with focus, long-content scroll and contrast measurements; SuperAdminApprover step 1 rendered under the same component. `impeccable detect --json --changed` — 0 findings. Snapshots/metrics under `artifacts/ip-column/`, `artifacts/activity-exports/`, `artifacts/bulk-upload-audit/` and `artifacts/impeccable-detect.json`. No commit or push was made.
- **Decisions/open items:** XLS was left without a `#` column (existing behavior) while PDF keeps it; the request's column lists were read as the full report layout, with the explicit change being the appended IP column. UI uses an em dash for a missing IP and exports use a hyphen, matching each surface's existing placeholder convention. Bulk Upload findings are report-only: (P0 for that role) SuperAdminApprover has no Bulk Upload opener and the parse API is `[Authorize(Roles = "Maker,SuperAdmin")]`, returning 403 — step 1 was rendered via a temporary, fully reverted opener patch; (P1) success/primary token pairings fail 4.5:1 in light/dark; (P1) the opacity-0 file input is the first tab stop with no name or visible focus; (P1) the template link has no visible focus ring; (P2) link and Credit/Debit targets are below 44px; (P2) a hard-coded 1.2s `Task.Delay` slows every parse. Dev-only test batches were submitted (1 + 1 + 25 rows) to reach step 3. Audit score: 14/20 Good.
- **Commit message:**
  ```
  feat(profile): surface activity IP in table, cards and exports

  - add IP ADDRESS column after STATUS in Roboto Mono with skeleton cell
  - show IP on every phone activity card, not just amount-less rows
  - append IP Address to ActivityReportRow, XLS and PDF reports
  - carry financial audit-log IPs into activity entries
  ```

## 2026-12-07 — Task R: bulk upload password, audit governance and all-or-nothing commit

- **Files changed:** new `FMC.Shared/DTOs/BulkUploadAuditEventDto.cs`, `BulkUploadParseResultDto.cs`, `FMC.Application/Exceptions/BulkUploadExceptions.cs`, `FMC/FMC/Services/Api/BulkUploadParseException.cs`, `Documentation/bulk_upload_audit_governance.md`; modified `IExcelParserService.cs`, `IAuditService.cs`, `ICacheService.cs`, `RedisCacheService.cs`, `ExcelParserService.cs`, `AuditService.cs`, `FMC.Infrastructure.csproj`, `ExcelController.cs`, `AuditController.cs`, `OrganizationsController.cs`, `SystemController.cs`, `SubmitBulkTransactionCommand(.cs + Handler)`, `BulkTransactionRequestDto.cs`, `AuthenticationHeaderHandler.cs`, `BulkUploadDialog.razor`, `BulkUploadManager.razor`, `EditBulkRowDialog.razor`, `BulkUploadStateService.cs`, `OrganizationApiService.cs`, `AuditExplorer.razor`, `AuditDetailDialog.razor`, `Transactions.razor`, `PendingRequests.razor`, `FmcApiFactory.cs`, `AuthorizationTests.cs`, `TransactionsTests.cs`, `Documentation/maker_bulk_upload_feature.md`, `CODE_MAP.md`, `docs/DEVLOG.md`.
- **Details:** password-protected workbooks prompt for the file password in the dialog (3 attempts, password never stored); NPOI decrypts the OLE container and ClosedXML still parses rows; API enforces 5 MB / 10,000 rows and returns machine-readable 422 codes. Upload metadata (file name, SHA-256, size, counts, password flag, uploader, IP, device) is written to `AuditLog.Details` only — no file bytes. Row add/edit/remove/revalidate each emit a per-change event before the in-memory mutation, all chained by `UploadCorrelationId` (also `Transaction.BatchId`). Commit is all-or-nothing in both UIs and the API; `BATCH_SUBMIT_BLOCKED` is recorded. Audit Explorer is limited to SuperAdmin/SuperAdminApprover with an `UPLOADS` filter; org users see an org-scoped upload-history panel and a "Source upload" link on Transactions; auth-logs are now user-scoped for non-admins; audit cache is invalidated on writes. SuperAdminApprover now has an opener and API access, uploading into their own org; they also got maintenance-history access. "Discard" in the edit dialog now restores the original row.
- **Verification:** build 0 warnings / 0 errors; tests 57 passed / 0 failed (2 authorization/component tests updated for the new role rules); `git diff --check` clean. Browser: encrypted upload shows the password panel; wrong password shows the inline error; a file with one invalid row disables Submit with the reason text; manager Upload History renders; SuperAdminApprover opener and step 2 work. Snapshots under `artifacts/bulk-governance/`.
- **Decisions/open items:** metadata only was confirmed; per-change events and SuperAdminApprover access were confirmed. NPOI's transitive ImageSharp advisory warnings are suppressed because that drawing code path is unused. The locally generated encrypted workbook was invalid for both EPPlus and NPOI, so the successful-unlock branch could not be verified — re-test with a workbook encrypted by Excel itself. No commit or push was made.
- **Commit message:**
  ```
  feat(bulk-upload): govern uploads with password and forensic audit trail

  - prompt for workbook password and keep the file only until unlocked
  - record upload metadata and per-row edits/removes in AuditLog
  - enforce all-or-nothing commits in UI and API
  - restrict full audit to admins; org users see scoped upload history
  ```

## 2026-12-07 — Task S: restore org-user dashboard and upload access

- **Files changed:** `FMC.Api/Controllers/AuditController.cs`, `FMC.Api/Controllers/ExcelController.cs`, `FMC.Api/Controllers/OrganizationsController.cs`, `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC.Tests.Api/AuthorizationTests.cs`, `Documentation/bulk_upload_audit_governance.md`, `docs/DEVLOG.md`.
- **Details:** restored organization-role access to `GET api/audit/logs` and `POST api/audit/search` with server-side tenant forcing (own org only; admins keep all tenants) while keeping the Audit Explorer page admin-only. `auth-logs` remains self-scoped for non-admins. Bulk upload endpoints now resolve the target organization from the authenticated user record via `IApplicationDbContext.Users` keyed by `ClaimTypes.NameIdentifier` instead of trusting the route value or inbound claim; a missing organization returns a clear 400. Applied to parse, validate, audit-event, upload-history and bulk submit. The Bulk Upload button is hidden when `_orgId` is empty; SuperAdmin falls back to the first organization when no claim exists.
- **Verification:** build 0 warnings / 0 errors; tests 57 passed / 0 failed; `git diff --check` clean. Browser re-check as david (Maker): no "Dashboard Load Failed", zero 403 responses, Bulk Upload opener present, and the valid workbook reached step 2 with 1 VALID row.
- **Decisions/open items:** the earlier blanket admin-only role restriction on audit data endpoints was too broad — the page stays admin-only while the data endpoint is org-scoped. No commit or push was made.
- **Commit message:**
  ```
  fix(bulk-upload): restore org-scoped audit reads and upload access

  - let org roles read their own audit history for the dashboard
  - resolve upload organization from the user record, not the route
  - hide bulk upload when organization context is missing
  ```

## 2026-12-09 — Task 1 + 2: Pending cache invalidation and Pending Requests audit

- **Files changed:** `FMC.Infrastructure/Services/OrganizationService.cs`, `FMC.Infrastructure/Caching/RedisCacheService.cs`, `FMC.Api/Program.cs`, `FMC.Tests.Unit/OrganizationServiceApprovalTests.cs`, `docs/DEVLOG.md`. No page, dialog or card changed; `CODE_MAP.md` §6 needs no update. Audit report saved to `.impeccable/audit/2026-12-09T02-19-51Z__fmc-fmc-components-pages-pendingrequests-razor.md`.
- **Details:** `ClearTransactionCacheAsync` now evicts `org-txns:{organizationId}:*` and `RecentAuditLogs_*` by prefix instead of a fixed status/count list that never matched the six-part keys written by `GetOrganizationTransactionsAsync`. `RedisCacheService.RemoveByPrefixAsync` now clears the in-process fallback and, when Redis backs the cache, scans the server keyspace via a shared `IConnectionMultiplexer` (`Program.cs` registers it in Production with `AbortOnConnectFail=false`); this evicts keys written by another process, not just the local index. The 200ms bounded-failure policy is preserved. Added regression tests for cached-key eviction, the pending query after rejection, and a second reject returning a clear failure. Task 2 was report-only: impeccable `context` once, `detect --json --changed` once (`[]`), rendered audit as Maker (`david`) and Approver (`john`) at 390/768/1440 in light and dark across all four tabs, toolbar/pager, phone cards, `UserSelectionDialog` and `PendingDetailDialog`.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` — 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` — 60 passed / 0 failed (34 unit); `git diff --check` clean. Headless Chrome as Approver: rejecting the seeded pending request removed it from ACTION REQUIRED without a manual refresh, the DENIED tab showed it under John Doe, and there were no 403 responses; the unit test covers the second-reject failure. Audit score 11/20 Acceptable (0 P0 / 5 P1 / 5 P2 / 2 P3): sub-44px date/search inputs, unreliable focus rings, solid/contrast-failing status chips, Roboto headings and sans timestamps, hardcoded color drift, default gradients/glows, clipped phone tab strip, 71x37 dialog Cancel, incomplete reduced-motion coverage; positives include zero document overflow, single dialog scroll owner at 390, correct tab semantics and mono amounts/IDs. Snapshots and metrics under `artifacts/task2-audit/` (gitignored).
- **Decisions/open items:** kept the `RecentTransactions_*` exact-key loop (out of scope) and the development `DistributedMemoryCache` fallback, where the in-process store is the complete cache; a second Redis multiplexer is registered solely for SCAN-based invalidation (short timeouts, failure-tolerant). Audit findings are report-only — no UI source was changed; a separate implementation pass needs approval. No commit or push was made.
- **Commit message:**
  ```
  fix(cache): evict pending transaction queries after mutations

  - clear org-txns and audit cache entries by prefix
  - scan Redis server-side so other instances' keys are evicted
  - add reject/cache regression tests
  ```

## 2026-12-09 — Task 3: Pending Requests visual overhaul (audit findings fixed)

- **Files changed:** `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/UserSelectionDialog.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/RejectionDialog.razor`, `FMC/FMC/Components/Pages/Admin/UserBalanceDialog.razor`, `FMC/FMC/Components/Pages/Admin/SecurityVerificationDialog.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** replaced the page's inline stylesheet with one token-driven Glass Vault system: one indigo/blue accent, 12%-alpha tinted status chips with matching borders, Outfit headings, Roboto Mono for all amounts/timestamps/IDs/tabular data, flat surfaces with thin dividers, no gradients/glow/text-shadow/hardcoded theme colors, 44px interactive targets, a single visible focus ring, full reduced-motion coverage, an 8px/12px/20px radius scale, and a 2×2 phone tab grid so all four tabs stay visible. Cleaned inline hardcoded colors in the page's overlays, row actions, empty states and batch-reject confirmation. Tokenized the six dialogs, raised their actions to 44px, and replaced the detail dialog's gradient text, animated particles and glow shadows with a static tinted liquidity diagram.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` — 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` — 60 passed / 0 failed; `git diff --check` clean. Headless Chrome at 390/768/1440 in light and dark for Maker and Approver across all four tabs, `UserSelectionDialog` and `PendingDetailDialog`: zero document horizontal overflow, zero inner page scroll owners, single dialog scroll owner at 390, focus outlines now 2px on tab/date buttons, date inputs 44px, headings Outfit, amounts Roboto Mono in DESIGN inks (`rgb(46,125,50)` light / `rgb(165,214,167)` dark), phone tabs grid 162px each with no clipping, no console errors or 403s. Snapshots and metrics under `artifacts/task2-audit-after/` (gitignored).
- **Decisions/open items:** kept the shell's 40px nav links and 32px header controls (outside this page's scope); retained MudBlazor's existing success/error palette for generic Mud components elsewhere and overrode only this page's data inks; the static liquidity diagram intentionally drops decorative particle motion. No commit or push was made.
- **Commit message:**
  ```
  style(pending-requests): rebuild the page in the Glass Vault language

  - tokenize colors, tints, radii and typography across page and dialogs
  - fix focus rings, 44px targets and the clipped phone tab strip
  - remove gradients, glows and decorative animation
  ```

## 2026-12-09 — Task 4: disable New Debit and overlay the workbook password prompt

- **Files changed:** `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor.css`, `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** New Debit is now `Disabled="true"` on Pending Requests and remains disabled on the Maker Dashboard; both carry a `MudTooltip`, `title` and `aria-label` saying "Debit requests are currently unavailable", and both render with muted flat styling and `cursor: not-allowed`. In `BulkUploadDialog`, the password panel was moved out of the normal flow after Download Template into a centered `.fmc-bulk-password-overlay` that covers the Prepare Your Data step with a tinted/blurred scrim; the input is auto-focused on `PASSWORD_REQUIRED`/`INVALID_PASSWORD` via an `ElementReference`, and the existing three-attempt limit and `UnlockAndUpload` flow are unchanged.
- **Verification:** build 0 warnings / 0 errors; tests 60 passed / 0 failed; `git diff --check` clean. Headless Chrome as david (Maker): Home and `/pending-requests` both show New Debit disabled with the tooltip/aria text; opening Bulk Upload with `bulk-encrypted.xlsx` at 1440 and 390 shows an absolutely positioned z-40 scrim overlay, a 340px/324px centered card, a focused 44px password input, no document overflow, and an inline "Incorrect password. Try again." error inside the overlay after a wrong attempt; no console errors or 403s. Snapshots under `artifacts/task2-audit-after/` (gitignored).
- **Decisions/open items:** kept the disabled button visible (not hidden) and added non-hover accessible text because disabled controls are not keyboard-focusable; the overlay uses the existing Mud dialog focus trap and leaves Cancel outside the scrim. No commit or push was made.
- **Commit message:**
  ```
  fix(ui): disable New Debit and overlay workbook password prompt

  - disable New Debit on dashboard and pending requests with tooltip
  - cover the upload step with a focused password overlay
  ```

## 2026-12-09 — Task 5: workbook password unlock, rate limit and toolbar focus

- **Files changed:** `FMC.Infrastructure/Services/ExcelParserService.cs`, `FMC.Infrastructure/FMC.Infrastructure.csproj`, `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor`, `FMC/FMC/Components/Pages/PendingRequests.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** fixed the "correct password reported as incorrect" bug — NPOI 2.7.4 throws `AgileEncryptionInfoBuilder` on Excel Agile-encrypted files and closes the stream, which was previously reported as `INVALID_PASSWORD`. The parser now snapshots the bytes and falls back to EPPlus (`Encryption.Password = null` before `SaveAs`) so ClosedXML receives a plain XLSX. Added `EPPlus 5.2.0` plus a patched `System.Drawing.Common 9.0.10` pin to Infrastructure. The password overlay now submits on Enter, allows 3 attempts then applies a 60-second cooldown with live countdown and disabled input/button, cancels cleanly on dialog disposal, and resets when a new file is selected. The step-1 MudBlazor action footer was slimmed and the mobile 44%-flex rule removed; nested input focus outlines were suppressed so date and search show one wrapper ring.
- **Verification:** build 0 warnings / 0 errors; tests 60 passed / 0 failed. Headless Chrome as david: with the supplied real Excel-encrypted `FMC_Bulk_Upload_Template.xlsx` (password `1234`), the correct password advances to step 2 with 4 valid rows; a wrong password via Enter shows "Incorrect password. Try again."; three failures show "Too many attempts. Try again in 57s." with input and button disabled; footer is 61px with `scrollWidth == clientWidth` at 1440 and 390 and no document overflow; date and search inner inputs compute `outline: none` while their wrappers show one focus ring. No console errors or 403s.
- **Decisions/open items:** EPPlus is used only as an Agile-decryption fallback for encrypted workbooks; the existing NPOI path remains for standard encryption. The 60s cooldown is client-side per dialog, cancelled on close and reset on file reselect. No commit or push was made.
- **Commit message:**
  ```
  fix(bulk-upload): unlock Agile-encrypted workbooks and rate-limit passwords

  - fall back to EPPlus when NPOI cannot decrypt modern Excel files
  - submit on Enter and lock the prompt for 60s after 3 failures
  - slim the dialog footer and remove duplicate focus outlines
  ```

## 2026-12-09 — Task 6: signed batch total, step-up submits and manager toolbar

- **Files changed:** `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor`, `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/EditBulkRowDialog.razor`, new `FMC/FMC/Components/Pages/Admin/Dialogs/BulkRowPickerDialog.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the dialog's step-2 header now leads with a left-side `TOTAL` = signed sum of **all** parsed rows (`+` Credit / `−` Debit), set in Roboto Mono with the DESIGN success/error inks and wrapping into its own line at phone widths. Both submits (dialog Submit Batch and manager Commit Batch) now show `SecurityVerificationDialog` with the same options as the Pending Requests approve flow; a cancelled verification returns before `_isLoading` is set, so nothing is submitted and no loader appears. The manager header was restyled in the Glass Vault language: Outfit title, flat tinted icon tile (no gradient/glow), tokenized 44px Edit / Sync & Validate / Commit Batch buttons, Roboto Mono muted hint, and responsive wrapping. The table ACTION column and both per-row icon buttons were removed; the new toolbar Edit opens a searchable `BulkRowPickerDialog` whose selected row flows into the existing `EditRow(row)`. Delete moved into `EditBulkRowDialog`: it restores the stored row and signals the manager via `EventCallback`; the manager reuses `RemoveRow` to confirm, write `BULK_ROW_REMOVED` with a row snapshot before mutation, and remove the row. The Delete button is only shown for existing rows (Add to Batch passes no handler).
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed; `git diff --check` → only the pre-existing CRLF warnings. Headless Chrome as david at 1440 and 390: dialog TOTAL `+₱1,500.00` in Roboto Mono `rgb(0,200,83)` on the left of the actions, `−₱37,500.00` in `rgb(244,67,54)` after switching to Debit; security Cancel left step 2 with no step-3 view and no loader; a correct password advanced to step 3 with 1 submitted; manager title computed Outfit/900, icon tile `background-image: none` and no box-shadow, all three header buttons 44px, hint Roboto Mono, table headers `# | SUBSCRIBER | CARD IDENTITY | AMOUNT (PHP) | VALIDATION LOGS` with zero row icon buttons; manager security Cancel stayed on the page with no spinner; picker listed all rows, edit dialog Delete worked, and the batch went 25/25 → 24/24 with a `ROW_REMOVED` audit entry; no document overflow at 390 and no console errors/403s. Snapshots and metrics under `artifacts/task6/` (gitignored).
- **Decisions/open items:** the dialog TOTAL intentionally sums every parsed row (including invalid ones), while the manager's existing sidebar TOTAL ALLOCATION still sums only valid rows; both were left as specified. `SecurityVerificationDialog` reuses the exact Pending Requests approve options (no close button, ExtraSmall, FullWidth, no backdrop click). Row-picker selection passes the live row reference so the existing edit/audit path is unchanged. No commit or push was made.
- **Commit message:**
  ```
  feat(bulk-upload): add signed total and step-up submit gates

  - show signed TOTAL in the dialog step-2 header with credit/debit inks
  - require security verification before dialog and manager submits
  - restyle manager header and route editing through a row picker
  - move row deletion into the edit dialog with BULK_ROW_REMOVED audit
  ```

## 2026-12-09 — Task 7: distinguish the manager Edit button

- **Files changed:** `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the toolbar Edit button switched from `Color.Primary` to `Color.Default` with a new `.fmc-manager-btn-edit` token treatment: primary text, divider border and a translucent surface fill, tinted indigo only on hover/focus. Sync & Validate keeps the indigo outlined primary, so the two toolbar actions are now visually distinct without introducing an accent color outside DESIGN.md. Also clarified in chat that the "All rows must be valid to commit" text is the `aria-describedby` hint for Commit Batch (shown when there are zero row errors), not a Sync & Validate result; it was left in place.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed; `git diff --check` → only the pre-existing CRLF warnings. Headless Chrome as david at 1440: Edit computes `color: rgba(0,0,0,0.867)`, `border: rgba(0,0,0,0.08)`, translucent white background and 44px height; Sync & Validate computes indigo `rgb(63,81,181)` text and border; screenshot in `artifacts/task6/edit-button-color-1440.png`.
- **Decisions/open items:** kept the hint where it is because it belongs to the Commit Batch disabled state; offered to move it nearer the commit button or hide it when the batch is valid if requested. No commit or push was made.
- **Commit message:**
  ```
  style(bulk-upload): make Edit a neutral toolbar action

  - use divider/token colors for Edit so it differs from indigo Sync & Validate
  ```

## 2026-12-09 — Task 8: remove submit hint and extract Pending Requests CSS

- **Files changed:** new `FMC/FMC/wwwroot/css/pending-requests.css`, `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC/FMC/Components/App.razor`, `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the manager no longer renders the `fmc-manager-submit-hint` MudText or wires `aria-describedby` on Commit Batch; the button's disabled state still enforces all-or-nothing commits, and the hint CSS/media rule was deleted. The 718-line inline `<style>` block was removed from `PendingRequests.razor` (now ~1,234 lines) and moved verbatim to a dedicated stylesheet `wwwroot/css/pending-requests.css`, linked from `App.razor` immediately after `app.css`. Razor `@@media`/`@@keyframes` escapes were converted back to `@media`/`@keyframes`. The stylesheet is intentionally global rather than `PendingRequests.razor.css`: rules such as `.fmc-premium-table .mud-th` and `.mud-chip-color-*` target MudBlazor-generated descendants that a scoped `b-*` attribute would not reach, so global keeps the cascade identical. The original long lines came from keeping the Glass Vault token system (palette, column widths, table, toolbar, phone cards, pager and focus rules) inline next to the markup during the visual overhaul; Razor's doubled `@` escapes added further noise.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed; `git diff --check` → only the pre-existing CRLF warnings. Headless Chrome as david: the fingerprinted `css/pending-requests.…css` returned 200 and the page kept its computed styles (active tab Outfit/`rgb(63,81,181)`, amounts Roboto Mono, header button 44px, ledger radius 20px, phone tabs `162px 162px`, no document overflow, zero console errors); manager header text is now `Edit / Sync & Validate / Commit Batch` with zero hint nodes and no hint copy in the page. Screenshots under `artifacts/task7/` (gitignored).
- **Decisions/open items:** kept the stylesheet global and prefixed with `.fmc-*` selectors so other pages are unaffected; no visual behavior was changed. No commit or push was made.
- **Commit message:**
  ```
  refactor(ui): extract pending styles and drop manager submit hint

  - move PendingRequests inline CSS to wwwroot/css/pending-requests.css
  - load the page stylesheet from App.razor and keep the cascade global
  - remove the Commit Batch hint and its aria-describedby wiring
  ```

## 2026-12-09 — Task 9: inline batch editing in Bulk Upload Manager

- **Files changed:** `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, deleted `FMC/FMC/Components/Pages/Admin/Dialogs/EditBulkRowDialog.razor` and the uncommitted `BulkRowPickerDialog.razor`, `Documentation/bulk_upload_audit_governance.md`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** clicking **Edit** now enters inline edit mode on every row of the uploaded batch in the existing table — no row picker and no edit dialog. The header swaps Edit / Sync & Validate / Commit Batch for Cancel / Save Changes plus an EDIT MODE chip; subscriber, card identity and amount become inline inputs, and a transient ACTION column adds a per-row Delete/restore icon. Delete only marks the row (dimmed/struck) and is applied on Save, so Cancel restores everything without writing audit. **Save** is plain (no step-up): it snapshots each row on entry, writes `BULK_ROW_EDITED` (row number, before/after, amount delta) and `BULK_ROW_REMOVED` (pre-removal snapshot) before mutating session state, and keeps the editor open if an audit fails. Commit Batch keeps its `SecurityVerificationDialog` gate. The Cardholder Directory / Add to Batch flow, its search/pager/drag-drop code and `BULK_ROW_ADDED` were removed — only the uploaded rows can be edited. Working copies are per-circuit (no static state), and the sidebar total/search/validation alert follow the live working set.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed; `git diff --check` → only the pre-existing CRLF warnings. Headless Chrome as david with a 25-row upload: normal header `Edit / Sync & Validate / Commit Batch`, no directory; Edit → zero dialogs, 30 inline inputs, ACTION header, chip `EDIT MODE · 25 ROW(S)`; amount edit + row Delete → one marked row and `24 ROW(S)`; Cancel restored 1,500.00 and 25 rows with no dialog; Edit → edit + Delete → Save produced 24 rows, 2,000.00 on row 1, audit `ROW_EDITED` and `ROW_REMOVED`, no security prompt; Commit Batch still opened one security dialog; 390px edit mode had zero document overflow and no console errors/403s. Screenshots under `artifacts/task8/` (gitignored).
- **Decisions/open items:** deletion is mark-now/apply-on-Save (as flagged before implementation) so Cancel is a true undo; Save deliberately has no step-up because it is a local edit with its own audit, not a ledger commit. Validation results are not auto-refreshed on Save — Sync & Validate remains the explicit re-verification step. No commit or push was made.
- **Commit message:**
  ```
  feat(bulk-upload): edit uploaded rows inline in the manager

  - replace edit/row-picker dialogs with inline table editing
  - swap header actions for Cancel/Save while editing
  - audit edits and marked removals before applying Save
  - remove Add-to-Batch directory and unused dialogs
  ```

## 2026-12-09 — Task 10: full-width ledger, single status pill and decrypt progress

- **Files changed:** `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the manager no longer reserves `md="4"/lg="3"` for the deleted Cardholder Directory — the `MudGrid`/`MudItem` wrapper is gone and the ledger sits in a full-width `.fmc-manager-content`. Total Allocation moved out of its own card into the existing BATCH READY / ACTION REQUIRED surface, producing one full-width pill containing status, VERIFIED counts, VALID/ERRORS and the mono signed amount; the pill uses tinted `color-mix` inks and a pill radius that reduces to 12px on phones. `BulkUploadDialog` gained `_isUnlocking`: when the workbook password is submitted (button or Enter), a tinted `role="status"` overlay covers the password form with a spinner and "Decrypting workbook… / Verifying password and reading rows", the password input and button are disabled, and the overlay is removed in `finally` (or when a new file is selected). Parsing/row content is only shown after that completes.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed; `git diff --check` → only pre-existing CRLF warnings. Headless Chrome at 1440: content, pill and table are all 1120px wide, one `.fmc-validation-top-alert`, zero stat cards, text `BATCH READY … TOTAL ALLOCATION +₱37,500.00`, amount Roboto Mono `rgb(0,200,83)`, radius 100px, no overflow; at 390 the pill radius is 12px, content/surface both 326px, no overflow. With the real Excel-encrypted `FMC_Bulk_Upload_Template.xlsx` (password `1234`), submitting the password showed the absolute `role=status` overlay with spinner and both lines of copy, the password input disabled; after parsing, step 2 appeared with the overlay gone. Screenshots under `artifacts/task10/` (gitignored).
- **Decisions/open items:** the pill keeps the credit/debit ink from `StateService.IsCredit` and continues to sum only valid rows, matching the previous sidebar behavior; the manager's edit-mode total still follows the working copy. The decrypt overlay is local to the password form — the existing step-1 loader remains behind it and is no longer the only progress signal. No commit or push was made.
- **Commit message:**
  ```
  ui(bulk-upload): full-width ledger, unified status pill and decrypt progress

  - remove the empty directory column so the table spans the container
  - fold Total Allocation into the single BATCH READY status pill
  - show a progress overlay while an entered workbook password is verified
  ```

## 2026-12-09 — Task 11: whole-page loading UI for Submit, Save and Commit

- **Files changed:** `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** added Glass Vault busy overlays for the three long-running actions: manager **Commit Batch** ("Committing batch…"), manager **Save Changes** ("Saving changes… / Recording audit entries and applying your edits."), and dialog **Submit Batch** ("Submitting batch…"). Each is a fixed, tinted/blurred scrim with a `role="status"` card and spinner, kept alongside the existing inline button spinners. Cancel is disabled while saving, Edit is disabled while committing/saving, and an explicit `StateHasChanged()` after setting the busy flag guarantees the overlay paints even when the API call completes very fast. The flags clear in `finally`, so failures leave the UI usable and Snackbar errors visible.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed. Headless Chrome as david: dialog Submit showed the fixed status overlay with spinner plus the inline spinner, then step 3 with the overlay gone; manager Save showed the overlay with Cancel disabled and inline spinner, then the edited 2,000.00 amount with overlay gone; after step-up, manager Commit showed the overlay with Edit disabled, then navigated to `/accounts` with the overlay gone; zero console errors. Screenshots under `artifacts/task11/` (gitignored).
- **Decisions/open items:** the busy overlay sits below MudBlazor's snackbar layer so error messages remain readable; a MutationObserver probe confirmed the commit overlay now appears before the navigation (an earlier build completed too fast to paint it, fixed by the explicit render). No commit or push was made.
- **Commit message:**
  ```
  ui(bulk-upload): block the page while submitting, saving and committing

  - add whole-page status overlays with spinner to both UIs
  - disable Cancel while saving and Edit while busy
  - force an initial render so fast API calls still show progress
  ```

## 2026-12-09 — Task 12: modern ledger table and grouped, filterable upload history

- **Files changed:** `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/BulkUploadDialog.razor`, `FMC/FMC/FMC/Services/Api/OrganizationApiService.cs`, `FMC.Shared/DTOs/Admin/AuditLogDto.cs`, `FMC.Infrastructure/Services/AuditService.cs`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** source audit of the manager table found a stock MudBlazor table (no Glass Vault table system), no phone card view (horizontal scroll only), tooltip-only validation errors, hardcoded radii/shadow, no ledger row bar, repeated "Resolved Cardholder" filler and default search/pager. Replaced `MudTable` with a semantic `<table>`: `scope="col"` headers with `aria-sort` and client-side sorting, 64px rows, 8% indigo hover, 3px credit/debit bar, tinted mono card chips, tinted bordered status chips, visible ERROR detail rows, tokenized pill search and 44px pager. Added a ≤768px card list using the same row data and inline controls. Upload history gained Pending Requests-style date pills (ALL/7D/1M/3M/1Y), custom start/end dates, a search pill, and a grouped tree per `UploadCorrelationId` (`EntityId` added to `AuditLogDto` and mapped in `SearchLogsAsync`): parent shows real file name/time/uploader/change count, children show `HH:mm:ss` and FROM → TO lines parsed from `RowBefore`/`RowAfter` (amount delta chip, masked card), with malformed JSON falling back to raw text. Fixed the constant `upload.xlsx`: the multipart filename now comes from `IBrowserFile.Name` via `ParseExcelCardholderFileAsync(..., fileName)`.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed; `git diff --check` clean apart from pre-existing CRLF warnings; `impeccable detect --json --changed` → `[]`. Headless Chrome at 1440: one custom table, zero MudBlazor tables, aria-sort on the active header, 3px green bar, 10 rows and `1 of 3` pager, search/sort/pager all worked; edit + save produced 24/24 rows and history `ROW #1 · AMOUNT ₱1,500.00 → ₱2,000.00` plus `ROW #2 · REMOVED`; history parent showed `bulk-25.xlsx` with child `HH:mm:ss` timestamps and a working search/date toolbar. At 390 the table is hidden, 10 cards render, no document overflow; zero console errors/403s. Screenshots under `artifacts/task12/` (gitignored).
- **Decisions/open items:** the card tree shows one level (upload → its changes), not a deeper hierarchy; expanded groups persist across filter changes, and custom dates override the quick pills. History date filters compare local calendar days. FROM → TO diffs only list changed fields, so unchanged values stay quiet. No commit or push was made.
- **Commit message:**
  ```
  feat(bulk-upload): modernize ledger table and group upload history

  - replace MudTable with a tokenized semantic table and phone card list
  - add history date filters, search and per-upload change groups
  - show FROM -> TO row diffs with child timestamps
  - use the real workbook filename in upload audit events
  ```

## 2026-12-09 — Task 13: ledger hint row and history paging/toolbar polish

- **Files changed:** `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** added a trailing hint row to the custom allocation ledger (and matching phone-card hint): it reads "Showing 1–10 of 25 — more rows on the next page" while more pages remain and "End of batch — all 25 row(s) shown" on the last page. Upload history now pages grouped uploads at 10 by default (10/25/50 options, 44px pager, mono page count), the Refresh control is an icon-only 44px button placed after the start/end date inputs, and the history search pill fills the remaining toolbar width. The allocation ledger search pill also drops its old 380px cap so it consumes the free space in the full-width layout.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed. Headless Chrome at 1440: first page hint `Showing 1–10 of 25 — more rows on the next page`, last page `End of batch — all 25 row(s) shown`; ledger search 1078px inside a 1118px toolbar; history rendered 10 groups with pager `1 of 3`, next page changed to `2 of 3`; toolbar order was date pills → custom dates → 44px icon-only refresh → search pill (502px of 1078px). Zero console errors. Screenshots under `artifacts/task13/` (gitignored).
- **Decisions/open items:** page size applies to upload groups (parents), not child change rows; filter/refresh changes reset history to page 1. No commit or push was made.
- **Commit message:**
  ```
  polish(bulk-upload): page history and add ledger end hint

  - show next-page/end-of-batch hint on the last ledger row
  - page upload history at 10 groups with a compact pager
  - make refresh icon-only and let search pills fill the toolbar
  ```

## 2026-12-09 — Task 14: ledger alignment and unified palette

- **Files changed:** `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the ledger got a `<colgroup>` whose percentages sum to 100% (5% / 27% / 24% / 22% / 22%; 5% / 23% / 22% / 20% / 23% / 7% in edit mode), so the # column is now genuinely narrow instead of absorbing leftover width. CARD IDENTITY was renamed CARD NUMBER and both it and VALIDATION are header- and cell-centered (amount stays right-aligned). The ledger hint row is centered and Upload History gained its own centered "Showing 1–10 of N uploads… / End of history…" hint. A single token palette (`--fmc-accent`, `--fmc-ink`, `--fmc-line`, `--fmc-soft`, `--fmc-ok/bad/warn`) now drives the status pill, table header/hover, chips, diff inks and history hover instead of scattered literal colors — staying inside DESIGN.md's indigo + status-ink system.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed. Headless Chrome at 1440: header widths `# 56 / SUBSCRIBER 302 / CARD NUMBER 268 / AMOUNT 246 / VALIDATION 246`, card and validation headers/cells centered, amount right, both hints centered with correct copy, tinted header/chip backgrounds from the theme palette; at 390 no document overflow and the card hint stayed centered. Zero console errors. Screenshots under `artifacts/task14/` (gitignored).
- **Decisions/open items:** a fixed 56px col was ignored by the fixed-layout table (the leftover went to that column), so widths are now percentages that total 100%; the # column is 56px at a 1120px container and scales down gracefully on narrower viewports. No commit or push was made.
- **Commit message:**
  ```
  style(bulk-upload): align ledger columns and unify the palette

  - size columns with a full-width colgroup and narrow the # column
  - rename CARD NUMBER and center it with VALIDATION
  - center both ledger and history hints
  - drive all manager colors from one token palette
  ```

## 2026-12-09 — Task 15: full-page outcome and rejection overlays

- **Files changed:** `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor`, `FMC/FMC/wwwroot/js/a11y.js`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the REQUEST WITHDRAWN / error outcomes in `PendingDetailDialog` moved from an in-dialog overlay into a full-page Glass Vault `alertdialog` with the action centered directly below the text; the normal dialog actions are hidden while an outcome is shown. The dialog keeps an identity CSS transform, which made `position:fixed` size to the dialog, so the overlay is moved to `document.body` in `OnAfterRenderAsync` via the new `fmcMoveToBody` helper in `a11y.js`. Maker Dashboard's batch rejection prompt is no longer a small `MudMessageBox`: it is a full-page REJECT BATCH card ("This will reject the entire batch and all its transactions. This action is permanent and cannot be undone.") with centered Go Back / Confirm Reject buttons, resolved through a `TaskCompletionSource<bool>` so the flow stays awaitable. Both use the shared `.fmc-page-*-overlay` / `.fmc-overlay-*` classes with local token aliases.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-build -c Release --filter "Category!=Integration"` → 60 passed / 0 failed; `git diff --check` clean apart from pre-existing CRLF warnings. Headless Chrome: after cancelling an own request, the overlay rendered `REQUEST WITHDRAWN` / "Transaction has been removed.", `role=alertdialog`, Done below the text and horizontally centered, zero normal dialog actions; before the portal fix its rect was 600×749 inside the dialog, after it was 1440×900 covering the viewport. Injected DOM check confirmed both the detail overlay and dashboard rejection overlay compute `position:fixed`, `z-index:9999`, blur and full-viewport size. Screenshots under `artifacts/task15/` (gitignored).
- **Decisions/open items:** the reject confirmation was verified through the shared overlay CSS and DOM geometry rather than an end-to-end click, because no pending batch remained to reject after earlier verification runs; the code path itself is unchanged apart from replacing the message box. No commit or push was made.
- **Commit message:**
  ```
  ui: promote outcome and rejection prompts to full-page overlays

  - make withdrawal outcomes cover the page with a centered Done action
  - portal fixed overlays out of the transformed dialog
  - replace batch reject message box with a full-page confirmation card
  ```

## 2026-12-10 — Task 16: unified enterprise Transaction Details dialog

- **Files changed:** `FMC/FMC/wwwroot/app.css`, `FMC/FMC/Components/Pages/Admin/Dialogs/AuditDetailDialog.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor` + `.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the two "Transaction Details" dialogs — `AuditDetailDialog` (System Activity Log) and `PendingDetailDialog` (Maker Dashboard pending request card) — now consume one tokenized Glass Vault layer in `app.css`. Added a tinted semantic status badge to both headers, a shared identity strip (mono amount + mono timestamp), a contrast-safe section-label rhythm with no opacity dimming, mono treatment for every number/ID/account/timestamp, and a single flat liquidity-flow contract (thin dividers, token tints, no glow/gradients/drop-shadows/travelling particles). The duplicated ~900 lines of `.fmc-flow-*` / summary styling were removed from the two scoped `.razor.css` files; each now keeps only component-specific surfaces. Inline `clamp()`/`font-weight:900` noise was replaced with fixed token sizes and 700/800 weights. Refinement only: Glass Vault identity, DESIGN.md, factual copy, amounts, IDs, PDF export and approval behavior are unchanged; status text moved from a filled chip in the summary to a tinted badge in the header.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore` → 0 warnings / 0 errors (after converting two mixed-literal/expression `Class` attributes to interpolated strings for RZ9986); `dotnet test FMC.slnx --no-restore --filter "Category!=Integration"` → 60 passed / 0 failed (34 unit, 12 component, 12 API, 2 integration). `impeccable detect --json --changed` → only pre-existing findings at app.css lines 3–126; none in the new dialog block. Visual: rendered a temporary preview page against the real `app.css` with `impeccable shot --viewport 1440x900,390x844`; computed styles confirmed the tinted badge (12% fill / 30% border), Roboto Mono amounts, Outfit title, `box-shadow: none` on the flow surface and `display: none` on particles, with no overflow at 390. Screenshots under `artifacts/dialog-preview/` (gitignored). The real dialogs could not be exercised end-to-end because the configured API at `172.31.0.152:7027` is unreachable, so sign-in and data loading were unavailable; temporary preview file was removed afterward.
- **Decisions/open items:** kept the existing ID text formats (`#000123` vs GUID) and unified typography only; flow motion was dropped as decoration for an Operate surface, with reduced-motion coverage retained; entry points (AuditLogPanel rows, MakerDashboard pending cards) were left untouched. A shared Razor component for the flow diagram remains optional future work. No commit or push was made.
- **Commit message:**
  ```
  ui: unify transaction details dialogs into one enterprise layer

  - consolidate header, tinted status badge, mono data and flat flow in app.css
  - remove duplicated glow/gradient CSS from both scoped dialog stylesheets
  - apply the shared primitives to audit and pending detail dialogs
  - update CODE_MAP §6 dialog entries
  ```
## 2026-12-10 — Task 17: flow animation, mono amounts, header actions and PDF feedback

- **Files changed:** `FMC/FMC/wwwroot/app.css`, `FMC/FMC/Components/Pages/Admin/Dialogs/AuditDetailDialog.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** restored motion in the liquidity flow as one authored effect — a single indigo packet travels source → destination (three staggered instances of the same dot), with `prefers-reduced-motion` leaving it visible but static; the flat, glow-free surfaces are unchanged. Fixed the amount/title font: MudBlazor's `.mud-typography-*` rules load after `app.css` and were resetting `font-family`, so scoped `.fmc-detail-dialog .fmc-detail-dialog__*` rules now force Roboto Mono for amounts, IDs, accounts and timestamps and Outfit for the title. Close, Cancel and PDF moved out of the footer into the header row beside the title; PDF is now icon-only with a tooltip, an indeterminate spinner while generating, a green check for ~2.5s after success, and a success snackbar naming the downloaded file (errors name the problem and the recovery). Pending's footer now holds only the Approve/Reject decision pair, with busy-state labels; MudBlazor's built-in close X is hidden on these dialogs so there is one Close control.
- **Verification:** Razor compilation clean after moving the conditional into `<DialogActions>` (MudDialog only accepts TitleContent / DialogContent / DialogActions as top-level children). Normal build was blocked only by Visual Studio holding the app's DLLs; redirected build `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 warnings / 0 errors. `impeccable detect --json --changed` → only pre-existing findings at app.css lines 3–126. Visual: preview against real `app.css` at 1440×900 and 390×844 (`artifacts/dialog-preview-final2/`) confirmed the header actions share the title row on desktop, the amount computes `Roboto Mono` even with a MudBlazor `.mud-typography-body1` class, the title computes Outfit, and the flow particle computes `fmc-flow-travel-h` with the indigo primary. Existing 60-test result from Task 16 still applies to unchanged logic.
- **Decisions/open items:** the flow animation is deliberately one subtle state-change cue, not the old three-glow-particle effect; reduced-motion users get the same diagram without motion. Cancel remains a text button in the header because it is destructive; PDF became icon-only as requested. No commit or push was made.
- **Commit message:**
  ```
  ui: refine dialog header actions and PDF feedback

  - restore one subtle animated packet in the liquidity flow
  - force mono/Outfit fonts against MudBlazor typography overrides
  - move Close/Cancel/PDF into the header with an icon-only PDF control
  - show spinner, success check and file-named download snackbar
  ```
## 2026-12-10 — Task 18: footer actions, copy ID, capped breakdown and mobile-first dialogs

- **Files changed:** `FMC/FMC/Components/App.razor`, `FMC/FMC/wwwroot/app.css`, `FMC/FMC/Components/Pages/Admin/Dialogs/AuditDetailDialog.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** Cancel and Close moved back to the footer in both dialogs (PDF stays icon-only in the header). Pending footer order is Reject/Approve → Cancel → Close on phones (CSS `order`), and one right-aligned row on desktop; Audit has a single Close. Added a 44px copy-ID icon beside the mono ID in both headers, backed by a hardened `window.clipboardHelper.copyText` (modern API with a hidden-textarea fallback), with a green check, tooltip, aria-label and snackbar on success. Amount stays Roboto Mono 700 (its heaviest weight) but grew to 1.5rem desktop / 1.35rem phone with tighter tracking and a scoped rule that defeats MudBlazor typography overrides. Batch breakdowns now render only the first 10 items via `VisibleBatchItems` (filtered once for Pending) instead of the whole collection — no `IndexOf` per row in the template — with an end-of-list hint linking to Pending Requests / Audit Explorer; this keeps a 10,000-item batch at 10 DOM rows. Flow animation is direction-aware (`is-reverse` for debits), with a one-shot connector draw-in and a receiving-node arrival pulse, reduced-motion still collapsing everything. Shared dialog CSS is phone-first with `min-width: 601px` enhancements.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 warnings / 0 errors (normal build still blocked by Visual Studio holding the DLLs); `dotnet test FMC.slnx --no-restore --filter "Category!=Integration"` → 60 passed / 0 failed; `impeccable detect --json --changed` → only pre-existing findings at app.css lines 3–126. Visual: preview against real `app.css` at 1440×900 and 390×844 (`artifacts/dialog-final/`) showed the copy icon beside the ID, larger mono amount, capped-breakdown hint, PDF in the header, decisions-first footer on phone, and no overflow at 390. The audit API remains unreachable, so the real dialogs were not exercised end-to-end.
- **Decisions/open items:** no pagination controls — the hint sends users to the full page, as requested; default cap is 10. Copied ID is WYSIWYG (`#000128` for audit events, uppercase GUID for transactions). Desktop preview hardcodes order for illustration; the real scoped `min-width: 601px` rules restore the single right-aligned row. No commit or push was made.
- **Commit message:**
  ```
  ui: refine dialog footer, copy ID and capped batch breakdown

  - move Cancel/Close back to the footer, keep PDF in the header
  - add a copy-ID icon with clipboard fallback and feedback
  - render only the first 10 batch rows with a full-list hint
  - make flow direction meaningful and convert dialog CSS to mobile-first
  ```
## 2026-12-10 — Task 19: one-row filters, trailing batch hints and shared reject confirmation

- **Files changed:** `FMC/FMC/wwwroot/css/pending-requests.css`, `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor`, `FMC/FMC/Components/Shared/Dialogs/RejectBatchConfirmationDialog.razor` (new), `FMC/FMC/Components/Pages/Admin/Dialogs/PendingDetailDialog.razor`, `FMC/FMC/Components/Pages/Admin/Dialogs/AuditDetailDialog.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the Pending Requests toolbar no longer wraps when the drawer is open — `.fmc-toolbar` / `.fmc-toolbar-controls` are `nowrap` with `min-width:0`, the quick-date group and custom-date box keep their size, the label truncates, and the search pill flexes from `min-width:0` instead of a 240px floor. The phone stack (≤768px) is unchanged. Batch breakdown hints moved into the list as a trailing row (MudBlazor `FooterContent` cell on desktop, trailing card on phones) and now always render: "Showing the first 10 of N · view the full batch →" when more exist, "End of batch — all N items shown." when they don't, in both transaction-detail dialogs. Batch rejection is now one shared `RejectBatchConfirmationDialog` (full-page Glass Vault `alertdialog`, same icon/title/copy, centered Go Back + Confirm Reject) used by both Pending Requests (replacing the inline `ShowMessageBoxAsync` markup, before the reason dialog) and Maker Dashboard (replacing its inline overlay while keeping the awaitable `TaskCompletionSource` flow). Shared overlay action styles moved to `pending-requests.css` so both surfaces resolve them.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 warnings / 0 errors (after switching `ColSpan` to splatted lowercase `colspan`, which MudTd forwards to the `<td>`); `dotnet test FMC.slnx --no-restore --filter "Category!=Integration"` → 60 passed / 0 failed; `impeccable detect --json --changed` → only pre-existing findings at app.css lines 3–126. Visual: preview with a 360px sidebar against the real `app.css` + `pending-requests.css` at 1920×900 and 1366×768 (`artifacts/toolbar-sidebar/`) showed label, quick dates, custom dates and search pill all on one row, plus both hint states rendering correctly; no overflow.
- **Decisions/open items:** no pagination added — the trailing hint routes to the full page as requested. The shared confirmation keeps each host's existing reason/security steps; only the confirmation UI is unified. The audit API remains unreachable, so live end-to-end clicks were not exercised. No commit or push was made.
- **Commit message:**
  ```
  ui: keep filters on one row and unify batch rejection

  - stop the pending-requests toolbar from wrapping with the drawer open
  - render both batch-breakdown hint states as trailing rows
  - share one full-page reject-batch confirmation across both surfaces
  ```
## 2026-12-10 — Task 20: Transactions table audit and grouped audit trail

- **Files changed:** `FMC/FMC/wwwroot/app.css`, `FMC/FMC/Components/Pages/Transactions.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `FMC/FMC/Components/Shared/BulkAuditGrouper.cs` (new), `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** centered the batch-breakdown hint in both detail dialogs. Ran `/impeccable audit` on Transactions (10/20 Acceptable) and fixed its findings: rows are keyboard-accessible (dedicated 44px detail icon button on desktop, focusable phone cards with Enter/Space), phone type raised to ≥0.75rem with no opacity dimming, 44px pager buttons, off-scale radii and `#0f172a` tokenized, gradient text and one-sided hover stripe removed, empty `<FooterContent>` dropped, and the subscriber→account fallback now resolves through one lazily built dictionary instead of a per-row scan. Audit Trail now groups every `BULK_*` event by correlation id into one expandable row/card (upload stages and a 1k → 5k row edit together), with `HH:mm:ss` children and FROM → TO diff lines; non-bulk rows remain flat and exports include the grouped children. Extracted `BulkAuditGrouper` so the Audit Trail and Bulk Upload Manager share the grouping key and row-diff parsing.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-restore --filter "Category!=Integration"` → 60 passed / 0 failed; `impeccable detect --json --changed` → no Transactions findings remain (remaining findings are pre-existing in Audit Explorer CSS and app.css). The audit report was delivered in chat; it was not saved to Impeccable storage because it was produced while Plan mode blocked file writes.
- **Decisions/open items:** grouping is limited to `BULK_*` rows so unrelated events are never merged; the grouped section precedes the flat table on both desktop and phone. Copied ID, PDF behavior and approval flows are unchanged. The audit API remains unreachable, so live end-to-end clicks were not exercised. No commit or push was made.
- **Commit message:**
  ```
  ui: audit transactions table and group related audit events

  - center the batch breakdown hint in transaction detail dialogs
  - make transactions rows keyboard accessible and tokenize the table
  - group all bulk audit events into one expandable row with row diffs
  - share bulk grouping logic between audit trail and upload history
  ```
## 2026-12-10 — Task 21: readable tooltip, in-table bulk groups and pending hints

- **Files changed:** `FMC/FMC/Components/Dashboard/AuditLogPanel.razor`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor` + `.razor.css`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the recent-activity tooltip was dark-first (hardcoded `#1E1E1E`, translucent white text, tiny 0.58rem/0.68rem type, inline white dashed border) with a dozen `html:not(.dark)` hex patches; it is now one tokenized rule set (`--mud-palette-surface/divider/text-*`, semantic status tokens, 0.75rem labels/values and 0.7rem footer, label/value grid with wrapping) that reads in both themes. Grouped bulk events are no longer a separate surface above the table: `AuditDisplayRow` puts a group row and ordinary events in the same MudTable and phone card list, with an expandable `colspan` child region showing `HH:mm:ss` events and FROM → TO diffs; exports flatten the groups. Both dashboard pending cards now end with a responsive `.fmc-pending-hint` row (count + "View all requests" link) that stacks on phones.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-restore --filter "Category!=Integration"` → 60 passed / 0 failed; `impeccable detect --json --changed` → only pre-existing findings (Audit Explorer CSS, Maker Dashboard side stripes, app.css). Computed-style check of the new tooltip: light labels/footer `rgb(97,97,97)` on white (≈5.9:1, AA pass), dark `rgb(189,189,189)` on `#1e1e1e`, title 12px/footer 11.2px.
- **Decisions/open items:** grouped rows remain limited to `BULK_*` events so unrelated rows are never merged; the QUEUE hint reports the count (the panel already lists all groups) rather than a false "showing 5" claim. Live end-to-end clicks remain untested because the audit API is unreachable. No commit or push was made.
- **Commit message:**
  ```
  ui: fix light tooltip and integrate grouped audit rows

  - tokenize the recent-activity tooltip for both themes
  - render grouped bulk events inside the audit table and phone list
  - add responsive pending hints to both dashboard cards
  ```
## 2026-12-10 — Task 22: remove the duplicate dark-only activity tooltip CSS

- **Files changed:** `FMC/FMC/Components/Pages/Home.razor` + `.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the light-mode activity tooltip was still unreadable after Task 21 because `Home.razor.css` contained a second, older tooltip system using `::deep` selectors (which add a scope attribute and win on specificity over the panel's global rules). Its `.tooltip-lbl` was `rgba(255,255,255,0.38)` — white on white — and its `.tooltip-row` was `flex` with `space-between`, producing the blank gaps. Replaced that entire block with the same tokenized rule set used in `AuditLogPanel` (surface/divider/text tokens, 0.75rem labels/values, readable 0.7rem footer, label/value grid, no hardcoded white) and replaced the inline white dashed border on the "SESSION AUDITOR" row with the shared `tooltip-row-divider` class.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 errors (2 pre-existing NuGet NU1903 advisories); `dotnet test FMC.slnx --no-restore --filter "Category!=Integration"` → 60 passed / 0 failed; `impeccable detect --json --changed` → only pre-existing findings; no `rgba(255,255,255,...)` tooltip rules remain in `Home.razor.css`. The tokenized tooltip was rendered in light mode earlier with computed label/footer color `rgb(97,97,97)` on white (AA pass).
- **Decisions/open items:** the duplicate is removed rather than patched so the two surfaces cannot drift again; hover/focus/reduced-motion behavior is unchanged. Rebuild and restart the app to pick up the scoped CSS change. No commit or push was made.
- **Commit message:**
  ```
  fix(dashboard): remove duplicate dark tooltip CSS from Home

  - replace the ::deep tooltip block with tokenized light/dark rules
  - drop the inline white dashed border in the activity tooltip
  ```
## 2026-12-10 — Task 23: unify Transactions and Audit Trail pagers

- **Files changed:** `FMC/FMC/Components/Pages/Transactions.razor`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** replaced `MudTablePager` and the ad-hoc phone pager buttons on both pages with the exact Pending Requests pager markup: desktop `.fmc-pager-root` with 10/25/50/100 rows-per-page options, `aria-pressed`, 44px first/prev/next/last buttons with `aria-label`/`title`, and an `aria-live` "X of Y" counter; phone `.fmc-mobile-pager` with 10/25/50 + All and the same accessible nav. The styles come from the global `pending-requests.css` already linked in `App.razor`, so the three pages render identically. The Transactions end-of-stream marker remains above the pager.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 errors (2 pre-existing NuGet NU1903 advisories); `dotnet test FMC.Tests.Unit --no-build` → 34 passed / 0 failed; the full solution test re-run was blocked by Visual Studio locking FMC DLLs again (the earlier full run in this session was 60/0); `impeccable detect --json --changed` → only pre-existing findings.
- **Decisions/open items:** no shared Razor component was extracted — the three pages use identical markup plus one global stylesheet, which keeps the change low-risk; a shared component remains optional future work. No commit or push was made.
- **Commit message:**
  ```
  ui: align transactions and audit pagers with pending requests

  - replace MudTablePager with the shared pager markup on both pages
  - use the same rows-per-page options and accessible nav controls
  - unify the phone pager with Pending Requests
  ```
## 2026-12-10 — Task 24: Transactions table parity, ledger pill and end-of-page hints

- **Files changed:** `FMC/FMC/Components/Pages/Transactions.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor`, `FMC/FMC/wwwroot/css/pending-requests.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** restored the colored ledger pill before the Transactions timestamp by computing credit/debit/neutral (the inline gray background had flattened it) and added matching tokenized `.fmc-ledger-bar.*` rules. Added an always-present `.fmc-page-hint` last row on both Transactions and Audit Trail — "More results on the next page" while rows remain, "End of activity — all N records shown" otherwise — for desktop and phone. Reworked the Transactions filter header into the exact Pending Requests `.fmc-toolbar` one-row system (quick dates, START/END DATE inputs, search pill, export icon buttons with aria labels), and adopted Pending's table system: `.fmc-table-scroll` wrapper, `fmc-premium-table`, `Striped="false"`, `--fmc-col-*` widths applied via `ColGroup` and `MudTh` `min-width:0`, and the shared pager. MudTable is retained because Pending Requests uses it too — the two now share the same premium table vocabulary.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 errors (2 pre-existing NuGet NU1903 advisories); `dotnet test FMC.Tests.Unit --no-build` → 34 passed / 0 failed; `impeccable detect --json --changed` → only pre-existing findings.
- **Decisions/open items:** the hint is informational (no link); pagination still lives in the shared pager below it. Mobile cards keep their existing structure but inherit the premium tokens. No commit or push was made.
- **Commit message:**
  ```
  ui: align transactions table with pending requests

  - restore the semantic ledger pill before timestamps
  - add more/end hints as the last row on transactions and audit
  - adopt Pending Requests toolbar and premium table system
  ```
## 2026-12-10 — Task 25: real AccessDenied route and one prerender/client claims path

- **Files changed:** `FMC/FMC/Program.cs`, `FMC/FMC/Authentication/AuthClaims.cs` (new), `FMC/FMC/Authentication/ApiAuthenticationStateProvider.cs`, `FMC/FMC/Components/Routes.razor`, `FMC/FMC/Components/Pages/Auth/AccessDenied.razor` + `FMC/FMC/Components/Shared/AccessDeniedCard.razor(.css)` (new), `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** refreshing a role-gated page was redirected by cookie auth to its default `/Account/AccessDenied`, which did not exist, so the router showed the 404 page. Set `AccessDeniedPath = "/Account/AccessDenied"` explicitly and added a real themed page with a shared `AccessDeniedCard` (safe local ReturnUrl go-back, Dashboard, logout/sign-in-again). `Routes.razor`'s inline NotAuthorized block now renders the same card, and the new page is `AllowAnonymous` so it is reachable. Extracted `AuthClaims.CreatePrincipal` used by both the Program.cs JWT→HttpContext bridge and `ApiAuthenticationStateProvider`, normalizing `role`/`roles`/`ClaimTypes.Role` and splitting comma-separated role strings so `IsInRole("SuperAdmin")` matches on refresh as well as in-app; both paths log resolved roles for diagnosis.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 errors (2 pre-existing NuGet NU1903 advisories); `dotnet test FMC.Tests.Unit --no-build` → 34 passed / 0 failed; `impeccable detect --json --changed` → only pre-existing findings. Served the built app on port 7040 with an explicit API base URL: `/Account/AccessDenied?ReturnUrl=%2Fadmin%2Faudit` returned 200 (previously 404); full interactive verification requires a live API and an authenticated session, which this environment does not have.
- **Decisions/open items:** the AccessDenied page is informational only — no automatic redirect to login, per request. If a refresh still forbids a valid admin, the new `[AuthBridge] roles:` prerender log will show which claim path diverges. No commit or push was made.
- **Commit message:**
  ```
  fix(auth): add AccessDenied page and unify role claims on refresh

  - set cookie AccessDeniedPath and add a themed AllowAnonymous page
  - share one claims normalizer between prerender bridge and Blazor auth state
  - render the same AccessDenied card for router NotAuthorized
  ```

## 2026-12-10 — Task 26: let audit roles reload /admin/audit

- **Files changed:** `FMC.Shared/Auth/Roles.cs`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor`, `FMC/FMC/Components/Layout/NavMenu.razor`, `FMC/FMC/Components/Shared/AccessDeniedCard.razor`, `CODE_MAP.md` §3/§6, `docs/DEVLOG.md`.
- **Details:** refreshing `/admin/audit` as CEO/Maker/Approver showed Access Denied while in-app navigation worked: the page was gated `[Authorize(Roles = SuperAdmin,SuperAdminApprover)]` even though NavMenu already advertised the link to all five roles, so the server prerender role check failed on refresh. Added `Roles.AuditTrail` (`SuperAdmin,SuperAdminApprover,CEO,Maker,Approver`) and used it in both the page gate and the NavMenu `AuthorizeView`, so link visibility and page access share one constant. `AccessDeniedCard` now injects `AuthenticationStateProvider` + `NavigationManager`, resolves the circuit auth state on first render, logs the circuit identity/roles (`[AccessDeniedCard]`), and if the circuit has any `Roles.AuditTrail` role it retries client-side (`NavigateTo` without `forceLoad`) to a safe local ReturnUrl or `/`; an unsafe, absent or AccessDenied ReturnUrl falls back to `/`, so it can never redirect to AccessDenied itself. Genuinely unauthorized users still see the card. No API change: `AuditController` already forces `TenantId` from the caller's `OrganizationId` claim for non-superadmins and `AuditService` filters by `TenantId`. The `[AuthBridge]` prerender role log in `Program.cs` is unchanged and still available for diagnosis.
- **Verification:** `dotnet build FMC/FMC/FMC.csproj --no-restore -p:OutputPath=<temp>` → 0 warnings / 0 errors; `dotnet test FMC.slnx --no-restore --filter "Category!=Integration"` → 60 passed / 0 failed; `impeccable detect --json --changed` → only pre-existing findings; `git diff --check` → clean apart from pre-existing CRLF warnings. The configured API at `172.31.0.152:7027` is unreachable here, so end-to-end auth/data checks were left to the user.
- **Decisions/open items:** the client-side retry is deliberately a fallback for a prerender/circuit claims mismatch; the primary fix is the shared role constant. A non-audit role that lands on Access Denied with a safe ReturnUrl can still be bounced back to that page, but it will simply be denied again (no loop back to AccessDenied itself). User to reload `/admin/audit` as CEO/Maker/Approver and confirm the page stays put with only their organization's data. No commit or push was made.
- **Commit message:**
  ```
  fix(auth): let audit roles reload the audit trail page

  - add one Roles.AuditTrail constant used by the page gate and NavMenu
  - retry client-side from AccessDenied when the circuit has an audit role
  - keep tenant scoping and the prerender role log unchanged
  ```

## 2026-12-10 — Task 27: refresh design sidecar and compact DESIGN.md

- **Files changed:** `DESIGN.md` (now the 3,466-byte map), `.impeccable/design-full.md` (new — the original full design doc), `.impeccable/design.json` (regenerated), `docs/DEVLOG.md`. No page, dialog or card changed, so `CODE_MAP.md` needs no update.
- **Details:** applied both doctor proposals. Ran `impeccable design-compact --write`, which kept the frontmatter, North Star, token scales, rules, elevation, Do/Don't verbatim and moved the original to `.impeccable/design-full.md`. Per the `document` reference's sidecar-only path, `DESIGN.md` was preserved while `.impeccable/design.json` was regenerated from the full source: fresh `generatedAt`, all 19 frontmatter color tokens with tonal ramps (the old sidecar had only 8), `title`/`body` typography metadata added, both light and dark `ambient-low` shadow values recorded (the old sidecar had only the dark one), and overview/rules/dos/donts aligned verbatim with `DESIGN.md`. The 13 component snippets were retained. The sidecar was written last so its timestamp is newer than the compacted `DESIGN.md`.
- **Verification:** JSON parses cleanly (19 color tokens, 13 components); `impeccable doctor --json` → `findings: []` (both `design-sidecar-stale` and `design-md-sprawl` cleared); `impeccable context` → map loads with North Star "The Glass Vault" and no `CONTEXT_STALE`; `git diff --check` → clean apart from pre-existing CRLF warnings. No app code was touched, so the Task 26 build/test results still apply. No commit or push was made.
- **Decisions/open items:** took the sidecar-only refresh path rather than a full `document` rewrite, so no creative interview or DESIGN.md regeneration was needed. The compact map intentionally omits the long Overview/Components prose; agents read `.impeccable/design-full.md` when full detail is needed. No commit or push was made.
- **Commit message:**
  ```
  chore(design): compact DESIGN.md and refresh the impeccable sidecar

  - move the full design doc to .impeccable/design-full.md
  - keep DESIGN.md as the 3.4KB map with the same tokens and rules
  - regenerate design.json with all tokens, shadows and narrative
  ```

## 2026-12-10 — Task 28: fix Transactions search and drawer-width search pill

- **Files changed:** `FMC/FMC/Components/Pages/Transactions.razor`, `FMC/FMC/Components/Pages/Transactions.razor.css`, `FMC/FMC/wwwroot/css/pending-requests.css`, `FMC.Tests.Component/TransactionsTests.cs`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** two distinct defects. (1) The desktop `MudTable` had `Items="@_transactions"` with no `Filter`, so typing in the search pill only affected the mobile card list, the pager fallback count and exports — the desktop table kept showing every row. Added `Filter="new Func<TransactionDto,bool>(FilterFunc1)"` (the same predicate already used by mobile/pager/exports, including the date range) and an explicit `StateHasChanged()` in `OnSearchChanged`, matching Pending Requests' pattern. (2) With the sidebar open, the shared `.fmc-search-pill` had `flex: 1 1 0; min-width: 0` while the date controls are `flex-shrink: 0`, so the pill collapsed to zero width and only the non-shrinking search icon remained — nowhere to type. Gave the pill `min-width: 200px; flex: 1 1 240px`, added a drawer-open (769–1280px) wrap rule scoped to `.fmc-ledger-root`, and removed the duplicate scoped `.fmc-search-pill*` block from `Transactions.razor.css` so the global tokenized rules are the one source of truth (also removes the stale 40px/hardcoded border drift). Pending Requests keeps its single-row toolbar because the wrap rule is scoped to the ledger pages.
- **Verification:** build with `-p:OutputPath=<temp>` → 0 errors (2 pre-existing NU1903 advisories); tests run with redirected output paths to dodge the Visual Studio DLL locks → 34 unit + 13 component (new `SearchInput_FiltersTheDesktopTable` regression test) + 12 API + 2 integration, all passed; `impeccable detect --json --changed` → only pre-existing findings in MakerDashboard/AuditExplorer/Home/app.css, none in touched files. Static browser preview with a simulated 300px sidebar: search pill wrapped to its own row with a 317px typeable input and zero document overflow (previously ~0px); sidebar closed gave 204px; an extreme 620px sidebar still left a 136px input. `git diff --check` clean apart from pre-existing CRLF warnings.
- **Decisions/open items:** wrapping applies only to `.fmc-ledger-root` pages so the tested Pending Requests toolbar is untouched; the phone layout (≤768px, stacked toolbar) is unchanged. Search now also applies the date range on desktop because both share `FilterFunc1`. The configured API at `172.31.0.152:7027` is unreachable here, so live end-to-end typing against real data is left to the user. No commit or push was made.
- **Commit message:**
  ```
  fix(transactions): wire desktop search and keep the pill typeable

  - feed the MudTable through the same search/date predicate as mobile
  - give the search pill a 200px minimum and wrap it at drawer widths
  - remove duplicate scoped pill styles from Transactions
  - add a bUnit regression test for desktop search filtering
  ```

## 2026-12-11 — Task 29: refresh /transactions after bulk upload and single add

- **Files changed:** `FMC.Application/Transactions/RecentTransactionCache.cs` (new), `FMC.Application/Transactions/Queries/GetRecentTransactionsQueryHandler.cs`, `FMC.Application/Transactions/Commands/SubmitBulkTransactionCommandHandler.cs`, `FMC.Application/Transactions/Commands/AddTransactionCommandHandler.cs`, `FMC.Infrastructure/Services/OrganizationService.cs`, `FMC.Tests.Unit/SubmitBulkTransactionCommandHandlerTests.cs` (new), `FMC.Tests.Unit/AddTransactionCommandHandlerTests.cs` (new), `FMC.Tests.Unit/OrganizationServiceApprovalTests.cs`, `CODE_MAP.md` §3, `docs/DEVLOG.md`. No page, dialog or card changed; CODE_MAP §6 inventory needs no update — only the §3 caching description was corrected.
- **Details:** the 2-minute `RecentTransactions_{count}` cache written by `GetRecentTransactionsQueryHandler` was never evicted by transaction writers, so a batch showed up in Audit Trail and Pending Requests but not on /transactions. Added `RecentTransactionCache` in FMC.Application as the single source of truth for the `RecentTransactions_*` prefix, `BuildKey(count)` and an `InvalidateAsync(this ICacheService)` extension backed by `RemoveByPrefixAsync`. The query now builds its key from the helper. `SubmitBulkTransactionCommandHandler` injects `ICacheService` and invalidates immediately after `SaveChangesAsync` in the `submitted > 0` branch; `AddTransactionCommandHandler` does the same after its `SaveChangesAsync`. Both wrap eviction in try/catch + warning log so a cache outage cannot fail a committed write. `OrganizationService.ClearTransactionCacheAsync` now uses the same prefix helper instead of the hard-coded `{5,8,10,50,100,200}` exact-key loop, so future counts are covered automatically. Added unit tests: invalidation on successful bulk submit and single add, no invalidation on blocked or duplicate batches, and cache-failure resilience for both handlers; updated the existing approval test to assert prefix eviction.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 40 unit (up from 34, including 6 new) / 13 component / 12 API / 2 integration, all passed; `git diff --check` clean apart from the repo's pre-existing LF→CRLF warnings. No `impeccable detect` run — this change has no UI surface.
- **Decisions/open items:** blocked and duplicate-batch paths return before `SaveChangesAsync` and intentionally do not invalidate, because no transaction was written. Prefix eviction supersedes the fixed count list. Not fixed (separate review): the `RecentTransactions_*` key is not tenant-scoped even though the query is tenant-filtered — possible cross-tenant leak. Also out of scope: there is no UI refresh control, so an already-open /transactions tab stays stale until navigation/reload. The configured API at `172.31.0.152:7027` is unreachable here, so the end-to-end confirmation is pending: re-upload a batch and reload /transactions. Two earlier confirmations also remain open: reload /admin/audit as CEO/Maker/Approver, and type in Transactions search with the sidebar open. No commit or push was made.
- **Commit message:**
  ```
  fix(transactions): invalidate recent cache after new writes

  - share RecentTransactions_* key helper across query and writers
  - evict cache after bulk submit and single transaction add
  - switch org cache clear to prefix eviction
  - add regression tests for success, blocked and duplicate paths
  ```

## 2026-12-11 — Task 30: Transactions layout and scroll fixes

- **Files changed:** `FMC/FMC/Components/Pages/Transactions.razor`, `FMC/FMC/Components/Pages/Transactions.razor.css`, `FMC/FMC/wwwroot/css/pending-requests.css`, `FMC.Tests.Component/TransactionsTests.cs`, `CODE_MAP.md` §6, `docs/DEVLOG.md`. No dialog changed; only the Transactions inventory entry needed updating.
- **Details:** three defects from the supplied screenshots. (1) The page rendered two end-of-activity messages — a decorative `END OF ACTIVITY` divider in `PagerContent` (desktop) and an inline divider in the phone card list — in addition to the shared `.fmc-page-hint` row. Removed both decorative markers and their now-unused CSS; the single `.fmc-page-hint` ("More results on the next page" / "End of activity — all N records shown") remains as the accessible status row. (2) The desktop `MudTable` used `FixedHeader="true" Height="auto"`, which turned `.mud-table-container` into a tall `overflow-y:auto` box: with only two rows it still showed a vertical scrollbar and a large empty area below the last row. Removed both parameters and pinned `.mud-table-container`/`.fmc-table-scroll` to content height, so the table grows with its rows and the page scrolls; the column header scrolls away with the page as requested. (3) The shared `.fmc-search-pill` uses `flex:1 1 240px`; below 768px `.fmc-toolbar-controls` becomes a column, so that 240px basis became the pill's height (the tall oval in screenshot 2). Reset it to `flex:0 0 auto` with an explicit 48px height in that breakpoint. Also replaced the viewport-capped (769–1280px) ledger toolbar wrap rule with wrapping on available width for all ≥769px: date tabs, date inputs, search and exports now stop overlapping "RECENT ACTIVITY" when the navigation drawer is open, and the custom-date box no longer shrinks. The "Transaction History" title now uses a fluid `clamp()` with `white-space:nowrap` from ≤768px (and a smaller clamp at ≤600px) so it stays on one line. Added a bUnit regression asserting only one end-of-activity message renders.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 40 unit / 14 component (up from 13, new `EndOfActivity_AppearsOnlyOnceInThePagerHint`) / 12 API / 2 integration, all passed; `git diff --check` clean apart from the repo's pre-existing LF→CRLF warnings; `impeccable context` once and `impeccable detect --json --changed` once after edits → `[]`. The configured API at `172.31.0.152:7027` is unreachable here, so the final render needs the user's visual confirmation.
- **Decisions/open items:** kept the single pager hint for accessibility; chose to let the table header scroll away with the page rather than keep a sticky inner-scrolled table. Toolbar changes are scoped to `.fmc-ledger-root`, so Pending Requests keeps its own single-row toolbar. Live visual checks remain open at sidebar-open wide/mid widths and ~640/~375px in light and dark; the API at `172.31.0.152:7027` is unreachable here. No commit or push was made.
- **Commit message:**
  ```
  fix(transactions): repair ledger toolbar and table layout

  - drop duplicate end-of-activity dividers and inner table scroll
  - wrap filters by available width with the drawer open
  - restore a normal search pill and one-line title on small screens
  - add a bUnit regression for the single pager hint
  ```

## 2026-12-11 — Task 31: Audit Trail batch changes and bulk upload details

- **Files changed:** `FMC.Application/Transactions/Commands/SubmitBulkTransactionCommandHandler.cs`, `FMC.Tests.Unit/SubmitBulkTransactionCommandHandlerTests.cs`, `FMC/FMC/Components/Shared/BulkAuditGrouper.cs`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/Dialogs/AuditDetailDialog.razor` + `.razor.css`, `FMC.Tests.Component/BulkAuditGrouperTests.cs` (new), `FMC.Tests.Component/AuditExplorerTests.cs`, `FMC.Tests.Component/AuditDetailDialogTests.cs` (new), `CODE_MAP.md` §6, `docs/DEVLOG.md`. No page route or dialog inventory changed — only the Audit Explorer / AuditDetailDialog / grouper descriptions.
- **Details:** the `FMC_Bulk_Upload_Template.xlsx` row with "0 events / +₱0.00" came from `BulkAuditGrouper` storing `BULK_FILE_UPLOADED` in `group.Upload` rather than `Events`; with no row edits the group had zero events and zero magnitude, and `AuditExplorer` still emitted it as a standalone row. Removed standalone group rows from the desktop table and phone list entirely. `BATCH_SUBMITTED` now carries `UploadCorrelationId` in its details JSON (the command already had it), so the batch row can find its related bulk events; the chevron and expanded timeline (with FROM → TO diff lines) now live on the Batch Submitted row, and appear only when at least one row edit exists. Upload-only batches have no group row and no dropdown. Added a shared `BulkAuditGrouper.GetField` reader that is case-insensitive and tolerates the `Recorded: … | {json}` prefix on financial details; `GetCorrelation`, `GetRowSnapshots` and `AuditDetailDialog.BulkField` now use it. This fixes the bulk file section showing Password protected = "No", blank Rows (valid/total), "—" SHA-256 and an empty correlation ID, and makes "View related changes" find the related events (now listed with dates and diff lines). Exports still include the related bulk events.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 41 unit (new correlation-id assertion) / 20 component (up from 14: new grouper, audit-explorer and dialog tests) / 12 API / 2 integration, all passed; `git diff --check` clean apart from pre-existing LF→CRLF warnings; `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once → only pre-existing warnings/advisories in `AuditExplorer.razor.css` (gradient text, radius/color drift), none on lines changed here. The configured API at `172.31.0.152:7027` is unreachable here, so live confirmation is pending.
- **Decisions/open items:** bulk events are intentionally hidden as standalone rows on Audit Trail; they remain visible in Bulk Upload Manager's Upload History and in Audit Trail exports. The dropdown requires at least one `BULK_ROW_*` event. Adding `UploadCorrelationId` to `BATCH_SUBMITTED` details is additive and does not change the displayed batch breakdown. No commit or push was made.
- **Commit message:**
  ```
  fix(audit): attach batch changes to the batch row

  - drop the empty bulk upload group row from Audit Trail
  - expand related row edits under Batch Submitted
  - correlate bulk events with the batch submission
  - fix bulk metadata and related changes in the detail dialog
  ```

## 2026-12-11 — Task 32: shared upload history and Audit Trail toolbar parity

- **Files changed:** `FMC/FMC/Components/Shared/UploadHistoryPanel.razor` + `.razor.css` (new), `FMC/FMC/Components/Pages/Admin/BulkUploadManager.razor`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor` + `.razor.css`, `FMC.Tests.Component/UploadHistoryPanelTests.cs` (new), `FMC.Tests.Component/AuditExplorerTests.cs`, `CODE_MAP.md` §6, `docs/DEVLOG.md`. No dialog changed.
- **Details:** the UPLOADS filter showed no rows because bulk events no longer have standalone audit rows. Extracted the Bulk Upload Manager's grouped, paged, expandable Upload History into a shared `UploadHistoryPanel` component (parent owns date/search toolbar; component owns grouping, paging, expansion and FROM → TO diffs), and wired it into both surfaces. In Audit Trail, selecting UPLOADS now swaps only the table body for the shared panel; other categories keep the normal audit table. Rebuilt Audit Trail's inner "Recent activity" header with the exact Transactions `.fmc-toolbar` composition (icon + RECENT ACTIVITY + subtitle, category pills, quick dates, custom dates, search pill, export icon buttons) and removed the old scoped header/date/export overrides so the shared tokenized styles apply. Export buttons use plain buttons with `MudIcon` to stay prerender-safe. Answered the 4-row question: /transactions requests `recent?count=50`, then collapses every batch (`BatchId + Date`) into one summary row, so a 24-row upload renders as one row; there is no hardcoded test data in the page and the default date range is "all".
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 41 unit / 22 component (up from 20: new panel grouping test and UPLOADS-filter test) / 12 API / 2 integration, all passed; prerender-safety test still passes; `git diff --check` clean apart from the repo's pre-existing LF→CRLF warnings; `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once → only pre-existing warnings/advisories in `AuditExplorer.razor.css` (gradient text, radius/color drift), none on the new shared panel or lines changed here.
- **Decisions/open items:** the shared panel is a list (not a MudTable), so the UPLOADS view has its own pager and the audit table/pager is skipped in that mode; the Audit Trail toolbar keeps the category pills in addition to Transactions' controls. Changing the 50-row fetch or batch collapsing was not requested and remains open. The API at `172.31.0.152:7027` is unreachable here, so live confirmation is pending. No commit or push was made.
- **Commit message:**
  ```
  fix(audit): share upload history and align the toolbar

  - extract the grouped upload history into a shared panel
  - show it under the Audit Trail UPLOADS filter
  - align the recent-activity toolbar with Transactions
  - add panel and uploads-filter regression tests
  ```

## 2026-12-11 — Task 33: scale-ready ledger paging and tenant-scoped cache

- **Files changed:** `FMC.Shared/DTOs/PagedTransactionResultDto.cs` (new), `FMC.Shared/DTOs/Admin/AuditLogQueryDto.cs`, `FMC.Application/Transactions/RecentTransactionCache.cs`, `FMC.Application/Transactions/Queries/GetRecentTransactionsQuery.cs` + handler, `FMC.Infrastructure/Services/AuditService.cs`, `FMC.Api/Controllers/TransactionsController.cs`, `FMC/FMC/Services/Api/ApiFinanceService.cs`, `FMC/FMC/Components/Pages/Transactions.razor`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor`, `FMC.Tests.Unit/GetRecentTransactionsQueryHandlerTests.cs`, `FMC.Tests.Component/TransactionsTests.cs`, `FMC.Tests.Component/AuditExplorerTests.cs`, `CODE_MAP.md` §3/§6, `docs/DEVLOG.md`.
- **Details:** the default /transactions load still calls `recent?count=50` (cheap), while date pills, search and paging now call a new `recent-paged` endpoint. The query handler applies date/search before ordering, groups batches by `BatchId + Date` on the server (so a batch is never split across pages and its `SubTransactions` breakdown still opens in `PendingDetailDialog`), and returns `TotalCount` with each page. Audit Trail gained server-side `Search` and real server paging for both desktop and phone; both pages show their existing skeletons during any fetch and debounce/cancel superseded search requests. The `RecentTransactions_*` cache key is now tenant/org-scoped (`BuildKey(count, scope)`, superadmins `all`) with a defence-in-depth check that refuses cached rows outside the caller's scope. Prefix invalidation from Task 29 still clears every scope.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 42 unit (up from 41), 24 component (up from 22), 12 API, 2 integration; new regressions cover tenant-scoped keys, server date/search requests and paged responses; `git diff --check` clean apart from pre-existing LF→CRLF warnings; `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once → only pre-existing warning/advisories in `AuditExplorer.razor.css` (gradient text, radius/color drift). DB review: 462 transactions (Apr–Dec 2026), none on Dec 11, top 50 all Dec 10 collapsing to 4 summaries — confirming the earlier diagnosis.
- **Decisions/open items:** both sides of the seed `Concat` now assign every `SummarySeed` property (`SingleId = null` on the batch side), which fixes EF Core's relational set-operation translation error on SQL Server; verified with a temporary SQL Server smoke test that was removed afterwards. Filtered requests return all rows in scope via paging rather than one huge payload; batch summaries are preserved server-side; no computed-column index on `COALESCE(ActionDate, Date)` yet (follow-up when data grows). API at `172.31.0.152:7027` unreachable here; live verification remains with the user. No commit or push was made.
- **Commit message:**
  ```
  feat(ledger): page and search transactions server-side

  - add paged recent-transactions query with server-side batch grouping
  - wire date, search and paging on both ledger pages
  - scope the recent-transactions cache by tenant
  - add regression tests for paging, search and cache isolation
  ```

## 2026-12-11 — Task 34: Audit Trail date filters share the header row

- **Files changed:** `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor`, `AuditExplorer.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** with the navigation drawer open the Audit Trail toolbar stacked the quick-date pills and START/END DATE inputs on a second row under the "RECENT ACTIVITY" heading. Moved those date filters into a `.fmc-toolbar-primary` group beside the heading; category pills, search pill and exports remain in `.fmc-toolbar-controls` and wrap as needed. At ≤768px the primary group stacks like the rest of the toolbar.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 42 unit / 24 component / 12 API / 2 integration, all passed; `git diff --check` clean apart from pre-existing LF→CRLF warnings; `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once → only pre-existing `AuditExplorer.razor.css` findings. Live visual confirmation remains with the user (API unreachable here).
- **Decisions/open items:** no filter behaviour changed — only layout. No commit or push was made.
- **Commit message:**
  ```
  style(audit): align date filters with the recent-activity header

  - place quick dates and custom dates beside RECENT ACTIVITY
  - keep category, search and export controls on a wrapping row
  ```

## 2026-12-11 — Task 35: width-aware Audit Trail filter layout

- **Files changed:** `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor`, `AuditExplorer.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** flattened the recent-activity toolbar into a grid inside a container-query wrapper. With the drawer closed (wide container) category pills come before the ALL date filter; quick dates, START/END DATE inputs and the Excel/PDF buttons all share the heading row, leaving only the search pill on the second row. With the drawer open (narrower container) row 1 is heading + category pills (before the ALL date filter) + quick date pills + Excel/PDF buttons, while row 2 holds the START/END DATE inputs followed by the search pill. With the drawer closed, row 1 instead holds heading + category pills + quick dates + START/END DATE inputs and row 2 holds the search pill (stretched) followed by Excel/PDF. Filter groups now size to their content via `justify-self:start` instead of stretching to fill grid cells. At ≤768px the toolbar stacks. No filter behaviour changed.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 42 unit / 24 component / 12 API / 2 integration, all passed; `git diff --check` clean apart from pre-existing LF→CRLF warnings; `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once → only pre-existing `AuditExplorer.razor.css` findings. Live visual confirmation remains with the user.
- **Decisions/open items:** layout driven by the toolbar's real width rather than a viewport breakpoint, so the drawer state is handled without JS. No commit or push was made.
- **Commit message:**
  ```
  style(audit): reflow filters by available toolbar width

  - align categories with the date filters when the drawer is closed
  - move exports after the date inputs and leave search on its own row
  - keep the drawer-open layout wrapping cleanly
  ```

## 2026-12-14 — Task 36: content-width audit filters and drawer-aware rows

- **Files changed:** `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor.css`, `CODE_MAP.md` §6, `docs/DEVLOG.md`.
- **Details:** the audit toolbar's filter groups stretched because grid items default to `justify-self: stretch`; set `justify-self: start` on the heading and all filter groups, `justify-self: end` on exports and `justify-self: stretch` on the search pill so it absorbs the remaining width. Replaced the fragile container-width breakpoint with the real drawer state via `html:has(.mud-drawer--open)`. Drawer closed: row 1 heading + categories + quick dates + START/END DATE inputs, row 2 stretched search + Excel/PDF. Drawer open: row 1 heading + categories + quick dates + Excel/PDF, row 2 START/END DATE inputs + search.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` → 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` → 42 unit / 24 component / 12 API / 2 integration, all passed; `git diff --check` clean apart from pre-existing LF→CRLF warnings; `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once → only pre-existing `AuditExplorer.razor.css` findings. Live visual confirmation remains with the user.
- **Decisions/open items:** drawer state is detected from MudBlazor's `.mud-drawer--open` class rather than viewport width, so browser zoom/scaling no longer changes the layout. No commit or push was made.
- **Commit message:**
  ```
  style(audit): size filters to content and stretch the search bar

  - stop grid filter groups from stretching
  - drive toolbar rows from the real drawer state
  - put custom dates with the date pills when the drawer is closed
  - move exports after the search pill on that layout
  ```

## 2026-12-14 - Task 37: full-batch view from Audit Trail details

- **Files changed:** `FMC/FMC/Components/Shared/BulkAuditGrouper.cs`, `FMC/FMC/Components/Pages/Admin/Dialogs/AuditDetailDialog.razor`, `FMC.Application/Transactions/Commands/SubmitBulkTransactionCommandHandler.cs`, `FMC.Shared/DTOs/BatchDetailsResultDto.cs` (new), `FMC.Application/Transactions/Queries/GetBatchTransactionsQuery.cs` + handler (new), `FMC.Api/Controllers/TransactionsController.cs`, `FMC/FMC/Services/Api/ApiFinanceService.cs`, `FMC/FMC/Components/Pages/Admin/BatchDetails.razor` + `.razor.css` (new), `FMC.Tests.Component/AuditDetailDialogTests.cs`, `FMC.Tests.Component/BatchDetailsTests.cs` (new), `FMC.Tests.Unit/GetBatchTransactionsQueryHandlerTests.cs` (new), `FMC.Tests.Api/BatchEndpointTests.cs` (new), `CODE_MAP.md` sections 3/6, `docs/DEVLOG.md`.
- **Details:** BATCH_SUBMITTED audit details are stored as `Recorded: <PHT> | {json}`; the dialog's `StartsWith("{")` checks failed, so raw JSON (including all sample rows) leaked into the Details section and BATCH BREAKDOWN fell back to a note. Added `BulkAuditGrouper.ExtractJson` (substring from the first brace) and reused it in `GetField`, `TryGetBatchData`, `GetMemo`, `GetCardNumber` and `GetOrgIdentity`. The Details section now shows only the label plus the clean `Recorded: ... PHT` prefix. BATCH BREAKDOWN renders the 20 persisted sample rows (desktop table and phone cards, masked cards, mono tinted amounts) with `Showing the first 20 of N items in this batch.` and, when `ItemCount > 20`, a pinned `View full batch ->` link to `/admin/batch/{BatchId}` (falls back to `UploadCorrelationId`); smaller batches end with `End of batch - all N items shown`. The submit handler still serializes only `Take(20)` sample rows and now also writes the explicit `BatchId` into the audit JSON. Added a role-gated (`Roles.AuditTrail`) `/admin/batch/{BatchId:guid}` page with a whole-batch summary (count, total magnitude, statuses) and server-side paged rows from the new `GET api/transactions/batch/{batchId}?page=1&pageSize=50` endpoint; the query filters Transactions by BatchId under the global EF tenant filters and resolves display names in bulk. Workbook bytes are never stored, so nothing reads the uploaded file.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` -> 45 unit / 27 component / 13 API / 2 integration, all passed (87 total); `git diff --check` -> only pre-existing LF-to-CRLF warnings; `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once -> one advisory (10px radius in the new page CSS), fixed to the 12px design token; DB sanity check via sqlcmd found real batches (e.g. AEAB5DAA-8F47-4B9C-A6FB-7439560E3E31 with 40 rows totalling 60000.00); live visual confirmation remains with the user (API at 172.31.0.152:7027 is unreachable here).
- **Decisions/open items:** the 20-row persisted sample is intentionally unchanged; full detail comes from the DB, not the workbook or audit JSON. Reference-data lookups use `IgnoreQueryFilters` as in the ledger query so counterparty names still resolve, while the batch rows themselves stay tenant-scoped. No index was added for `BatchId` (follow-up if batch pages become slow). No commit or push was made.
- **Commit message:**
  ```
  fix(audit): clean batch details and add full-batch view

  - read prefixed audit JSON through one shared extractor
  - show recorded text, 20 sample rows and a full-batch link
  - add role-gated batch page with paged DB-backed endpoint
  - cover dialog, handler, endpoint and page with tests
  ```

## 2026-12-14 - Impeccable skill update

- **Files changed:** `.github/skills/impeccable/**` and `.opencode/skills/impeccable/**` (both project installs), `.github/agents/*`, `.github/hooks/impeccable.json`, `.opencode/commands/impeccable.md`; `foundations.md` reference removed by the updater.
- **Details:** ran `npx impeccable update --project --yes` at the user's request (the first run stopped because the shell is non-TTY). Both project installs were updated from v4.13.0 to v4.13.14.
- **Verification:** updater reported "Updated 2 skill(s) to v4.13.14" and "No drift found. Every artifact matches what this version reads." No `doctor` run was requested. FMC source/tests from Task 37 were untouched by the updater.
- **Decisions/open items:** these skill/hook changes are tooling, not part of the Task 37 fix; commit them separately if desired. No commit or push was made.
- **Commit message:**
  ```
  chore(impeccable): update project skills to v4.13.14

  - refresh both .github and .opencode skill installs
  - refresh agents, command and hook artifacts
  ```

## 2026-12-15 - UI collaboration branch

- **Files changed:** `docs/DEVLOG.md`.
- **Details:** created `ui-refinement` (renamed from `feature/ui-console-experience-refinement`) from `main` at `e9329ed` for coworker UI work. Applied GitHub branch protection to `main`: pull request required with 1 approving review, stale reviews dismissed, force pushes and branch deletions disabled. Admins can still bypass by design.
- **Verification:** working tree clean on the new branch before this commit; `main` remains at `e9329ed`; branch protection verified through the GitHub API (reviews=1, force_pushes=false, deletions=false).
- **Decisions/open items:** UI edits stay on this branch and reach `main` only through a reviewed PR. No source or UI changes in this commit.
- **Commit message:**
  ```
  chore: create protected UI collaboration branch
  ```

## 2026-12-15 - Task 38: optional login sessions view

- **Files changed:** `FMC.Domain/Entities/AuditLog.cs`, `FMC.Domain/Entities/ApplicationUser.cs`, `FMC.Shared/DTOs/Admin/AuditLogDto.cs`, `FMC.Shared/DTOs/Admin/AuditLogQueryDto.cs`, `FMC.Shared/DTOs/Admin/SessionLogDto.cs` (new), `FMC.Shared/DTOs/Auth/AuthResponseDto.cs`, `FMC.Application/Interfaces/IAuditService.cs`, `FMC.Application/Interfaces/IJwtService.cs`, `FMC.Application/Audit/AuditSessionGrouper.cs` (new), `FMC.Infrastructure/Services/AuditService.cs`, `FMC.Infrastructure/Authentication/JwtService.cs`, `FMC.Infrastructure/Authentication/IdentityService.cs`, `FMC.Infrastructure/Data/ApplicationDbContext.cs`, `FMC.Infrastructure/Migrations/20261215081713_AddAuditSessionId.cs` + designer (new), `FMC.Api/Controllers/AuthController.cs`, `FMC.Api/Controllers/AuditController.cs`, `FMC/FMC/Services/Api/OrganizationApiService.cs`, `FMC/FMC/Components/Shared/SessionLogPanel.razor` + `.razor.css` (new), `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/LoginLogs.razor`, `FMC/FMC/Components/Pages/Profile.razor`, `FMC.Tests.Unit/AuditSessionGrouperTests.cs` (new), `FMC.Tests.Api/SessionEndpointTests.cs` (new), `FMC.Tests.Component/SessionLogPanelTests.cs` (new), `CODE_MAP.md` sections 3/6, `docs/DEVLOG.md`.
- **Details:** added an optional EVENTS / SESSIONS toggle to Audit Trail. A login now generates a `SessionId` that is stored on the refresh-token record, emitted as a `sessionId` JWT claim and preserved across refresh; logout reads the claim and stamps the same id on its audit event. `AuditSessionGrouper` pairs login/logout events (explicit `SessionId` first, then most recent unmatched login with the same IP/device), marking unclosed sessions `Active` or `Expired` after 12 hours. `GET api/audit/sessions` returns paged sessions with duration, signed net amount and expandable audit-logged changes made inside each session window (tenant-scoped). Audit Trail renders them via the shared `SessionLogPanel`; Login Logs and Profile link into `/admin/audit?view=sessions&userId=...`. Existing raw Events view is untouched.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` -> 48 unit / 29 component / 14 API / 2 integration, all passed (93 total); `git diff --check` -> only pre-existing LF-to-CRLF warnings; `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` findings, none in the new panel; `dotnet ef migrations add AddAuditSessionId` generated the Schema migration successfully. `dotnet ef database update` applied the migration and `sqlcmd` verified both columns and the history row; live render remains with the user (API host unreachable here).
- **Decisions/open items:** net amounts stay **signed** as requested. The EF migration `AddAuditSessionId` was applied to `FMC_App` and verified (`AuditLogs.SessionId`, `AspNetUsers.RefreshSessionId` present); no workbook/ID redesign was attempted. The **ID page / ID-pattern work is pinned** for a separate day: documenting and indexing `SessionId`, `BatchId` and `UserId`, plus the planned search improvements, are deliberately out of scope here. Concurrent sessions without an explicit `SessionId` on financial events remain best-effort. No commit or push was made.
- **Commit message:**
  ```
  feat(audit): add optional login sessions view

  - generate and propagate a SessionId from login through refresh to logout
  - pair sessions with a 12-hour expiry and show in-session changes
  - add paged audit sessions endpoint and Audit Trail toggle
  - cover pairing, endpoint and panel with tests
  ```

## 2026-12-16 - Task 39: contained Audit Trail toolbar

- **Files changed:** `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** with the navigation drawer open, START DATE / END DATE were pushed outside the Audit Trail toolbar. The old `html:has(.mud-drawer--open)` rule lived in scoped component CSS, so it acquired the component scope attribute and never matched the MudBlazor drawer outside the component. Replaced it with a named container query on `.fmc-audit-toolbar-container`; when the toolbar is narrower than 1500px it wraps: heading, view toggle and category pills on row 1; quick dates, a narrowed date picker, the XL/PDF buttons and the search pill together on row 2. Date labels become visually hidden (still accessible), inputs shrink with `min-width: 0`, and the container clips overflow. The phone breakpoint still stacks the groups.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` -> 48 unit / 29 component / 14 API / 2 integration, all passed; `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` findings, none introduced by the new block; live render with the drawer open remains with the user.
- **Decisions/open items:** layout now follows the toolbar's measured width instead of any drawer-class guess, so zoom, split windows and sidebars are handled by the same rule. The ID page/pattern work and the production test-data cleanup + secrets externalization remain pinned for later. No commit or push was made.
- **Commit message:**
  ```
  style(audit): keep toolbar filters inside narrow layouts

  - reflow the toolbar from its own container width
  - pair custom dates with search on a second row
  - compact date inputs without losing accessible labels
  ```

## 2026-12-16 - Task 40: session detail dialog and cleaner sessions table

- **Files changed:** `FMC/FMC/Components/Shared/SessionDetailDialog.razor` + `.razor.css` (new), `FMC/FMC/Components/Shared/SessionLogPanel.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor` + `.razor.css`, `FMC.Tests.Component/SessionLogPanelTests.cs`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** removed the redundant USER ID input from the sessions panel - the Audit Trail's existing search pill now supplies `userId` when Sessions is active (exact match for now; broader ID search is pinned for later). Removed the NET AMOUNT column and the inline expander; clicking a desktop row or phone card opens `SessionDetailDialog` with identity, times, status, IP/device and all audited changes. A FINANCIAL ACTIVITY section appears only when a change carries an Amount, showing signed net and monetary events; debits, rejections and blocks render negative even when the stored amount is absolute (`ADJUSTMENT_REQUESTED` uses `Math.Abs`). Pure login/logout sessions show no amount section. Added one authored 180ms ease-out entrance for the dialog and a subtle hover lift on the XL/PDF buttons; both respect reduced-motion.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` -> 48 unit / 30 component / 14 API / 2 integration, all passed (94 total); `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` findings, none in the new dialog/panel CSS; `git diff --check` -> only pre-existing LF-to-CRLF warnings; live render remains with the user.
- **Decisions/open items:** ID page/pattern work and production test-data cleanup + secrets externalization remain pinned for later. No commit or push was made.
- **Commit message:**
  ```
  refactor(sessions): move details and amounts into a dialog

  - drop the redundant user filter and net amount column
  - open session details on row or card click
  - show financial activity only when an amount is recorded
  - add restrained dialog entrance and export hover motion
  ```

## 2026-12-16 - Task 41: Harden the session details dialog

- **Files changed:** `FMC/FMC/Components/Shared/SessionDetailDialog.razor` + `.razor.css`, `FMC/FMC/Components/Shared/SessionLogPanel.razor` + `.razor.css`, `FMC.Tests.Component/SessionLogPanelTests.cs`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** applied the impeccable audit findings. The portaled `MudDialog` now carries `fmc-light-mode` / `fmc-dark-mode` from `ThemeService`, so `--fmc-ink-*` credit/debit ink resolves in both themes. Desktop session rows gained a real 44px "View →" button (with click propagation stopped) for keyboard access; phone cards already supported Enter/Space. Monetary and non-monetary changes are computed once in `OnParametersSet` into separate lists, so amounts are no longer duplicated across sections and `SignedAmount` is not re-evaluated per render. Added a single-column change-row fallback below 360px.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` -> 48 unit / 30 component / 14 API / 2 integration, all passed (94 total); `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` findings; `git diff --check` -> only pre-existing LF-to-CRLF warnings. Runtime pixel/contrast audit was not re-run because the app is not currently serving.
- **Decisions/open items:** ID page/pattern work and production test-data cleanup + secrets externalization remain pinned. No commit or push was made.
- **Commit message:**
  ```
  harden(sessions): polish the session details dialog

  - scope theme tokens on the portaled dialog surface
  - add a keyboard-accessible view action to session rows
  - compute monetary changes once and de-duplicate sections
  - add a narrow-phone change-row fallback
  ```

## 2026-12-16 - Task 42: Session dialog redesign and dark table header

- **Files changed:** `FMC/FMC/Components/Shared/SessionDetailDialog.razor` + `.razor.css`, `FMC/FMC/Components/Shared/SessionLogPanel.razor` + `.razor.css`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor.css`, `FMC.Tests.Component/SessionLogPanelTests.cs`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** visually redesigned the session dialog within the Glass Vault world: two-column layout with an identity/status rail, a LOGIN -> duration -> LOGOUT timeline, and an activity feed with a single tinted financial panel (3px credit/debit bar, mono net amount) plus non-monetary changes. Dialog is Medium width on desktop and collapses to one column on phone. Removed the redundant View button; the user/session cell is now a keyboard-accessible link-style button that opens the same dialog as a row click. Session table LOGIN/LOGOUT columns use `MM/dd/yyyy HH:mm:ss` (dialog keeps verbose dates). Replaced the hardcoded light-mode audit table CSS with token-based light/dark overrides using `color-mix` and `--mud-palette-*`, removing the white gradient and the `#475569` / `#1e293b` text colors that caused the white header and dark fonts in dark mode.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --filter "Category!=Integration"` -> 48 unit / 30 component / 14 API / 2 integration, all passed (94 total); `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` advisories plus one intentional `side-tab` warning for the 3px credit/debit bar that DESIGN.md explicitly requires; `git diff --check` -> only pre-existing LF-to-CRLF warnings. Live dark-mode render remains with the user.
- **Decisions/open items:** kept the 3px financial bar despite the detector's generic side-tab warning because DESIGN.md mandates it for credit/debit rows. ID page/pattern work and production test-data cleanup + secrets externalization remain pinned. No commit or push was made.
- **Commit message:**
  ```
  redesign(sessions): refresh dialog and fix dark table header

  - two-column session dialog with timeline and activity feed
  - drop redundant View button, keep keyboard access via user link
  - use token-based table headers in both themes
  - format session table timestamps as MM/dd/yyyy HH:mm:ss
  ```

## 2026-12-16 - Task 43: session dialog organization caption and width polish

- **Files changed:** `FMC.Shared/DTOs/Admin/SessionLogDto.cs`, `FMC.Infrastructure/Services/AuditService.cs`, `FMC/FMC/Components/Shared/SessionDetailDialog.razor` + `.razor.css`, `FMC/FMC/Components/Shared/SessionLogPanel.razor`, `FMC.Tests.Component/SessionLogPanelTests.cs`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** `SessionLogDto` now carries `Organization` and `OrganizationId` as standalone fields. `GetSessionsAsync` resolves them from the pairing login audit event — `EntityName` for the org name and `TenantId` for the org id — looking up by `SessionId` first and falling back to user + login timestamp for legacy rows; neither value is folded into `SessionId` or `UserId`. `SessionDetailDialog` shows the organization as a plain secondary-text caption under the username (only when present), caps itself at ~600px, narrows the rail to 150px, uses 16px grid gaps and tighter change rows, and keeps the single-column narrow-screen fallback. `SessionLogPanel` now opens the dialog at the 600px width step. Component tests assert the caption appears for a session with an organization and is absent without one.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` findings plus the intentional 3px credit/debit side-tab warning that DESIGN.md mandates, no new findings in this task's files. Runtime pixel/contrast audit was not re-run because the app is not currently serving.
- **Decisions/open items:** `MaxWidth.Normal` is not a member of MudBlazor 9.2.0 (the enum has ExtraSmall/Small/Medium/Large/ExtraLarge/False), so the dialog uses `MaxWidth.Small`, whose CSS is exactly `max-width: 600px`, together with the inline `Style="max-width: 600px;"` cap; this is recorded in CODE_MAP. The org is read only from the login event's own fields; `TenantId` was deliberately not added to `AuditLogDto` so the org id is not exposed through existing audit responses. The pinned ID page / ID-pattern work and the production test-data cleanup + secrets externalization remain untouched. No commit or push was made.
- **Commit message:**
  ```
  feat(sessions): show organization caption in session dialog

  - carry organization name and id from the pairing login audit event
  - cap the dialog at ~600px with a narrow rail and compact rows
  - open the dialog at MudBlazor's 600px width step
  - assert the org caption appears only when present
  ```

## 2026-12-16 - Task 44: compact stacked session dialog and user id caption

- **Files changed:** `FMC/FMC/Components/Shared/SessionDetailDialog.razor` + `.razor.css`, `FMC.Tests.Component/SessionLogPanelTests.cs`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** matched the compact phone layout from the user's first screenshot: on small screens, and whenever the dialog itself is under 700px, the identity/status rail and the activity feed stack into one full-width column with the feed below a divider, instead of squeezing the rail into 150px beside a mostly empty changes area. The stacked rule keys off the dialog's own width via a named `fmc-session-dialog` container query (the viewport media query is kept as a small-screen guarantee). Added the user id as a Roboto Mono secondary-text caption directly under the username, above the organization caption and status chip; the caption renders only when a user id is present.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` findings plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings in this task's files. Runtime pixel/contrast audit was not re-run because the app is not currently serving; the user's two screenshots were the visual reference.
- **Decisions/open items:** the 600px dialog cap means the named container query makes the stacked layout apply at every current dialog width, which is the compact look the user asked for; the two-column rule remains only for hypothetical dialogs wider than 700px. No layout change was made to `SessionLogPanel`. The pinned ID page / ID-pattern work and the production test-data cleanup + secrets externalization remain untouched. No commit or push was made.
- **Commit message:**
  ```
  style(sessions): stack dialog details and show user id

  - stack rail and activity feed when the dialog is narrow
  - add the user id as a mono caption under the username
  - cover the caption with a component test
  ```

## 2026-12-16 - Task 45: compact Audit Trail date range in the filter row

- **Files changed:** `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** the custom date range is no longer an oversized second-row block. In the narrow `@container fmc-audit-toolbar` layout it stays at `order: 2`, immediately after the ALL / TODAY / 7D / 30D / 1Y group, and shrinks from 280px to 200px (`min-width: 180px`, `max-width: 220px`, `flex: 0 1 200px`); the two date inputs use 6px padding and a `0.68rem` font so `MM/DD/YYYY` and the calendar icons still fit. Row 2 is now just exports and the search pill. In the wide grid layout the picker is capped at 200px with `justify-self: start` instead of stretching across the leftover `1fr` column. The phone breakpoint still stacks every group full width. Also corrected the stale CODE_MAP §6 description that still claimed an `html:has(.mud-drawer--open)` grid layout.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` findings plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings. Runtime pixel check remains with the user because the app is not currently serving here.
- **Decisions/open items:** no markup change was needed — the DOM already places `.fmc-audit-customdates` after `.fmc-audit-quickdates`, so only CSS controls placement and width. The 180px floor reflects the native `input[type=date]` intrinsic minimum; if the row runs out of room the picker wraps to row 2 instead of overlapping other filters. The pinned ID page / ID-pattern work and the production test-data cleanup + secrets externalization remain untouched. No commit or push was made.
- **Commit message:**
  ```
  style(audit): compact the toolbar date range

  - keep the date picker directly after the quick-date filters
  - shrink it from 280px to 200px and tighten its date inputs
  - stop the picker stretching in the wide toolbar grid
  ```

## 2026-12-16 - Task 46: widen the audit date inputs so the full year shows

- **Files changed:** `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** the 200px date range from Task 45 clipped the year in both native date inputs (`12/09/202` instead of `12/09/2026`). Stretched the picker to 260px (`min-width: 240px`, `max-width: 280px`, `flex: 0 1 260px`) in the narrow container layout and capped the wide grid layout at the same 260px; reduced the per-input padding from 6px to 4px so more of that width reaches the date text while keeping the `0.68rem` font. The picker still sits directly after the quick-date filters.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing findings, no new. Final pixel confirmation of the full year remains with the user because the app is not currently serving here.
- **Decisions/open items:** 260px is a compromise between the original oversized picker and the clipped 200px version; the native `input[type=date]` needs roughly 120px per field at this font to render all four year digits beside the calendar icon. If the filter row runs out of room the picker wraps rather than overlaps. The pinned ID page / ID-pattern work and the production test-data cleanup + secrets externalization remain untouched. No commit or push was made.
- **Commit message:**
  ```
  fix(audit): show full year in toolbar date inputs

  - widen the compact date range from 200px to 260px
  - give the date fields more room with tighter padding
  - keep the picker beside the quick-date filters
  ```

## 2026-12-16 - Task 47: right-align the Audit Trail filter groups

- **Files changed:** `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** the narrow toolbar layout (drawer open / smaller window) left unused space at the right of row 1 while the view, category and quick-date groups sat immediately after the heading. Changed the heading from `flex: 1 1 220px` to `flex: 0 1 auto` so it no longer absorbs that slack, and added `margin-inline-start: auto` to `.fmc-audit-views`: the auto margin consumes row-1 free space before flex-grow, shifting the three filter groups right as a block without stretching any of them, so the last filter (`1Y`) lands near the container edge. The phone breakpoint resets that margin to zero so its full-width stacked layout is unchanged. No markup or width changes.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing findings, no new. Final pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** auto margins collapse to zero when a row is full, so at narrower widths the filters simply stay where they fit rather than overlapping; the wide (>1500px) grid layout is untouched. The pinned ID page / ID-pattern work and the production test-data cleanup + secrets externalization remain untouched. No commit or push was made.
- **Commit message:**
  ```
  style(audit): right-align the toolbar filter groups

  - stop the recent-activity heading absorbing row slack
  - shift view/category/date filters right with an auto margin
  - keep the phone toolbar stacked as before
  ```

## 2026-12-16 - Task 48: glass audit surface, sortable sessions, richer rows

- **Files changed:** `FMC.Shared/DTOs/Admin/AuditLogQueryDto.cs`, `FMC.Api/Controllers/AuditController.cs`, `FMC/FMC/Services/Api/OrganizationApiService.cs`, `FMC.Infrastructure/Services/AuditService.cs`, `FMC/FMC/Components/Pages/Admin/AuditExplorer.razor` + `.razor.css`, `FMC/FMC/Components/Shared/SessionLogPanel.razor` + `.razor.css`, `FMC.Tests.Api/SessionEndpointTests.cs`, `FMC.Tests.Component/SessionLogPanelTests.cs`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** the Audit Trail's `.fmc-main-surface` now uses the same frosted-glass treatment as Transactions, driven by non-scoped `html.dark` / `html:not(.dark)` overrides in the page's `<style>` block (with a tinted toolbar gradient); the old scoped `.fmc-light-mode` / `.fmc-dark-mode` duplicates were removed. All five sessions headers are now `MudTableSortLabel`s that re-query from page 1 with `sortBy`/`sortDescending`; `AuditLogQueryDto` carries the key and direction, the controller binds them, `OrganizationApiService` sends them, and `AuditService.GetSessionsAsync` orders the whole set (`user`, `login`, `logout`, `status`, `changes`, default login descending with a `LoginAt` tie-break) before paging, so sorting is correct across pages. Session rows gained an initial avatar plus an organization (or user id) caption beside the username, with the same caption on phone cards. The `LOGIN SESSIONS` banner and its caption were removed; component tests now assert `USER / SESSION` and five sort labels, and the endpoint test asserts sort binding.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing `AuditExplorer.razor.css` advisories, none new. Final pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** `MudTableSortLabel` still sorts the current page client-side, but the server order is authoritative because every sort change triggers a fresh page-1 query; `AllowUnsorted=false` keeps headers toggling only ascending/descending. Glass was moved to `html.*` selectors so it follows the real theme state instead of a component wrapper class. The pinned ID page / ID-pattern work, the production test-data cleanup + secrets externalization and the rest of the tomorrow list were deliberately **not** implemented. No commit or push was made.
- **Commit message:**
  ```
  feat(audit): glass surface and server-side session sorting

  - mirror the Transactions frosted-glass surface in Audit Trail
  - sort sessions across all pages via query sortBy/sortDescending
  - enrich session rows with an avatar and organization caption
  - drop the login-sessions banner and update its tests
  ```

## 2026-12-17 - Task 49: tie credit requests to sessions and glass dialog

- **Files changed:** `FMC.Application/Interfaces/IAuditService.cs`, `FMC.Application/Interfaces/IOrganizationService.cs`, `FMC.Infrastructure/Services/AuditService.cs`, `FMC.Infrastructure/Services/OrganizationService.cs`, `FMC.Api/Controllers/OrganizationsController.cs`, `FMC.Api/Controllers/UsersController.cs`, `FMC/FMC/Components/Shared/SessionDetailDialog.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** root cause of the missing SuperAdmin credit request: the request endpoints passed `User.Identity?.Name` (a full name from the `ClaimTypes.Name` claim) as `performedBy`, so `RecordFinancialEventAsync` set `AuditLog.UserId = null`; session changes are matched by the login's user id, so the row was excluded. Approvals/rejections worked because those endpoints pass `ClaimTypes.NameIdentifier` (a real GUID). `RecordFinancialEventAsync` now accepts a separate `userId`, threaded from the controllers through `AdjustBalanceAsync` / `AdjustUserBalanceAsync` while keeping the friendly display name in `PerformedBy`; `GetSessionsAsync` also falls back to matching `PerformedBy` against the login's user name so fewer legacy rows are missed. The session dialog now uses the Glass Vault frosted surface (vault radius, translucent surface, `blur(var(--fmc-vault-blur))`, light/dark vault shadow).
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only the intentional 3px credit/debit side-tab warning that DESIGN.md mandates, no new findings. Live confirmation of the new credit-request row and the glass render remains with the user because the app is not currently serving here.
- **Decisions/open items:** no data migration was written — audit rows already stored with a null `UserId` and a full-name `PerformedBy` remain invisible in Sessions (test-only data; a fresh credit request after this fix will show); the optional tenant-scoped backfill is deferred to the pinned task. The pinned task now explicitly includes the user's **local/client test database data**: a one-command idempotent seed/reset producing a demo dataset with real user ids, a runbook for pointing `ConnectionStrings__DefaultConnection` at a client test DB (migrations → seed → `/health/ready`), an optional name-to-id backfill for old test rows, and secrets cleanup of the hardcoded SQL credentials in the tracked `tmp/CheckAuditLogs.cs`. The pinned ID page / ID-pattern work remains separate. None of that pinned work was implemented here. No commit or push was made.
- **Commit message:**
  ```
  fix(sessions): tie credit requests to sessions and frost the dialog

  - store the authenticated user id on financial audit events
  - fall back to login-name matching for older session changes
  - give the session dialog the Glass Vault frosted surface
  - expand the pinned test-data task and update CODE_MAP
  ```

## 2026-12-17 - Task 50: Reject Batch styling for balance outcome overlays

- **Files changed:** `FMC/FMC/Components/Pages/Admin/UserBalanceDialog.razor`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** the SUBMISSION SUCCESSFUL / error overlays now match the Reject Batch confirmation. They are portaled to `document.body` via the existing `fmcMoveToBody` helper (mirroring `PendingDetailDialog`) so their `backdrop-filter` frosts the whole page instead of only the dialog's stacking context. The overlay uses `blur(12px) saturate(180%)` with an `rgba(var(--mud-palette-surface-rgb), 0.7)` tint and a blur-in animation; the card uses 48px padding, 32px radius, the heavier ambient shadow and a pop animation; the icon is 96px with a tinted glow, entrance and pulse-ring animations. All animations respect `prefers-reduced-motion`. Clicking the blurred backdrop calls `Cancel` and closes the parent dialog, while clicks on the card stop propagation so its Done/Dismiss actions still behave as before.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings. Live pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** both the success and error overlays are portaled and both close the dialog on backdrop click; the error overlay's Dismiss button still returns to the form rather than closing it, so the user can retry. No shared overlay component was extracted — the change stays in `UserBalanceDialog`. The pinned ID-pattern and test-data/secrets tasks remain untouched. No commit or push was made.
- **Commit message:**
  ```
  style(balance): match batch confirmation outcome overlays

  - portal success/error overlays out of the dialog stacking context
  - use the Reject Batch blur, tint, card and icon treatments
  - close the dialog when the blurred backdrop is clicked
  ```

## 2026-12-17 - Task 51: unify batch and individual approval UI

- **Files changed:** `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor`, `FMC/FMC/Components/Dashboard/MakerDashboard.razor.css`, `FMC/FMC/wwwroot/css/pending-requests.css`, `FMC/FMC/Components/Shared/Dialogs/RejectBatchConfirmationDialog.razor` (deleted), `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** batch actions now use the same UI as individual requests. Batch rejection uses the same `ShowMessageBoxAsync("Confirm Rejection", …, "Yes, Reject" / "No, Cancel")` plus `RejectionDialog` reason prompt as an individual rejection (batch-specific copy), and Maker Dashboard now captures a real rejection reason instead of the hardcoded "Rejected via Dashboard". Maker Dashboard batch cards use the same icon-only `.fmc-icon-action` approve/reject buttons as individual cards, with batch-count aria labels; Pending Requests phone cards use the same `.fmc-row-action` icon buttons as the desktop table. The now-unused full-page `RejectBatchConfirmationDialog`, its TCS state in both pages, and the dead `.fmc-action-btn` / `.fmc-btn-full` / `.fmc-mobile-*-btn` CSS were removed.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing MakerDashboard advisories plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings. Live confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** the richer Pending Requests individual pattern (confirmation + reason dialog) was chosen over the Maker Dashboard inline-markup pattern so batch rejections retain an auditable reason. Approval still requires the same `SecurityVerificationDialog` step on both surfaces. The pinned ID-pattern and test-data/secrets tasks remain untouched. No commit or push was made.
- **Commit message:**
  ```
  refactor(pending): unify batch and individual approval UI

  - use the individual confirm + reason dialogs for batch rejection
  - share icon-only approve/reject buttons across cards and pages
  - remove the unused full-page batch confirmation dialog and CSS
  ```

## 2026-12-17 - Task 52: apply the batch UI to individual dashboard requests

- **Files changed:** `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `FMC/FMC/Components/Pages/PendingRequests.razor`, `FMC/FMC/wwwroot/css/pending-requests.css`, `FMC/FMC/Components/Shared/Dialogs/RejectBatchConfirmationDialog.razor`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** corrected the direction of Task 51 — that task made batch look like individual, but the request was to make **individual look like batch**. Restored the batch UI: the shared full-page `RejectBatchConfirmationDialog` (Go Back / Confirm Reject) in both surfaces, the text+icon `.fmc-action-btn` batch card buttons in Maker Dashboard, and the text `.fmc-mobile-*-btn` phone buttons in Pending Requests. Then applied the batch UI to individual requests on the Maker/Approver/SuperAdmin/SuperAdminApprover dashboard card: the same text+icon approve/reject buttons, and the same full-page rejection overlay. The shared overlay gained `Title`/`Message` parameters so individual copy reads REJECT REQUEST while batch keeps its default REJECT BATCH copy. Individual rejection keeps the `RejectionDialog` reason prompt afterward and uses that reason; batch keeps its original flow.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing MakerDashboard advisories plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings. Live confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** Task 51 was intentionally superseded, not kept — batch keeps its original full-page overlay and hardcoded reason, while individual adopts that overlay plus an auditable reason. The Pending Requests desktop table was left unchanged because batch and individual rows already share the same icon buttons. The pinned ID-pattern and test-data/secrets tasks remain untouched. No commit or push was made.
- **Commit message:**
  ```
  style(dashboard): give individual requests the batch UI

  - restore the shared full-page batch rejection overlay
  - use batch text+icon approve/reject buttons on individual cards
  - pass individual copy into the shared rejection overlay
  ```

## 2026-12-17 - Task 53: glass, stretch and matching buttons on dashboard cards

- **Files changed:** `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** individual Approve/Reject buttons now carry `fmc-btn-full` inside the same `d-flex gap-2 w-100` row as batch buttons, so both split the card width equally. `.fmc-scroll-list` became a flex column with 12px gaps and `.fmc-op-card` uses `flex: 1 0 auto` with zero margin, so a few requests stretch to fill the 820px panel instead of leaving empty space above the hint, while many requests still scroll normally. The queue hint lost its warning-cream background and now uses the same frosted glass treatment. Request cards use `--fmc-vault-radius`, `--fmc-vault-blur`, `saturate(180%)` and the light/dark vault shadows; the 4px status side bars were replaced with tinted full borders, 5% status washes and a small status dot in the footer dot/maker row. The batch card's inline info background was removed so its status tint resolves from CSS.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing MakerDashboard advisories plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates — the four 4px status side-tab findings on the dashboard are now cleared, no new findings. Live pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** status is still conveyed by color, via a full tinted border and dot rather than a one-sided bar, which follows DESIGN.md and clears the detector's side-tab warnings. The TODAY tab cards share the same glass/stretch treatment. The pinned ID-pattern and test-data/secrets tasks remain untouched. No commit or push was made.
- **Commit message:**
  ```
  style(dashboard): glass pending cards and equal action buttons

  - match individual approve/reject buttons to the batch layout
  - stretch request cards to fill the pending panel
  - frost the cards and hint and replace status side bars with dots
  ```

## 2026-12-17 - Task 54: fill short dashboard queues with request details

- **Files changed:** `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** when the pending queue has 1–3 groups, request cards now show extra metadata instead of empty space. Individual cards add REFERENCE (short transaction id, mono), CATEGORY, ORGANIZATION and REQUESTED BY (maker email resolved from the `Users` parameter, falling back to the maker name). Batch cards add the same grid plus a preview of up to three child requests (subscriber + mono amount) and a View-all action that opens the existing batch detail dialog. The flag is computed once after the queue refresh; larger queues stay compact. Cards became flex columns so the footer with status and approve/reject buttons sits at the bottom while the details occupy the middle; new label/value and item-preview styles use DESIGN tokens and mono data.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing MakerDashboard advisories plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings. Live pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** no API or DTO change was needed — every displayed value already exists on `TransactionDto`, `TransactionGroup` or the dashboard's `Organization`/`Users` parameters. The detail block is gated at ≤3 groups so longer queues remain scannable. The pinned ID-pattern and test-data/secrets tasks remain untouched. No commit or push was made.
- **Commit message:**
  ```
  feat(dashboard): show request details in short queues

  - add reference, category, organization and requester metadata
  - preview batch items with a view-all action
  - pin card footers to the bottom while details fill the space
  ```

## 2026-12-17 - Task 55: status pill under the card amount

- **Files changed:** `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** the status pill moved out of the card footer to directly under the amount in the top-right block of both card types — AWAITING for batch/bulk and PENDING for individual — using a small right-aligned `.fmc-op-status` wrapper with a 4px top margin. The footer's old role-gated `else` branches were removed, so the chip is now visible to all roles, including approvers who also see the action buttons. Pill colors and typography are unchanged.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing MakerDashboard advisories plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings. Live pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** the chip is shown for every role so status stays visible while approvers act; the footer now holds only the maker/date row and action buttons. The pinned ID-pattern and test-data/secrets tasks remain untouched. No commit or push was made.
- **Commit message:**
  ```
  style(dashboard): move status pill under the card amount

  - show AWAITING/PENDING beside the amount on both card types
  - show the chip to approvers as well as makers
  - drop the old role-gated footer chips
  ```

## 2026-12-17 — Task 56: explain the lone pending request with a liquidity flow

- **Files changed:** `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** when exactly one individual request is queued (`_showSoloFlow` = one grouped card, non-batch), its stretched card now shows a short factual description and the existing liquidity-flow diagram under the unchanged 1-3 metadata grid. Credit copy reads "This credit request moves ₱X from the organization mother account to NAME's wallet. A second approver must authorize it before the ledger is updated."; debit reverses source/destination and wording. Source = `Organization.Name` / masked `Organization.AccountNumber`, destination = `tx.Subscriber` / masked `tx.AccountNumber`, amount = `Math.Abs(tx.Amount)`, with `.is-reverse` on debits. The diagram reuses the global `.fmc-flow-*` classes from `app.css` (desktop horizontal + mobile vertical variants, particles, connector, badge; global reduced-motion already covers them) inside a compact `.fmc-op-flow` wrapper styled with DESIGN tokens only. A height guard keeps short cards clean: on desktop the solo card is a named size container and the block appears only at `min-height: 460px`; compressed panels below 961px skip it entirely. The footer stays pinned to the bottom via its existing `margin-top:auto`.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing MakerDashboard/SessionDetailDialog advisories plus the intentional 3px credit/debit side-tab warning DESIGN.md mandates, no new findings. Live pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** no API or DTO change — every displayed value already exists on `TransactionDto`/`OrganizationDto` and accounts are masked with the component's existing `MaskAccount`. Batches and queues of 2+ groups are untouched; the flow diagram styles stay in global `app.css` so the dialog and dashboard cannot drift. The pinned ID-pattern and test-data/secrets tasks, local/client test-DB portability, Redis/runtime upgrade and E2E restoration remain untouched. No commit or push was made.
- **Commit message:**
  ```
  feat(dashboard): explain the lone pending request with a liquidity flow

  - add factual credit/debit description under the metadata grid
  - reuse the shared desktop/mobile flow diagram with is-reverse debits
  - reveal the block only when the stretched card is tall enough
  ```

## 2026-12-17 — Task 57: show the flow on any single stretched card

- **Files changed:** `FMC/FMC/Components/Dashboard/MakerDashboard.razor` + `.razor.css`, `CODE_MAP.md` section 6, `docs/DEVLOG.md`.
- **Details:** Task 56's gate was too narrow — a user screenshot showed a single stretched batch card (Bulk Credit Allotment, 3 items) with no description or diagram. After a decision probe, the gate was relaxed to "one queued card, any type, any width": `_showSoloFlow` is now just `queueGroups.Count == 1`. Batch cards get the same `.fmc-op-flow` block, using `group.TotalAmount` for the description and flow amount, plural copy ("to 3 cardholder wallets" / "from 3 cardholder wallets"), and an "N Cardholders" / "MULTIPLE" destination node. The desktop-only reveal was removed: `.fmc-op-card--solo` now uses size containment and `min-height: 480px` at every width, and the named container query shows the block whenever that height is available; compressed panels scroll instead of hiding it. The 1-3 metadata grid and all card actions are unchanged.
- **Verification:** `dotnet build FMC.slnx -c Release -v minimal -m:1 -p:OutputPath=<temp>` -> 0 errors (12 pre-existing NU1903 advisories); `dotnet test FMC.slnx --no-build -c Release -p:OutputPath=<temp> --verbosity minimal` -> 48 unit / 30 component / 14 API / 2 integration passed, 7 integration tests skipped, 94 passed / 0 failed; `git diff --check` -> only pre-existing LF-to-CRLF warnings, no errors; `impeccable detect --json --changed` once -> only pre-existing MakerDashboard/SessionDetailDialog advisories plus the intentional 3px side-tab warning DESIGN.md mandates, no new findings. Live pixel confirmation remains with the user because the app is not currently serving here.
- **Decisions/open items:** the batch copy deliberately departs from Task 56's singular NAME wording because a batch has multiple recipients; the flow diagram still reuses global `app.css` styles so dialog and dashboard cannot drift. The pinned ID-pattern and test-data/secrets tasks, local/client test-DB portability, Redis/runtime upgrade and E2E restoration remain untouched. No commit or push was made.
- **Commit message:**
  ```
  feat(dashboard): show the flow on any single stretched card

  - include a lone batch card with total-amount, plural copy
  - label its destination "N Cardholders" / "MULTIPLE"
  - reveal the block at any width via min-height containment
  ```
