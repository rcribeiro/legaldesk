using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TeamReviewPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0036 §11, docs/specs/access-by-permission.md: team review Permissions and the Coordenador and Gerente jurídico
            // built-in Profiles; see TeamReviewSeed.
            TeamReviewSeed.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TeamReviewSeed.Down(migrationBuilder, oracle: false);
        }
    }
}
