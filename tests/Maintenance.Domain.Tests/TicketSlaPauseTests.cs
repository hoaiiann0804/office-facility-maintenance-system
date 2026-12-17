using InternalMaintenance.Maintenance.Domain;

namespace Maintenance.Domain.Tests;

public class TicketSlaPauseTests
{
    [Fact]
    public void Close_calculates_duration_on_server_and_approve_records_reviewer()
    {
        var pause = TicketSlaPause.Start(
            42,
            TicketSlaPauseReasons.VendorParts,
            "Vendor đang đặt bo mạch thay thế.",
            requestedByUserId: 100,
            Utc(2026, 12, 1, 11));

        var minutes = pause.Close(Utc(2026, 12, 1, 15));
        pause.Approve(reviewerUserId: 200, Utc(2026, 12, 1, 16));

        Assert.Equal(240, minutes);
        Assert.Equal(240, pause.DurationMinutes);
        Assert.Equal(TicketSlaPauseReviewStatuses.Approved, pause.ReviewStatus);
        Assert.Equal(200, pause.ReviewedByUserId);
    }

    [Fact]
    public void Reject_requires_reason_and_does_not_allow_requester_to_review_own_pause()
    {
        var pause = TicketSlaPause.Start(
            42,
            TicketSlaPauseReasons.VendorRepair,
            "Vendor đang sửa thiết bị.",
            requestedByUserId: 100,
            Utc(2026, 12, 1, 11));
        pause.Close(Utc(2026, 12, 1, 12));

        Assert.Throws<InvalidOperationException>(() => pause.Approve(100, Utc(2026, 12, 1, 13)));
        Assert.Throws<ArgumentException>(() => pause.Reject(200, Utc(2026, 12, 1, 13), "  "));

        pause.Reject(200, Utc(2026, 12, 1, 13), "Không có xác nhận vendor trong hồ sơ.");

        Assert.Equal(TicketSlaPauseReviewStatuses.Rejected, pause.ReviewStatus);
        Assert.Equal("Không có xác nhận vendor trong hồ sơ.", pause.ReviewNote);
    }

    [Fact]
    public void Pause_requires_known_reason_and_nonempty_note()
    {
        Assert.Throws<ArgumentException>(() => TicketSlaPause.Start(
            42, "Unknown", "Lý do", 100, Utc(2026, 12, 1, 11)));
        Assert.Throws<ArgumentException>(() => TicketSlaPause.Start(
            42, TicketSlaPauseReasons.Other, "  ", 100, Utc(2026, 12, 1, 11)));
    }

    private static DateTime Utc(int year, int month, int day, int hour) =>
        new(year, month, day, hour, 0, 0, DateTimeKind.Utc);
}
