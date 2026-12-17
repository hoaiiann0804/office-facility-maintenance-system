using InternalMaintenance.Identity.Infrastructure;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.RefreshTokenSlice;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Domain;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Api.IntegrationTests;

public sealed class Phase0HardeningModelTests
{
    [Fact]
    public void Refresh_token_hash_is_fixed_length_and_not_the_bearer_value()
    {
        const string token = "client-bearer-token";

        var hash = JwtTokenService.HashRefreshToken(token);

        Assert.Equal(64, hash.Length);
        Assert.NotEqual(token, hash);
        Assert.Equal(hash, JwtTokenService.HashRefreshToken(token));
    }

    [Fact]
    public void Access_token_lifetime_defaults_to_15_minutes()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Equal(15, new JwtTokenService(configuration).GetAccessTokenLifeTime());
    }

    [Fact]
    public void Sql_model_has_refresh_session_email_lookup_and_ticket_concurrency_metadata()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;User Id=x;Password=x;TrustServerCertificate=True")
            .Options;
        using var db = new AppDbContext(options);

        var refresh = db.Model.FindEntityType(typeof(InternalMaintenance.Identity.Domain.RefreshToken))!;
        Assert.Equal(64, refresh.FindProperty("Token")!.GetMaxLength());
        Assert.NotNull(refresh.FindProperty("SessionId"));

        var bffSession = db.Model.FindEntityType(typeof(BffSession))!;
        Assert.Equal(64, bffSession.FindProperty(nameof(BffSession.SessionKeyHash))!.GetMaxLength());
        Assert.NotNull(bffSession.FindProperty(nameof(BffSession.ProtectedAccessToken)));
        Assert.NotNull(bffSession.FindProperty(nameof(BffSession.ProtectedRefreshToken)));
        Assert.Contains(bffSession.GetIndexes(), index =>
            index.IsUnique && index.Properties.Single().Name == nameof(BffSession.SessionKeyHash));

        var user = db.Model.FindEntityType(typeof(InternalMaintenance.Identity.Domain.User))!;
        Assert.Equal("LOWER([Email])", user.FindProperty("NormalizedEmail")!.GetComputedColumnSql());

        var ticket = db.Model.FindEntityType(typeof(MaintenanceTicket))!;
        Assert.True(ticket.FindProperty(nameof(MaintenanceTicket.RowVersion))!.IsConcurrencyToken);
        Assert.Equal("rowversion", ticket.FindProperty(nameof(MaintenanceTicket.RowVersion))!.GetColumnType());

        var vendorLog = db.Model.FindEntityType(typeof(TicketVendorLog))!;
        Assert.True(vendorLog.FindProperty(nameof(TicketVendorLog.RowVersion))!.IsConcurrencyToken);
        Assert.Equal(24, vendorLog.FindProperty(nameof(TicketVendorLog.CostStatus))!.GetMaxLength());
        var costHistory = db.Model.FindEntityType(typeof(TicketVendorCostHistory))!;
        Assert.NotNull(costHistory.FindProperty(nameof(TicketVendorCostHistory.ChangedByUserId)));
        Assert.Contains(costHistory.GetIndexes(), index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual([nameof(TicketVendorCostHistory.TicketVendorLogId), nameof(TicketVendorCostHistory.ChangedAtUtc)]));
    }

    [Fact]
    [Trait("Category", "SqlServerIntegration")]
    public async Task Reuse_revokes_only_the_refresh_token_session()
    {
        await using var sqlServer = new MsSqlBuilder().Build();
        await sqlServer.StartAsync();
        var connectionString = new SqlConnectionStringBuilder(sqlServer.GetConnectionString())
        {
            InitialCatalog = "RefreshReuseTest"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connectionString).Options;
        var oldToken = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
        string? issuedToken = null;
        var sessionId = Guid.NewGuid();
        var otherSessionId = Guid.NewGuid();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-key-that-is-long-enough-for-hmac-sha256",
            ["Jwt:Issuer"] = "test-issuer",
            ["Jwt:Audience"] = "test-audience",
            ["Jwt:ExpiresInMinutes"] = "15"
        }).Build();

        await using (var db = new AppDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            var role = new Role { Name = "Staff" };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
            var user = new User
            {
                FullName = "Refresh Test",
                Email = "refresh-test@example.test",
                RoleId = role.Id,
                IsActive = true,
                PasswordHash = "unused",
                CreatedAt = DateTime.UtcNow
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            db.RefreshTokens.AddRange(
                new RefreshToken
                {
                    UserId = user.Id,
                    SessionId = sessionId,
                    Token = JwtTokenService.HashRefreshToken(oldToken),
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddDays(1)
                },
                new RefreshToken
                {
                    UserId = user.Id,
                    SessionId = otherSessionId,
                    Token = JwtTokenService.HashRefreshToken("other-device-token"),
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddDays(1)
                });
            await db.SaveChangesAsync();
        }

        await using (var db = new AppDbContext(options))
        {
            var handler = new RefreshTokenHandler(db, new JwtTokenService(configuration));
            var rotated = await handler.HandleAsync(new RefreshTokenRequest { RefreshToken = oldToken });
            Assert.True(rotated.IsSuccess);
            Assert.NotNull(rotated.Data);
            issuedToken = rotated.Data.RefreshToken;

            var replay = await handler.HandleAsync(new RefreshTokenRequest { RefreshToken = oldToken });
            Assert.False(replay.IsSuccess);
            Assert.Equal(401, replay.StatusCode);
        }

        await using var verifyDb = new AppDbContext(options);
        var tokens = await verifyDb.RefreshTokens.ToListAsync();
        Assert.All(tokens.Where(token => token.SessionId == sessionId), token => Assert.True(token.IsRevoked));
        Assert.Single(tokens.Where(token => token.SessionId == otherSessionId && !token.IsRevoked));
        Assert.DoesNotContain(tokens, token => token.Token == oldToken);
        Assert.Contains(tokens, token => token.Token == JwtTokenService.HashRefreshToken(issuedToken!));
    }
}
