using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillExchangeRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "payor_currency",
                table: "prebill_payor_total",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "payor_rate",
                table: "prebill_payor_total",
                type: "numeric(18,10)",
                precision: 18,
                scale: 10,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "prebill_exchange_rate",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    to_currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    reference_date = table.Column<DateOnly>(type: "date", nullable: false),
                    rate_date = table.Column<DateOnly>(type: "date", nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    bulletin = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    inverted = table.Column<bool>(type: "boolean", nullable: false),
                    lookback_days = table.Column<int>(type: "integer", nullable: false),
                    exchange_rate_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_exchange_rate", x => x.id);
                    table.CheckConstraint("CK_PREBILL_EXCHANGE_RATE_RATE", "rate BETWEEN 0.0000000001 AND 99999999.9999999999");
                    table.CheckConstraint("CK_PREBILL_EXCHANGE_RATE_SOURCE", "source IN ('Ptax', 'Tenant', 'Legacy')");
                    table.ForeignKey(
                        name: "fk_prebill_exchange_rate_prebill_prebill_id",
                        column: x => x.prebill_id,
                        principalTable: "prebill",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_prebill_exchange_rate_prebill_id_from_currency_to_currency",
                table: "prebill_exchange_rate",
                columns: new[] { "prebill_id", "from_currency", "to_currency" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prebill_exchange_rate");

            migrationBuilder.DropColumn(
                name: "payor_currency",
                table: "prebill_payor_total");

            migrationBuilder.DropColumn(
                name: "payor_rate",
                table: "prebill_payor_total");
        }
    }
}
