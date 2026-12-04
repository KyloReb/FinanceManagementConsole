# FMC.Tests.E2E

> STATUS: scaffolded but NOT verified in this environment. NuGet could not download
> `Microsoft.Playwright` 1.56.0 (~196 MB; "response ended prematurely" twice), so this
> project has not compiled and is deliberately NOT a member of `FMC.slnx`. Add it back
> to the solution only after `dotnet restore FMC.Tests.E2E/FMC.Tests.E2E.csproj` succeeds.

Playwright + xUnit end-to-end smoke tests for the Finance Management Console UI.
The tests drive a **running** UI over HTTP; they never start the Blazor host or API
themselves. An operator or CI job must start both applications first.

## Skipped by default

Every test uses `[E2EFact]`, which sets `Skip` unless:

```powershell
$env:RUN_E2E_TESTS = "1"
```

A plain `dotnet test` therefore passes with all tests skipped and needs neither
browsers nor running hosts.

## Environment variables

| Variable | Purpose | Default |
| --- | --- | --- |
| `RUN_E2E_TESTS` | Set to `1` to enable the tests | unset (all tests skipped) |
| `E2E_UI_URL` | Blazor UI base URL | `http://localhost:7027` |
| `E2E_API_URL` | API base URL (used to verify server-side API traffic) | `http://localhost:7026` |
| `E2E_TEST_USER` | Test-only username/email for the login form | unset (login form is inspected but not submitted) |
| `E2E_TEST_PASSWORD` | Test-only password for the login form | unset |
| `E2E_STORAGE_STATE` | Optional path to a Playwright `storageState` JSON file for a pre-authenticated session | unset |

No credentials are stored in source. Never use production accounts for these tests.
If neither credentials nor a storage-state file are available, tests that need an
authenticated session fail with an explicit setup message.

## Install Playwright browsers

After restoring packages, run the install script produced in the build output:

```powershell
dotnet restore FMC.Tests.E2E/FMC.Tests.E2E.csproj
pwsh bin/Debug/net10.0/playwright.ps1 install
```

For a Release build, use `bin/Release/net10.0/playwright.ps1 install` instead.
On Linux/macOS use `./bin/Debug/net10.0/playwright.sh install`. The equivalent dotnet
tool flow is:

```powershell
dotnet tool install --global Microsoft.Playwright.CLI
pwsh bin/Debug/net10.0/playwright.ps1 install
```

## Run locally

```powershell
# 1. Start the API and the Blazor UI (operator responsibility), then:
$env:RUN_E2E_TESTS = "1"
$env:E2E_UI_URL = "http://localhost:7027"
$env:E2E_API_URL = "http://localhost:7026"
$env:E2E_TEST_USER = "<test-account>"
$env:E2E_TEST_PASSWORD = "<test-password>"

dotnet test FMC.Tests.E2E/FMC.Tests.E2E.csproj -c Release --verbosity minimal
```

The login-page test inspects the form without submitting when credentials are unset.
The dashboard, transactions and admin-audit tests require either credentials or
`E2E_STORAGE_STATE`. The dark-mode toggle test works on the public home page.

## Run in CI

1. Restore/build the project and install Chromium via the generated
   `playwright.ps1 install` script.
2. Start the API and UI hosts with test configuration (e.g. the `Test` environment).
3. Export `RUN_E2E_TESTS=1`, `E2E_UI_URL`, `E2E_API_URL`, and inject
   `E2E_TEST_USER` / `E2E_TEST_PASSWORD` from the CI secret store.
4. Run:

```bash
dotnet test FMC.Tests.E2E/FMC.Tests.E2E.csproj -c Release --verbosity minimal
```

## What the smoke tests cover

- `/login` renders username, password and submit controls (and submits only when
  test credentials are configured).
- `/` renders a dashboard heading after the authenticated-session placeholder.
- `/transactions` renders and requests `api/transactions/recent?count=50`, observed
  with a Playwright response listener. Because this app is Blazor Server, the API
  call is normally made by the server-side circuit and is invisible to the browser
  network; in that case the test verifies the same endpoint using Playwright's
  `APIRequestContext` against `E2E_API_URL`.
- `/admin/audit` renders its search, category and date filter controls.
- The app-bar theme toggle flips the `dark` class on the `<html>` element.

Selectors are based on the real components in `FMC/FMC/Components/Pages` and use
roles, accessible labels, text and element ids rather than implementation details.
