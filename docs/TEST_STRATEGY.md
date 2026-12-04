# FMC Test Strategy

Applies to solution `FMC.slnx` (.NET 10). API host: `FMC.Api`. Blazor host: `FMC/FMC/FMC.csproj` using MudBlazor 9. The intended local developer loop requires **no Docker and no cloud account**; container-backed tests are opt-in and run by CI.

## Test layers

| Layer | Project | Status in repo | What it covers | Tooling | Docker needed |
| --- | --- | --- | --- | --- | --- |
| Unit | `FMC.Tests.Unit` | Present | Domain/application logic, handlers, JWT service, finance/time calculations; no external infrastructure | xUnit, Moq, EF Core InMemory | No |
| Component | `FMC.Tests.Component` | Present | Blazor component rendering and interaction against MudBlazor 9 components | bUnit + MudBlazor 9 | No |
| API contract | `FMC.Tests.Api` | Present | `FMC.Api` endpoints via `WebApplicationFactory<Program>`; request/response contracts, auth and validation behaviour | WebApplicationFactory; `FMC.Api.csproj` declares `InternalsVisibleTo FMC.Tests.Api`; uses `ASPNETCORE_ENVIRONMENT=Testing` | No |
| Integration | `FMC.Tests.Integration` | Present | Real SQL Server behaviour, finance services, notification handling; database reset between tests | Testcontainers.MsSql + Respawn, `[IntegrationFact]` with `Trait(Category, Integration)` | Only when enabled |
| E2E | `FMC.Tests.E2E` | Present on disk, **not a solution member** until the 196 MB Playwright NuGet package can be restored in this environment | Browser smoke journeys: login, dashboard, transactions paging, audit filter, dark mode | Playwright | No (but needs running hosts) |
| Benchmarks | `FMC.Benchmarks` | Present | Micro-benchmarks of finance calculations and hot paths | BenchmarkDotNet (CI uses `--job Dry`) | No |
| Load budgets | k6 scripts | **Planned — no k6 suite is committed** | Sustained-load checks against the budgets below | k6 | No |

Performance budgets (targets, not yet enforced by a committed k6 suite):

| Budget | Target |
| --- | --- |
| Dashboard interactive load (Playwright/k6) | < 2.5 s |
| API request latency, p95 (k6) | < 300 ms |

## Exact local commands

```powershell
dotnet build FMC.slnx -c Release -v q
dotnet test FMC.slnx --no-build -c Release --verbosity minimal
```

**Docker is NOT required locally.** Integration tests are skipped unless `RUN_INTEGRATION_TESTS=1` is set, so the second command above is safe on a machine without Docker.

All four test projects are solution members, so `dotnet test FMC.slnx ...` discovers them. `FMC.Benchmarks` is intentionally NOT in the solution; it is run by project path in CI.

## Running integration tests locally with Docker

Requires a running Docker daemon. Testcontainers starts SQL Server; Respawn resets database state between tests.

```powershell
$env:RUN_INTEGRATION_TESTS = '1'; dotnet test FMC.slnx --no-build -c Release --verbosity minimal --filter "Category=Integration"
$env:RUN_INTEGRATION_TESTS = $null
```

## What a CI run does

`.github/workflows/ci.yml` runs on pushes and PRs to `main`/`develop`:

1. Checkout, setup .NET 10, `dotnet restore FMC.slnx`.
2. Release build (`dotnet build FMC.slnx --no-restore -c Release -v minimal`).
3. Unit/component/API-contract tests: `dotnet test FMC.slnx --no-build -c Release --verbosity minimal --filter "Category!=Integration"` — no Docker.
4. Integration tests: same command with `--filter "Category=Integration"` and `RUN_INTEGRATION_TESTS=1` — Docker-backed, runs only in CI by default.
5. Optional high-severity Snyk dependency gate (skipped with a notice when `SNYK_TOKEN` is unset).
6. Uploads `**/TestResults/**/*.trx` as the `test-results` artifact (even on failure).
7. Separate `performance-benchmark` job runs `FMC.Benchmarks` with `--job Dry` and uploads benchmark artifacts.

`deploy-test.yml` repeats the non-integration test step before building release images. `deploy-prod.yml` contains only placeholders — see `docs/DEPLOYMENT.md`.

## Known acceptable warnings

These are the accepted, non-blocking build warnings; the build is still considered green:

- NuGet audit advisories `NU1902` / `NU1903` from transitive packages.
- Two `MUD0002` analyzer warnings in `FMC/FMC/Components/Layout/MainLayout.razor`.

Note: warning inventories vary with package versions and which projects are built. The captured `build_output.txt` in this checkout lists a larger set of `MUD0002` warnings in other `.razor` files and no `NU1902`/`NU1903`; re-baseline the accepted list if the warning set changes. No warning should be suppressed merely to make the build quiet — review new ones.
