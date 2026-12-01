using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantViewBilling : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => ViewBillingSeed.Up(migrationBuilder, oracle: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => ViewBillingSeed.Down(migrationBuilder, oracle: true);
}
