namespace InternalMaintenance.Maintenance.Contracts;

public sealed record UpdateTicketVendorCostRequest(
    string CostStatus,
    decimal? RepairCost,
    string? Note);

public sealed record TicketVendorCostHistoryResponse(
    int Id,
    int TicketVendorLogId,
    string CostStatus,
    decimal? RepairCost,
    string? Note,
    int ChangedByUserId,
    string ChangedByUserName,
    DateTime ChangedAtUtc);

public sealed record TicketVendorCostResponse(
    int VendorLogId,
    string CostStatus,
    decimal? RepairCost,
    string? Note,
    int? UpdatedByUserId,
    DateTime? UpdatedAtUtc);
