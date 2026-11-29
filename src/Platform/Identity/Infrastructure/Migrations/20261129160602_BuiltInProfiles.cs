using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BuiltInProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The Profiles every Tenant starts with (ADR-0036 §5); see BuiltInProfilesSeed.
            BuiltInProfilesSeed.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            BuiltInProfilesSeed.Down(migrationBuilder, oracle: false);
        }
    }
}
