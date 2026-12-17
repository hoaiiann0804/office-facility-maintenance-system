using System.Security.Claims;
using InternalMaintenance.BuildingBlocks.Security;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Maintenance.Application;
using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.Common;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.SlaPauses;

public static class TicketSlaPauseEndpoints
{
    public static RouteGroupBuilder MapTicketSlaPauseEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("{ticketId:int}/sla-pauses", GetTicketPausesAsync)
            .WithName("GetTicketSlaPauses")
            .Produces<IReadOnlyList<TicketSlaPauseResponse>>();

        group.MapGet("sla-pauses/pending", GetPendingReviewsAsync)
            .RequireAuthorization(new AuthorizeAttribute { Roles = $"{UserRoles.Admin},{UserRoles.Manager}" })
            .WithName("GetPendingTicketSlaPauseReviews")
            .Produces<IReadOnlyList<PendingTicketSlaPauseResponse>>();

        group.MapPost("sla-pauses/{pauseId:int}/review", ReviewAsync)
            .RequireAuthorization(new AuthorizeAttribute { Roles = $"{UserRoles.Admin},{UserRoles.Manager}" })
            .WithName("ReviewTicketSlaPause")
            .Produces<ReviewTicketSlaPauseResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return group;
    }

    private static async Task<IResult> GetTicketPausesAsync(
        int ticketId,
        ClaimsPrincipal user,
        AppDbContext db,
        TicketVisibilityFilter visibility,
        IIdentityUserDirectory identity,
        CancellationToken cancellationToken)
    {
        var actor = ToActor(user);
        var visibleTickets = await visibility.ApplyVisibilityAsync(
            db.MaintenanceTickets.AsNoTracking(), actor, cancellationToken);
        if (!await visibleTickets.AnyAsync(ticket => ticket.Id == ticketId, cancellationToken))
            return Results.NotFound(new { message = "Ticket not found" });

        var pauses = await db.TicketSlaPauses.AsNoTracking()
            .Where(pause => pause.MaintenanceTicketId == ticketId)
            .OrderByDescending(pause => pause.StartedAtUtc)
            .ToListAsync(cancellationToken);
        var names = await LoadNamesAsync(pauses, identity, cancellationToken);
        return Results.Ok(pauses.Select(pause => ToResponse(pause, names)).ToArray());
    }

    private static async Task<IResult> GetPendingReviewsAsync(
        ClaimsPrincipal user,
        AppDbContext db,
        TicketVisibilityFilter visibility,
        IIdentityUserDirectory identity,
        CancellationToken cancellationToken)
    {
        // Hàng chờ duyệt tuân theo cùng phạm vi xem ticket: Manager chỉ thấy pause thuộc ticket trong phạm vi phòng ban.
        var actor = ToActor(user);
        var visibleTickets = await visibility.ApplyVisibilityAsync(
            db.MaintenanceTickets.AsNoTracking(), actor, cancellationToken);
        var visibleTicketIds = visibleTickets.Select(ticket => ticket.Id);
        var pauses = await db.TicketSlaPauses.AsNoTracking()
            .Where(pause => pause.ReviewStatus == TicketSlaPauseReviewStatuses.Pending &&
                            pause.EndedAtUtc != null &&
                            visibleTicketIds.Contains(pause.MaintenanceTicketId))
            .Include(pause => pause.MaintenanceTicket)
            .OrderBy(pause => pause.EndedAtUtc)
            .ToListAsync(cancellationToken);

        var names = await identity.FindDisplayNamesAsync(
            pauses.Select(pause => pause.RequestedByUserId).Distinct().ToArray(), cancellationToken);
        var response = pauses.Select(pause => new PendingTicketSlaPauseResponse(
            pause.Id,
            pause.MaintenanceTicketId,
            pause.MaintenanceTicket?.TicketCode ?? string.Empty,
            pause.MaintenanceTicket?.Title ?? string.Empty,
            pause.MaintenanceTicket?.Status ?? string.Empty,
            pause.MaintenanceTicket?.Priority ?? string.Empty,
            pause.MaintenanceTicket?.DueAt,
            pause.ReasonCode,
            pause.ReasonNote,
            pause.StartedAtUtc,
            pause.EndedAtUtc!.Value,
            pause.DurationMinutes!.Value,
            pause.RequestedByUserId,
            names.GetValueOrDefault(pause.RequestedByUserId, string.Empty)))
            .ToArray();
        return Results.Ok(response);
    }

    private static async Task<IResult> ReviewAsync(
        int pauseId,
        ReviewTicketSlaPauseRequest request,
        ClaimsPrincipal user,
        AppDbContext db,
        TicketVisibilityFilter visibility,
        IIdentityUserDirectory identity,
        IEmailService emailService,
        CancellationToken cancellationToken)
    {
        var actor = ToActor(user);
        var pause = await db.TicketSlaPauses
            .Include(item => item.MaintenanceTicket)
            .SingleOrDefaultAsync(item => item.Id == pauseId, cancellationToken);
        if (pause?.MaintenanceTicket is null)
            return Results.NotFound(new { message = "SLA pause not found" });

        var visibleTickets = await visibility.ApplyVisibilityAsync(
            db.MaintenanceTickets.AsNoTracking(), actor, cancellationToken);
        if (!await visibleTickets.AnyAsync(ticket => ticket.Id == pause.MaintenanceTicketId, cancellationToken))
            return Results.NotFound(new { message = "SLA pause not found" });

        // Người đề nghị không thể tự xác nhận dữ liệu do chính mình nhập.
        if (pause.RequestedByUserId == actor.UserId)
            return Results.Forbid();

        var decision = request.Decision?.Trim();
        var reviewedAt = DateTime.UtcNow;
        try
        {
            if (decision == TicketSlaPauseReviewStatuses.Approved)
            {
                // DueAt đã được cộng tạm lúc nhận thiết bị; duyệt chỉ chốt số phút vào KPI, không cộng DueAt lần hai.
                pause.Approve(actor.UserId, reviewedAt);
                pause.MaintenanceTicket.ApproveVendorSlaPause(pause.DurationMinutes!.Value);
            }
            else if (decision == TicketSlaPauseReviewStatuses.Rejected)
            {
                // Từ chối gỡ đúng phần phút cộng tạm và tính lại Met/Missed/Breached theo deadline được khôi phục.
                pause.Reject(actor.UserId, reviewedAt, request.ReviewNote);
                pause.MaintenanceTicket.RejectVendorSlaPause(pause.DurationMinutes!.Value, reviewedAt);
            }
            else
            {
                return Results.BadRequest(new { message = "Decision must be Approved or Rejected." });
            }
        }
        catch (ArgumentException exception)
        {
            return Results.BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Results.Conflict(new { message = exception.Message });
        }

        // Review ledger và điều chỉnh DueAt/SLA phải commit cùng nhau để không có trạng thái lệch.
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Hai quản lý có thể mở cùng một yêu cầu; rowversion bảo đảm chỉ quyết định đầu tiên được ghi nhận.
            return Results.Conflict(new { message = "Ticket hoặc pause đã được cập nhật. Tải lại rồi thử lại." });
        }

        var ticket = pause.MaintenanceTicket;
        var anotherPendingReview = await db.TicketSlaPauses.AnyAsync(
            item => item.MaintenanceTicketId == ticket.Id &&
                    item.ReviewStatus == TicketSlaPauseReviewStatuses.Pending &&
                    item.EndedAtUtc != null,
            cancellationToken);
        if (!anotherPendingReview && ticket.ResolvedAt.HasValue)
        {
            // Nếu ticket được resolve trước khi review xong, chỉ gửi kết quả cuối cùng sau review cuối.
            try
            {
                await emailService.SendSlaResultAsync(
                    ticket, ticket.SlaStatus == SlaPolicy.MetSLA, cancellationToken);
            }
            catch (Exception)
            {
                // Lỗi email không được rollback quyết định nghiệp vụ đã commit.
            }
        }

        var names = await LoadNamesAsync([pause], identity, cancellationToken);
        return Results.Ok(new ReviewTicketSlaPauseResponse(
            ToResponse(pause, names),
            ticket.DueAt,
            ticket.SlaStatus,
            ticket.TotalSlaPausedMinutes,
            ticket.ApprovedSlaPausedMinutes));
    }

    private static MaintenanceTicketActor ToActor(ClaimsPrincipal user) => new(
        user.GetRequiredUserId(),
        user.GetRole(),
        user.GetDepartmentId());

    private static async Task<IReadOnlyDictionary<int, string>> LoadNamesAsync(
        IReadOnlyCollection<TicketSlaPause> pauses,
        IIdentityUserDirectory identity,
        CancellationToken cancellationToken)
    {
        var ids = pauses.SelectMany(pause => new int?[] { pause.RequestedByUserId, pause.ReviewedByUserId })
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();
        return await identity.FindDisplayNamesAsync(ids, cancellationToken);
    }

    private static TicketSlaPauseResponse ToResponse(
        TicketSlaPause pause,
        IReadOnlyDictionary<int, string> names) => new(
            pause.Id,
            pause.MaintenanceTicketId,
            pause.ReasonCode,
            pause.ReasonNote,
            pause.StartedAtUtc,
            pause.EndedAtUtc,
            pause.DurationMinutes,
            pause.RequestedByUserId,
            names.GetValueOrDefault(pause.RequestedByUserId, string.Empty),
            pause.ReviewStatus,
            pause.ReviewedByUserId,
            pause.ReviewedByUserId is int reviewerId ? names.GetValueOrDefault(reviewerId) : null,
            pause.ReviewedAtUtc,
            pause.ReviewNote);
}
