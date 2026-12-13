using System.Security.Cryptography;
using System.Text;
using InternalMaintenance.Api.Middleware;
using InternalMaintenance.Identity.Application;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Domain;
using InternalMaintenance.Identity.Infrastructure;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.ChangePassword;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using InternalMaintenance.Identity.Infrastructure.Features.Users.GetUserById;
using InternalMaintenance.Identity.Infrastructure.Features.Users.ResetUserPassword;
using InternalMaintenance.Identity.Infrastructure.Features.Users.SetUserActive;
using InternalMaintenance.Organization.Contracts;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Testcontainers.MsSql;

namespace Api.IntegrationTests;

public sealed class BffSessionRevocationTests
{
    [Fact]
    [Trait("Category", "SqlServerIntegration")]
    public async Task Password_changes_resets_and_account_deactivation_revoke_bff_sessions()
    {
        await using var sqlServer = new MsSqlBuilder().Build();
        await sqlServer.StartAsync();

        var connectionString = new SqlConnectionStringBuilder(sqlServer.GetConnectionString())
        {
            InitialCatalog = "BffSessionRevocationTest"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        int userId;
        int otherUserId;
        Guid changePasswordSessionId;
        Guid secondChangePasswordSessionId;
        Guid unrelatedSessionId;
        const string resetCookie = "reset-session-cookie";
        const string logoutCookie = "logout-session-cookie";
        Guid resetSessionId;
        Guid logoutSessionId;

        await using (var db = new AppDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            var role = new Role { Name = "Staff" };
            db.Roles.Add(role);
            await db.SaveChangesAsync();

            var user = new User
            {
                FullName = "Session Test User",
                Email = "session-test@example.test",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("CurrentPassword123!"),
                RoleId = role.Id,
                IsActive = true,
                MustChangePassword = true,
                CreatedAt = DateTime.UtcNow
            };
            var otherUser = new User
            {
                FullName = "Other Session User",
                Email = "other-session-test@example.test",
                PasswordHash = "unused",
                RoleId = role.Id,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            db.Users.AddRange(user, otherUser);
            await db.SaveChangesAsync();

            userId = user.Id;
            otherUserId = otherUser.Id;
            changePasswordSessionId = Guid.NewGuid();
            secondChangePasswordSessionId = Guid.NewGuid();
            unrelatedSessionId = Guid.NewGuid();
            db.BffSessions.AddRange(
                CreateSession(changePasswordSessionId, userId, "change-password-cookie"),
                CreateSession(secondChangePasswordSessionId, userId, "second-user-device-cookie"),
                CreateSession(unrelatedSessionId, otherUserId, "unrelated-user-cookie"));
            await db.SaveChangesAsync();
        }

        await using (var db = new AppDbContext(options))
        {
            var result = await new ChangePasswordHandler(db).HandleAsync(userId, new ChangePasswordRequest
            {
                CurrentPassword = "CurrentPassword123!",
                NewPassword = "ChangedPassword123!"
            });

            Assert.True(result.IsSuccess);
            await AssertRevokedAsync(db, changePasswordSessionId, secondChangePasswordSessionId);
            Assert.False((await db.BffSessions.SingleAsync(session => session.Id == unrelatedSessionId)).IsRevoked);
        }

        await using (var db = new AppDbContext(options))
        {
            logoutSessionId = Guid.NewGuid();
            db.BffSessions.Add(CreateSession(logoutSessionId, userId, logoutCookie));
            await db.SaveChangesAsync();

            var context = new DefaultHttpContext();
            context.Request.Host = new HostString("localhost");
            context.Request.Headers.Cookie = $"im-session={logoutCookie}";
            var sessionService = CreateSessionService(db);

            await sessionService.RevokeCurrentAsync(context, CancellationToken.None);

            await AssertRevokedAsync(db, logoutSessionId);
            Assert.False((await db.BffSessions.SingleAsync(session => session.Id == unrelatedSessionId)).IsRevoked);
        }

        await using (var db = new AppDbContext(options))
        {
            resetSessionId = Guid.NewGuid();
            db.BffSessions.Add(CreateSession(resetSessionId, userId, resetCookie));
            await db.SaveChangesAsync();

            var result = await new ResetUserPasswordHandler(db).HandleAsync(
                userId,
                "TemporaryPassword123!",
                otherUserId);

            Assert.True(result.IsSuccess);
            await AssertRevokedAsync(db, resetSessionId);
            Assert.False((await db.BffSessions.SingleAsync(session => session.Id == unrelatedSessionId)).IsRevoked);

            var context = new DefaultHttpContext();
            context.Request.Host = new HostString("localhost");
            context.Request.Path = "/api/auth/me";
            context.Request.Method = HttpMethods.Get;
            context.Request.Headers.Cookie = $"im-session={resetCookie}";
            var middleware = new BffSessionMiddleware(
                next: httpContext =>
                {
                    // A protected endpoint receives no bearer identity from a revoked BFF cookie.
                    httpContext.Response.StatusCode = httpContext.Request.Headers.Authorization.Count == 0
                        ? StatusCodes.Status401Unauthorized
                        : StatusCodes.Status200OK;
                    return Task.CompletedTask;
                },
                new ConfigurationBuilder().Build());
            var sessionService = CreateSessionService(db);

            await middleware.InvokeAsync(context, sessionService);

            Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
            Assert.Contains("im-session=", context.Response.Headers.SetCookie.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        await using (var db = new AppDbContext(options))
        {
            var lockSessionId = Guid.NewGuid();
            db.BffSessions.Add(CreateSession(lockSessionId, userId, "lock-session-cookie"));
            await db.SaveChangesAsync();

            var getUserById = new GetUserByIdHandler(db, new EmptyOrganizationDirectory());
            var result = await new SetUserActiveHandler(db, getUserById)
                .HandleAsync(userId, isActive: false, actorUserId: otherUserId);

            Assert.True(result.IsSuccess);
            Assert.False(result.Data!.IsActive);
            await AssertRevokedAsync(db, lockSessionId);
            Assert.False((await db.BffSessions.SingleAsync(session => session.Id == unrelatedSessionId)).IsRevoked);

            var unlockResult = await new SetUserActiveHandler(db, getUserById)
                .HandleAsync(userId, isActive: true, actorUserId: otherUserId);

            Assert.True(unlockResult.IsSuccess);
            Assert.True(unlockResult.Data!.IsActive);
            await AssertRevokedAsync(db, lockSessionId);
        }
    }

    private static BffSessionService CreateSessionService(AppDbContext db)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Jwt:RefreshTokenExpiresInDays"] = "7"
            }).Build();
        return new BffSessionService(
            db,
            DataProtectionProvider.Create("BffSessionRevocationTests"),
            null!,
            new JwtTokenService(configuration),
            configuration);
    }

    private static async Task AssertRevokedAsync(AppDbContext db, params Guid[] sessionIds)
    {
        var sessions = await db.BffSessions
            .Where(session => sessionIds.Contains(session.Id))
            .ToListAsync();

        Assert.Equal(sessionIds.Length, sessions.Count);
        Assert.All(sessions, session =>
        {
            Assert.True(session.IsRevoked);
            Assert.NotNull(session.RevokedAt);
        });
    }

    private static BffSession CreateSession(Guid id, int userId, string cookieKey) => new()
    {
        Id = id,
        UserId = userId,
        SessionKeyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cookieKey))),
        CsrfToken = "test-csrf-token",
        ProtectedAccessToken = "protected-test-access-token",
        ProtectedRefreshToken = null,
        AccessTokenExpiresAt = DateTime.UtcNow.AddMinutes(15),
        ExpiresAt = DateTime.UtcNow.AddDays(7),
        IsDemoSession = false,
        IsRevoked = false,
        CreatedAt = DateTime.UtcNow
    };

    private sealed class EmptyOrganizationDirectory : IOrganizationDirectory
    {
        public Task<bool> IsMaintenanceTeamAsync(int departmentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<int?> GetDefaultDepartmentIdAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(null);

        public Task<OrganizationDepartmentInfo?> FindAsync(int? departmentId, CancellationToken cancellationToken = default) =>
            Task.FromResult<OrganizationDepartmentInfo?>(null);

        public Task<OrganizationDepartmentInfo?> FindMaintenanceTeamOrDefaultAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<OrganizationDepartmentInfo?>(null);

        public Task<IReadOnlyDictionary<int, string>> FindNamesAsync(
            IReadOnlyCollection<int> departmentIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>());
    }
}
