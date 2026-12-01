using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantViewTaxIds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => ViewTaxIdsSeed.Up(migrationBuilder, oracle: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => ViewTaxIdsSeed.Down(migrationBuilder, oracle: true);
}
