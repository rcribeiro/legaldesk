using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillReadAtScale : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PREBILL_EVENT_PREBILL_ID_AT",
            table: "PREBILL_EVENT");

        migrationBuilder.AddColumn<int>(
            name: "LINE_ORDINAL",
            table: "PREBILL_LINE",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "PREBILL_PAYOR_TOTAL",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                SHARE_PERCENT = table.Column<decimal>(type: "DECIMAL(5,2)", precision: 5, scale: 2, nullable: true),
                OWN_DISCOUNT_PERCENT = table.Column<decimal>(type: "DECIMAL(5,2)", precision: 5, scale: 2, nullable: true),
                GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                SPLIT_STORED = table.Column<bool>(type: "NUMBER(1)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_PAYOR_TOTAL", x => x.ID);
                table.ForeignKey(
                    name: "FK_PREBILL_PAYOR_TOTAL_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        PrebillReadAtScaleSql.LineOrdinals(migrationBuilder, oracle: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_LINE_PREBILL_ID_MATTER_POSITION_LINE_ORDINAL",
            table: "PREBILL_LINE",
            columns: new[] { "PREBILL_ID", "MATTER_POSITION", "LINE_ORDINAL" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_EVENT_PREBILL_ID_AT_ID",
            table: "PREBILL_EVENT",
            columns: new[] { "PREBILL_ID", "OCCURRED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PAYOR_TOTAL_PREBILL_ID_NET_PAYOR_POSITION",
            table: "PREBILL_PAYOR_TOTAL",
            columns: new[] { "PREBILL_ID", "NET", "PAYOR_POSITION" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PAYOR_TOTAL_PREBILL_ID_PAYOR_POSITION",
            table: "PREBILL_PAYOR_TOTAL",
            columns: new[] { "PREBILL_ID", "PAYOR_POSITION" },
            unique: true);

        PrebillReadAtScaleSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PREBILL_PAYOR_TOTAL");

        migrationBuilder.DropIndex(
            name: "IX_PREBILL_LINE_PREBILL_ID_MATTER_POSITION_LINE_ORDINAL",
            table: "PREBILL_LINE");

        migrationBuilder.DropIndex(
            name: "IX_PREBILL_EVENT_PREBILL_ID_AT_ID",
            table: "PREBILL_EVENT");

        migrationBuilder.DropColumn(
            name: "LINE_ORDINAL",
            table: "PREBILL_LINE");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_EVENT_PREBILL_ID_AT",
            table: "PREBILL_EVENT",
            columns: new[] { "PREBILL_ID", "OCCURRED_AT" });
    }
}
