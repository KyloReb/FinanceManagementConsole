# FMC Deployment (release flow and target decision)

> **STATUS: NO CLOUD TARGET EXISTS YET.** Everything below that touches a cloud subscription, registry, slot, firewall or secret store is a **NOT IMPLEMENTED placeholder** requiring an explicit decision. The scaffolded workflows deliberately fail with `Write-Error` rather than report a successful deployment. Do not claim FMC is deployed.

## Release flow

1. **Build/publish once.** Produce the API artifact from `FMC.Api/FMC.Api.csproj` and the Blazor artifact from `FMC/FMC/FMC.csproj` (MudBlazor 9), both .NET 10, solution `FMC.slnx`.
2. **Test the artifact.** Local/CI non-integration suite plus the CI-only integration suite; see `docs/TEST_STRATEGY.md`.
3. **Promote the same artifact.** Retag the unchanged container image (or copy the same published output) from test to production — never rebuild for production. `FMC.Api/Dockerfile` and `FMC/FMC/Dockerfile` are written for this flow.
4. **Apply the migration release step** using the generated idempotent script `docs/sql/fmc-migrations.sql`, before swapping traffic.
5. **Blue/green swap.** Deploy green, gate on `/health/live` and `/health/ready`, then swap the route/slot.
6. **Automatic rollback on failure.** Restore the previous known-good tag. Currently a placeholder (see below).

### Build once (placeholder pipeline commands)

```powershell
$sha = (git rev-parse HEAD).Substring(0, 12); dotnet build FMC.slnx -c Release -v q
docker build -f FMC.Api/Dockerfile -t "fmc-api:$sha" .
docker build -f FMC/FMC/Dockerfile -t "fmc-ui:$sha" .
```

Published-output alternative (if not using containers):

```powershell
dotnet publish FMC.Api/FMC.Api.csproj -c Release -o publish/api; dotnet publish FMC/FMC/FMC.csproj -c Release -o publish/ui
```

The publish directory is gitignored. Keep the produced bytes immutable between environments.

## Migration release step

`docs/sql/fmc-migrations.sql` is idempotent (guards on `__EFMigrationsHistory`) and may be re-run safely. Apply it with `sqlcmd`; the connection string comes from the environment, never from a file committed to git:

```powershell
$cs = $env:ConnectionStrings__DefaultConnection
if ([string]::IsNullOrWhiteSpace($cs)) { throw 'ConnectionStrings__DefaultConnection is not set.' }
$server = ([regex]::Match($cs, '(?i)(Data Source|Server)=([^;]+)')).Groups[2].Value
$database = ([regex]::Match($cs, '(?i)(Initial Catalog|Database)=([^;]+)')).Groups[2].Value
sqlcmd -S $server -d $database -E -b -i docs/sql/fmc-migrations.sql
if ($LASTEXITCODE -ne 0) { throw 'Migration failed; do not swap traffic.' }
```

`-E` assumes integrated auth / managed identity; use `-U` and `-P` for SQL authentication. Do not echo `$cs` or `$env:...` values into CI logs. Take a pre-migration backup first — see `docs/RUNBOOK.md`.

### Seeding

There is **no startup seeding in Test or Production**. `SeedOnStartup=true` is honoured only when `ASPNETCORE_ENVIRONMENT=Development`; it runs the legacy `DatabaseInitializer`. Seed production data explicitly as a separate, reviewed release step when that capability exists (currently planned, not implemented).

## Blue/green swap and rollback (NOT IMPLEMENTED)

Intended behaviour: deploy the promoted image to the green slot with the same environment-variable contract (`docs/ENVIRONMENTS.md`); probe `/health/live` and `/health/ready`; swap only when both are healthy; on any failure trigger rollback to the previous known-good tag automatically.

Current reality:

- `.github/workflows/deploy-test.yml` builds release images, then its deploy/health-gate steps are placeholders that stop with `STATUS=SKIPPED_NO_CLOUD_TARGET` when `DEPLOY_TARGET` is unset, and fail deliberately if it is set.
- `.github/workflows/deploy-prod.yml` checks only that an image tag was supplied, then its migration, swap, health-gate and rollback steps are placeholders that call `Write-Error` and exit non-zero. It requests `id-token: write` for OIDC federation — **no long-lived publish secret is stored**.
- `.github/workflows/rollback.yml` exists as a scaffold but contains a deliberately failing placeholder; **no rollback is performed** until a cloud target is configured. Manual rollback is the only available procedure today (`docs/RUNBOOK.md`).

## OIDC / publishing (planned)

Use OIDC federated credentials from the CI identity provider to the cloud role, so the workflow holds no publish keys. GitHub Environments (with required reviewers) gate production. This is configured in `deploy-prod.yml` as intent only; no federation has been created.

## Decisions and prerequisites required before any deployment works

Exactly what must be decided and provided:

1. An **Azure subscription** (or a GCP project) and owner access to create resources.
2. **Resource names**: resource group, App Service plan and two App Services (test/production, blue/green slots), Azure SQL server and databases, Azure Cache for Redis instance.
3. **Federated credential subjects**: repository, branch/tag and environment subject strings for the OIDC trust relationship.
4. **SQL firewall rules** allowing the App Service outbound IPs (or a VNet/service endpoint) to reach Azure SQL.
5. **Secrets location**: Azure Key Vault references or GitHub Environments secrets for every variable in `docs/ENVIRONMENTS.md` — especially `ConnectionStrings__DefaultConnection`, `JwtSettings__Key`, SMTP credentials, CORS/CSP origins and `Hangfire__AllowedIpAddresses__0`.

Also required: a container registry (or published-artifact store), a `DEPLOY_TARGET` repository variable, `TEST_API_URL`, and production health-gate URLs.

## GCP Cloud Run alternative (conceptual, not implemented)

Equivalent flow: build the same images once, push to Artifact Registry, deploy a new Cloud Run revision (blue/green via traffic splitting) with Cloud SQL and Memorystore, apply the same idempotent SQL script with `sqlcmd`, gate on the health endpoints, then shift traffic or roll back to the previous revision. Federated credentials replace static service-account keys. No GCP resources exist yet.
