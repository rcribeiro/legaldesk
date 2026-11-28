using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class DataIssuesAndChecks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PERSON_TAX_ID",
            table: "PERSON");

        migrationBuilder.AddCheckConstraint(
            name: "CK_STATUS_CHANGE_KIND",
            table: "STATUS_CHANGE",
            sql: "KIND IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_TAX_ID",
            table: "PERSON",
            column: "TAX_ID");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PERSON_KIND",
            table: "PERSON",
            sql: "KIND IN ('Individual', 'Company', 'Foreign')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_MATTER_PAYOR_SHARE_PERCENT",
            table: "MATTER_PAYOR",
            sql: "SHARE_PERCENT BETWEEN 0.01 AND 100");

        migrationBuilder.AddCheckConstraint(
            name: "CK_MATTER_STATUS",
            table: "MATTER",
            sql: "STATUS IN ('Open', 'Closed')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CLIENT_STAGE",
            table: "CLIENT",
            sql: "STAGE IN ('Lead', 'Prospect', 'Active')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_CLIENT_STATUS",
            table: "CLIENT",
            sql: "STATUS IN ('Open', 'Closed')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_STATUS_CHANGE_KIND",
            table: "STATUS_CHANGE");

        migrationBuilder.DropIndex(
            name: "IX_PERSON_TAX_ID",
            table: "PERSON");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PERSON_KIND",
            table: "PERSON");

        migrationBuilder.DropCheckConstraint(
            name: "CK_MATTER_PAYOR_SHARE_PERCENT",
            table: "MATTER_PAYOR");

        migrationBuilder.DropCheckConstraint(
            name: "CK_MATTER_STATUS",
            table: "MATTER");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CLIENT_STAGE",
            table: "CLIENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_CLIENT_STATUS",
            table: "CLIENT");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_TAX_ID",
            table: "PERSON",
            column: "TAX_ID",
            unique: true,
            filter: "\"TAX_ID\" IS NOT NULL");
    }
}
