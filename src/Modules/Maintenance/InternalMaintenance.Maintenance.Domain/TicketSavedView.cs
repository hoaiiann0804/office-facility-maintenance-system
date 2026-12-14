namespace InternalMaintenance.Maintenance.Domain;

/// <summary>
/// Bộ lọc ticket do một người dùng lưu để tái sử dụng trong công việc điều phối.
/// OwnerUserId là ranh giới quyền sở hữu; không chia sẻ mặc định giữa các tài khoản.
/// </summary>
public sealed class TicketSavedView
{
    public int Id { get; set; }
    public int OwnerUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Keyword { get; set; }
    public string? Status { get; set; }
    public string? Priority { get; set; }
    public string? SlaStatus { get; set; }
    public DateTimeOffset? CreatedFrom { get; set; }
    public DateTimeOffset? CreatedTo { get; set; }
    public string SortBy { get; set; } = "createdAt";
    public string SortDirection { get; set; } = "desc";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
