using InternalMaintenance.Assets.Contracts;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Vendors.Contracts;

namespace InternalMaintenance.Maintenance.Application;

/// <summary>
/// [VERTICAL SLICE WRITE HANDLER: CHANGE TICKET STATUS - MÁY TRẠNG THÁI VÒNG ĐỜI PHIẾU BẢO TRÌ &amp; SLA PAUSE/RESUME]
///
/// 1. LUỒNG ĐI DỮ LIỆU (REQUEST FLOW):
///    Client -> PATCH /api/tickets/{id}/status (MaintenanceTicketsController)
///           -> ChangeTicketStatusHandler.Handle(command, cancellationToken)
///           -> Bước 1: Tải Ticket và thông tin thiết bị (`IEquipmentTicketContextReader`).
///           -> Bước 2: Kiểm tra quy tắc chuyển trạng thái qua Máy trạng thái `TicketWorkflowRules.CanTransition(oldStatus, newStatus)`.
///           -> Bước 3 (Xử lý nghiệp vụ theo từng trạng thái đích trên Domain Aggregate `MaintenanceTicket`):
///              + `WaitingForVendor`: Kiểm tra Vendor hoạt động, yêu cầu lý do pause, tạo ledger Pending
///                cùng vendor log và tạm dừng SLA. Ticket được gửi vendor ngay, không chờ review.
///              + `WaitingForVendor -> InProgress`: Đóng ledger/vendor log bằng thời gian server tính;
///                cộng phút vào hạn SLA tạm tính để Manager/Admin review sau.
///              + `InProgress`: Bắt đầu xử lý (`ticket.Start`) và chuyển trạng thái thiết bị sang `UnderMaintenance`
///                qua `IEquipmentMaintenanceGateway.SetStatusAsync`.
///              + `Resolved`: Ghi nhận kết quả sửa chữa (`ticket.Resolve`) và chốt kết quả SLA (`MetSLA` / `Breached`).
///              + `Closed` / `Cancelled`: Đóng/Hủy phiếu và trả trạng thái thiết bị về `Active` qua `IEquipmentMaintenanceGateway`.
///           -> Bước 4: Ghi `TicketStatusHistory` và gọi `SaveChangesAsync()` 1 lần duy nhất (Atomic Unit of Work).
/// </summary>
public sealed class ChangeTicketStatusHandler(
    ITicketStatusChangeStore store,
    IEquipmentMaintenanceGateway equipmentGateway,
    IEquipmentTicketContextReader equipmentReader,
    IIdentityUserDirectory identityUserDirectory,
    IVendorDirectory vendorDirectory)
{
    private static readonly string[] ClientTransitionStatuses =
    [
        TicketStatuses.InProgress,
        TicketStatuses.Resolved,
        TicketStatuses.Closed,
        TicketStatuses.Cancelled,
        TicketStatuses.WaitingForVendor
    ];

    public async Task<TicketStatusChangeOutcome> Handle(
        ChangeTicketStatusCommand command,
        CancellationToken cancellationToken)
    {
        var ticket = await store.GetForStatusChangeAsync(command.TicketId, cancellationToken);
        if (ticket is null)
            return TicketStatusChangeOutcome.Fail(TicketStatusChangeError.NotFound, "Ticket not found");

        // Equipment và Identity sở hữu dữ liệu phòng ban. Maintenance lấy projection qua
        // contract để kiểm tra quyền mà không Include navigation chéo vào aggregate Ticket.
        var equipment = await equipmentReader.GetAsync(ticket.EquipmentId, cancellationToken);
        if (equipment is null)
            return TicketStatusChangeOutcome.Fail(TicketStatusChangeError.NotFound, "Equipment not found");

        var newStatus = command.NewStatus?.Trim();
        if (string.IsNullOrWhiteSpace(newStatus) || !ClientTransitionStatuses.Contains(newStatus))
            return Invalid("Invalid ticket status");

        if (ticket.Status is TicketStatuses.Closed or TicketStatuses.Cancelled)
            return Invalid("Finalized ticket cannot be updated");

        if (!TicketWorkflowRules.CanTransition(ticket.Status, newStatus))
            return Invalid($"Cannot change ticket from {ticket.Status} to {newStatus}");

        // Người xác nhận vendor đã trả thiết bị phải tách khỏi technician đang xử lý;
        // chỉ Admin/Manager mới đóng khoảng pause để đưa nó vào hàng chờ review.
        if (ticket.Status == TicketStatuses.WaitingForVendor &&
            newStatus == TicketStatuses.InProgress &&
            command.ActorRole is not (UserRoles.Admin or UserRoles.Manager))
        {
            return TicketStatusChangeOutcome.Fail(TicketStatusChangeError.Forbidden, "Forbidden");
        }

        if (newStatus == TicketStatuses.InProgress && ticket.AssignedTechnicianId is null)
            return Invalid("Ticket must be assigned before moving to InProgress");

        if (RequiresAssignedTechnician(newStatus) &&
            command.ActorRole is not (UserRoles.Admin or UserRoles.Manager) &&
            ticket.AssignedTechnicianId != command.ActorUserId)
        {
            return TicketStatusChangeOutcome.Fail(TicketStatusChangeError.Forbidden, "Forbidden");
        }

        if (newStatus == TicketStatuses.Resolved && string.IsNullOrWhiteSpace(command.ResolutionNote))
            return Invalid("Resolution note is required when resolving a ticket");

        if (newStatus != TicketStatuses.WaitingForVendor &&
            (!string.IsNullOrWhiteSpace(command.SlaPauseReasonCode) ||
             !string.IsNullOrWhiteSpace(command.SlaPauseReasonNote)))
            return Invalid("SLA pause reason is only accepted when moving the ticket to WaitingForVendor");

        var isVendorReturn = ticket.Status == TicketStatuses.WaitingForVendor &&
                             newStatus == TicketStatuses.InProgress;
        if (!isVendorReturn &&
            (!string.IsNullOrWhiteSpace(command.VendorCostStatus) ||
             command.VendorRepairCost.HasValue ||
             !string.IsNullOrWhiteSpace(command.VendorCostNote)))
            return Invalid("Vendor cost details are only accepted when confirming a vendor return");

        var cancellationReason = string.IsNullOrWhiteSpace(command.CancellationReason)
            ? command.Note
            : command.CancellationReason;
        if (newStatus == TicketStatuses.Cancelled && string.IsNullOrWhiteSpace(cancellationReason))
            return Invalid("Cancellation reason is required when cancelling a ticket");

        // Kiểm tra quyền trước khi sửa entity đang được EF track. Request bị từ chối
        // không được để lại thay đổi có thể bị SaveChanges của luồng khác ghi nhầm.
        if ((newStatus is TicketStatuses.Closed or TicketStatuses.Cancelled) &&
            !await CanCloseOrCancelAsync(ticket, equipment, command, cancellationToken))
            return TicketStatusChangeOutcome.Fail(TicketStatusChangeError.Forbidden, "Forbidden");

        var oldStatus = ticket.Status;
        var changedAt = DateTime.UtcNow;

        if (newStatus == TicketStatuses.WaitingForVendor)
        {
            if (!command.VendorId.HasValue || !command.VendorEstimatedReturnDate.HasValue)
                return Invalid("Vendor ID and Estimated Return Date are required when waiting for vendor");

            if (command.VendorEstimatedReturnDate.Value.Date < changedAt.Date)
                return Invalid("Estimated Return Date cannot be in the past");

            // Kiểm tra qua contract của Vendors trước khi sửa Ticket. Điều này ngăn gán vendor
            // đã ngừng hoạt động, đồng thời giữ Maintenance độc lập với entity/DbSet của Vendors.
            if (!await vendorDirectory.IsActiveAsync(command.VendorId.Value, cancellationToken))
                return Invalid("Vendor does not exist or is inactive");

            if (await store.GetOpenSlaPauseAsync(ticket.Id, cancellationToken) is not null)
                return TicketStatusChangeOutcome.Fail(
                    TicketStatusChangeError.Conflict,
                    "Ticket đã có một khoảng tạm dừng SLA đang mở.");

            TicketSlaPause pause;
            try
            {
                pause = TicketSlaPause.Start(
                    ticket.Id,
                    command.SlaPauseReasonCode,
                    command.SlaPauseReasonNote,
                    command.ActorUserId,
                    changedAt);
            }
            catch (ArgumentException exception)
            {
                return Invalid(exception.Message);
            }

            // Business cho phép gửi vendor ngay; đồng hồ SLA dừng từ mốc dispatch, còn thời lượng chỉ chốt
            // khi thiết bị quay về. Ledger, vendor log và status history được ghi cùng một lần commit.
            ticket.SendToVendor(changedAt);
            store.AddSlaPause(pause);
            store.AddVendorLog(new TicketVendorLog
            {
                MaintenanceTicketId = ticket.Id,
                VendorId = command.VendorId.Value,
                // Chốt phòng sở hữu và phòng chịu trách nhiệm bảo trì tại đúng thời điểm dispatch;
                // báo cáo cũ không bị đổi khi quản trị viên điều chuyển thiết bị sang phòng khác.
                DepartmentIdAtDispatch = equipment.DepartmentId,
                MaintenanceDepartmentIdAtDispatch = equipment.MaintenanceDepartmentId,
                DispatchedAt = changedAt,
                EstimatedReturnDate = command.VendorEstimatedReturnDate.Value,
                Note = command.VendorNote?.Trim()
            });
        }

        if (oldStatus == TicketStatuses.WaitingForVendor && newStatus == TicketStatuses.InProgress)
        {
            var activeLog = await store.GetOpenVendorLogAsync(ticket.Id, cancellationToken);
            var activePause = await store.GetOpenSlaPauseAsync(ticket.Id, cancellationToken);
            var pausedMinutes = activePause?.Close(changedAt) ?? 0;
            if (activeLog is not null)
            {
                if (string.IsNullOrWhiteSpace(command.VendorCostStatus))
                    return Invalid("A vendor cost outcome is required when confirming the vendor return");

                activeLog.ActualReturnDate = changedAt;
                // Ledger là nguồn tính phút pause mới; log vendor giữ cùng con số để báo cáo không lệch.
                activeLog.PausedMinutes = activePause is null
                    ? Math.Max(0, (int)Math.Round(
                        (changedAt - activeLog.DispatchedAt).TotalMinutes,
                        MidpointRounding.AwayFromZero))
                    : pausedMinutes;
                try
                {
                    // Admin/Manager đối chiếu hóa đơn lúc nhận máy; nếu hóa đơn chưa tới thì ghi PendingInvoice,
                    // không giả định chi phí bằng 0. Quyết định này được lưu cùng lần đóng vendor log.
                    activeLog.RecordCostDecision(
                        command.VendorCostStatus,
                        command.VendorRepairCost,
                        command.VendorCostNote,
                        command.ActorUserId,
                        changedAt);
                }
                catch (ArgumentException exception)
                {
                    return Invalid(exception.Message);
                }
                if (activePause is null)
                    pausedMinutes = activeLog.PausedMinutes;
            }
            else if (!string.IsNullOrWhiteSpace(command.VendorCostStatus) || command.VendorRepairCost.HasValue ||
                     !string.IsNullOrWhiteSpace(command.VendorCostNote))
            {
                return Invalid("There is no open vendor record to attach cost details to");
            }

            ticket.ReturnFromVendor(changedAt, pausedMinutes);
            if (activePause is null && pausedMinutes > 0)
            {
                // Ticket đang chờ vendor từ trước migration chưa có ledger; giữ cách tính cũ
                // và coi khoảng lịch sử này là đã xác nhận để không làm đổi KPI đột ngột.
                ticket.ApproveVendorSlaPause(pausedMinutes);
            }
        }
        else if (newStatus == TicketStatuses.InProgress)
        {
            ticket.Start(changedAt);
        }
        else if (newStatus == TicketStatuses.Resolved)
        {
            ticket.Resolve(command.ResolutionNote!, changedAt);
        }
        else if (newStatus == TicketStatuses.Closed)
        {
            ticket.Close(changedAt);
        }
        else if (newStatus == TicketStatuses.Cancelled)
        {
            ticket.Cancel(cancellationReason!);
        }

        if (newStatus == TicketStatuses.InProgress)
            await equipmentGateway.SetStatusAsync(ticket.EquipmentId, EquipmentStatuses.UnderMaintenance, cancellationToken);
        else if (newStatus is TicketStatuses.Closed or TicketStatuses.Cancelled)
            await equipmentGateway.SetStatusAsync(ticket.EquipmentId, EquipmentStatuses.Active, cancellationToken);

        store.AddStatusHistory(new TicketStatusHistory
        {
            MaintenanceTicketId = ticket.Id,
            OldStatus = oldStatus,
            NewStatus = newStatus,
            ChangedByUserId = command.ActorUserId,
            ChangedAt = changedAt,
            Note = command.Note?.Trim()
        });

        // Chỉ commit một lần để ticket, equipment, vendor log và history cùng thành công
        // hoặc cùng rollback; store và gateway đang dùng chung scoped AppDbContext.
        try { await store.SaveChangesAsync(cancellationToken); }
        catch (TicketUpdateConflictException)
        {
            return TicketStatusChangeOutcome.Fail(TicketStatusChangeError.Conflict,
                "Ticket đã được người khác cập nhật. Tải lại dữ liệu rồi thử lại.");
        }

        var response = await store.GetResponseAsync(ticket.Id, cancellationToken);
        return response is null
            ? TicketStatusChangeOutcome.Fail(TicketStatusChangeError.NotFound, "Ticket not found after update")
            : TicketStatusChangeOutcome.Success(response);
    }

    private static bool RequiresAssignedTechnician(string status) =>
        status is TicketStatuses.InProgress or TicketStatuses.Resolved or TicketStatuses.WaitingForVendor;

    private async Task<bool> CanCloseOrCancelAsync(
        MaintenanceTicket ticket,
        EquipmentTicketContext equipment,
        ChangeTicketStatusCommand actor,
        CancellationToken cancellationToken)
    {
        if (actor.ActorRole == UserRoles.Admin || ticket.CreatedByUserId == actor.ActorUserId)
            return true;

        if (actor.ActorRole != UserRoles.Manager || actor.ActorDepartmentId is null)
            return false;

        if (equipment.DepartmentId == actor.ActorDepartmentId ||
            equipment.MaintenanceDepartmentId == actor.ActorDepartmentId)
            return true;

        // Chỉ cần đọc phòng ban người tạo ở nhánh Manager chưa khớp với hai phòng ban Assets.
        // Như vậy Identity giữ quyền sở hữu dữ liệu User mà không phải Include navigation trong mọi request.
        var requesterDepartmentId = await identityUserDirectory.FindDepartmentIdAsync(
            ticket.CreatedByUserId,
            cancellationToken);
        return requesterDepartmentId == actor.ActorDepartmentId;
    }

    private static TicketStatusChangeOutcome Invalid(string message) =>
        TicketStatusChangeOutcome.Fail(TicketStatusChangeError.InvalidRequest, message);
}
