using System.Security.Claims;
using InternalMaintenance.BuildingBlocks.Security;
using InternalMaintenance.Identity.Application;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.ChangePassword;

/// <summary>
/// [MINIMAL API ENDPOINT - ĐỔI MẬT KHẨU CÁ NHÂN]
///
/// - Luồng đi (Request Flow):
///   HTTP POST /api/auth/change-password
///     -> ChangePasswordEndpoint.MapChangePasswordEndpoint(...)
///     -> Lấy UserId từ ClaimsPrincipal
///     -> IAuthService.ChangePasswordAsync(...) (điều phối xuống ChangePasswordHandler)
///     -> Trả về HTTP 200 OK hoặc mã lỗi từ ServiceResult.
/// </summary>
public static class ChangePasswordEndpoint
{
    public static RouteHandlerBuilder MapChangePasswordEndpoint(this IEndpointRouteBuilder group)
    {
        return group.MapPost("change-password", async (
            [FromBody] ChangePasswordRequest request,
            ClaimsPrincipal user,
            IAuthService authService,
            AuthTokenIssuer tokenIssuer,
            AppDbContext db,
            BffSessionService sessions,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var currentUserId = user.GetRequiredUserId();
            var result = await authService.ChangePasswordAsync(currentUserId, request);
            if (!result.IsSuccess)
                return Results.Json(new { message = result.Message }, statusCode: result.StatusCode);

            // Password changes revoke all old sessions and refresh tokens. Issue a fresh session
            // for this browser with the updated mustChangePassword=false claim; other devices stay signed out.
            var changedUser = await db.Users
                .Include(candidate => candidate.Role)
                .SingleAsync(candidate => candidate.Id == currentUserId, cancellationToken);
            var loginResponse = await tokenIssuer.IssueLoginResponseAsync(changedUser, cancellationToken);
            var sessionResponse = await sessions.StartAsync(context, loginResponse, cancellationToken);

            return Results.Ok(new ChangePasswordResponse
            {
                Message = "Password changed successfully.",
                User = sessionResponse.User,
                MustChangePassword = sessionResponse.MustChangePassword,
                IsDemoSession = sessionResponse.IsDemoSession,
                CsrfToken = sessionResponse.CsrfToken
            });
        })
        .RequireAuthorization()
        .WithName("ChangePassword");
    }
}

