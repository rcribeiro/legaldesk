using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillingAndFinanceAdminProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0036 §10: the Administrador de faturamento and Administrador financeiro built-in Profiles; see AdminProfilesSeed.
            AdminProfilesSeed.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            AdminProfilesSeed.Down(migrationBuilder);
        }
    }
}
