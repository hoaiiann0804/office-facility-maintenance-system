using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InternalMaintenance.Api.Migrations
{
    /// <inheritdoc />
    public partial class Phase1TicketSlaPauseLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ApprovedSlaPausedMinutes",
                table: "MaintenanceTickets",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Bảo toàn số liệu SLA lịch sử: các phút pause trước khi có quy trình duyệt
            // đã được hệ thống tự động chấp nhận nên tiếp tục được tính là phút đã xác nhận.
            migrationBuilder.Sql("UPDATE [MaintenanceTickets] SET [ApprovedSlaPausedMinutes] = [TotalSlaPausedMinutes]");

            migrationBuilder.CreateTable(
                name: "TicketSlaPauses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MaintenanceTicketId = table.Column<int>(type: "int", nullable: false),
                    ReasonCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ReasonNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DurationMinutes = table.Column<int>(type: "int", nullable: true),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    ReviewStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReviewedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketSlaPauses", x => x.Id);
                    table.CheckConstraint("CK_TicketSlaPauses_ReasonCode", "[ReasonCode] IN ('VendorInspection', 'VendorQuote', 'VendorParts', 'VendorRepair', 'Other')");
                    table.CheckConstraint("CK_TicketSlaPauses_ReasonNote", "LEN(LTRIM(RTRIM([ReasonNote]))) > 0");
                    table.CheckConstraint("CK_TicketSlaPauses_RejectionNote", "[ReviewStatus] <> 'Rejected' OR ([ReviewNote] IS NOT NULL AND LEN(LTRIM(RTRIM([ReviewNote]))) > 0)");
                    table.CheckConstraint("CK_TicketSlaPauses_EndDurationPair", "([EndedAtUtc] IS NULL AND [DurationMinutes] IS NULL) OR ([EndedAtUtc] IS NOT NULL AND [DurationMinutes] IS NOT NULL)");
                    table.CheckConstraint("CK_TicketSlaPauses_DurationMinutes", "[DurationMinutes] IS NULL OR [DurationMinutes] >= 0");
                    table.CheckConstraint("CK_TicketSlaPauses_ReviewState", "([ReviewStatus] = 'Pending' AND [ReviewedByUserId] IS NULL AND [ReviewedAtUtc] IS NULL) OR ([ReviewStatus] IN ('Approved', 'Rejected') AND [ReviewedByUserId] IS NOT NULL AND [ReviewedAtUtc] IS NOT NULL)");
                    table.CheckConstraint("CK_TicketSlaPauses_TimeRange", "[EndedAtUtc] IS NULL OR [EndedAtUtc] >= [StartedAtUtc]");
                    table.ForeignKey(
                        name: "FK_TicketSlaPauses_MaintenanceTickets_MaintenanceTicketId",
                        column: x => x.MaintenanceTicketId,
                        principalTable: "MaintenanceTickets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MaintenanceTickets_ApprovedSlaPausedMinutes",
                table: "MaintenanceTickets",
                sql: "[ApprovedSlaPausedMinutes] >= 0 AND [ApprovedSlaPausedMinutes] <= [TotalSlaPausedMinutes]");

            migrationBuilder.CreateIndex(
                name: "IX_TicketSlaPauses_OneOpenPerTicket",
                table: "TicketSlaPauses",
                column: "MaintenanceTicketId",
                unique: true,
                filter: "[EndedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TicketSlaPauses_ReviewQueue",
                table: "TicketSlaPauses",
                columns: new[] { "ReviewStatus", "EndedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_TicketSlaPauses_TicketTimeline",
                table: "TicketSlaPauses",
                columns: new[] { "MaintenanceTicketId", "StartedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TicketSlaPauses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MaintenanceTickets_ApprovedSlaPausedMinutes",
                table: "MaintenanceTickets");

            migrationBuilder.DropColumn(
                name: "ApprovedSlaPausedMinutes",
                table: "MaintenanceTickets");
        }
    }
}
