using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.DemoSession;

public static class DemoSessionEndpoint
{
    public static RouteHandlerBuilder MapDemoSessionEndpoint(this IEndpointRouteBuilder group)
    {
        return group.MapPost("demo-session", async (
            [FromBody] DemoSessionRequest request,
            DemoSessionHandler handler,
            BffSessionService sessions,
            HttpContext context,
            IConfiguration configuration,
            CancellationToken cancellationToken) =>
        {
            // The endpoint is available only in the isolated demo deployment, never by default.
            if (!configuration.GetValue<bool>("DemoMode:Enabled"))
                return Results.NotFound();

            var response = await handler.HandleAsync(request, cancellationToken);
            return response is null
                ? Results.BadRequest(new { message = "Unsupported or unavailable demo persona." })
                : Results.Ok(await sessions.StartAsync(context, response, cancellationToken));
        })
        .AllowAnonymous()
        .RequireRateLimiting("demo-session")
        .WithName("CreateDemoSession")
        .Produces<BffAuthResponse>(StatusCodes.Status200OK);
    }
}
