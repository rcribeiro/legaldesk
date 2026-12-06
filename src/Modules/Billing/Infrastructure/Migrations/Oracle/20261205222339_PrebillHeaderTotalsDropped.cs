using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <summary>
/// The Pre-bill header's amounts, lines and minutes are dropped: prebill_totals, which every edit changes, is their only copy
/// (docs/specs/prebill-review.md §3.1, fix of 2026-12-05). Every Pre-bill has its row since PrebillStoredLayers copied them.
/// </summary>
public partial class PrebillHeaderTotalsDropped : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DISCOUNTS",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "EXPENSES",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "FEES_GROSS",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "FEES_NET",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "LINE_COUNT",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "MINUTES",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "TOTAL",
            table: "PREBILL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "DISCOUNTS",
            table: "PREBILL",
            type: "DECIMAL(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "EXPENSES",
            table: "PREBILL",
            type: "DECIMAL(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "FEES_GROSS",
            table: "PREBILL",
            type: "DECIMAL(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<decimal>(
            name: "FEES_NET",
            table: "PREBILL",
            type: "DECIMAL(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.AddColumn<int>(
            name: "LINE_COUNT",
            table: "PREBILL",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "MINUTES",
            table: "PREBILL",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "TOTAL",
            table: "PREBILL",
            type: "DECIMAL(18,2)",
            precision: 18,
            scale: 2,
            nullable: false,
            defaultValue: 0m);

        // Back as they are now (prebill_totals is the only copy since this migration).
        migrationBuilder.Sql("UPDATE PREBILL p SET (FEES_GROSS, DISCOUNTS, FEES_NET, EXPENSES, TOTAL, LINE_COUNT, MINUTES) = (SELECT t.FEES_GROSS, t.DISCOUNTS, t.FEES_NET, t.EXPENSES, t.TOTAL, t.LINE_COUNT, t.MINUTES FROM PREBILL_TOTALS t WHERE t.PREBILL_ID = p.ID) WHERE EXISTS (SELECT 1 FROM PREBILL_TOTALS t WHERE t.PREBILL_ID = p.ID)");
    }
}
