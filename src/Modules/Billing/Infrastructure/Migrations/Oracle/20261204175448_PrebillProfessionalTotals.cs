using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillProfessionalTotals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "WORKED_MINUTES",
            table: "PREBILL_LINE",
            type: "NUMBER(10)",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PREBILL_PROFESSIONAL_TOTAL",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                BILLED_AS_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                RATE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: true),
                RATE_CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: true),
                FACTOR = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: false),
                LINE_COUNT = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                WORKED_MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PRICED_WORKED_MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                VALUE_SUM = table.Column<decimal>(type: "DECIMAL(38,10)", precision: 38, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_PROFESSIONAL_TOTAL", x => x.ID);
                table.ForeignKey(
                    name: "FK_PREBILL_PROFESSIONAL_TOTAL_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PROFESSIONAL_TOTAL_PREBILL_ID_MATTER_POSITION",
            table: "PREBILL_PROFESSIONAL_TOTAL",
            columns: new[] { "PREBILL_ID", "MATTER_POSITION" });

        // Lines already on a Pre-bill take their entry's Worked Time, then every Pre-bill gets its per-Professional totals (frozen data step).
        PrebillProfessionalTotalsSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PREBILL_PROFESSIONAL_TOTAL");

        migrationBuilder.DropColumn(
            name: "WORKED_MINUTES",
            table: "PREBILL_LINE");
    }
}
