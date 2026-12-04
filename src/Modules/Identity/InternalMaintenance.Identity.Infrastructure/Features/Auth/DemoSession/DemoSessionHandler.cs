using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Domain;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using InternalMaintenance.Persistence;
using InternalMaintenance.Organization.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.DemoSession;

/// <summary>
/// Người xem nhận phiên ngắn hạn cho persona đã seed sẵn. API công khai không nhận mật khẩu
/// hoặc user ID tùy ý; Demo Admin là fixture riêng trong database demo.
/// </summary>
public sealed class DemoSessionHandler(
    AppDbContext db,
    JwtTokenService jwtTokenService,
    IOrganizationDirectory organizationDirectory,
    IConfiguration configuration)
{
    private static readonly IReadOnlyDictionary<string, (string Email, string Role)> Personas =
        new Dictionary<string, (string Email, string Role)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Staff"] = ("demo.staff@office.vn", UserRoles.Staff),
            ["Technician"] = ("demo.tech@office.vn", UserRoles.Technician),
            ["Manager"] = ("demo.manager@office.vn", UserRoles.Manager),
            // Chỉ cấp identity Admin đã seed sẵn; request không được tự chọn user hoặc role tùy ý.
            ["Admin"] = ("demo.admin@office.vn", UserRoles.Admin)
        };

    public async Task<LoginResponse?> HandleAsync(
        DemoSessionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!Personas.TryGetValue(request.Persona?.Trim() ?? string.Empty, out var persona))
            return null;

        var user = await db.Users
            .Include(candidate => candidate.Role)
            .FirstOrDefaultAsync(candidate => candidate.Email == persona.Email, cancellationToken);

        // Do not silently issue a differently scoped identity if demo seeding is incomplete.
        if (user is null || !user.IsActive || user.Role?.Name != persona.Role)
            return null;

        var lifetimeMinutes = int.TryParse(configuration["Demo:SessionExpiresInMinutes"], out var configured)
            ? Math.Clamp(configured, 5, 60)
            : 30;
        var department = await organizationDirectory.FindAsync(user.DepartmentId, cancellationToken);

        return new LoginResponse
        {
            AccessToken = jwtTokenService.GenerateDemoAccessToken(user, lifetimeMinutes),
            // Demo access is intentionally non-renewable; a new click starts a fresh bounded session.
            RefreshToken = string.Empty,
            ExpiresInMinutes = lifetimeMinutes,
            MustChangePassword = false,
            User = AuthTokenIssuer.BuildAuthUserResponse(user, department)
        };
    }
}
