namespace InternalMaintenance.Maintenance.Domain;

/// <summary>
/// Nhật ký nối tiếp các quyết định chi phí để lần điều chỉnh sau không xóa mất số tiền/lý do đã báo cáo trước đó.
/// </summary>
public sealed class TicketVendorCostHistory
{
    public int Id { get; set; }
    public int TicketVendorLogId { get; set; }
    public TicketVendorLog? TicketVendorLog { get; set; }
    public string CostStatus { get; set; } = TicketVendorCostStatuses.AwaitingReturn;
    public decimal? RepairCost { get; set; }
    public string? Note { get; set; }
    public int ChangedByUserId { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}
