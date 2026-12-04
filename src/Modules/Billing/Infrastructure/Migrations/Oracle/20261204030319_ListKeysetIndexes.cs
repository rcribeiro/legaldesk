using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <summary>
    /// Rate Rules by start month, the list's default order (ADR-0048 keyset pages). Billing Arrangements need nothing here: the
    /// NAME_SEARCH index already sorts in Oracle's binary order, as the list does.
    /// </summary>
    public partial class ListKeysetIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_RATE_RULE_START_MONTH",
                table: "RATE_RULE",
                column: "START_MONTH");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RATE_RULE_START_MONTH",
                table: "RATE_RULE");
        }
    }
}
