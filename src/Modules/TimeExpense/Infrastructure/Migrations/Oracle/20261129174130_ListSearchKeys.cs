using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ListSearchKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "NARRATIVE_SEARCH",
            table: "TIME_ENTRY",
            type: "NCLOB",
            maxLength: 4000,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NAME_SEARCH",
            table: "ACTIVITY_TYPE",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_WORKED_ON_CREATED_AT",
            table: "TIME_ENTRY",
            columns: new[] { "WORKED_ON", "CREATED_AT" });

        // Search keys of the rows already there (docs/ux/list-parity.md); the application writes them from now on.
        migrationBuilder.Sql(ListText.BackfillSql("ACTIVITY_TYPE", "NAME", "NAME_SEARCH", oracle: true));
        migrationBuilder.Sql(ListText.BackfillSql("TIME_ENTRY", "NARRATIVE", "NARRATIVE_SEARCH", oracle: true));
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_WORKED_ON_CREATED_AT",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "NARRATIVE_SEARCH",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "NAME_SEARCH",
            table: "ACTIVITY_TYPE");
    }
}
