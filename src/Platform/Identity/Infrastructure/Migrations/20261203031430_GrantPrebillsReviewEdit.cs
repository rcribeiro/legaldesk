using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GrantPrebillsReviewEdit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => PrebillsReviewEditSeed.Up(migrationBuilder, oracle: false);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => PrebillsReviewEditSeed.Down(migrationBuilder, oracle: false);
    }
}
