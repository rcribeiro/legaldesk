using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RegistersAndBillableDefaults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ADR-0036 §8 amendment (2026-11-30): Clients and Matters registered by the billing Profiles only, and
            // time-entries.set-billable; built-in Profiles only, see RegistersAndBillableDefaultsSeed.
            RegistersAndBillableDefaultsSeed.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            RegistersAndBillableDefaultsSeed.Down(migrationBuilder, oracle: false);
        }
    }
}
