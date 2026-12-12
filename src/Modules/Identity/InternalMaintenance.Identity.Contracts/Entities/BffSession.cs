namespace InternalMaintenance.Identity.Contracts;

/// <summary>
/// Phiên BFF phía server. Browser chỉ giữ SessionKey; JWT và refresh token không được gửi xuống React.
/// Refresh token được bảo vệ bằng ASP.NET Data Protection trước khi lưu vào SQL Server.
/// </summary>
public sealed class BffSession
{
    public Guid Id { get; set; }
    public int UserId { get; set; }
    public string SessionKeyHash { get; set; } = string.Empty;
    public string CsrfToken { get; set; } = string.Empty;
    public string ProtectedAccessToken { get; set; } = string.Empty;
    public string? ProtectedRefreshToken { get; set; }
    public DateTime AccessTokenExpiresAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public bool IsDemoSession { get; set; }
    public bool IsRevoked { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}
