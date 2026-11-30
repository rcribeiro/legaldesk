using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FeeTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fee_type",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    name_es = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    method = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fee_type", x => x.id);
                    table.CheckConstraint("CK_FEE_TYPE_METHOD", "method IN ('Hourly', 'HourlyOverallCap', 'HourlyInvoiceCap', 'FixedInstalments', 'Mixed', 'MinimumValue', 'NoCharge')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_fee_type_code",
                table: "fee_type",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fee_type_legacy_source_legacy_id",
                table: "fee_type",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fee_type_name_search",
                table: "fee_type",
                column: "name_search");

            // Codes are unique ignoring case (the service checks first; this refuses two saves at once).
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_fee_type_code_upper ON fee_type (UPPER(code))");

            // Seeded Fee Types and the billing-arrangements.fee-types Permission (ADR-0045 §8, ADR-0036 §10); see FeeTypesSeed.
            FeeTypesSeed.Up(migrationBuilder, oracle: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            FeeTypesSeed.Down(migrationBuilder);
            migrationBuilder.Sql("DROP INDEX ux_fee_type_code_upper");
            migrationBuilder.DropTable(
                name: "fee_type");
        }
    }
}
