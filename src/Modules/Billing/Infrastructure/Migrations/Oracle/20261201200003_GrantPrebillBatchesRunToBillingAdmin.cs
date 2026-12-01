using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class GrantPrebillBatchesRunToBillingAdmin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => PrebillBatchesRunGrantSql.Up(migrationBuilder, oracle: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => PrebillBatchesRunGrantSql.Down(migrationBuilder, oracle: true);
}
