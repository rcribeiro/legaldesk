using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ValuationChecks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "FROZEN_AT",
            table: "TIME_ENTRY_VALUATION",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        // Valuations frozen before this column existed: frozen since they were last valued.
        migrationBuilder.Sql("UPDATE TIME_ENTRY_VALUATION SET FROZEN_AT = VALUED_AT WHERE STATE = 'Frozen'");

        migrationBuilder.CreateTable(
            name: "VALUATION_CHECK_RUN",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CHECKED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                STALE_OUTBOX = table.Column<int>(type: "NUMBER(10)", nullable: false),
                BILLED_CHANGED = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VALUATION_CHECK_RUN", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_VALUATION_CHECK_RUN_CHECKED_AT",
            table: "VALUATION_CHECK_RUN",
            column: "CHECKED_AT");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "VALUATION_CHECK_RUN");

        migrationBuilder.DropColumn(
            name: "FROZEN_AT",
            table: "TIME_ENTRY_VALUATION");
    }
}
