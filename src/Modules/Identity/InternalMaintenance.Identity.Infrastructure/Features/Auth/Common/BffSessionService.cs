using System.Security.Cryptography;
using System.Text;
using InternalMaintenance.BuildingBlocks.Results;
using InternalMaintenance.Identity.Application;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;

/// <summary>
/// Quản lý server-side session cho BFF. Cookie chỉ chứa secret ngẫu nhiên; SQL giữ JWT và refresh token đã protect.
/// </summary>
public sealed class BffSessionService(
    AppDbContext db,
    IDataProtectionProvider protectionProvider,
    IAuthService authService,
    JwtTokenService jwtTokenService,
    IConfiguration configuration)
{
    public string SessionCookieName => configuration["Bff:SessionCookieName"] ?? "im-session";
    public string CsrfCookieName => configuration["Bff:CsrfCookieName"] ?? "XSRF-TOKEN";
    private string CookiePath => configuration["Bff:CookiePath"] ?? "/";
    public const string CsrfHeaderName = "X-XSRF-TOKEN";
    private readonly IDataProtector _protector = protectionProvider.CreateProtector("InternalMaintenance.Bff.RefreshToken.v1");
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> RefreshLocks = new();

    public async Task<BffAuthResponse> StartAsync(HttpContext context, LoginResponse response, CancellationToken cancellationToken)
    {
        // Nếu browser đang đăng nhập, thu hồi phiên cũ trước khi thay bằng phiên mới trên tab này.
        await RevokeCurrentAsync(context, cancellationToken);
        var sessionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var csrfToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var isDemo = string.IsNullOrWhiteSpace(response.RefreshToken);
        var now = DateTime.UtcNow;
        var session = new BffSession
        {
            Id = Guid.NewGuid(),
            UserId = response.User.Id,
            SessionKeyHash = Hash(sessionKey),
            CsrfToken = csrfToken,
            ProtectedAccessToken = _protector.Protect(response.AccessToken),
            ProtectedRefreshToken = isDemo ? null : _protector.Protect(response.RefreshToken),
            AccessTokenExpiresAt = now.AddMinutes(response.ExpiresInMinutes),
            ExpiresAt = isDemo ? now.AddMinutes(response.ExpiresInMinutes) : now.AddDays(jwtTokenService.GetRefreshTokenLifeTime()),
            IsDemoSession = isDemo,
            CreatedAt = now
        };
        db.BffSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        SetSessionCookie(context, sessionKey, session.ExpiresAt);
        SetCsrfCookie(context, csrfToken);
        return ToResponse(response.User, response.MustChangePassword, isDemo, csrfToken);
    }

    public async Task<BffAuthResponse?> RefreshCurrentAsync(HttpContext context, CancellationToken cancellationToken, bool force = false)
    {
        var cookieKey = context.Request.Cookies[SessionCookieName];
        if (string.IsNullOrWhiteSpace(cookieKey)) return null;
        var gate = RefreshLocks.GetOrAdd(Hash(cookieKey), _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var session = await FindCurrentAsync(context, cancellationToken);
            if (session is null || session.IsDemoSession || string.IsNullOrEmpty(session.ProtectedRefreshToken))
                return null;
            // Một request khác trong cùng worker có thể đã refresh session trong lúc request này chờ lock.
            if (!force && session.AccessTokenExpiresAt > DateTime.UtcNow.AddMinutes(1))
            {
                var currentUser = await authService.GetCurrentUserAsync(session.UserId);
                return currentUser.IsSuccess
                    ? ToResponse(currentUser.Data!, currentUser.Data!.MustChangePassword, session.IsDemoSession, session.CsrfToken)
                    : null;
            }

            try
            {
                // Refresh token chỉ được giải mã trong server để gọi luồng rotation đang có.
                var refreshToken = _protector.Unprotect(session.ProtectedRefreshToken!);
                var result = await authService.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = refreshToken });
                if (!result.IsSuccess)
                {
                    await RevokeAsync(session, cancellationToken);
                    DeleteCookies(context);
                    return null;
                }

                var userResult = await authService.GetCurrentUserAsync(session.UserId);
                if (!userResult.IsSuccess)
                {
                    await RevokeAsync(session, cancellationToken);
                    DeleteCookies(context);
                    return null;
                }

                session.ProtectedAccessToken = _protector.Protect(result.Data!.AccessToken);
                session.ProtectedRefreshToken = _protector.Protect(result.Data.RefreshToken);
                session.AccessTokenExpiresAt = DateTime.UtcNow.AddMinutes(result.Data.ExpiresInMinutes);
                session.ExpiresAt = DateTime.UtcNow.AddDays(jwtTokenService.GetRefreshTokenLifeTime());
                await db.SaveChangesAsync(cancellationToken);
                SetSessionCookie(context, context.Request.Cookies[SessionCookieName]!, session.ExpiresAt);
                SetCsrfCookie(context, session.CsrfToken);
                return ToResponse(userResult.Data!, userResult.Data!.MustChangePassword, false, session.CsrfToken);
            }
            catch (CryptographicException)
            {
                await RevokeAsync(session, cancellationToken);
                DeleteCookies(context);
                return null;
            }
        }
        finally { gate.Release(); }
    }

    public async Task<BffSession?> FindCurrentAsync(HttpContext context, CancellationToken cancellationToken)
    {
        if (!context.Request.Cookies.TryGetValue(SessionCookieName, out var key) || string.IsNullOrWhiteSpace(key))
            return null;
        return await db.BffSessions.FirstOrDefaultAsync(
            session => session.SessionKeyHash == Hash(key) && !session.IsRevoked && session.ExpiresAt > DateTime.UtcNow,
            cancellationToken);
    }

    public string GetAccessToken(BffSession session) => _protector.Unprotect(session.ProtectedAccessToken);

    public async Task RevokeCurrentAsync(HttpContext context, CancellationToken cancellationToken)
    {
        var session = await FindCurrentAsync(context, cancellationToken);
        if (session is not null)
            await RevokeAsync(session, cancellationToken);
        DeleteCookies(context);
    }

    private void SetSessionCookie(HttpContext context, string key, DateTime expiresAt)
    {
        context.Response.Cookies.Append(SessionCookieName, key, new CookieOptions
        {
            HttpOnly = true,
            Secure = IsSecureRequest(context),
            SameSite = GetSameSite(context),
            Path = CookiePath,
            Expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc)),
            IsEssential = true
        });
    }

    public void SetCsrfCookie(HttpContext context, string csrfToken)
    {
        context.Response.Cookies.Append(CsrfCookieName, csrfToken, new CookieOptions
        {
            HttpOnly = false,
            Secure = IsSecureRequest(context),
            SameSite = GetSameSite(context),
            Path = CookiePath,
            IsEssential = true
        });
    }

    public void DeleteCookies(HttpContext context)
    {
        context.Response.Cookies.Delete(SessionCookieName, new CookieOptions { Path = CookiePath, Secure = IsSecureRequest(context), SameSite = GetSameSite(context) });
        context.Response.Cookies.Delete(CsrfCookieName, new CookieOptions { Path = CookiePath, Secure = IsSecureRequest(context), SameSite = GetSameSite(context) });
    }

    public static BffAuthResponse ToResponse(AuthUserResponse user, bool mustChangePassword, bool isDemo, string? csrfToken = null) => new()
    {
        User = user,
        MustChangePassword = mustChangePassword,
        IsDemoSession = isDemo,
        CsrfToken = csrfToken
    };

    private async Task RevokeAsync(BffSession session, CancellationToken cancellationToken)
    {
        session.IsRevoked = true;
        session.RevokedAt = DateTime.UtcNow;
        if (!string.IsNullOrEmpty(session.ProtectedRefreshToken))
        {
            try
            {
                var token = _protector.Unprotect(session.ProtectedRefreshToken);
                await authService.LogoutAsync(new LogoutRequest { RefreshToken = token });
            }
            catch (CryptographicException)
            {
                // Phiên vẫn phải bị đóng trong DB dù key ring không còn giải mã được refresh token.
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool IsSecureRequest(HttpContext context) => context.Request.IsHttps ||
        !(context.Request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
          context.Request.Host.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase));

    private static SameSiteMode GetSameSite(HttpContext context)
    {
        var origin = context.Request.Headers.Origin.ToString();
        return Uri.TryCreate(origin, UriKind.Absolute, out var parsed) &&
               !string.Equals(parsed.Host, context.Request.Host.Host, StringComparison.OrdinalIgnoreCase)
            ? SameSiteMode.None
            : SameSiteMode.Lax;
    }
}
