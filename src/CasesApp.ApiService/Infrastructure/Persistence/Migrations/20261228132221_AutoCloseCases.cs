using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CasesApp.ApiService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AutoCloseCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "debt_cases",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClosureReason",
                table: "debt_cases",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_debt_cases_LifecycleStatus_ActivatedAt",
                table: "debt_cases",
                columns: new[] { "LifecycleStatus", "ActivatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_debt_cases_LifecycleStatus_ActivatedAt",
                table: "debt_cases");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "debt_cases");

            migrationBuilder.DropColumn(
                name: "ClosureReason",
                table: "debt_cases");
        }
    }
}
