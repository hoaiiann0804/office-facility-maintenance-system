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
        builder.Property(ticket => ticket.RowVersion).IsRowVersion();
        builder.Property(ticket => ticket.Priority).HasMaxLength(20).IsRequired();
        builder.Property(ticket => ticket.Status).HasMaxLength(30).IsRequired();
        builder.Property(ticket => ticket.SlaStatus).HasMaxLength(30).IsRequired();
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_MaintenanceTickets_Priority", "[Priority] IN ('Low', 'Medium', 'High', 'Critical')");
            table.HasCheckConstraint("CK_MaintenanceTickets_Status", "[Status] IN ('Pending', 'Assigned', 'InProgress', 'Resolved', 'Closed', 'Cancelled', 'WaitingForVendor')");
            table.HasCheckConstraint("CK_MaintenanceTickets_SlaPausedMinutes", "[TotalSlaPausedMinutes] >= 0");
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

public sealed class TicketVendorLogConfiguration : IEntityTypeConfiguration<TicketVendorLog>
{
    public void Configure(EntityTypeBuilder<TicketVendorLog> builder)
    {
        builder.HasIndex(log => log.VendorId).HasDatabaseName("IX_TicketVendorLogs_VendorId");
        builder.Property(log => log.RepairCost).HasColumnType("decimal(18,2)");
        builder.Property(log => log.Note).HasMaxLength(1000);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_TicketVendorLogs_PausedMinutes", "[PausedMinutes] >= 0");
            table.HasCheckConstraint("CK_TicketVendorLogs_RepairCost", "[RepairCost] IS NULL OR [RepairCost] >= 0");
        });
    }
}
