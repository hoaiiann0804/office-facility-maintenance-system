using InternalMaintenance.Maintenance.Domain;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Maintenance.Infrastructure.Reporting;

// Caller applies its own visibility and date filters before aggregating.
internal static class SlaTicketQueries
{
    private static IQueryable<MaintenanceTicket> Pending(IQueryable<MaintenanceTicket> tickets) =>
        tickets.Where(ticket => ticket.SlaPauses.Any(pause =>
            pause.ReviewStatus == TicketSlaPauseReviewStatuses.Pending && pause.EndedAtUtc != null));

    private static IQueryable<MaintenanceTicket> Settled(IQueryable<MaintenanceTicket> tickets) =>
        tickets.Where(ticket => !ticket.SlaPauses.Any(pause =>
            pause.ReviewStatus == TicketSlaPauseReviewStatuses.Pending && pause.EndedAtUtc != null));

    internal static IQueryable<MaintenanceTicket> Completed(IQueryable<MaintenanceTicket> tickets) =>
        Settled(tickets).Where(ticket =>
            (ticket.Status == TicketStatuses.Resolved || ticket.Status == TicketStatuses.Closed) &&
            (ticket.SlaStatus == SlaPolicy.MetSLA || ticket.SlaStatus == SlaPolicy.MissedSLA));

    internal static async Task<(int Pending, Dictionary<string, int> Active, Dictionary<string, int> Completed)>
        CountAsync(IQueryable<MaintenanceTicket> tickets, CancellationToken cancellationToken)
    {
        var activeStatuses = TicketWorkflowRules.SlaTrackedStatuses.Append(TicketStatuses.WaitingForVendor).ToArray();
        var active = Settled(tickets).Where(ticket => activeStatuses.Contains(ticket.Status));
        return (
            await Pending(tickets).CountAsync(cancellationToken),
            await CountByStatusAsync(active, cancellationToken),
            await CountByStatusAsync(Completed(tickets), cancellationToken));
    }

    private static Task<Dictionary<string, int>> CountByStatusAsync(
        IQueryable<MaintenanceTicket> tickets, CancellationToken cancellationToken) =>
        tickets.GroupBy(ticket => ticket.SlaStatus)
            .Select(group => new { SlaStatus = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.SlaStatus, item => item.Count, cancellationToken);
}
