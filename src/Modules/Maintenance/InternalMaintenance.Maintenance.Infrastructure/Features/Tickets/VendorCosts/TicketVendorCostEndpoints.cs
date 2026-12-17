using System.Security.Claims;
using InternalMaintenance.BuildingBlocks.Security;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.Common;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.VendorCosts;

public static class TicketVendorCostEndpoints
{
    public static RouteGroupBuilder MapTicketVendorCostEndpoints(this RouteGroupBuilder group)
    {
        var financialReview = new AuthorizeAttribute { Roles = $"{UserRoles.Admin},{UserRoles.Manager}" };

        group.MapPatch("vendor-logs/{vendorLogId:int}/cost", UpdateCostAsync)
            .RequireAuthorization(financialReview)
            .WithName("UpdateTicketVendorCost")
            .Produces<TicketVendorCostResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        group.MapGet("vendor-logs/{vendorLogId:int}/cost-history", GetCostHistoryAsync)
            .RequireAuthorization(financialReview)
            .WithName("GetTicketVendorCostHistory")
            .Produces<IReadOnlyList<TicketVendorCostHistoryResponse>>()
            .Produces(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> UpdateCostAsync(
        int vendorLogId,
        UpdateTicketVendorCostRequest request,
        ClaimsPrincipal user,
        AppDbContext db,
        TicketVisibilityFilter visibility,
        CancellationToken cancellationToken)
    {
        var log = await db.TicketVendorLogs
            .SingleOrDefaultAsync(item => item.Id == vendorLogId, cancellationToken);
        if (log is null)
            return Results.NotFound(new { message = "Vendor record not found." });

        var actor = ToActor(user);
        var visibleTickets = await visibility.ApplyVisibilityAsync(
            db.MaintenanceTickets.AsNoTracking(), actor, cancellationToken);
        if (!await visibleTickets.AnyAsync(ticket => ticket.Id == log.MaintenanceTicketId, cancellationToken))
            return Results.NotFound(new { message = "Vendor record not found." });

        try
        {
            // Chỉ ghi nhận chi phí đã đối chiếu; các lần sửa sau phải có căn cứ và được lưu thành lịch sử mới.
            log.RecordCostDecision(
                request.CostStatus,
                request.RepairCost,
                request.Note,
                user.GetRequiredUserId(),
                DateTime.UtcNow);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (ArgumentException exception)
        {
            return Results.BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Results.Conflict(new { message = exception.Message });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(new { message = "Chi phí vừa được người khác cập nhật. Tải lại dữ liệu rồi thử lại." });
        }

        return Results.Ok(new TicketVendorCostResponse(
            log.Id,
            log.CostStatus,
            log.RepairCost,
            log.CostNote,
            log.CostUpdatedByUserId,
            log.CostUpdatedAtUtc));
    }

    private static async Task<IResult> GetCostHistoryAsync(
        int vendorLogId,
        ClaimsPrincipal user,
        AppDbContext db,
        TicketVisibilityFilter visibility,
        IIdentityUserDirectory identity,
        CancellationToken cancellationToken)
    {
        var log = await db.TicketVendorLogs.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == vendorLogId, cancellationToken);
        if (log is null)
            return Results.NotFound(new { message = "Vendor record not found." });

        var visibleTickets = await visibility.ApplyVisibilityAsync(
            db.MaintenanceTickets.AsNoTracking(), ToActor(user), cancellationToken);
        if (!await visibleTickets.AnyAsync(ticket => ticket.Id == log.MaintenanceTicketId, cancellationToken))
            return Results.NotFound(new { message = "Vendor record not found." });

        var history = await db.TicketVendorCostHistories.AsNoTracking()
            .Where(item => item.TicketVendorLogId == vendorLogId)
            .OrderBy(item => item.ChangedAtUtc)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);
        var names = await identity.FindDisplayNamesAsync(
            history.Select(item => item.ChangedByUserId).Distinct().ToArray(), cancellationToken);

        return Results.Ok(history.Select(item => new TicketVendorCostHistoryResponse(
            item.Id,
            item.TicketVendorLogId,
            item.CostStatus,
            item.RepairCost,
            item.Note,
            item.ChangedByUserId,
            names.GetValueOrDefault(item.ChangedByUserId, string.Empty),
            item.ChangedAtUtc)).ToArray());
    }

    private static MaintenanceTicketActor ToActor(ClaimsPrincipal user) => new(
        user.GetRequiredUserId(),
        user.GetRole(),
        user.GetDepartmentId());
}
