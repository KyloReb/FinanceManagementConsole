# FMC Secrets Policy

## Rules

- **No secrets in git.** Connection strings, JWT signing keys, SMTP app passwords, and any other credentials come from environment variables or the deployment secret store only (see `docs/ENVIRONMENTS.md`).
- `.gitignore` excludes appsettings files except four **placeholder-only** templates: `FMC.Api/appsettings.Production.json`, `FMC.Api/appsettings.Test.json`, `FMC/FMC/appsettings.Production.json`, `FMC/FMC/appsettings.Test.json`. They contain `REPLACE_VIA_...` markers and must never be filled with real values.
- `.env`, `.env.*` and `secrets.json` are also ignored. Local `appsettings.json` / `appsettings.Development.json` files are ignored but exist in this checkout with development credentials — treat them as local-only.
- Never paste secrets into issues, PR descriptions, CI logs or terminal transcripts. Do not echo connection strings in shell scripts; reference environment variables instead.

## Rotating the JWT signing key

The same key signs API tokens and is used by the Blazor host's cookie bridge (`JwtSettings__Key`, legacy alias `JwtSettings__Secret`). Rotate in both places together:

1. Generate a new high-entropy key of at least 32 bytes; store it in the secret store / GitHub Environments secret, not in a file.
2. Set `JwtSettings__Key` for both hosts. If `JwtSettings__Secret` is still used anywhere, retire it after the rollout.
3. Restart the green deployment first; because tokens signed with the old key will fail validation, expect users to be signed out — schedule a low-traffic window and announce it.
4. Verify login and an authenticated API request on green, then swap traffic (swap is a pending target decision — `docs/DEPLOYMENT.md`).
5. Confirm `JwtSettings__ValidateLifetime` remains `true` and that both hosts use identical issuer/audience values.

## Rotating the SMTP app password

1. Create a new app password with the email provider; keep the old one valid during the cutover if the provider supports overlap.
2. Update `SmtpSettings__Password` (and `SmtpSettings__Username` if the account changes) in the secret store for the API host. `SmtpSettings__Host` / `__Port` should come from configuration as well; `SmtpSettings__From` is the target key while code currently reads `SmtpSettings__SenderEmail` — set both until aligned.
3. Restart/roll the API host and send a test notification (for example a maintenance notification) to confirm delivery; check mail logs for authentication errors.
4. Revoke the old app password at the provider and remove any local copy.

## If a secret is committed

1. **Rotate first** — treat the secret as compromised immediately, using the procedures above; do not wait for history cleanup.
2. Remove the value from the working tree and replace it with an environment-variable reference / placeholder.
3. Purge it from git history with `git filter-repo` (coordinate a force-push with all collaborators; a normal new commit does not remove the secret).
4. Notify the application owner and security contact (placeholders in `docs/RUNBOOK.md`), and review access logs for use of the exposed credential.
5. Add/verify a pre-commit secret scanner and re-check that the relevant appsettings file is covered by `.gitignore` before closing the incident.
