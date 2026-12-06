using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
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
                name: "discounts",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "expenses",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "fees_gross",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "fees_net",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "line_count",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "minutes",
                table: "prebill");

            migrationBuilder.DropColumn(
                name: "total",
                table: "prebill");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "discounts",
                table: "prebill",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "expenses",
                table: "prebill",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "fees_gross",
                table: "prebill",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "fees_net",
                table: "prebill",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "line_count",
                table: "prebill",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "minutes",
                table: "prebill",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "total",
                table: "prebill",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Back as they are now (prebill_totals is the only copy since this migration).
            migrationBuilder.Sql("UPDATE prebill p SET (fees_gross, discounts, fees_net, expenses, total, line_count, minutes) = (SELECT t.fees_gross, t.discounts, t.fees_net, t.expenses, t.total, t.line_count, t.minutes FROM prebill_totals t WHERE t.prebill_id = p.id) WHERE EXISTS (SELECT 1 FROM prebill_totals t WHERE t.prebill_id = p.id)");
        }
    }
}
