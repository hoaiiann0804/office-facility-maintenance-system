using System.Text;
using InternalMaintenance.Persistence;
using InternalMaintenance.Api.Services;
using InternalMaintenance.Api.Modules.TicketAttachments;
using InternalMaintenance.TicketAttachments.Infrastructure.DependencyInjection;
using InternalMaintenance.Assets.Infrastructure.DependencyInjection;
using InternalMaintenance.Identity.Infrastructure.DependencyInjection;
using InternalMaintenance.Maintenance.Infrastructure.DependencyInjection;
using InternalMaintenance.Reporting.Infrastructure.DependencyInjection;
using InternalMaintenance.Organization.Infrastructure.DependencyInjection;
using InternalMaintenance.Vendors.Infrastructure.DependencyInjection;
using InternalMaintenance.Api.Modules.Reports;
using InternalMaintenance.Api.Services.Implementation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.Threading.RateLimiting;
using System.Net;

namespace InternalMaintenance.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public const string FrontendCorsPolicyName = "FrontendCors";

    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment = false)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Missing connection string: ConnectionStrings:DefaultConnection (or environment variable ConnectionStrings__DefaultConnection)");
        }

        // AddDbContext mặc định tạo context Scoped. Store của Maintenance và gateway của Equipment
        // vì thế nhận cùng một instance trong request; use case đổi trạng thái chỉ SaveChanges một lần
        // để Ticket, Equipment, vendor log và history commit/rollback cùng nhau trong SQL Server.
        // [LƯU Ý VỀ TRANSIENT RETRY]: Chủ đích KHÔNG bật EnableRetryOnFailure() toàn cục ở đây vì hệ thống có
        // các luồng dùng manual transaction (BeginTransactionAsync tại SlaMonitorWorker, GoogleLoginHandler,
        // ConfirmAttachmentHandler) sẽ xung đột với SqlServerRetryingExecutionStrategy. Thay vào đó, việc chờ
        // SQL Server container khởi động/recovery được xử lý bằng vòng lặp retry riêng lúc Startup ở ApplicationBuilderExtensions.
        services.AddDbContext<AppDbContext>(options =>
            // Migration vẫn được quản lý trong API host; DbContext/mapping chuyển sang Persistence.
            // Ghi rõ assembly để EF runtime và dotnet ef tiếp tục tìm đúng lịch sử migration hiện có.
            options.UseSqlServer(connectionString, sql =>
                sql.MigrationsAssembly(typeof(ServiceCollectionExtensions).Assembly.GetName().Name)));

        // DP key ring cần nằm trên storage persistent; nếu mất key, server không thể giải mã refresh token của session.
        var dataProtectionPath = configuration["DataProtection:KeysPath"];
        var dataProtection = services.AddDataProtection();
        if (!string.IsNullOrWhiteSpace(dataProtectionPath))
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath));

        // Health Checks: Giám sát trạng thái API và kết nối SQL Server
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

        // Chỉ tin forwarded headers từ proxy đã khai báo; không để client Internet tự giả IP
        // để né rate limit hoặc làm sai log địa chỉ truy cập.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders =
                ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var proxy in configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
            {
                if (IPAddress.TryParse(proxy, out var address))
                    options.KnownProxies.Add(address);
            }

            foreach (var network in configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
            {
                var parts = network.Split('/', 2);
                if (parts.Length == 2 && IPAddress.TryParse(parts[0], out var prefix) &&
                    int.TryParse(parts[1], out var prefixLength))
                    options.KnownIPNetworks.Add(new System.Net.IPNetwork(prefix, prefixLength));
            }
        });

        var allowedOrigins = configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? [];

        // Production/demo stacks trust only explicitly configured origins. Local development may
        // use localhost; broad preview/tunnel suffix matching would cross the demo/production boundary.
        services.AddCors(options =>
        {
            options.AddPolicy(FrontendCorsPolicyName, policy =>
            {
                policy.SetIsOriginAllowed(origin =>
                    allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase) ||
                    (isDevelopment && Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
                     (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                      uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase))))
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
            });
        });

        var jwtKey = GetRequiredConfigurationValue(configuration, "Jwt:Key");
        var jwtIssuer = GetRequiredConfigurationValue(configuration, "Jwt:Issuer");
        var jwtAudience = GetRequiredConfigurationValue(configuration, "Jwt:Audience");

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtIssuer,
                    ValidateAudience = true,
                    ValidAudience = jwtAudience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey)
                    ),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
            });

        services.AddAuthorization();
        // Self-host chỉ nhận traffic công khai qua Cloudflare Tunnel và Nginx; Cloudflare ghi đè header IP này.
        // Hệ thống triển khai ngoài Cloudflare phải đặt header tương ứng hoặc để rỗng để dùng peer IP.
        var trustedClientIpHeader = configuration["RateLimit:TrustedClientIpHeader"] ?? "CF-Connecting-IP";
        var globalPermitLimit = configuration.GetValue("RateLimit:GlobalPermitLimitPerMinute", 300);
        var authPermitLimit = configuration.GetValue("RateLimit:AuthPermitLimitPerMinute", 10);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (rejection, cancellationToken) =>
            {
                var httpContext = rejection.HttpContext;
                var retryAfter = rejection.Lease.TryGetMetadata(MetadataName.RetryAfter, out var leaseRetryAfter)
                    ? leaseRetryAfter
                    : TimeSpan.FromMinutes(1);
                var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
                var endpoint = httpContext.GetEndpoint();
                var policy = endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? "global";
                var clientIp = GetClientIpPartitionKey(httpContext, trustedClientIpHeader);

                // Log đủ dữ kiện để dev tìm đúng lần bị chặn; tuyệt đối không ghi body đăng nhập/token.
                httpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("ApiRateLimit")
                    .LogWarning(
                        "Rate limit rejected request. Policy={RateLimitPolicy} Method={HttpMethod} Path={RequestPath} ClientIp={ClientIp} RetryAfterSeconds={RetryAfterSeconds}",
                        policy,
                        httpContext.Request.Method,
                        httpContext.Request.Path.Value,
                        clientIp,
                        retryAfterSeconds);

                httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                await httpContext.Response.WriteAsJsonAsync(new
                {
                    message = "Too many requests. Please wait before trying again.",
                    retryAfterSeconds
                }, cancellationToken);
            };
            // Giới hạn rộng toàn API để một client không thể chiếm hết tài nguyên bằng lưu lượng lớn.
            // Mức này cố ý rộng hơn policy đăng nhập để thao tác nghiệp vụ bình thường không bị bóp quá chặt.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase) ||
                context.Request.Path.Equals("/", StringComparison.OrdinalIgnoreCase)
                    ? RateLimitPartition.GetNoLimiter("health-check")
                    : RateLimitPartition.GetFixedWindowLimiter(
                        GetClientIpPartitionKey(context, trustedClientIpHeader),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = globalPermitLimit,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true
                        }));

            options.AddPolicy("auth", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    GetClientIpPartitionKey(context, trustedClientIpHeader),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = authPermitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));

            options.AddPolicy("demo-session", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    GetClientIpPartitionKey(context, trustedClientIpHeader),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.Converters.Add(new InternalMaintenance.Api.Common.UtcDateTimeJsonConverter());
        });
        // Các route HTTP được đăng ký bằng Minimal API; không nạp MVC controller vào ApiExplorer/Swagger.
        // Controller cũ vẫn được giữ trong source nhưng không được MapControllers() và không phải API đang chạy.
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen();
        
        services.AddHttpClient();
        services.AddHttpContextAccessor();

        services.AddTicketAttachmentsModule(configuration);
        services.AddTicketAttachmentActorContext();
        // Host biết cách lắp module, nhưng không phải biết từng implementation bên trong module.
        services.AddMaintenanceModule(configuration);
        services.AddEquipmentModule();
        services.AddIdentityModule();
        services.AddOrganizationModule();
        services.AddVendorModule();
        services.AddReportingModule();
        services.AddReportsModule();
        // CurrentUserService đọc claims HTTP và được nhiều module dùng; đây là adapter theo request
        // của Host, còn JWT token generator được đăng ký trong IdentityModuleRegistration.
        services.AddScoped<CurrentUserService>();

        return services;
    }

    private static string GetRequiredConfigurationValue(
        IConfiguration configuration,
        string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"{key} is missing from configuration/environment variables");
        }

        return value;
    }

    private static string GetClientIpPartitionKey(HttpContext context, string? trustedHeaderName)
    {
        // Chỉ đọc header IP khi vận hành chủ động cấu hình ingress tin cậy (ví dụ Cloudflare Tunnel).
        // Nếu không cấu hình, dùng địa chỉ peer đã qua ForwardedHeaders middleware.
        if (!string.IsNullOrWhiteSpace(trustedHeaderName) &&
            context.Request.Headers.TryGetValue(trustedHeaderName, out var headerValue) &&
            System.Net.IPAddress.TryParse(headerValue.ToString(), out var clientIp))
            return clientIp.ToString();

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
