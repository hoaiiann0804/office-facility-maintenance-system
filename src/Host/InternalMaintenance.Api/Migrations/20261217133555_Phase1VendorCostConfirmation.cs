using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InternalMaintenance.Api.Migrations
{
    /// <inheritdoc />
    public partial class Phase1VendorCostConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CostNote",
                table: "TicketVendorLogs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CostStatus",
                table: "TicketVendorLogs",
                type: "nvarchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "AwaitingReturn");

            migrationBuilder.AddColumn<DateTime>(
                name: "CostUpdatedAtUtc",
                table: "TicketVendorLogs",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CostUpdatedByUserId",
                table: "TicketVendorLogs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "TicketVendorLogs",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            // Phân loại dữ liệu lịch sử theo bằng chứng đang có: chưa có ngày nhận lại thì chưa trả máy;
            // đã trả nhưng chưa ghi tiền thì chờ hóa đơn; 0 là miễn phí; số dương là chi phí đã ghi nhận.
            // Không tạo lịch sử người xác nhận giả cho dữ liệu cũ vì trước đây hệ thống chưa lưu actor.
            migrationBuilder.Sql(
                "UPDATE [TicketVendorLogs] SET [CostStatus] = CASE " +
                "WHEN [ActualReturnDate] IS NULL THEN 'AwaitingReturn' " +
                "WHEN [RepairCost] IS NULL THEN 'PendingInvoice' " +
                "WHEN [RepairCost] = 0 THEN 'NoCharge' " +
                "ELSE 'Confirmed' END, [CostUpdatedAtUtc] = [ActualReturnDate];");

            migrationBuilder.CreateTable(
                name: "TicketVendorCostHistories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TicketVendorLogId = table.Column<int>(type: "int", nullable: false),
                    CostStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    RepairCost = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ChangedByUserId = table.Column<int>(type: "int", nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketVendorCostHistories", x => x.Id);
                    table.CheckConstraint("CK_TicketVendorCostHistories_CostAmount", "([CostStatus] = 'PendingInvoice' AND [RepairCost] IS NULL) OR ([CostStatus] = 'Confirmed' AND [RepairCost] > 0) OR ([CostStatus] = 'NoCharge' AND [RepairCost] = 0)");
                    table.CheckConstraint("CK_TicketVendorCostHistories_CostStatus", "[CostStatus] IN ('PendingInvoice', 'Confirmed', 'NoCharge')");
                    table.ForeignKey(
                        name: "FK_TicketVendorCostHistories_TicketVendorLogs_TicketVendorLogId",
                        column: x => x.TicketVendorLogId,
                        principalTable: "TicketVendorLogs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TicketVendorLogs_CostDecision",
                table: "TicketVendorLogs",
                sql: "([CostStatus] = 'AwaitingReturn' AND [ActualReturnDate] IS NULL AND [RepairCost] IS NULL) OR ([CostStatus] = 'PendingInvoice' AND [ActualReturnDate] IS NOT NULL AND [RepairCost] IS NULL) OR ([CostStatus] = 'Confirmed' AND [ActualReturnDate] IS NOT NULL AND [RepairCost] > 0) OR ([CostStatus] = 'NoCharge' AND [ActualReturnDate] IS NOT NULL AND [RepairCost] = 0)");

            migrationBuilder.CreateIndex(
                name: "IX_TicketVendorCostHistories_TicketVendorLogId_ChangedAtUtc",
                table: "TicketVendorCostHistories",
                columns: new[] { "TicketVendorLogId", "ChangedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TicketVendorCostHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TicketVendorLogs_CostDecision",
                table: "TicketVendorLogs");

            migrationBuilder.DropColumn(
                name: "CostNote",
                table: "TicketVendorLogs");

            migrationBuilder.DropColumn(
                name: "CostStatus",
                table: "TicketVendorLogs");

            migrationBuilder.DropColumn(
                name: "CostUpdatedAtUtc",
                table: "TicketVendorLogs");

            migrationBuilder.DropColumn(
                name: "CostUpdatedByUserId",
                table: "TicketVendorLogs");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "TicketVendorLogs");
        }
    }
}
