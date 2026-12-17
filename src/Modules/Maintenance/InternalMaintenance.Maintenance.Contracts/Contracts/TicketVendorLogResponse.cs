namespace InternalMaintenance.Maintenance.Contracts;

public class TicketVendorLogResponse
{
    public int Id { get; set; }
    public int MaintenanceTicketId { get; set; }
    public int VendorId { get; set; }
    public string VendorName { get; set; } = string.Empty;
    public DateTime DispatchedAt { get; set; }
    public DateTime EstimatedReturnDate { get; set; }
    public DateTime? ActualReturnDate { get; set; }
    public int PausedMinutes { get; set; }
    public string CostStatus { get; set; } = string.Empty;
    public decimal? RepairCost { get; set; }
    public string? CostNote { get; set; }
    public int? CostUpdatedByUserId { get; set; }
    public DateTime? CostUpdatedAtUtc { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}
