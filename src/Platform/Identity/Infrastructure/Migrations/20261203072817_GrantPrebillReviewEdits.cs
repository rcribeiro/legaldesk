using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GrantPrebillReviewEdits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => PrebillReviewEditsSeed.Up(migrationBuilder, oracle: false);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => PrebillReviewEditsSeed.Down(migrationBuilder, oracle: false);
    }
}
