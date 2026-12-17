namespace InternalMaintenance.Maintenance.Contracts;

public sealed record TicketSlaPauseResponse(
    int Id,
    int MaintenanceTicketId,
    string ReasonCode,
    string ReasonNote,
    DateTime StartedAtUtc,
    DateTime? EndedAtUtc,
    int? DurationMinutes,
    int RequestedByUserId,
    string RequestedByUserName,
    string ReviewStatus,
    int? ReviewedByUserId,
    string? ReviewedByUserName,
    DateTime? ReviewedAtUtc,
    string? ReviewNote);

public sealed record PendingTicketSlaPauseResponse(
    int Id,
    int MaintenanceTicketId,
    string TicketCode,
    string TicketTitle,
    string TicketStatus,
    string Priority,
    DateTime? DueAt,
    string ReasonCode,
    string ReasonNote,
    DateTime StartedAtUtc,
    DateTime EndedAtUtc,
    int DurationMinutes,
    int RequestedByUserId,
    string RequestedByUserName);

public sealed record ReviewTicketSlaPauseRequest(string Decision, string? ReviewNote);

public sealed record ReviewTicketSlaPauseResponse(
    TicketSlaPauseResponse Pause,
    DateTime? DueAt,
    string? SlaStatus,
    int TotalSlaPausedMinutes,
    int ApprovedSlaPausedMinutes);
