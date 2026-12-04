using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillLineOrdinalsDense : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Sections a respread left with holes in their line ordinals: 1..n again, in their order (prebill-review-ux-v2 §11).
            PrebillLineOrdinalsDenseSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: dense ordinals are what the older code expected too.
        }
    }
}
