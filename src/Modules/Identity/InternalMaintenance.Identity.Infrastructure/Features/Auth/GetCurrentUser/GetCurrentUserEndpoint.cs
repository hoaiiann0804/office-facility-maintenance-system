using System.Security.Claims;
using InternalMaintenance.BuildingBlocks.Security;
using InternalMaintenance.Identity.Application;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.GetCurrentUser;

/// <summary>
/// [MINIMAL API ENDPOINT - LẤY THÔNG TIN USER HIỆN TẠI]
///
/// - Luồng đi (Request Flow):
///   HTTP GET /api/auth/me
///     -> GetCurrentUserEndpoint.MapGetCurrentUserEndpoint(...)
///     -> Lấy UserId từ ClaimsPrincipal
///     -> IAuthService.GetCurrentUserAsync(...) (điều phối xuống GetCurrentUserHandler)
///     -> Trả về HTTP 200 OK kèm AuthUserResponse.
/// </summary>
public static class GetCurrentUserEndpoint
{
    public static RouteHandlerBuilder MapGetCurrentUserEndpoint(this IEndpointRouteBuilder group)
    {
        return group.MapGet("me", async (
            ClaimsPrincipal user,
            IAuthService authService,
            BffSessionService sessions,
            HttpContext context) =>
        {
            var currentUserId = user.GetRequiredUserId();
            var result = await authService.GetCurrentUserAsync(currentUserId);
            var session = await sessions.FindCurrentAsync(context, context.RequestAborted);
            if (!result.IsSuccess && result.StatusCode is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden or StatusCodes.Status404NotFound)
            {
                // Tài khoản bị khóa/xóa thì không giữ BFF session có thể tiếp tục phát JWT.
                await sessions.RevokeCurrentAsync(context, context.RequestAborted);
                session = null;
            }
            if (session is not null)
                sessions.SetCsrfCookie(context, session.CsrfToken);
            return result.IsSuccess
                ? Results.Ok(BffSessionService.ToResponse(result.Data!, result.Data!.MustChangePassword, session?.IsDemoSession ?? false, session?.CsrfToken))
                : Results.Json(new { message = result.Message }, statusCode: result.StatusCode);
        })
        .RequireAuthorization()
        .WithName("Me")
        .Produces<BffAuthResponse>(StatusCodes.Status200OK);
    }
}

