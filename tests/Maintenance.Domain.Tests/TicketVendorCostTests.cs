using InternalMaintenance.Maintenance.Domain;

namespace Maintenance.Domain.Tests;

public sealed class TicketVendorCostTests
{
    [Fact]
    public void First_return_decision_can_remain_pending_without_faking_zero_cost()
    {
        var log = ReturnedLog();

        log.RecordCostDecision(TicketVendorCostStatuses.PendingInvoice, null, null, 17, DateTime.UtcNow);

        Assert.Equal(TicketVendorCostStatuses.PendingInvoice, log.CostStatus);
        Assert.Null(log.RepairCost);
        Assert.Single(log.CostHistory);
    }

    [Fact]
    public void No_charge_is_stored_as_an_explicit_zero()
    {
        var log = ReturnedLog();

        log.RecordCostDecision(TicketVendorCostStatuses.NoCharge, null, "Bảo hành còn hiệu lực", 17, DateTime.UtcNow);

        Assert.Equal(0m, log.RepairCost);
        Assert.Equal(TicketVendorCostStatuses.NoCharge, log.CostHistory.Single().CostStatus);
    }

    [Fact]
    public void Confirmed_cost_requires_positive_amount_and_correction_reason()
    {
        var log = ReturnedLog();
        log.RecordCostDecision(TicketVendorCostStatuses.Confirmed, 1_500_000m, "Hóa đơn A-01", 17, DateTime.UtcNow);

        Assert.Throws<ArgumentException>(() =>
            log.RecordCostDecision(TicketVendorCostStatuses.Confirmed, 1_600_000m, null, 17, DateTime.UtcNow));
        Assert.Equal(1_500_000m, log.RepairCost);
        Assert.Single(log.CostHistory);
    }

    private static TicketVendorLog ReturnedLog() => new()
    {
        MaintenanceTicketId = 10,
        VendorId = 3,
        DispatchedAt = DateTime.UtcNow.AddHours(-1),
        EstimatedReturnDate = DateTime.UtcNow,
        ActualReturnDate = DateTime.UtcNow
    };
}
