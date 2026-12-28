using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CasesApp.ApiService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DialerEmulator : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Availability",
                table: "negotiators",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "dialer_calls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NegotiatorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DebtCaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ContactMade = table.Column<bool>(type: "boolean", nullable: true),
                    PaymentPromiseMade = table.Column<bool>(type: "boolean", nullable: true),
                    PaymentPromiseDueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PaymentPromiseOutcome = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dialer_calls", x => x.Id);
                    table.CheckConstraint("CK_dialer_calls_end_after_start", "\"EndedAt\" IS NULL OR \"EndedAt\" > \"StartedAt\"");
                    table.CheckConstraint("CK_dialer_calls_promise_details", "(\"EndedAt\" IS NULL AND \"ContactMade\" IS NULL AND \"PaymentPromiseMade\" IS NULL AND \"PaymentPromiseDueDate\" IS NULL AND \"PaymentPromiseOutcome\" IS NULL) OR (\"EndedAt\" IS NOT NULL AND \"ContactMade\" IS NOT NULL AND \"PaymentPromiseMade\" = FALSE AND \"PaymentPromiseDueDate\" IS NULL AND \"PaymentPromiseOutcome\" IS NULL) OR (\"EndedAt\" IS NOT NULL AND \"ContactMade\" = TRUE AND \"PaymentPromiseMade\" = TRUE AND \"PaymentPromiseDueDate\" IS NOT NULL AND \"PaymentPromiseOutcome\" IS NOT NULL)");
                    table.CheckConstraint("CK_dialer_calls_promise_outcome", "\"PaymentPromiseOutcome\" IS NULL OR \"PaymentPromiseOutcome\" IN (0, 1, 2)");
                    table.ForeignKey(
                        name: "FK_dialer_calls_debt_cases_DebtCaseId",
                        column: x => x.DebtCaseId,
                        principalTable: "debt_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dialer_calls_negotiators_NegotiatorId",
                        column: x => x.NegotiatorId,
                        principalTable: "negotiators",
                        principalColumn: "KeycloakUserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_negotiators_availability",
                table: "negotiators",
                sql: "\"Availability\" IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_dialer_calls_DebtCaseId",
                table: "dialer_calls",
                column: "DebtCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_dialer_calls_NegotiatorId",
                table: "dialer_calls",
                column: "NegotiatorId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dialer_calls");

            migrationBuilder.DropCheckConstraint(
                name: "CK_negotiators_availability",
                table: "negotiators");

            migrationBuilder.DropColumn(
                name: "Availability",
                table: "negotiators");
        }
    }
}
