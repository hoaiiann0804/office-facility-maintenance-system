using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.Common;
using InternalMaintenance.Maintenance.Infrastructure.Reporting;
using InternalMaintenance.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Maintenance.Infrastructure.Features.Dashboard;

public sealed class DashboardSlaReader(AppDbContext db, TicketVisibilityFilter visibility) : IDashboardSlaReader
{
    public async Task<DashboardSlaSummary> GetAsync(MaintenanceTicketActor actor, CancellationToken cancellationToken)
    {
        var tickets = await visibility.ApplyVisibilityAsync(db.MaintenanceTickets.AsNoTracking(), actor, cancellationToken);
        var (pending, active, completed) = await SlaTicketQueries.CountAsync(tickets, cancellationToken);
        return new DashboardSlaSummary(
            completed.GetValueOrDefault(SlaPolicy.MetSLA),
            completed.GetValueOrDefault(SlaPolicy.MissedSLA),
            active.GetValueOrDefault(SlaPolicy.Breached),
            pending);
    }
}
