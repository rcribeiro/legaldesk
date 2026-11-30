using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class RegistersAndBillableDefaults : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ADR-0036 §8 amendment (2026-11-30); see RegistersAndBillableDefaultsSeed.
        RegistersAndBillableDefaultsSeed.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        RegistersAndBillableDefaultsSeed.Down(migrationBuilder, oracle: true);
    }
}
