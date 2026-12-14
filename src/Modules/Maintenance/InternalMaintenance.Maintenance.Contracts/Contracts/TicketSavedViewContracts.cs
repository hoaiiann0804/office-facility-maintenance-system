namespace InternalMaintenance.Maintenance.Contracts;

public sealed record TicketSavedViewRequest(
    string Name,
    string? Keyword,
    string? Status,
    string? Priority,
    string? SlaStatus,
    DateTimeOffset? CreatedFrom,
    DateTimeOffset? CreatedTo,
    string SortBy,
    string SortDirection);

public sealed record TicketSavedViewResponse(
    int Id,
    string Name,
    string? Keyword,
    string? Status,
    string? Priority,
    string? SlaStatus,
    DateTimeOffset? CreatedFrom,
    DateTimeOffset? CreatedTo,
    string SortBy,
    string SortDirection,
    DateTime CreatedAt,
    DateTime UpdatedAt);
