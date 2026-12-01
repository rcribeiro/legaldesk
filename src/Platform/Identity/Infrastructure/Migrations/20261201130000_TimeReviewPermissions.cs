using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TimeReviewPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0053 §3, docs/specs/time-review-by-matter.md §3.10: the review-by-Matter Permissions' built-in grants
            // see TimeReviewSeed.
            TimeReviewSeed.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TimeReviewSeed.Down(migrationBuilder, oracle: false);
        }
    }
}
