namespace InternalMaintenance.Identity.Contracts;

/// <summary>Password change result and the replacement BFF session for the current browser.</summary>
public sealed class ChangePasswordResponse
{
    public string Message { get; init; } = string.Empty;
    public AuthUserResponse User { get; init; } = new();
    public bool MustChangePassword { get; init; }
    public bool IsDemoSession { get; init; }
    public string? CsrfToken { get; init; }
}
