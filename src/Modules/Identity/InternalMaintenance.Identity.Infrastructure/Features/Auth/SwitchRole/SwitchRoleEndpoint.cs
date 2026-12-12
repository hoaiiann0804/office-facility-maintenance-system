using System.Security.Claims;
using InternalMaintenance.BuildingBlocks.Security;
using InternalMaintenance.Identity.Application;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.SwitchRole;

/// <summary>
/// [MINIMAL API ENDPOINT - CHUYỂN ĐỔI VAI TRÒ (DEV/DEMO)]
///
/// - Luồng đi (Request Flow):
///   HTTP POST /api/auth/switch-role
///     -> SwitchRoleEndpoint.MapSwitchRoleEndpoint(...)
///     -> Lấy UserId từ ClaimsPrincipal
///     -> IAuthService.SwitchRoleAsync(...) (điều phối xuống SwitchRoleHandler)
///     -> Trả về HTTP 200 OK kèm LoginResponse mới.
/// </summary>
public static class SwitchRoleEndpoint
{
    public static RouteHandlerBuilder MapSwitchRoleEndpoint(this IEndpointRouteBuilder group)
    {
        return group.MapPost("switch-role", async (
            [FromBody] SwitchRoleRequest request,
            ClaimsPrincipal user,
            IAuthService authService,
            BffSessionService sessions,
            HttpContext context,
            CancellationToken cancellationToken,
            IHostEnvironment environment,
            IConfiguration configuration) =>
        {
            // A demo session is a public, bounded persona; changing its role would turn it into
            // an unrestricted privilege-escalation path even when the demo stack is isolated.
            if (string.Equals(user.FindFirst("demoSession")?.Value, "true", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Json(
                    new { message = "Demo sessions cannot switch roles." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            // [FIX G-02 - PHÂN TÁCH MÔI TRƯỜNG DEVELOPMENT / DEMO VÀ PRODUCTION]:
            // Cho phép chuyển đổi vai trò nhanh khi đang ở môi trường Development HOẶC khi chủ động bật
            // cờ cấu hình "DemoMode:Enabled": true (phục vụ nhà tuyển dụng/người dùng test nhanh).
            // Trên Production thật ("DemoMode:Enabled": false), chặn hoàn toàn với HTTP 403 Forbidden.
            var isDemoModeEnabled = environment.IsDevelopment() ||
                                    configuration.GetValue<bool>("DemoMode:Enabled");
            if (!isDemoModeEnabled)
            {
                return Results.Json(
                    new { message = "Role switching is disabled in Production environment." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var currentUserId = user.GetRequiredUserId();
            var result = await authService.SwitchRoleAsync(currentUserId, request);
            return result.IsSuccess
                ? Results.Ok(await sessions.StartAsync(context, result.Data!, cancellationToken))
                : Results.Json(new { message = result.Message }, statusCode: result.StatusCode);
        })
        .RequireAuthorization()
        .WithName("SwitchRole")
        .Produces<BffAuthResponse>(StatusCodes.Status200OK);
    }
}

