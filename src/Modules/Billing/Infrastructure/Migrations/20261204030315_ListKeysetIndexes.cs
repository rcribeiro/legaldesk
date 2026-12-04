using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <summary>
    /// The Billing Arrangements list's default order (name, code) leads with name_search, sorted in the "C" collation as the list
    /// sorts text on PostgreSQL (ADR-0048 keyset pages); the default-collation index stays for searches. PostgreSQL only, with no
    /// model change: Oracle's NAME_SEARCH index already sorts in binary order, so it has no counterpart migration. Rate Rules need
    /// nothing new: <c>ix_rate_rule_start_month_id (start_month, id)</c> already serves their default order.
    /// </summary>
    public partial class ListKeysetIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS ix_billing_arrangement_name_search_c ON billing_arrangement (name_search COLLATE \"C\")");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_billing_arrangement_name_search_c");
        }
    }
}
