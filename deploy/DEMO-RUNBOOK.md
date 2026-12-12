# Isolated demo environment runbook

## BFF Data Protection key storage

The API uses the `imm_selfhost_dpkeys` and `imm_demo_dpkeys` Docker volumes to persist ASP.NET Data Protection keys. Keep these volumes when replacing API containers or resetting demo data: the API needs the keys to decrypt server-side BFF tokens and preserve active sessions. The demo uses separate cookie names and the `/demo` cookie path so it can share the public hostname with self-host without replacing that session.

# Hướng dẫn triển khai môi trường demo cô lập

## Bản tiếng Việt

Bản demo công khai chạy bằng một Compose project riêng, có SQL Server, volume database, credentials ứng dụng, khóa ký JWT, API và web riêng. Có thể dùng chung máy chủ với hệ thống thật, nhưng tuyệt đối không dùng chung credentials database, volume, bucket R2, tài khoản gửi mail hoặc khóa JWT với production.

### Chạy self-host và demo đồng thời

Hai môi trường được thiết kế để chạy song song trên cùng Docker host. Self-host dùng Compose project `internal-maintenance-selfhost`, SQL tại `127.0.0.1:1434`, web tại `127.0.0.1:5180` và volume `imm_selfhost_sqlserver_data`. Demo dùng project `internal-maintenance-demo`, SQL tại `127.0.0.1:1435`, web tại `127.0.0.1:5181` và volume `imm_demo_sqlserver_data`. API chỉ truy cập nội bộ trong từng Compose network. Không đổi tên volume hoặc trỏ `.env.demo` vào database self-host.

Trên Windows host, chạy từ PowerShell tại thư mục gốc repository:

1. Cấu hình riêng `.env.selfhost` và `.env.demo`; self-host phải có `DemoMode__Enabled=false` và `VITE_ENABLE_DEMO_MODE=false`, còn `.env.demo` bật demo mode. Không tái sử dụng secret giữa hai file.
2. Cập nhật `main` và triển khai self-host theo [SELFHOST-CICD-RUNBOOK.md](SELFHOST-CICD-RUNBOOK.md). Sau khi CI publish image thành công, chọn commit SHA 40 ký tự rồi chạy:

   ```powershell
   .\deploy-selfhost.ps1 -Tag "<40-character-commit-sha>"
   ```

   Script này cần checkout sạch, đúng `main` và đồng bộ với `origin/main`; nó pull image API/web từ GHCR, không build image trên host.
3. Khởi chạy demo riêng:

   ```powershell
   .\deploy-demo.ps1
   ```

   Script này build API/web demo tại host và chỉ tạo/cập nhật database `InternalMaintenanceDemoDb`. Hai lệnh deploy có thể chạy lần lượt; sau đó các container tự restart theo chính sách Compose.
4. Cấu hình Cloudflare Tunnel cùng hostname để chuyển `/demo(/.*)?` tới `http://127.0.0.1:5181`; rule hostname/catch-all hiện có tiếp tục chuyển self-host tới `http://127.0.0.1:5180`. Đặt rule `/demo` trước rule self-host/catch-all.

Kiểm tra nhanh trên host bằng `docker ps`: cần thấy `imm-sqlserver-selfhost`, `imm-api-selfhost`, `imm-web-selfhost`, `imm-sqlserver-demo`, `imm-api-demo`, `imm-web-demo` đều đang chạy/healthy. Truy cập self-host tại `https://maintenance.shopmini.io.vn/` và demo tại `https://maintenance.shopmini.io.vn/demo/`. Có thể kiểm tra trực tiếp từ host lần lượt ở `http://127.0.0.1:5180/` và `http://127.0.0.1:5181/demo/`.

Để chỉ dừng một môi trường, dùng đúng Compose file và env file; không dùng `docker compose down -v` chung chung vì có thể xóa volume dữ liệu:

```powershell
docker compose -f docker-compose.demo.yml --env-file .env.demo stop
docker compose -f docker-compose.selfhost.yml --env-file .env.selfhost stop
```

Chạy lại môi trường tương ứng bằng script deploy ở trên. Tránh `docker compose down -v`; đặc biệt không xóa named volumes nếu cần giữ dữ liệu.

### Triển khai lần đầu

