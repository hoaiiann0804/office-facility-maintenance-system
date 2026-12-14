using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InternalMaintenance.Api.Migrations
{
    /// <inheritdoc />
    public partial class Phase1TicketSavedViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TicketSavedViews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OwnerUserId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Keyword = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Priority = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    SlaStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    CreatedFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedTo = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SortBy = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SortDirection = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketSavedViews", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceTickets_CreatedAt",
                table: "MaintenanceTickets",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_TicketSavedViews_OwnerUserId",
                table: "TicketSavedViews",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketSavedViews_OwnerUserId_Name",
                table: "TicketSavedViews",
                columns: new[] { "OwnerUserId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TicketSavedViews");

            migrationBuilder.DropIndex(
                name: "IX_MaintenanceTickets_CreatedAt",
                table: "MaintenanceTickets");
        }
    }
}
