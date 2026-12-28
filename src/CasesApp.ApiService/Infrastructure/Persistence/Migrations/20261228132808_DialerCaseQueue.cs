using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CasesApp.ApiService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DialerCaseQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dialer_queue_entries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NegotiatorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DebtCaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dialer_queue_entries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_dialer_queue_entries_debt_cases_DebtCaseId",
                        column: x => x.DebtCaseId,
                        principalTable: "debt_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dialer_queue_entries_negotiators_NegotiatorId",
                        column: x => x.NegotiatorId,
                        principalTable: "negotiators",
                        principalColumn: "KeycloakUserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dialer_queue_entries_DebtCaseId",
                table: "dialer_queue_entries",
                column: "DebtCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_dialer_queue_entries_NegotiatorId_DebtCaseId",
                table: "dialer_queue_entries",
                columns: new[] { "NegotiatorId", "DebtCaseId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dialer_queue_entries");
        }
    }
}
