using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillReadAtScale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_prebill_event_prebill_id_at",
                table: "prebill_event");

            migrationBuilder.AddColumn<int>(
                name: "line_ordinal",
                table: "prebill_line",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "prebill_payor_total",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payor_position = table.Column<int>(type: "integer", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: true),
                    share_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    own_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    discounts = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    split_stored = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_payor_total", x => x.id);
                    table.ForeignKey(
                        name: "fk_prebill_payor_total_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            PrebillReadAtScaleSql.LineOrdinals(migrationBuilder, oracle: false);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_line_prebill_id_matter_position_line_ordinal",
                table: "prebill_line",
                columns: new[] { "prebill_id", "matter_position", "line_ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_event_prebill_id_at_id",
                table: "prebill_event",
                columns: new[] { "prebill_id", "occurred_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_payor_total_prebill_id_net_payor_position",
                table: "prebill_payor_total",
                columns: new[] { "prebill_id", "net", "payor_position" });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_payor_total_prebill_id_payor_position",
                table: "prebill_payor_total",
                columns: new[] { "prebill_id", "payor_position" },
                unique: true);

            PrebillReadAtScaleSql.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prebill_payor_total");

            migrationBuilder.DropIndex(
                name: "ix_prebill_line_prebill_id_matter_position_line_ordinal",
                table: "prebill_line");

            migrationBuilder.DropIndex(
                name: "ix_prebill_event_prebill_id_at_id",
                table: "prebill_event");

            migrationBuilder.DropColumn(
                name: "line_ordinal",
                table: "prebill_line");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_event_prebill_id_at",
                table: "prebill_event",
                columns: new[] { "prebill_id", "occurred_at" });
        }
    }
}
