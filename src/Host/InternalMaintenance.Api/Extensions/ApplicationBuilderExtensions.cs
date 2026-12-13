using InternalMaintenance.Api.Data;
using InternalMaintenance.Api.Middleware;
using InternalMaintenance.Api.Modules.Dashboard;
using InternalMaintenance.Assets.Infrastructure.DependencyInjection;
using InternalMaintenance.Identity.Infrastructure.DependencyInjection;
using InternalMaintenance.Maintenance.Infrastructure.DependencyInjection;
using InternalMaintenance.Organization.Infrastructure.DependencyInjection;
using InternalMaintenance.Persistence;
using InternalMaintenance.Reporting.Infrastructure.DependencyInjection;
using InternalMaintenance.TicketAttachments.Infrastructure.DependencyInjection;
using InternalMaintenance.Vendors.Infrastructure.DependencyInjection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InternalMaintenance.Api.Extensions;

public static class ApplicationBuilderExtensions
{
    public static async Task<WebApplication> UseApplicationPipelineAsync(
        this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        // [STARTUP DB RETRY — CHỜ SQL SERVER CONTAINER RECOVERY KHI VỪA KHỞI ĐỘNG]:
        // Khi vừa bật Docker container (đặc biệt ở môi trường Development chưa có depends_on service_healthy),
        // SQL Server mất khoảng 15-20 giây để mở cổng TCP và hoàn tất Recovery cho InternalMaintenanceDb.
        // Ta bọc retry có kiểm soát riêng cho bước Migrate + Seed (tạo mới DI scope mỗi lần thử để làm sạch kết nối lỗi),
        // thay vì bật EnableRetryOnFailure() toàn cục gây xung đột với các luồng BeginTransactionAsync thủ công.
        const int maxStartupDbAttempts = 6;
        var startupRetryDelay = TimeSpan.FromSeconds(3);

        for (var attempt = 1; attempt <= maxStartupDbAttempts; attempt++)
        {
            try
            {
                using var scope = app.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                // Áp dụng tất cả các Migration chưa thực thi vào Database và đồng bộ schema
                await dbContext.Database.MigrateAsync();

                // [PHÂN TÁCH TÀI KHOẢN QUICK LOGIN GIỮA DEVELOPMENT VÀ PRODUCTION]:
                // - Ở Development: Seed bộ tài khoản Dev (*@test.com).
                // - Ở môi trường demo tách biệt (DemoMode:Enabled = true): nạp fixture persona và ticket mẫu.
                // - Production phục vụ người dùng thật mặc định không seed dữ liệu demo.
                var isProduction = !app.Environment.IsDevelopment();
                var includeDemoData = app.Environment.IsDevelopment() ||
                                      app.Configuration.GetValue<bool>("DemoMode:Enabled", false);
                await SeedData.InitializeAsync(
                    dbContext,
                    includeDemoData,
                    isProduction,
                    app.Configuration["AdminBootstrap:FullName"],
                    app.Configuration["AdminBootstrap:Email"],
                    app.Configuration["AdminBootstrap:TemporaryPassword"]);
                app.Logger.LogInformation(
                    "Database migrations and seed data initialized successfully on attempt {Attempt}/{MaxAttempts} (IsProduction: {IsProduction}, IncludeDemoData: {IncludeDemoData}).",
                    attempt,
                    maxStartupDbAttempts,
                    isProduction,
                    includeDemoData);
                break;
            }
            catch (Exception ex) when (attempt < maxStartupDbAttempts)
            {
                app.Logger.LogWarning(
                    ex,
                    "Database not ready during startup (attempt {Attempt}/{MaxAttempts}). Retrying in {DelaySeconds}s...",
                    attempt,
                    maxStartupDbAttempts,
                    startupRetryDelay.TotalSeconds);
                await Task.Delay(startupRetryDelay);
            }
            catch (Exception ex)
            {
                app.Logger.LogError(
                    ex,
                    "Database initialization/seed failed during startup after {MaxAttempts} attempts.",
                    maxStartupDbAttempts);
            }
        }

        app.UseForwardedHeaders();
        app.UseMiddleware<BffSessionMiddleware>();
        app.UseCors(ServiceCollectionExtensions.FrontendCorsPolicyName);
        app.UseAuthentication();
        app.UseMiddleware<MustChangePasswordMiddleware>();
        app.UseRateLimiter();
        app.UseAuthorization();

        // [FULLSTACKHERO MINIMAL API ENDPOINT PIPELINE]
        // Thay vì dùng app.MapControllers() quét các Controller cồng kềnh ở Host,
        // Host giờ đây chỉ đóng vai trò Composition Root gọi hàm đăng ký Minimal API Endpoints
        // của từng Module. Mỗi Endpoint nằm ngay trong thư mục Features/{FeatureName}/ của Module đó.
        app.MapVendorEndpoints();
        app.MapOrganizationEndpoints();
        app.MapEquipmentEndpoints();
        app.MapIdentityEndpoints();
        app.MapTicketAttachmentEndpoints();
        app.MapReportingEndpoints();
        app.MapMaintenanceEndpoints();
        app.MapDashboardEndpoints();

        // Health Check Endpoint (Giám sát trạng thái API và kết nối Database)
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = async (context, report) =>
            {
                context.Response.ContentType = "application/json";
                var payload = new
                {
                    status = report.Status.ToString(),
                    timestamp = DateTime.UtcNow,
                    durationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
                    components = report.Entries.Select(e => new
                    {
                        name = e.Key,
                        status = e.Value.Status.ToString(),
                        durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2),
                        description = e.Value.Description
                    })
                };
                await context.Response.WriteAsJsonAsync(payload);
            }
        });

        app.MapGet("/", () => Results.Ok(new
        {
            service = "Internal Maintenance API",
            status = "running",
            environment = app.Environment.EnvironmentName
        }));

        return app;
    }
}