1. Tại thư mục gốc repository, sao chép `.env.demo.example` thành `.env.demo`. Tạo secrets SQL và JWT riêng. Đặt `ConnectionStrings__DefaultConnection` dùng đúng `DEMO_DB_PASSWORD` và service `sqlserver-demo`. Nếu cần trình diễn upload, cấu hình bucket R2 riêng cho demo; để gửi mail tắt trừ khi đã cấu hình tài khoản gửi demo riêng.
2. Đảm bảo môi trường self-host thật đặt `DemoMode__Enabled=false` và `VITE_ENABLE_DEMO_MODE=false`. Khi triển khai production lần đầu, đổi `Jwt__Key` để vô hiệu hóa các token Admin demo đã cấp trước đó; người dùng hiện tại sẽ phải đăng nhập lại.
3. Mở PowerShell tại thư mục gốc repository và chạy `./deploy-demo.ps1`. Script kiểm tra credentials demo (và dò secrets bị dùng lại từ `.env.selfhost`, nếu có), chỉ khởi động SQL Server demo, tạo `InternalMaintenanceDemoDb` cùng tài khoản ứng dụng có quyền giới hạn, build/chạy API và web rồi chờ health check. API tự áp dụng migrations và nạp dữ liệu mẫu. Stack nằm trong `docker-compose.demo.yml`; frontend được build với base path `/demo/` và gọi API qua `/demo/api`.
4. Giữ web container demo chỉ bind vào `127.0.0.1:5181` (hoặc cổng đặt trong `DEMO_WEB_PORT`). Trong `config.yml` của Cloudflare Tunnel được quản lý trên máy, thêm rule sau trước rule hostname self-host và catch-all:

   ```yaml
   - hostname: maintenance.shopmini.io.vn
     path: ^/demo(/.*)?$
     service: http://127.0.0.1:5181
   ```

   Giữ rule `maintenance.shopmini.io.vn` hiện tại trỏ tới `http://127.0.0.1:5180`. Kiểm tra cấu hình tunnel bằng PowerShell:

   ```powershell
   cloudflared tunnel --config "$env:USERPROFILE\.cloudflared\config.yml" ingress validate
   ```

   Dừng tiến trình `cloudflared` foreground cũ bằng Ctrl+C, sau đó khởi động lại và không thêm `--url`:

   ```powershell
   & 'C:\Program Files (x86)\cloudflared\cloudflared.exe' tunnel --config "$env:USERPROFILE\.cloudflared\config.yml" run maintenance
   ```

   Frontend demo dùng `/demo/` làm base path. Web container bỏ prefix này khi phục vụ assets và proxy API đến `api-demo` trong Compose network riêng. Không cần DNS record mới cho đường dẫn `/demo`.
5. Kiểm tra `/` vẫn phục vụ self-host, `/demo/` mở demo, API demo đi qua `/demo/api` và cả bốn persona Admin, Manager, Technician, Staff đều hoạt động. Xác nhận phiên demo không được đổi role và thao tác Admin chỉ tác động database demo riêng. Sau khi kiểm tra thành công, có thể xóa DNS record cũ `demo.maintenance.shopmini.io.vn` trên Cloudflare nếu không còn dùng.

Endpoint tạo phiên demo chỉ bật khi `DemoMode__Enabled=true`, chỉ chấp nhận bốn persona cố định (bao gồm tài khoản seed `demo.admin@office.vn`), giới hạn 10 request mỗi phút trên mỗi IP nguồn, cấp access token 30 phút và không cấp refresh token. Production mặc định tắt demo mode. Người dùng demo có thể thay đổi dữ liệu demo; các thay đổi này sẽ bị xóa trong lần reset.

### Kết nối database demo bằng DBeaver

SQL Server demo chỉ publish tại `127.0.0.1:1435` trên Docker host, không mở ra mạng LAN. Trong DBeaver, chọn Microsoft SQL Server và nhập Host `127.0.0.1`, Port `1435`, Database `InternalMaintenanceDemoDb`, kiểu xác thực SQL Server Authentication cùng `DEMO_DB_USER` và `DEMO_DB_PASSWORD` trong `.env.demo`. Bật Trust Server Certificate nếu driver yêu cầu. Nếu đổi port mapping trong Compose, áp dụng trên máy demo bằng lệnh sau; thao tác chỉ tạo lại SQL container và giữ named volume dữ liệu:

```powershell
docker compose -f docker-compose.demo.yml --env-file .env.demo up -d --force-recreate sqlserver-demo
```

### Reset dữ liệu

Chạy `./schedule-demo-reset.ps1` một lần trong PowerShell tại thư mục gốc trên máy demo và hoàn tất yêu cầu thông tin tài khoản Windows. Kiểm tra task `InternalMaintenanceDemoReset` trong Task Scheduler, bảo đảm tài khoản chạy task có thể truy cập Docker khi chạy nền. Task chạy hằng ngày lúc 03:00 theo giờ máy chủ.

