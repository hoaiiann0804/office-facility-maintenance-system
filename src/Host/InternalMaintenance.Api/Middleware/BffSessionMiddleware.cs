using System.Security.Cryptography;
using System.Text;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using Microsoft.Extensions.Configuration;

namespace InternalMaintenance.Api.Middleware;

/// <summary>
/// Chuyển opaque BFF cookie thành Bearer identity nội bộ để các endpoint [Authorize] giữ nguyên.
/// Đồng thời bảo vệ request dùng cookie khỏi CSRF bằng Origin check và double-submit token.
/// </summary>
public sealed class BffSessionMiddleware(RequestDelegate next, IConfiguration configuration)
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET", "HEAD", "OPTIONS", "TRACE"
    };

    public async Task InvokeAsync(HttpContext context, BffSessionService sessions)
    {
        // The demo reverse proxy removes /demo before forwarding to the API. Restore it
        // as PathBase so BFF cookies use /demo and remain isolated from the self-host app.
        // This also makes session/CSRF cookies available to requests under /demo/api.
        if (string.Equals(configuration["Bff:CookiePath"], "/demo", StringComparison.Ordinal) &&
            context.Request.PathBase != "/demo")
        {
            context.Request.PathBase = "/demo";
        }

        var hasSessionCookie = context.Request.Cookies.ContainsKey(sessions.SessionCookieName);
        if (!SafeMethods.Contains(context.Request.Method))
        {
            // Origin được so khớp với origin public sau ForwardedHeaders; không tin Origin tùy ý do client gửi.
            var origin = context.Request.Headers.Origin.ToString();
            if (!hasSessionCookie && string.IsNullOrWhiteSpace(origin))
            {
                await next(context);
                return;
            }
            var parsed = Uri.TryCreate(origin, UriKind.Absolute, out var parsedOrigin);
            var isSameOrigin = parsed &&
                               string.Equals(parsedOrigin!.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase) &&
                               (!context.Request.IsHttps || parsedOrigin.Scheme == "https");
            var isConfiguredOrigin = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
                .Any(allowed => string.Equals(allowed.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
            if (!isSameOrigin && !isConfiguredOrigin)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = "Request origin is not allowed." });
                return;
            }

        }

        var isSafeMethod = SafeMethods.Contains(context.Request.Method);
        var skipRefresh = context.Request.Path.Equals("/api/auth/refresh-token", StringComparison.OrdinalIgnoreCase) ||
                          context.Request.Path.Equals("/api/auth/logout", StringComparison.OrdinalIgnoreCase);
        var session = await sessions.FindCurrentAsync(context, context.RequestAborted);
        var isLoginRequest = context.Request.Path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
                             context.Request.Path.Equals("/api/auth/google", StringComparison.OrdinalIgnoreCase) ||
                             context.Request.Path.Equals("/api/auth/demo-session", StringComparison.OrdinalIgnoreCase);
        if (!isSafeMethod && hasSessionCookie && !isLoginRequest)
        {
            var cookieToken = context.Request.Cookies[sessions.CsrfCookieName];
            var headerToken = context.Request.Headers[BffSessionService.CsrfHeaderName].ToString();
            if (session is null || !FixedEquals(cookieToken, session.CsrfToken) ||
                !FixedEquals(headerToken, session.CsrfToken))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = "CSRF validation failed." });
                return;
            }
        }

        if (session is not null)
        {
            // Gia hạn trước khi access JWT hết hạn. Demo session không có refresh token nên hết hạn đúng giới hạn đã cấu hình.
            if (!skipRefresh && session.AccessTokenExpiresAt <= DateTime.UtcNow.AddMinutes(1))
            {
                var refreshed = await sessions.RefreshCurrentAsync(context, context.RequestAborted);
                if (refreshed is null)
                {
                    sessions.DeleteCookies(context);
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
                session = await sessions.FindCurrentAsync(context, context.RequestAborted);
            }

            if (session is not null)
            {
                try
                {
                    context.Request.Headers.Authorization = $"Bearer {sessions.GetAccessToken(session)}";
                }
                catch (CryptographicException)
                {
                    await sessions.RevokeCurrentAsync(context, context.RequestAborted);
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
            }
        }
        else if (hasSessionCookie)
        {
            sessions.DeleteCookies(context);
        }

        await next(context);
    }

    private static bool FixedEquals(string? left, string right) =>
        !string.IsNullOrEmpty(left) && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
