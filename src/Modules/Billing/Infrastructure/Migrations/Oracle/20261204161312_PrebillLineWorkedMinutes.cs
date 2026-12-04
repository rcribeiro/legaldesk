using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillLineWorkedMinutes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "WORKED_MINUTES",
            table: "PREBILL_LINE",
            type: "NUMBER(10)",
            nullable: true);

        // Lines already on a Pre-bill take their entry's Worked Time (frozen data step).
        PrebillLineWorkedMinutesSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "WORKED_MINUTES",
            table: "PREBILL_LINE");
    }
}
