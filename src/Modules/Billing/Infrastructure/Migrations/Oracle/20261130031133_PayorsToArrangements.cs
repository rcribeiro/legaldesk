using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PayorsToArrangements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // One arrangement per Matter with its Payors, then the cross-module keys and Permissions, re-runnable; see PayorsToArrangementsSql.
        PayorsToArrangementsSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        PayorsToArrangementsSql.Down(migrationBuilder, oracle: true);
    }
}
