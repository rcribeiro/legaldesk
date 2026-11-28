using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DataIssuesAndChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_person_tax_id",
                table: "person");

            migrationBuilder.AddCheckConstraint(
                name: "CK_STATUS_CHANGE_KIND",
                table: "status_change",
                sql: "kind IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");

            migrationBuilder.CreateIndex(
                name: "ix_person_tax_id",
                table: "person",
                column: "tax_id");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PERSON_KIND",
                table: "person",
                sql: "kind IN ('Individual', 'Company', 'Foreign')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MATTER_PAYOR_SHARE_PERCENT",
                table: "matter_payor",
                sql: "share_percent BETWEEN 0.01 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MATTER_STATUS",
                table: "matter",
                sql: "status IN ('Open', 'Closed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CLIENT_STAGE",
                table: "client",
                sql: "stage IN ('Lead', 'Prospect', 'Active')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CLIENT_STATUS",
                table: "client",
                sql: "status IN ('Open', 'Closed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_STATUS_CHANGE_KIND",
                table: "status_change");

            migrationBuilder.DropIndex(
                name: "ix_person_tax_id",
                table: "person");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PERSON_KIND",
                table: "person");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MATTER_PAYOR_SHARE_PERCENT",
                table: "matter_payor");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MATTER_STATUS",
                table: "matter");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CLIENT_STAGE",
                table: "client");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CLIENT_STATUS",
                table: "client");

            migrationBuilder.CreateIndex(
                name: "ix_person_tax_id",
                table: "person",
                column: "tax_id",
                unique: true);
        }
    }
}
