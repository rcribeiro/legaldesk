using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantBillingArrangementsView : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // billing-arrangements.view with a "system" history row per Profile; see BillingArrangementsViewSeed.
        BillingArrangementsViewSeed.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        BillingArrangementsViewSeed.Down(migrationBuilder, oracle: true);
    }
}
