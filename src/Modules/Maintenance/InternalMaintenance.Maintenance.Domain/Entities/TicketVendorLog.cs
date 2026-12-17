namespace InternalMaintenance.Maintenance.Domain;

public static class TicketVendorCostStatuses
{
    public const string AwaitingReturn = "AwaitingReturn";
    public const string PendingInvoice = "PendingInvoice";
    public const string Confirmed = "Confirmed";
    public const string NoCharge = "NoCharge";

    public static bool IsAllowed(string? value) => value is
        AwaitingReturn or PendingInvoice or Confirmed or NoCharge;
}

public class TicketVendorLog
{
    public int Id { get; set; }

    public int MaintenanceTicketId { get; set; }

    // Vendor log thuộc vòng đời ticket; giữ quan hệ trong module Maintenance, còn Vendor chỉ được tham chiếu bằng ID.
    public MaintenanceTicket? MaintenanceTicket { get; set; }

    public int VendorId { get; set; }
    // Tên vendor do module Vendors cung cấp qua contract; log chỉ lưu khóa tham chiếu.

    // Lưu snapshot hai phòng ban khi gửi vendor để báo cáo lịch sử không đổi nếu thiết bị chuyển phòng sau này.
    // Nullable để các log cũ sau migration vẫn có thể dùng dữ liệu Equipment hiện tại làm phương án dự phòng.
    public int? DepartmentIdAtDispatch { get; set; }
    public int? MaintenanceDepartmentIdAtDispatch { get; set; }

    public DateTime DispatchedAt { get; set; }

    public DateTime EstimatedReturnDate { get; set; }

    public DateTime? ActualReturnDate { get; set; }

    public int PausedMinutes { get; set; }

    public decimal? RepairCost { get; set; }

    public string CostStatus { get; private set; } = TicketVendorCostStatuses.AwaitingReturn;

    public string? CostNote { get; private set; }

    public int? CostUpdatedByUserId { get; private set; }

    public DateTime? CostUpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    public ICollection<TicketVendorCostHistory> CostHistory { get; set; } = new List<TicketVendorCostHistory>();

    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public void RecordCostDecision(
        string? costStatus,
        decimal? repairCost,
        string? costNote,
        int actorUserId,
        DateTime changedAtUtc)
    {
        var normalizedStatus = costStatus?.Trim();
        var normalizedNote = costNote?.Trim();

        if (!TicketVendorCostStatuses.IsAllowed(normalizedStatus) ||
            normalizedStatus == TicketVendorCostStatuses.AwaitingReturn)
            throw new ArgumentException("Trạng thái chi phí không hợp lệ cho lần cập nhật này.", nameof(costStatus));
        if (ActualReturnDate is null)
            throw new InvalidOperationException("Chỉ ghi nhận chi phí sau khi đã xác nhận nhận thiết bị từ vendor.");
        if (actorUserId <= 0)
            throw new ArgumentOutOfRangeException(nameof(actorUserId));
        if (normalizedNote?.Length > 1000)
            throw new ArgumentException("Ghi chú chi phí tối đa 1000 ký tự.", nameof(costNote));

        var normalizedCost = normalizedStatus switch
        {
            TicketVendorCostStatuses.PendingInvoice when repairCost is null => null,
            TicketVendorCostStatuses.Confirmed when repairCost is > 0m => repairCost,
            TicketVendorCostStatuses.NoCharge when repairCost is null or 0m => 0m,
            TicketVendorCostStatuses.PendingInvoice => throw new ArgumentException(
                "Chi phí đang chờ hóa đơn không được gán số tiền.", nameof(repairCost)),
            TicketVendorCostStatuses.Confirmed => throw new ArgumentException(
                "Chi phí đã xác nhận phải lớn hơn 0.", nameof(repairCost)),
            TicketVendorCostStatuses.NoCharge => throw new ArgumentException(
                "Trạng thái bảo hành/không thu phí chỉ nhận số tiền 0.", nameof(repairCost)),
            _ => throw new ArgumentException("Trạng thái chi phí không hợp lệ.", nameof(costStatus))
        };

        // Khi sửa một quyết định tài chính đã chốt, bắt buộc lưu căn cứ để không âm thầm ghi đè số liệu đã báo cáo.
        if ((CostStatus is TicketVendorCostStatuses.Confirmed or TicketVendorCostStatuses.NoCharge) &&
            string.IsNullOrWhiteSpace(normalizedNote))
            throw new ArgumentException("Cần ghi chú lý do khi điều chỉnh chi phí đã chốt.", nameof(costNote));

        var changedAt = DateTime.SpecifyKind(changedAtUtc, DateTimeKind.Utc);
        CostStatus = normalizedStatus!;
        RepairCost = normalizedCost;
        CostNote = normalizedNote;
        CostUpdatedByUserId = actorUserId;
        CostUpdatedAtUtc = changedAt;
        CostHistory.Add(new TicketVendorCostHistory
        {
            TicketVendorLog = this,
            CostStatus = CostStatus,
            RepairCost = RepairCost,
            Note = CostNote,
            ChangedByUserId = actorUserId,
            ChangedAtUtc = changedAt
        });
    }
}
