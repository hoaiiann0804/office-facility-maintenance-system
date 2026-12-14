using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.GetTicketsPage;

namespace Maintenance.Domain.Tests;

public sealed class TicketQueryTests
{
    [Theory]
    [InlineData(10, 10)]
    [InlineData(100, 100)]
    [InlineData(500, 100)]
    [InlineData(0, 10)]
    [InlineData(-5, 10)]
    public void NormalizePageSize_uses_default_and_never_exceeds_ticket_cap(int requested, int expected)
    {
        var query = new TicketQuery { PageSize = requested };

        Assert.Equal(expected, query.NormalizePageSize());
    }

    [Theory]
    [InlineData("createdAt", "desc", true)]
    [InlineData("dueAt", "asc", true)]
    [InlineData("priority", "desc", true)]
    [InlineData("status", "asc", true)]
    [InlineData("createdAt; DROP TABLE MaintenanceTickets", "desc", false)]
    [InlineData("createdAt", "random", false)]
    public void Sort_validation_only_accepts_whitelisted_fields_and_directions(
        string sortBy,
        string direction,
        bool expected)
    {
        Assert.Equal(expected, TicketQueryRules.IsValidSort(sortBy, direction));
    }

    [Theory]
    [InlineData("2026-01-02T00:00:00+00:00", "2026-01-03T00:00:00+00:00", true)]
    [InlineData("2026-01-03T00:00:00+00:00", "2026-01-03T00:00:00+00:00", false)]
    [InlineData("2026-01-04T00:00:00+00:00", "2026-01-03T00:00:00+00:00", false)]
    public void Created_date_range_requires_lower_bound_before_exclusive_upper_bound(
        string from,
        string to,
        bool expected)
    {
        Assert.Equal(expected, TicketQueryRules.IsValidCreatedRange(DateTimeOffset.Parse(from), DateTimeOffset.Parse(to)));
    }
}
