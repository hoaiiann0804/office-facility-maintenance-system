namespace InternalMaintenance.Identity.Contracts;

/// <summary>
/// Public demo entry is limited to named personas; callers never choose arbitrary roles or users.
/// </summary>
public sealed class DemoSessionRequest
{
    public string Persona { get; set; } = string.Empty;
}
