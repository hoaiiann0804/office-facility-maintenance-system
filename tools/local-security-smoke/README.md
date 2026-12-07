# Local Security Smoke Dashboard

Dashboard local không cần Postman hay package mới. Nó kiểm tra 7 case bảo mật bằng API Development và hiển thị trạng thái đạt/lỗi ngay trên trang.

## Chạy

1. Đảm bảo SQL Development đang chạy, `.env` trỏ tới database local, và API được chạy bằng environment `Development`:

   ```powershell
   docker compose up -d sqlserver-dev
   dotnet run --project src/Host/InternalMaintenance.Api --launch-profile http
   ```

2. Mở terminal khác ở thư mục gốc repo:

   ```powershell
   node tools/local-security-smoke/server.mjs
   ```

3. Mở `http://127.0.0.1:4177`, bấm **Kiểm tra môi trường**. Chỉ khi API `/` trả `environment=Development`, các case mới được bật.

Không dùng dashboard với môi trường Production. Server UI chỉ bind `127.0.0.1`, URL API bị giới hạn ở localhost.

## Bảy case

| Case | Hành vi | Điều kiện đạt |
|---|---|---|
| 1 | Đăng nhập Staff Development; đọc `/api/auth/me` và `/api/tickets` | 200, `MustChangePassword=false` |
| 2 | Tạo hoặc reset `security-smoke@local.test`, thử API nghiệp vụ | `/auth/me` 200, `/tickets` 403 |
| 3 | Admin reset disposable user có refresh token | Refresh cũ 401; mật khẩu tạm mới đăng nhập được và buộc đổi |
| 4 | Disposable user đổi mật khẩu | Refresh cũ 401; login mật khẩu mới thành công và cờ buộc đổi tắt |
| 5 | Google login bằng ID token email chưa provision | Google login 403; user không xuất hiện trong DB |
| 6 | 12 lần login sai liên tục | Thấy 401 và 429 trong cùng lượt |
| 7 | 320 GET `/api/auth/me` | Thấy 200 trước quota và 429 sau quota; không có lỗi khác |

Case 2–4 dùng cố định một tài khoản disposable local. Case 2 tạo tài khoản lần đầu; các lần chạy tiếp theo reset mật khẩu tài khoản đó. Không dùng tài khoản nhân viên thật làm fixture.

Case 3 cần chạy sau Case 2; Case 4 cần chạy sau Case 3. Case 5 cần ID token Google hợp lệ cho một email chưa tồn tại trong database Development. Token chỉ nằm trong bộ nhớ trang.

Case 6 và 7 đợi 65 giây để cửa sổ quota sạch. Đóng frontend local và các tool khác đang gọi API trong lúc chạy hai case burst. Case 7 gửi nhiều request chỉ đọc và có thể làm API/SQL local bận trong thời gian ngắn.

## Dọn fixture

Runner không xóa user tự động để tránh thao tác phá dữ liệu. Sau khi test, có thể để lại `security-smoke@local.test` trong database Development hoặc xóa riêng qua công cụ quản trị database local. Không xóa volume/database để dọn tài khoản.
