using InternalMaintenance.Maintenance.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InternalMaintenance.Persistence.Configurations.Maintenance;

// Maintenance mapping nằm cùng nhóm để index trạng thái hoạt động và chi phí có thể đối chiếu với quy tắc ticket.
public sealed class MaintenanceTicketConfiguration : IEntityTypeConfiguration<MaintenanceTicket>
{
    public void Configure(EntityTypeBuilder<MaintenanceTicket> builder)
    {
        builder.HasIndex(ticket => ticket.TicketCode).IsUnique();
        builder.HasIndex(ticket => ticket.CreatedAt).HasDatabaseName("IX_MaintenanceTickets_CreatedAt");
        builder.Property(ticket => ticket.RowVersion).IsRowVersion();
        builder.Property(ticket => ticket.Priority).HasMaxLength(20).IsRequired();
        builder.Property(ticket => ticket.Status).HasMaxLength(30).IsRequired();
        builder.Property(ticket => ticket.SlaStatus).HasMaxLength(30).IsRequired();
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_MaintenanceTickets_Priority", "[Priority] IN ('Low', 'Medium', 'High', 'Critical')");
            table.HasCheckConstraint("CK_MaintenanceTickets_Status", "[Status] IN ('Pending', 'Assigned', 'InProgress', 'Resolved', 'Closed', 'Cancelled', 'WaitingForVendor')");
            table.HasCheckConstraint("CK_MaintenanceTickets_SlaPausedMinutes", "[TotalSlaPausedMinutes] >= 0");
            table.HasCheckConstraint("CK_MaintenanceTickets_ApprovedSlaPausedMinutes", "[ApprovedSlaPausedMinutes] >= 0 AND [ApprovedSlaPausedMinutes] <= [TotalSlaPausedMinutes]");
        });
        builder.HasIndex(ticket => new { ticket.DueAt, ticket.Status })
            .HasDatabaseName("IX_MaintenanceTickets_SlaDueAt_Status")
            .HasFilter($"[DueAt] IS NOT NULL AND [Status] IN ({string.Join(", ", TicketWorkflowRules.SlaTrackedStatuses.Select(status => $"'{status}'"))})");
        builder.HasIndex(ticket => ticket.EquipmentId)
            .HasDatabaseName("IX_MaintenanceTickets_EquipmentId_Active")
            .IsUnique()
            // Resolved vẫn chiếm thiết bị tới khi đóng; filtered index phải khớp tập status của domain.
            .HasFilter($"[Status] IN ({string.Join(", ", TicketWorkflowRules.EquipmentOccupyingStatuses.Select(status => $"'{status}'"))})");
    }
}

public sealed class TicketSavedViewConfiguration : IEntityTypeConfiguration<TicketSavedView>
{
    public void Configure(EntityTypeBuilder<TicketSavedView> builder)
    {
        builder.HasKey(view => view.Id);
        builder.Property(view => view.Name).HasMaxLength(80).IsRequired();
        builder.Property(view => view.Keyword).HasMaxLength(200);
        builder.Property(view => view.Status).HasMaxLength(30);
        builder.Property(view => view.Priority).HasMaxLength(20);
        builder.Property(view => view.SlaStatus).HasMaxLength(30);
        builder.Property(view => view.SortBy).HasMaxLength(30).IsRequired();
        builder.Property(view => view.SortDirection).HasMaxLength(4).IsRequired();
        builder.HasIndex(view => new { view.OwnerUserId, view.Name }).IsUnique();
        builder.HasIndex(view => view.OwnerUserId);
    }
}

public sealed class TicketVendorLogConfiguration : IEntityTypeConfiguration<TicketVendorLog>
{
    public void Configure(EntityTypeBuilder<TicketVendorLog> builder)
    {
        builder.HasIndex(log => log.VendorId).HasDatabaseName("IX_TicketVendorLogs_VendorId");
        builder.Property(log => log.RepairCost).HasColumnType("decimal(18,2)");
        builder.Property(log => log.CostStatus).HasMaxLength(24).IsRequired();
        builder.Property(log => log.CostNote).HasMaxLength(1000);
        builder.Property(log => log.RowVersion).IsRowVersion();
        builder.Property(log => log.Note).HasMaxLength(1000);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_TicketVendorLogs_PausedMinutes", "[PausedMinutes] >= 0");
            table.HasCheckConstraint("CK_TicketVendorLogs_RepairCost", "[RepairCost] IS NULL OR [RepairCost] >= 0");
            table.HasCheckConstraint(
                "CK_TicketVendorLogs_CostDecision",
                "([CostStatus] = 'AwaitingReturn' AND [ActualReturnDate] IS NULL AND [RepairCost] IS NULL) OR " +
                "([CostStatus] = 'PendingInvoice' AND [ActualReturnDate] IS NOT NULL AND [RepairCost] IS NULL) OR " +
                "([CostStatus] = 'Confirmed' AND [ActualReturnDate] IS NOT NULL AND [RepairCost] > 0) OR " +
                "([CostStatus] = 'NoCharge' AND [ActualReturnDate] IS NOT NULL AND [RepairCost] = 0)");
        });
    }
}

