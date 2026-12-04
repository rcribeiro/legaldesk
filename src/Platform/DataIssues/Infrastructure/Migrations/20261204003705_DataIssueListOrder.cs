using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.DataIssues.Infrastructure.Migrations
{
    /// <summary>
    /// The Data Issues list's default order, as <c>ListCriteria</c> sorts it (entity, code, raised at, id; text upper-cased, then as
    /// written), led by the status the tabs filter by, so a page is read in index order from the previous page's last row (ADR-0048
    /// keyset pages, never OFFSET; up to about a million issues after a Pre-load). EF can't model an expression index: SQL on both
    /// databases. PostgreSQL sorts list text in the "C" collation (byte order, as Oracle's binary sort), so the index is built in it.
    /// </summary>
    public partial class DataIssueListOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "CREATE INDEX IF NOT EXISTS ix_data_issue_list_order ON data_issue (status, (upper(entity)) COLLATE \"C\", entity COLLATE \"C\", " +
                "(upper(code)) COLLATE \"C\", code COLLATE \"C\", raised_at, id)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_data_issue_list_order");
        }
    }
}
