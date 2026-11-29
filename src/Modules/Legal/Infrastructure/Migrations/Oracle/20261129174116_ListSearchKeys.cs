using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ListSearchKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "NAME_SEARCH",
            table: "PERSON",
            type: "NVARCHAR2(255)",
            maxLength: 255,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TRADE_NAME_SEARCH",
            table: "PERSON",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "TITLE_SEARCH",
            table: "MATTER",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_NAME_SEARCH",
            table: "PERSON",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_OPENED_ON",
            table: "MATTER",
            column: "OPENED_ON");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_TITLE_SEARCH",
            table: "MATTER",
            column: "TITLE_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_OPENED_ON",
            table: "CLIENT",
            column: "OPENED_ON");

        // Search keys of the rows already there (docs/ux/list-parity.md); the application writes them from now on.
        migrationBuilder.Sql(ListText.BackfillSql("PERSON", "NAME", "NAME_SEARCH", oracle: true));
        migrationBuilder.Sql(ListText.BackfillSql("PERSON", "TRADE_NAME", "TRADE_NAME_SEARCH", oracle: true));
        migrationBuilder.Sql(ListText.BackfillSql("MATTER", "TITLE", "TITLE_SEARCH", oracle: true));
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PERSON_NAME_SEARCH",
            table: "PERSON");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_OPENED_ON",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_TITLE_SEARCH",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_CLIENT_OPENED_ON",
            table: "CLIENT");

        migrationBuilder.DropColumn(
            name: "NAME_SEARCH",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "TRADE_NAME_SEARCH",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "TITLE_SEARCH",
            table: "MATTER");
    }
}
