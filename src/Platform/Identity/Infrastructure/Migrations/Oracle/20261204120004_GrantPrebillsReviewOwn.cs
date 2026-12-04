using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantPrebillsReviewOwn : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => PrebillsReviewOwnSeed.Up(migrationBuilder, oracle: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => PrebillsReviewOwnSeed.Down(migrationBuilder, oracle: true);
}
