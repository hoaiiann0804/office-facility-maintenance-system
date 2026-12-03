# Isolated demo environment runbook

The public demo is a separate Compose project with its own SQL Server container, database volume, app credentials, signing key, API and web container. It can share the host with the real system, but must never share its database credentials, volume, R2 bucket, mail account or JWT key with production.

## First deployment

1. Copy `.env.demo.example` to `.env.demo`. Generate unique SQL and JWT secrets. Set `ConnectionStrings__DefaultConnection` to the same `DEMO_DB_PASSWORD` and the `sqlserver-demo` service. Configure a dedicated demo R2 bucket if uploads are to be demonstrated; leave mail disabled unless a dedicated demo sender is configured.
2. Ensure the real self-host environment has `DemoMode__Enabled=false` and `VITE_ENABLE_DEMO_MODE=false`. At the first production rollout, rotate `Jwt__Key` to invalidate previously issued shared demo Admin tokens; this signs out all current users, who must log in again.
3. Run `./deploy-demo.ps1`. It provisions only `InternalMaintenanceDemoDb` and brings up the demo containers. The demo database is created from migrations and seeded with sample equipment, vendor, persona users and ticket scenarios.
4. Configure the reverse proxy or Cloudflare Tunnel for `demo.maintenance.shopmini.io.vn` to `http://127.0.0.1:5181` (or the configured `DEMO_WEB_PORT`). The demo web container proxies `/api` only to `api-demo` on the isolated Compose network.
5. Verify the demo hostname, one-click Staff/Technician/Manager sessions, that Admin persona and role switching are denied, and that the production hostname continues to use its own stack and database.

The public demo session endpoint is enabled only when `DemoMode__Enabled=true`, accepts only the three demo personas, is limited to ten requests per source IP per minute, issues a 30-minute access token, and does not issue a refresh token. Production configuration defaults demo mode off. Demo actions can modify demo data; those changes are discarded by the reset job.

## Daily reset

Run `./schedule-demo-reset.ps1` once on the demo host and complete the Windows account prompt. Review the `InternalMaintenanceDemoReset` task in Task Scheduler and confirm its account can access Docker unattended. It runs daily at 03:00 local host time.

The task stops only `api-demo`, rotates the demo JWT signing key, drops and recreates only `InternalMaintenanceDemoDb`, then recreates the demo API container so it migrates and seeds the fixture data. Key rotation invalidates access tokens from before the reset. If reset fails, inspect the task history and `docker logs imm-api-demo`; do not point the script at the production Compose file or database.

## Operational boundaries

- Production and demo use separate named volumes and Compose networks. The demo SQL service publishes no host port.
- Keep the demo hostname separate from the business system hostname; point DNS/tunnel routing only to the demo web loopback port.
- Do not place production database, JWT, R2 or email credentials in `.env.demo`.
- Review demo resource limits against the host's available capacity. A separate Compose stack on the same machine does not isolate against host compromise or total host failure.
- Existing demo sample rows in a database that previously served public demo logins are retained to preserve historical relationships. Review and clean those rows separately if that database is being repurposed for real business data.
