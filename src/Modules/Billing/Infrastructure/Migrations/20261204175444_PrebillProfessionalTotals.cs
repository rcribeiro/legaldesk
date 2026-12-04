using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations;

/// <inheritdoc />
public partial class PrebillProfessionalTotals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "worked_minutes",
            table: "prebill_line",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "prebill_professional_total",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                matter_position = table.Column<int>(type: "integer", nullable: false),
                billed_as_id = table.Column<Guid>(type: "uuid", nullable: false),
                category_id = table.Column<Guid>(type: "uuid", nullable: true),
                rate = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: true),
                rate_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                factor = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                line_count = table.Column<int>(type: "integer", nullable: false),
                minutes = table.Column<int>(type: "integer", nullable: false),
                worked_minutes = table.Column<int>(type: "integer", nullable: false),
                priced_worked_minutes = table.Column<int>(type: "integer", nullable: false),
                value_sum = table.Column<decimal>(type: "numeric(38,10)", precision: 38, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_prebill_professional_total", x => x.id);
                table.ForeignKey(
                    name: "fk_prebill_professional_total_prebill_prebill_id",
                    column: x => x.prebill_id,
                    principalTable: "prebill",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_prebill_professional_total_prebill_id_matter_position",
            table: "prebill_professional_total",
            columns: new[] { "prebill_id", "matter_position" });

        // Lines already on a Pre-bill take their entry's Worked Time, then every Pre-bill gets its per-Professional totals (frozen data step).
        PrebillProfessionalTotalsSql.Up(migrationBuilder, oracle: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "prebill_professional_total");

        migrationBuilder.DropColumn(
            name: "worked_minutes",
            table: "prebill_line");
    }
}
