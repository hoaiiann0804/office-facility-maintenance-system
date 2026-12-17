namespace InternalMaintenance.Maintenance.Domain;

public static class TicketSlaPauseReasons
{
    public const string VendorInspection = "VendorInspection";
    public const string VendorQuote = "VendorQuote";
    public const string VendorParts = "VendorParts";
    public const string VendorRepair = "VendorRepair";
    public const string Other = "Other";

    public static bool IsAllowed(string? value) => value is
        VendorInspection or VendorQuote or VendorParts or VendorRepair or Other;
}

public static class TicketSlaPauseReviewStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

/// <summary>
/// Nhật ký bất biến về một lần dừng SLA chờ vendor; quyết định duyệt được ghi riêng,
/// không sửa mất lý do hoặc mốc thời gian ban đầu.
/// </summary>
public sealed class TicketSlaPause
{
    public int Id { get; set; }
    public int MaintenanceTicketId { get; set; }
    public MaintenanceTicket? MaintenanceTicket { get; set; }
    public string ReasonCode { get; private set; } = string.Empty;
    public string ReasonNote { get; private set; } = string.Empty;
    public DateTime StartedAtUtc { get; private set; }
    public DateTime? EndedAtUtc { get; private set; }
    public int? DurationMinutes { get; private set; }
    public int RequestedByUserId { get; private set; }
    public string ReviewStatus { get; private set; } = TicketSlaPauseReviewStatuses.Pending;
    public int? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public string? ReviewNote { get; private set; }
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    private TicketSlaPause() { }

    public static TicketSlaPause Start(
        int ticketId,
        string? reasonCode,
        string? reasonNote,
        int requestedByUserId,
        DateTime startedAtUtc)
    {
        var normalizedCode = reasonCode?.Trim();
        var normalizedNote = reasonNote?.Trim();
        if (ticketId <= 0) throw new ArgumentOutOfRangeException(nameof(ticketId));
        if (requestedByUserId <= 0) throw new ArgumentOutOfRangeException(nameof(requestedByUserId));
        if (!TicketSlaPauseReasons.IsAllowed(normalizedCode))
            throw new ArgumentException("Lý do tạm dừng SLA không hợp lệ.", nameof(reasonCode));
        if (string.IsNullOrWhiteSpace(normalizedNote) || normalizedNote.Length > 1000)
            throw new ArgumentException("Ghi chú lý do là bắt buộc và tối đa 1000 ký tự.", nameof(reasonNote));

        return new TicketSlaPause
        {
            MaintenanceTicketId = ticketId,
            ReasonCode = normalizedCode!,
            ReasonNote = normalizedNote,
            RequestedByUserId = requestedByUserId,
            StartedAtUtc = DateTime.SpecifyKind(startedAtUtc, DateTimeKind.Utc),
            ReviewStatus = TicketSlaPauseReviewStatuses.Pending
        };
    }

    public int Close(DateTime endedAtUtc)
    {
        if (EndedAtUtc.HasValue)
            throw new InvalidOperationException("Khoảng tạm dừng SLA đã được đóng.");

        var end = DateTime.SpecifyKind(endedAtUtc, DateTimeKind.Utc);
        if (end < StartedAtUtc)
            throw new ArgumentOutOfRangeException(nameof(endedAtUtc), "Thời điểm kết thúc không thể trước lúc bắt đầu.");

        // Chỉ server chốt mốc kết thúc và số phút; client không được tự khai thời lượng để làm lệch DueAt/KPI.
        EndedAtUtc = end;
        DurationMinutes = Math.Max(0, (int)Math.Round(
            (end - StartedAtUtc).TotalMinutes,
            MidpointRounding.AwayFromZero));
        return DurationMinutes.Value;
    }

    public void Approve(int reviewerUserId, DateTime reviewedAtUtc)
    {
        EnsureCanReview(reviewerUserId);
        // Duyệt xác nhận lý do chờ vendor đủ điều kiện được loại khỏi thời gian xử lý SLA chính thức.
        ReviewStatus = TicketSlaPauseReviewStatuses.Approved;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = DateTime.SpecifyKind(reviewedAtUtc, DateTimeKind.Utc);
        ReviewNote = null;
    }

    public void Reject(int reviewerUserId, DateTime reviewedAtUtc, string? reviewNote)
    {
        EnsureCanReview(reviewerUserId);
        var normalizedNote = reviewNote?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedNote) || normalizedNote.Length > 1000)
            throw new ArgumentException("Ghi chú từ chối là bắt buộc và tối đa 1000 ký tự.", nameof(reviewNote));

        // Từ chối nghĩa là thời gian chờ vẫn tính vào SLA; lưu ghi chú để người yêu cầu biết căn cứ quyết định.
        ReviewStatus = TicketSlaPauseReviewStatuses.Rejected;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = DateTime.SpecifyKind(reviewedAtUtc, DateTimeKind.Utc);
        ReviewNote = normalizedNote;
    }

    private void EnsureCanReview(int reviewerUserId)
    {
        if (!EndedAtUtc.HasValue || !DurationMinutes.HasValue)
            throw new InvalidOperationException("Chỉ có thể duyệt khoảng tạm dừng đã kết thúc.");
        if (ReviewStatus != TicketSlaPauseReviewStatuses.Pending)
            throw new InvalidOperationException("Khoảng tạm dừng này đã được duyệt hoặc từ chối.");
        if (reviewerUserId <= 0 || reviewerUserId == RequestedByUserId)
            throw new InvalidOperationException("Người yêu cầu không được tự duyệt khoảng tạm dừng.");
    }
}
