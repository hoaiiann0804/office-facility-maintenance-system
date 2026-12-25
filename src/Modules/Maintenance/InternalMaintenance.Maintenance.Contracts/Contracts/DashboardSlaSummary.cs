namespace InternalMaintenance.Maintenance.Contracts;

public sealed record DashboardSlaSummary(
    int MetSlaCount,
    int MissedSlaCount,
    int BreachedActiveCount,
    int PendingPauseReviewCount)
{
    public double? ComplianceRate => Reporting.SlaComplianceRate.Calculate(MetSlaCount, MetSlaCount + MissedSlaCount);
}

public interface IDashboardSlaReader
{
    Task<DashboardSlaSummary> GetAsync(MaintenanceTicketActor actor, CancellationToken cancellationToken);
}
