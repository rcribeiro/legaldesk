using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Indicators.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class IndicatorValuePrecision : Microsoft.EntityFrameworkCore.Migrations.Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Plain DDL: the provider's AlterColumn looks the column up in USER_TAB_COLUMNS, which misses a Tenant schema reached
            // through CURRENT_SCHEMA (ORA-01403). No NOT NULL in the MODIFY: the columns already are (ORA-01442).
            migrationBuilder.Sql("ALTER TABLE EXCHANGE_RATE MODIFY (RATE NUMBER(28,10))");
            migrationBuilder.Sql("ALTER TABLE CORRECTION_INDEX_VALUE MODIFY (INDEX_VALUE NUMBER(28,10))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE EXCHANGE_RATE MODIFY (RATE NUMBER(18,10))");
            migrationBuilder.Sql("ALTER TABLE CORRECTION_INDEX_VALUE MODIFY (INDEX_VALUE NUMBER(18,10))");
        }
    }
}
