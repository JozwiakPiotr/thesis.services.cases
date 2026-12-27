using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CasesApp.ApiService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NegotiatorAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NegotiatorId",
                table: "debt_cases",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "negotiators",
                columns: table => new
                {
                    KeycloakUserId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Username = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    FirstName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LastName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    LastSynchronizedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_negotiators", x => x.KeycloakUserId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_debt_cases_NegotiatorId",
                table: "debt_cases",
                column: "NegotiatorId");

            migrationBuilder.AddForeignKey(
                name: "FK_debt_cases_negotiators_NegotiatorId",
                table: "debt_cases",
                column: "NegotiatorId",
                principalTable: "negotiators",
                principalColumn: "KeycloakUserId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_debt_cases_negotiators_NegotiatorId",
                table: "debt_cases");

            migrationBuilder.DropTable(
                name: "negotiators");

            migrationBuilder.DropIndex(
                name: "IX_debt_cases_NegotiatorId",
                table: "debt_cases");

            migrationBuilder.DropColumn(
                name: "NegotiatorId",
                table: "debt_cases");
        }
    }
}
