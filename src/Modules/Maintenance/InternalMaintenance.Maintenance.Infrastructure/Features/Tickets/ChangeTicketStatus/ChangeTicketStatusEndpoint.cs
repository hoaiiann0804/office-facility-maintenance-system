using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using InternalMaintenance.BuildingBlocks.Security;
using InternalMaintenance.Maintenance.Application;
using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.Common;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.ChangeTicketStatus;

public sealed class ChangeTicketStatusEndpointRequest
{
    [Required(ErrorMessage = "Status is required")]
    [StringLength(30, ErrorMessage = "Status must not exceed 30 characters")]
    public string Status { get; set; } = string.Empty;

    public string? ResolutionNote { get; set; }
    public string? CancellationReason { get; set; }
    public string? Note { get; set; }
    public int? VendorId { get; set; }
    public DateTime? VendorEstimatedReturnDate { get; set; }
    public string? VendorNote { get; set; }
    public string? VendorCostStatus { get; set; }
    public decimal? VendorRepairCost { get; set; }
    public string? VendorCostNote { get; set; }
    public string? SlaPauseReasonCode { get; set; }
    public string? SlaPauseReasonNote { get; set; }
}

/// <summary>
/// [MINIMAL API ENDPOINT - CHUYỂN ĐỔI TRẠNG THÁI PHIẾU BẢO TRÌ]
///
/// - Luồng đi (Request Flow):
///   HTTP PATCH /api/tickets/{id:int}/status
///     -> ChangeTicketStatusEndpoint.MapChangeTicketStatusEndpoint(...)
///     -> ChangeTicketStatusHandler.Handle(...)
///     -> Trả về HTTP 200 OK hoặc 404/403/400.
/// </summary>
public static class ChangeTicketStatusEndpoint
{
    public static RouteHandlerBuilder MapChangeTicketStatusEndpoint(this IEndpointRouteBuilder group)
    {
        return group.MapPatch("{id:int}/status", async (
            int id,
            [FromBody] ChangeTicketStatusEndpointRequest request,
            ClaimsPrincipal user,
            ChangeTicketStatusHandler handler,
            AppDbContext db,
            TicketVisibilityFilter visibility,
            IEmailService emailService,
            CancellationToken cancellationToken) =>
        {
            if (request.Status == TicketStatuses.InProgress)
            {
                var currentStatus = await db.MaintenanceTickets.AsNoTracking()
                    .Where(ticket => ticket.Id == id)
                    .Select(ticket => ticket.Status)
                    .SingleOrDefaultAsync(cancellationToken);
                if (currentStatus == TicketStatuses.WaitingForVendor)
                {
                    // Xác nhận tài chính khi nhận máy phải tuân theo đúng phạm vi ticket của Manager;
                    // không để Manager dùng API trực tiếp xác nhận chi phí của phòng ban ngoài phạm vi.
                    var actor = new MaintenanceTicketActor(
                        user.GetRequiredUserId(), user.GetRole(), user.GetDepartmentId());
                    var visibleTickets = await visibility.ApplyVisibilityAsync(
                        db.MaintenanceTickets.AsNoTracking(), actor, cancellationToken);
                    if (!await visibleTickets.AnyAsync(ticket => ticket.Id == id, cancellationToken))
                        return Results.NotFound(new { message = "Ticket not found" });
                }
            }

            var outcome = await handler.Handle(
                new ChangeTicketStatusCommand(
                    id,
                    request.Status,
                    request.ResolutionNote,
                    request.CancellationReason,
                    request.Note,
                    request.VendorId,
                    request.VendorEstimatedReturnDate,
                    request.VendorNote,
                    user.GetRequiredUserId(),
                    user.GetRole(),
                    user.GetDepartmentId(),
                    request.VendorCostStatus,
                    request.VendorRepairCost,
                    request.VendorCostNote,
                    request.SlaPauseReasonCode,
                    request.SlaPauseReasonNote),
                cancellationToken);

            if (outcome.IsSuccess)
            {
                // [FIX G-06]: Khi ticket vừa chuyển sang trạng thái Resolved, gọi SendSlaResultAsync
                // để gửi email thông báo kết quả xử lý (MetSLA / MissedSLA) cho người tạo ticket.
                // Bọc trong try/catch để nếu môi trường dev chưa cấu hình Resend API key thì thao tác
                // hoàn thành ticket trên giao diện vẫn thành công bình thường.
                if (outcome.Response?.Status == TicketStatuses.Resolved)
                {
                    try
                    {
                        // Kết quả SLA của ticket vừa resolve còn tạm tính nếu có pause chờ review.
                        // Hoãn email để không thông báo Met/Missed trước khi quản lý xác nhận dữ liệu.
                        var hasPendingPauseReview = await db.TicketSlaPauses.AnyAsync(
                            pause => pause.MaintenanceTicketId == id &&
                                     pause.ReviewStatus == TicketSlaPauseReviewStatuses.Pending &&
                                     pause.EndedAtUtc != null,
                            cancellationToken);
                        var resolvedTicket = await db.MaintenanceTickets
                            .AsNoTracking()
                            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
                        if (!hasPendingPauseReview && resolvedTicket is not null)
                        {
                            var isMet = resolvedTicket.SlaStatus == SlaPolicy.MetSLA;
                            await emailService.SendSlaResultAsync(resolvedTicket, isMet, cancellationToken);
                        }
                    }
                    catch (Exception)
                    {
                        // Ignore email delivery failures after the ticket transaction has committed.
                    }
                }

                return Results.Ok(outcome.Response);
            }

            return outcome.Error switch
            {
                TicketStatusChangeError.NotFound => Results.NotFound(new { message = outcome.Message }),
                TicketStatusChangeError.Forbidden => Results.Forbid(),
                TicketStatusChangeError.Conflict => Results.Conflict(new { message = outcome.Message }),
                _ => Results.BadRequest(new { message = outcome.Message })
            };
        })
        .RequireAuthorization()
        .WithName("TransitionTicketStatus")
        .Produces<MaintenanceTicketResponse>(StatusCodes.Status200OK);
    }
}