Muốn reset thủ công, chạy `./reset-demo.ps1 -Confirm`. Script chỉ xóa và tạo lại `InternalMaintenanceDemoDb`, đổi demo JWT key rồi seed lại dữ liệu qua API. Tham số `-Confirm` bắt buộc vì dữ liệu phát sinh trong demo sẽ bị xóa. Task reset dừng riêng `api-demo`, xoay JWT signing key, tạo lại database rồi dựng lại API để chạy migrations và nạp fixture. Việc đổi key vô hiệu hóa access token đã cấp trước reset. Nếu lỗi, xem lịch sử task và `docker logs imm-api-demo`; không trỏ script tới Compose file hoặc database production.

### Ranh giới vận hành và bảo mật

- Production và demo dùng named volume cùng Compose network riêng. SQL demo chỉ bind loopback host ở port `1435` để quản trị cục bộ, không mở ra mạng LAN.
- Demo dùng chung hostname production nhưng được cô lập bằng Compose stack, API và database riêng. Đặt route `/demo` trước route catch-all self-host trong Tunnel config.
- Không đưa credentials database, JWT, R2 hoặc email production vào `.env.demo`.
- Đối chiếu giới hạn tài nguyên demo với khả năng máy chủ. Compose stack riêng trên cùng máy không bảo vệ khi host bị xâm nhập hoặc ngừng hoạt động hoàn toàn.
- Các dòng dữ liệu demo cũ trong database từng phục vụ đăng nhập demo công khai được giữ lại để bảo toàn quan hệ lịch sử. Nếu tái sử dụng database đó cho dữ liệu doanh nghiệp thật, cần rà soát và dọn riêng các dòng này.

The public demo is a separate Compose project with its own SQL Server container, database volume, app credentials, signing key, API and web container. It can share the host with the real system, but must never share its database credentials, volume, R2 bucket, mail account or JWT key with production.

## First deployment

1. From the repository root, copy `.env.demo.example` to `.env.demo`. Generate unique SQL and JWT secrets. Set `ConnectionStrings__DefaultConnection` to the same `DEMO_DB_PASSWORD` and the `sqlserver-demo` service. Configure a dedicated demo R2 bucket if uploads are to be demonstrated; leave mail disabled unless a dedicated demo sender is configured.
2. Ensure the real self-host environment has `DemoMode__Enabled=false` and `VITE_ENABLE_DEMO_MODE=false`. At the first production rollout, rotate `Jwt__Key` to invalidate previously issued shared demo Admin tokens; this signs out all current users, who must log in again.
3. From the repository root in PowerShell, run `./deploy-demo.ps1`. The script validates demo credentials (and checks for reused secrets against `.env.selfhost` when present), starts only the demo SQL Server, provisions `InternalMaintenanceDemoDb` and its restricted app login, builds and starts the demo API/web containers, then waits for health checks. The API applies migrations and seeds demo fixtures. The stack is defined in `docker-compose.demo.yml`; its frontend is built with `/demo/` as its base path and calls `/demo/api`.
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

Run `./schedule-demo-reset.ps1` once from the repository root in PowerShell on the demo host and complete the Windows account prompt. Review the `InternalMaintenanceDemoReset` task in Task Scheduler and confirm its account can access Docker unattended. It runs daily at 03:00 local host time. To reset manually, run `./reset-demo.ps1 -Confirm`; this drops and recreates only `InternalMaintenanceDemoDb`, rotates the demo JWT key, and re-seeds through the API. The confirmation switch is required because demo activity is discarded.

The task stops only `api-demo`, rotates the demo JWT signing key, drops and recreates only `InternalMaintenanceDemoDb`, then recreates the demo API container so it migrates and seeds the fixture data. Key rotation invalidates access tokens from before the reset. If reset fails, inspect the task history and `docker logs imm-api-demo`; do not point the script at the production Compose file or database.

## Operational boundaries

- Production and demo use separate named volumes and Compose networks. The demo SQL service binds only to host loopback at port `1435` for local administration; it is not exposed to LAN interfaces.
- The demo shares the production hostname but remains isolated by its Compose stack, API and database. Keep the `/demo` path route ahead of the self-host catch-all route in the locally-managed Tunnel config.
- Do not place production database, JWT, R2 or email credentials in `.env.demo`.
- Review demo resource limits against the host's available capacity. A separate Compose stack on the same machine does not isolate against host compromise or total host failure.
- Existing demo sample rows in a database that previously served public demo logins are retained to preserve historical relationships. Review and clean those rows separately if that database is being repurposed for real business data.
