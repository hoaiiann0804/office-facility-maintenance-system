# Isolated demo environment runbook

The public demo is a separate Compose project with its own SQL Server container, database volume, app credentials, signing key, API and web container. It can share the host with the real system, but must never share its database credentials, volume, R2 bucket, mail account or JWT key with production.

## First deployment

1. Copy `.env.demo.example` to `.env.demo`. Generate unique SQL and JWT secrets. Set `ConnectionStrings__DefaultConnection` to the same `DEMO_DB_PASSWORD` and the `sqlserver-demo` service. Configure a dedicated demo R2 bucket if uploads are to be demonstrated; leave mail disabled unless a dedicated demo sender is configured.
2. Ensure the real self-host environment has `DemoMode__Enabled=false` and `VITE_ENABLE_DEMO_MODE=false`. At the first production rollout, rotate `Jwt__Key` to invalidate previously issued shared demo Admin tokens; this signs out all current users, who must log in again.
3. Run `./deploy-demo.ps1`. It provisions only `InternalMaintenanceDemoDb` and brings up the demo containers. The demo database is created from migrations and seeded with sample equipment, vendor, persona users and ticket scenarios.
4. Keep the demo web container bound to `127.0.0.1:5181` (or the configured `DEMO_WEB_PORT`). In the locally-managed Cloudflare Tunnel `config.yml`, add this rule before the self-host hostname rule and catch-all:

   ```yaml
   - hostname: maintenance.shopmini.io.vn
     path: ^/demo(/.*)?$
     service: http://127.0.0.1:5181
   ```

   Keep the existing `maintenance.shopmini.io.vn` rule pointed at `http://127.0.0.1:5180`. Validate and restart the tunnel from PowerShell:

   ```powershell
   cloudflared tunnel --config "$env:USERPROFILE\.cloudflared\config.yml" ingress validate
   ```

   Stop the old foreground `cloudflared` process with Ctrl+C, then start it again without `--url`:

   ```powershell
   & 'C:\Program Files (x86)\cloudflared\cloudflared.exe' tunnel --config "$env:USERPROFILE\.cloudflared\config.yml" run maintenance
   ```

   The demo frontend uses `/demo/` as its base path; the demo web container strips that prefix for assets and API proxying to `api-demo` on the isolated Compose network. No new DNS record is needed for `/demo`.
5. Verify `/` continues to serve self-host, `/demo/` serves the demo, demo API calls remain under `/demo/api`, and all four fixed demo personas (Admin, Manager, Technician and Staff) work. Confirm every demo session is denied role switching and Admin actions affect only the isolated demo database. After this succeeds, remove the obsolete `demo.maintenance.shopmini.io.vn` DNS record from Cloudflare if it is no longer needed.

The public demo session endpoint is enabled only when `DemoMode__Enabled=true`, accepts only the four fixed demo personas (including the seeded `demo.admin@office.vn` identity), is limited to ten requests per source IP per minute, issues a 30-minute access token, and does not issue a refresh token. Production configuration defaults demo mode off. Demo actions can modify demo data; those changes are discarded by the reset job.

## Inspecting the demo database with DBeaver

The demo SQL Server publishes `127.0.0.1:1435` on the Docker host and is not exposed on LAN interfaces. In DBeaver, select Microsoft SQL Server and use Host `127.0.0.1`, Port `1435`, Database `InternalMaintenanceDemoDb`, SQL Server Authentication, and the `DEMO_DB_USER` / `DEMO_DB_PASSWORD` values from `.env.demo`. Enable Trust Server Certificate if the driver requests it. After changing the Compose port mapping, apply it on the demo host with `docker compose -f docker-compose.demo.yml --env-file .env.demo up -d --force-recreate sqlserver-demo`; this recreates only the SQL container and preserves its named data volume.

## Daily reset

Run `./schedule-demo-reset.ps1` once on the demo host and complete the Windows account prompt. Review the `InternalMaintenanceDemoReset` task in Task Scheduler and confirm its account can access Docker unattended. It runs daily at 03:00 local host time.

The task stops only `api-demo`, rotates the demo JWT signing key, drops and recreates only `InternalMaintenanceDemoDb`, then recreates the demo API container so it migrates and seeds the fixture data. Key rotation invalidates access tokens from before the reset. If reset fails, inspect the task history and `docker logs imm-api-demo`; do not point the script at the production Compose file or database.

## Operational boundaries

- Production and demo use separate named volumes and Compose networks. The demo SQL service binds only to host loopback at port `1435` for local administration; it is not exposed to LAN interfaces.
- The demo shares the production hostname but remains isolated by its Compose stack, API and database. Keep the `/demo` path route ahead of the self-host catch-all route in the locally-managed Tunnel config.
- Do not place production database, JWT, R2 or email credentials in `.env.demo`.
- Review demo resource limits against the host's available capacity. A separate Compose stack on the same machine does not isolate against host compromise or total host failure.
- Existing demo sample rows in a database that previously served public demo logins are retained to preserve historical relationships. Review and clean those rows separately if that database is being repurposed for real business data.
