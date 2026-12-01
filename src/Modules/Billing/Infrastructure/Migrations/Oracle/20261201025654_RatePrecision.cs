using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <summary>
/// Rates and amounts keep 10 decimal places. Plain DDL: the provider's AlterColumn looks the column up in USER_TAB_COLUMNS,
/// which misses a Tenant schema reached through CURRENT_SCHEMA (ORA-01403). Widening precision and scale together keeps every
/// stored value.
/// </summary>
public partial class RatePrecision : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE RATE_TABLE_RATE MODIFY (RATE DECIMAL(28,10))");
        migrationBuilder.Sql("ALTER TABLE RATE_RULE MODIFY (PERCENT DECIMAL(28,10), AMOUNT DECIMAL(28,10))");
        migrationBuilder.Sql("ALTER TABLE MATTER_RATE_TERMS MODIFY (TARIFF_AMOUNT DECIMAL(28,10))");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE RATE_TABLE_RATE MODIFY (RATE DECIMAL(18,4))");
        migrationBuilder.Sql("ALTER TABLE RATE_RULE MODIFY (PERCENT DECIMAL(9,4), AMOUNT DECIMAL(18,4))");
        migrationBuilder.Sql("ALTER TABLE MATTER_RATE_TERMS MODIFY (TARIFF_AMOUNT DECIMAL(18,4))");
    }
}
