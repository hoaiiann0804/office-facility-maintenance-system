namespace InternalMaintenance.Identity.Contracts;

/// <summary>Thông tin an toàn để frontend dựng UI; tuyệt đối không chứa credential.</summary>
public sealed class BffAuthResponse
{
    public AuthUserResponse User { get; init; } = new();
    public bool MustChangePassword { get; init; }
    public bool IsDemoSession { get; init; }
    public string? CsrfToken { get; init; }
}
