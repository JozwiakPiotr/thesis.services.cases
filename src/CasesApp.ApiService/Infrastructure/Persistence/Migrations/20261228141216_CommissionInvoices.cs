using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CasesApp.ApiService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommissionInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "commission_invoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DebtCaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    CalculationBasis = table.Column<int>(type: "integer", nullable: false),
                    CommissionBase = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RatePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    CommissionAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    GeneratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commission_invoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_commission_invoices_debt_cases_DebtCaseId",
                        column: x => x.DebtCaseId,
                        principalTable: "debt_cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_commission_invoices_DebtCaseId",
                table: "commission_invoices",
                column: "DebtCaseId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "commission_invoices");
        }
    }
}
