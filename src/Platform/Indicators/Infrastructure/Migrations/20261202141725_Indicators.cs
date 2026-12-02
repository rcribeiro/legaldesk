using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Indicators.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Indicators : Microsoft.EntityFrameworkCore.Migrations.Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "correction_index",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    series_code = table.Column<int>(type: "integer", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_correction_index", x => x.id);
                    table.CheckConstraint("CK_CORRECTION_INDEX_KIND", "kind IN ('MonthlyPercent', 'AccumulatedDecreasing', 'AccumulatedIncreasing', 'Factor')");
                    table.CheckConstraint("CK_CORRECTION_INDEX_SOURCE", "source IN ('BcbSgs', 'Tenant')");
                });

            migrationBuilder.CreateTable(
                name: "currency",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    iso_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    symbol = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    decimals = table.Column<int>(type: "integer", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_currency", x => x.code);
                    table.CheckConstraint("CK_CURRENCY_DECIMALS", "decimals BETWEEN 0 AND 4");
                });

            migrationBuilder.CreateTable(
                name: "exchange_rate",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    to_currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    rate_date = table.Column<DateOnly>(type: "date", nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    bulletin = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exchange_rate", x => x.id);
                    table.CheckConstraint("CK_EXCHANGE_RATE_POSITIVE", "rate > 0");
                    table.CheckConstraint("CK_EXCHANGE_RATE_SOURCE", "source IN ('Ptax', 'Tenant', 'Legacy')");
                });

            migrationBuilder.CreateTable(
                name: "indicator_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    subject = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    before = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    after = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_indicator_change", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "indicator_stamp",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    stamp_value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_indicator_stamp", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "correction_index_value",
                columns: table => new
                {
                    index_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value_month = table.Column<DateOnly>(type: "date", nullable: false),
                    index_value = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    origin = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_correction_index_value", x => new { x.index_id, x.value_month });
                    table.ForeignKey(
                        name: "fk_correction_index_value_correction_index_index_id",
                        column: x => x.index_id,
                        principalTable: "correction_index",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_correction_index_code",
                table: "correction_index",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_correction_index_legacy_source_legacy_id",
                table: "correction_index",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_currency_iso_code",
                table: "currency",
                column: "iso_code");

            migrationBuilder.CreateIndex(
                name: "ix_currency_legacy_source_legacy_id",
                table: "currency",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exchange_rate_from_currency_to_currency_rate_date_source",
                table: "exchange_rate",
                columns: new[] { "from_currency", "to_currency", "rate_date", "source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exchange_rate_legacy_source_legacy_id",
                table: "exchange_rate",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_indicator_change_changed_at",
                table: "indicator_change",
                column: "changed_at");

            IndicatorsSeed.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            IndicatorsSeed.Down(migrationBuilder);

            migrationBuilder.DropTable(
                name: "correction_index_value");

            migrationBuilder.DropTable(
                name: "currency");

            migrationBuilder.DropTable(
                name: "exchange_rate");

            migrationBuilder.DropTable(
                name: "indicator_change");

            migrationBuilder.DropTable(
                name: "indicator_stamp");

            migrationBuilder.DropTable(
                name: "correction_index");
        }
    }
}
