using InternalMaintenance.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;

internal static class BffSessionRevocation
{
    public static async Task RevokeActiveForUserAsync(
        AppDbContext db,
        int userId,
        DateTime revokedAt,
        CancellationToken cancellationToken)
    {
        var sessions = await db.BffSessions
            .Where(session => session.UserId == userId && !session.IsRevoked)
            .ToListAsync(cancellationToken);

        foreach (var session in sessions)
        {
            session.IsRevoked = true;
            session.RevokedAt = revokedAt;
        }
    }
}
