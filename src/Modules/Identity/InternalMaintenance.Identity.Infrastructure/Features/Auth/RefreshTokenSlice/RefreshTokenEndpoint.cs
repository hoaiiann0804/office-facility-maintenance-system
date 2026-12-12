using InternalMaintenance.Identity.Application;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.RateLimiting;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.RefreshTokenSlice;

/// <summary>
/// [MINIMAL API ENDPOINT - LÀM MỚI ACCESS TOKEN (REFRESH TOKEN ROTATION)]
///
/// - Luồng đi (Request Flow):
///   HTTP POST /api/auth/refresh-token
///     -> RefreshTokenEndpoint.MapRefreshTokenEndpoint(...)
///     -> IAuthService.RefreshTokenAsync(...) (điều phối xuống RefreshTokenHandler)
///     -> Trả về HTTP 200 OK kèm RefreshTokenResponse.
/// </summary>
public static class RefreshTokenEndpoint
{
    public static RouteHandlerBuilder MapRefreshTokenEndpoint(this IEndpointRouteBuilder group)
    {
        return group.MapPost("refresh-token", async (
            BffSessionService sessions,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var response = await sessions.RefreshCurrentAsync(context, cancellationToken, force: true);
            return response is not null
                ? Results.Ok(response)
                : Results.Unauthorized();
        })
        .AllowAnonymous()
        .RequireRateLimiting("auth")
        .WithName("RefreshToken")
        .Produces<BffAuthResponse>(StatusCodes.Status200OK);
    }
}

