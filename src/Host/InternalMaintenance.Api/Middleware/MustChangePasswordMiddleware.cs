using System.Security.Claims;

namespace InternalMaintenance.Api.Middleware;

/// <summary>
/// Đảm bảo tài khoản đang dùng mật khẩu tạm chỉ hoàn tất xác thực cơ bản, không thao tác nghiệp vụ.
/// </summary>
public sealed class MustChangePasswordMiddleware(RequestDelegate next)
{
    private static readonly PathString[] AllowedPaths =
    [
        new("/api/auth/login"),
        new("/api/auth/google"),
        new("/api/auth/demo-session"),
        new("/api/auth/me"),
        new("/api/auth/change-password"),
        new("/api/auth/refresh-token"),
        new("/api/auth/logout")
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        var isApiRequest = context.Request.Path.StartsWithSegments("/api");
        var mustChangePassword = string.Equals(
            context.User.FindFirst("mustChangePassword")?.Value,
            bool.TrueString,
            StringComparison.OrdinalIgnoreCase);
        var isDemoSession = string.Equals(
            context.User.FindFirst("demoSession")?.Value,
            bool.TrueString,
            StringComparison.OrdinalIgnoreCase);

        if (isApiRequest && context.User.Identity?.IsAuthenticated == true &&
            mustChangePassword && !isDemoSession &&
            !AllowedPaths.Any(path => context.Request.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            // Chính sách nghiệp vụ: mật khẩu tạm chỉ đủ để hoàn tất đổi mật khẩu; không cho đọc/ghi dữ liệu.
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                message = "Please change your password before using the system."
            });
            return;
        }

        await next(context);
    }
}
