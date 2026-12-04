using System.IdentityModel.Tokens.Jwt;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.DemoSession;
using InternalMaintenance.Organization.Contracts;
using InternalMaintenance.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Testcontainers.MsSql;

namespace Api.IntegrationTests;

public sealed class DemoSessionTests
{
    [Fact]
    [Trait("Category", "SqlServerIntegration")]
    public async Task Demo_admin_is_a_seeded_fixed_persona_with_a_bounded_non_refreshable_session()
    {
        await using var sqlServer = new MsSqlBuilder().Build();
        await sqlServer.StartAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(sqlServer.GetConnectionString())
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();

        await IdentitySeedData.SeedRolesAsync(db);
        await IdentitySeedData.SeedUsersAsync(db, isProduction: true);

        // Fixture này chứng minh Demo Admin được tạo riêng trong database demo, không phải tài khoản nội bộ.
        var seededAdmin = await db.Users.Include(user => user.Role)
            .SingleAsync(user => user.Email == "demo.admin@office.vn");
        Assert.Equal(UserRoles.Admin, seededAdmin.Role?.Name);
        Assert.True(seededAdmin.IsActive);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "integration-test-demo-signing-key-at-least-32-characters",
                ["Jwt:Issuer"] = "InternalMaintenanceDemoApi",
                ["Jwt:Audience"] = "InternalMaintenanceDemoClient",
                ["Demo:SessionExpiresInMinutes"] = "30"
            })
            .Build();
        var handler = new DemoSessionHandler(
            db,
            new JwtTokenService(configuration),
            new EmptyOrganizationDirectory(),
            configuration);

        var session = await handler.HandleAsync(new DemoSessionRequest { Persona = "Admin" });

        Assert.NotNull(session);
        Assert.Equal(UserRoles.Admin, session.User.RoleName);
        Assert.Equal(string.Empty, session.RefreshToken);
        Assert.Equal(30, session.ExpiresInMinutes);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        Assert.Contains(token.Claims, claim => claim.Type == "demoSession" && claim.Value == "true");

        // Cùng endpoint không nhận tên bất kỳ để tránh biến persona thành quyền chọn user tùy ý.
        Assert.Null(await handler.HandleAsync(new DemoSessionRequest { Persona = "SuperAdmin" }));

        // Nhánh production thật phải retire fixture demo, bảo toàn lịch sử nhưng khóa đăng nhập.
        await IdentitySeedData.DisablePublicDemoAccountsAsync(db);
        Assert.False((await db.Users.SingleAsync(user => user.Email == "demo.admin@office.vn")).IsActive);
    }

    private sealed class EmptyOrganizationDirectory : IOrganizationDirectory
    {
        public Task<bool> IsMaintenanceTeamAsync(int departmentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<int> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task<int?> GetDefaultDepartmentIdAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(null);

        public Task<OrganizationDepartmentInfo?> FindAsync(
            int? departmentId,
            CancellationToken cancellationToken = default) => Task.FromResult<OrganizationDepartmentInfo?>(null);

        public Task<OrganizationDepartmentInfo?> FindMaintenanceTeamOrDefaultAsync(
            CancellationToken cancellationToken = default) => Task.FromResult<OrganizationDepartmentInfo?>(null);

        public Task<IReadOnlyDictionary<int, string>> FindNamesAsync(
            IReadOnlyCollection<int> departmentIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>());
    }
}