public sealed class TicketVendorCostHistoryConfiguration : IEntityTypeConfiguration<TicketVendorCostHistory>
{
    public void Configure(EntityTypeBuilder<TicketVendorCostHistory> builder)
    {
        builder.HasKey(history => history.Id);
        builder.Property(history => history.CostStatus).HasMaxLength(24).IsRequired();
        builder.Property(history => history.RepairCost).HasColumnType("decimal(18,2)");
        builder.Property(history => history.Note).HasMaxLength(1000);
        builder.HasIndex(history => new { history.TicketVendorLogId, history.ChangedAtUtc });
        builder.HasOne(history => history.TicketVendorLog)
            .WithMany(log => log.CostHistory)
            .HasForeignKey(history => history.TicketVendorLogId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "CK_TicketVendorCostHistories_CostStatus",
                "[CostStatus] IN ('PendingInvoice', 'Confirmed', 'NoCharge')");
            table.HasCheckConstraint(
                "CK_TicketVendorCostHistories_CostAmount",
                "([CostStatus] = 'PendingInvoice' AND [RepairCost] IS NULL) OR " +
                "([CostStatus] = 'Confirmed' AND [RepairCost] > 0) OR " +
                "([CostStatus] = 'NoCharge' AND [RepairCost] = 0)");
        });
    }
}

public sealed class TicketSlaPauseConfiguration : IEntityTypeConfiguration<TicketSlaPause>
{
    public void Configure(EntityTypeBuilder<TicketSlaPause> builder)
    {
        builder.HasKey(pause => pause.Id);
        builder.Property(pause => pause.ReasonCode).HasMaxLength(40).IsRequired();
        builder.Property(pause => pause.ReasonNote).HasMaxLength(1000).IsRequired();
        builder.Property(pause => pause.ReviewStatus).HasMaxLength(20).IsRequired();
        builder.Property(pause => pause.ReviewNote).HasMaxLength(1000);
        builder.Property(pause => pause.RowVersion).IsRowVersion();
        builder.HasOne(pause => pause.MaintenanceTicket)
            .WithMany(ticket => ticket.SlaPauses)
            .HasForeignKey(pause => pause.MaintenanceTicketId)
            .OnDelete(DeleteBehavior.Cascade);
        // Chỉ một lần pause đang mở cho một ticket; SQL Server sẽ bảo vệ cả request đồng thời.
        builder.HasIndex(pause => pause.MaintenanceTicketId)
            .HasDatabaseName("IX_TicketSlaPauses_OneOpenPerTicket")
            .IsUnique()
            .HasFilter("[EndedAtUtc] IS NULL");
        builder.HasIndex(pause => new { pause.ReviewStatus, pause.EndedAtUtc })
            .HasDatabaseName("IX_TicketSlaPauses_ReviewQueue");
        builder.HasIndex(pause => new { pause.MaintenanceTicketId, pause.StartedAtUtc })
            .HasDatabaseName("IX_TicketSlaPauses_TicketTimeline");
        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "CK_TicketSlaPauses_ReasonCode",
                "[ReasonCode] IN ('VendorInspection', 'VendorQuote', 'VendorParts', 'VendorRepair', 'Other')");
            table.HasCheckConstraint("CK_TicketSlaPauses_ReasonNote", "LEN(LTRIM(RTRIM([ReasonNote]))) > 0");
            table.HasCheckConstraint("CK_TicketSlaPauses_RejectionNote", "[ReviewStatus] <> 'Rejected' OR ([ReviewNote] IS NOT NULL AND LEN(LTRIM(RTRIM([ReviewNote]))) > 0)");
            table.HasCheckConstraint("CK_TicketSlaPauses_EndDurationPair", "([EndedAtUtc] IS NULL AND [DurationMinutes] IS NULL) OR ([EndedAtUtc] IS NOT NULL AND [DurationMinutes] IS NOT NULL)");
            table.HasCheckConstraint("CK_TicketSlaPauses_DurationMinutes", "[DurationMinutes] IS NULL OR [DurationMinutes] >= 0");
            table.HasCheckConstraint("CK_TicketSlaPauses_TimeRange", "[EndedAtUtc] IS NULL OR [EndedAtUtc] >= [StartedAtUtc]");
            table.HasCheckConstraint("CK_TicketSlaPauses_ReviewState", "([ReviewStatus] = 'Pending' AND [ReviewedByUserId] IS NULL AND [ReviewedAtUtc] IS NULL) OR ([ReviewStatus] IN ('Approved', 'Rejected') AND [ReviewedByUserId] IS NOT NULL AND [ReviewedAtUtc] IS NOT NULL)");
        });
    }
}
