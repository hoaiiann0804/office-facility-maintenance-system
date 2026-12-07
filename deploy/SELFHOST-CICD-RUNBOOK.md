# Self-host CI and intentional deployment

This release path tests changes on GitHub-hosted runners, publishes immutable API and web images to GHCR only after both validation jobs pass on `main`, then waits for an operator to deploy a selected 40-character commit SHA on the Windows host. It does not install a GitHub runner on the application host and does not deploy the demo stack.

## One-time GitHub configuration

1. In **Settings → Secrets and variables → Actions → Variables**, add `VITE_GOOGLE_CLIENT_ID` with the existing Google OAuth Web Client ID. A Google Client ID is a public identifier, so it is a repository variable rather than a secret. The web image is built on GitHub and cannot read the host's `.env.selfhost` at build time.
2. Merge a change to `main`. The `CI and publish self-host images` workflow must finish `Backend validation`, `Frontend validation`, and then `Publish immutable GHCR images` successfully.
3. The first GHCR packages are private by default. In the repository owner's **Packages** page, open each package ending in `-api` and `-web`, then **Package settings → Change visibility → Public**. Confirm that both package names are public before the host's first pull. Public packages can then be pulled without a PAT or `docker login` on the host.
4. In **Settings → Rules → Rulesets** (or branch protection for `main`), require pull requests and the `Backend validation` and `Frontend validation` checks before merge. Block force pushes and branch deletion. Image publication is a downstream job on a push to `main`; it does not run for pull requests.

## Deliberate deployment on the Windows host

Run these commands in PowerShell from the project checkout. First make sure `.env.selfhost` already exists and is configured; never copy secrets into the GitHub workflow.

```powershell
Set-Location D:\PROJECT\internal-maintenance-management
git switch main
git pull --ff-only origin main
```

After the selected commit's workflow reports success, copy its full 40-character SHA from the Actions run or commit page and deploy it explicitly:

```powershell
$releaseSha = "<40-character-commit-sha>"
.\deploy-selfhost.ps1 -Tag $releaseSha
```

The script verifies that the checkout is on `main` and current with `origin/main`, confirms the selected SHA belongs to `main`, and retains a local bootstrap rollback point on the first GHCR deployment. Uncommitted files are allowed and produce a warning; they are not built into the API/web images, which are pulled from GHCR using the selected immutable SHA. The deploy script and Compose configuration are still read from the local checkout, so review local edits to deployment files before proceeding. It prefers the exact running image when Docker still has its image record. If that record is missing, it can use the previously saved API/web release tags when both are present locally; it warns that this fallback is one saved release older than the running containers. It then starts/checks the existing self-host SQL service, backs up the database when it contains tables, pulls only the two requested GHCR images, and checks container health plus HTTP 200 on the self-host web port. It never builds application images on the host. The API may apply EF Core migrations on startup; a failed application rollout attempts to restore the prior app images but does not restore or roll back the SQL database.

Compose requires `IMM_IMAGE_TAG`; use the deployment scripts so this value is always an explicit SHA or the saved first-deployment bootstrap tag. The self-host SQL volume and Compose project remain the existing ones. The demo Compose file and `imm_demo_sqlserver_data` volume are not referenced by these commands.

## Intentional rollback

The script records the last known deployed tag in `.last-deployed-tag`. Roll back to it with:

```powershell
.\rollback-selfhost.ps1
```

Or select a previous full SHA explicitly:

```powershell
.\rollback-selfhost.ps1 -Tag "<previous-40-character-sha>"
```

The first deployment can also roll back to the local `bootstrap-YYYYMMDDHHMMSS` tag recorded in `.last-deployed-tag`. Rollback changes only API and web images. If the release ran an incompatible EF migration, inspect the pre-deploy backup under `BACKUP_DIR` and plan a database restore separately; the script never restores it automatically.

## Operational checks

- Confirm `imm-api-selfhost`, `imm-web-selfhost`, and the existing `imm-sqlserver-selfhost` are healthy with `docker ps`.
- Open `https://maintenance.shopmini.io.vn/` and test sign-in and a representative read-only workflow.
- Confirm the `/demo` route and the demo containers still work; this pipeline must not change them.
- Keep GHCR image packages public if the host is expected to pull without authentication. No deploy token, Docker credential, or SSH endpoint is needed on the host.
