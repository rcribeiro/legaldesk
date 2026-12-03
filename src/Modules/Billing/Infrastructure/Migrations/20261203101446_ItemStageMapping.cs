using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <summary>
    /// Billing maps the Item Stage (<c>item_stage</c>, prebill-review §4) to read it with LINQ; the table is not Billing's (excluded from
    /// its migrations: a temporary table on PostgreSQL, Time &amp; Expense's Oracle migration on Oracle). Nothing to create: the model only.
    /// </summary>
    public partial class ItemStageMapping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
