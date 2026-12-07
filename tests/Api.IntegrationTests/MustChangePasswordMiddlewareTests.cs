using System.Security.Claims;
using InternalMaintenance.Api.Middleware;
using Microsoft.AspNetCore.Http;

namespace Api.IntegrationTests;

public sealed class MustChangePasswordMiddlewareTests
{
    [Fact]
    public async Task Forced_password_change_blocks_business_api_requests()
    {
        var context = CreateContext("/api/tickets", mustChangePassword: true);
        var nextCalled = false;
        var middleware = new MustChangePasswordMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/change-password")]
    [InlineData("/api/auth/me")]
    [InlineData("/api/auth/logout")]
    public async Task Forced_password_change_allows_required_authentication_routes(string path)
    {
        var context = CreateContext(path, mustChangePassword: true);
        var nextCalled = false;
        var middleware = new MustChangePasswordMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Demo_session_is_not_blocked_by_password_change_gate()
    {
        var context = CreateContext("/api/tickets", mustChangePassword: true, demoSession: true);
        var nextCalled = false;
        var middleware = new MustChangePasswordMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
    }

    private static DefaultHttpContext CreateContext(
        string path,
        bool mustChangePassword,
        bool demoSession = false)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "10"),
            new("mustChangePassword", mustChangePassword.ToString())
        };
        if (demoSession)
            claims.Add(new Claim("demoSession", "true"));

        context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return context;
    }
}
