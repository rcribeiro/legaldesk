using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <summary>
    /// Indexes for the keyset pages of the Billing lists (ADR-0048, never OFFSET): Rate Rules by start month (the default order,
    /// newest first); on PostgreSQL, Billing Arrangements by name_search in the "C" collation the list sorts text in (Oracle's
    /// existing index already sorts in binary order).
    /// </summary>
    public partial class ListKeysetIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The arrangements list's default order (name, code) leads with name_search, sorted in the "C" collation as the list
            // sorts text (ADR-0048 keyset pages); the default-collation index stays for searches.
            migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS ix_billing_arrangement_name_search_c ON billing_arrangement (name_search COLLATE \"C\")");

            migrationBuilder.CreateIndex(
                name: "ix_rate_rule_start_month",
                table: "rate_rule",
                column: "start_month");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_billing_arrangement_name_search_c");

            migrationBuilder.DropIndex(
                name: "ix_rate_rule_start_month",
                table: "rate_rule");
        }
    }
}
