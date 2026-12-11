using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InternalMaintenance.Api.Migrations
{
    /// <inheritdoc />
    public partial class Phase0RefreshTokenAndSchemaHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_Email",
                table: "Users");

            migrationBuilder.AddColumn<Guid>(
                name: "SessionId",
                table: "RefreshTokens",
                type: "uniqueidentifier",
                nullable: true);

            // Thu hồi phiên cũ, xóa khả năng replay bearer token lộ từ DB và gán family riêng cho từng dòng.
            migrationBuilder.Sql("UPDATE [RefreshTokens] SET [Token] = CONVERT(varchar(64), HASHBYTES('SHA2_256', CONVERT(varbinary(max), [Token])), 2), [IsRevoked] = 1, [RevokedAt] = COALESCE([RevokedAt], SYSUTCDATETIME()), [SessionId] = NEWID();");

            migrationBuilder.AlterColumn<Guid>(
                name: "SessionId",
                table: "RefreshTokens",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Token",
                table: "RefreshTokens",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500);

            // SQL Server không cho đổi kiểu cột đang được filtered index tham chiếu.
            // Gỡ index chiếm dụng thiết bị trước, rồi tạo lại sau khi Status đã được giới hạn độ dài.
            migrationBuilder.DropIndex(
                name: "IX_MaintenanceTickets_EquipmentId_Active",
                table: "MaintenanceTickets");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "MaintenanceTickets",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "SlaStatus",
                table: "MaintenanceTickets",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Priority",
                table: "MaintenanceTickets",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "MaintenanceTickets",
                type: "rowversion",
                rowVersion: true,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedEmail",
                table: "Users",
                type: "nvarchar(450)",
                nullable: false,
                computedColumnSql: "LOWER([Email])",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_NormalizedEmail",
                table: "Users",
                column: "NormalizedEmail",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TicketVendorLogs_PausedMinutes",
                table: "TicketVendorLogs",
                sql: "[PausedMinutes] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TicketVendorLogs_RepairCost",
                table: "TicketVendorLogs",
                sql: "[RepairCost] IS NULL OR [RepairCost] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_SessionId",
                table: "RefreshTokens",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceTickets_SlaDueAt_Status",
                table: "MaintenanceTickets",
                columns: new[] { "DueAt", "Status" },
                filter: "[DueAt] IS NOT NULL AND [Status] IN ('Pending', 'Assigned', 'InProgress')");

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceTickets_EquipmentId_Active",
                table: "MaintenanceTickets",
                column: "EquipmentId",
                unique: true,
                filter: "[Status] IN ('Pending', 'Assigned', 'InProgress', 'Resolved', 'WaitingForVendor')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MaintenanceTickets_Priority",
                table: "MaintenanceTickets",
                sql: "[Priority] IN ('Low', 'Medium', 'High', 'Critical')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MaintenanceTickets_SlaPausedMinutes",
                table: "MaintenanceTickets",
                sql: "[TotalSlaPausedMinutes] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MaintenanceTickets_Status",
                table: "MaintenanceTickets",
                sql: "[Status] IN ('Pending', 'Assigned', 'InProgress', 'Resolved', 'Closed', 'Cancelled', 'WaitingForVendor')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MaintenanceTickets_EquipmentId_Active",
                table: "MaintenanceTickets");

            migrationBuilder.DropIndex(
                name: "IX_Users_NormalizedEmail",
                table: "Users");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TicketVendorLogs_PausedMinutes",
                table: "TicketVendorLogs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TicketVendorLogs_RepairCost",
                table: "TicketVendorLogs");

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_SessionId",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_MaintenanceTickets_SlaDueAt_Status",
                table: "MaintenanceTickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MaintenanceTickets_Priority",
                table: "MaintenanceTickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MaintenanceTickets_SlaPausedMinutes",
                table: "MaintenanceTickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MaintenanceTickets_Status",
                table: "MaintenanceTickets");

            migrationBuilder.DropColumn(
                name: "NormalizedEmail",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SessionId",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "MaintenanceTickets");

            migrationBuilder.AlterColumn<string>(
                name: "Token",
                table: "RefreshTokens",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(64)",
                oldMaxLength: 64);

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "MaintenanceTickets",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);

            migrationBuilder.AlterColumn<string>(
                name: "SlaStatus",
                table: "MaintenanceTickets",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);

            migrationBuilder.AlterColumn<string>(
                name: "Priority",
                table: "MaintenanceTickets",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceTickets_EquipmentId_Active",
                table: "MaintenanceTickets",
                column: "EquipmentId",
                unique: true,
                filter: "[Status] IN ('Pending', 'Assigned', 'InProgress', 'Resolved', 'WaitingForVendor')");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);
        }
    }
}
