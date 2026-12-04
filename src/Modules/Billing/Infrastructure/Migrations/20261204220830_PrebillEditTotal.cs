using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <summary>Edit Total's built-in grants (docs/specs/prebill-review.md §3.13; <see cref="PrebillEditTotalSql"/>).</summary>
    public partial class PrebillEditTotal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            PrebillEditTotalSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            PrebillEditTotalSql.Down(migrationBuilder, oracle: false);
        }
    }
}
