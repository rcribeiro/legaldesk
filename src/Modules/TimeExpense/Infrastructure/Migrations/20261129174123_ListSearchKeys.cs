using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ListSearchKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "narrative_search",
                table: "time_entry",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_search",
                table: "activity_type",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_time_entry_worked_on_created_at",
                table: "time_entry",
                columns: new[] { "worked_on", "created_at" });

            // Search keys of the rows already there (docs/ux/list-parity.md); the application writes them from now on.
            migrationBuilder.Sql(ListText.BackfillSql("activity_type", "name", "name_search", oracle: false));
            migrationBuilder.Sql(ListText.BackfillSql("time_entry", "narrative", "narrative_search", oracle: false));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_time_entry_worked_on_created_at",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "narrative_search",
                table: "time_entry");

            migrationBuilder.DropColumn(
                name: "name_search",
                table: "activity_type");
        }
    }
}
