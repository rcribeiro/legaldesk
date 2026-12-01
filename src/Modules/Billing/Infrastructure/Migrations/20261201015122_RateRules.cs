using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RateRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RATE_CHANGE_SUBJECT",
                table: "rate_change");

            migrationBuilder.CreateTable(
                name: "rate_rule",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    scope_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adjustment = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    percent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    combine = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    invoice_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    start_month = table.Column<DateOnly>(type: "date", nullable: false),
                    end_month = table.Column<DateOnly>(type: "date", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("pk_rate_rule", x => x.id);
                    table.CheckConstraint("CK_RATE_RULE_ADJUSTMENT", "adjustment IN ('Fixed', 'AddAmount', 'AddPercent', 'UseCategoryRate')");
                    table.CheckConstraint("CK_RATE_RULE_COMBINE", "combine IN ('Stack', 'Replace')");
                    table.CheckConstraint("CK_RATE_RULE_SCOPE_KIND", "scope_kind IN ('RateTable', 'Client', 'Matter')");
                    table.CheckConstraint("CK_RATE_RULE_TARGET_KIND", "target_kind IN ('Category', 'Professional')");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_RATE_CHANGE_SUBJECT",
                table: "rate_change",
                sql: "subject IN ('RateTable', 'MatterRateTerms', 'ClientRateDefault', 'RateRule')");

            migrationBuilder.CreateIndex(
                name: "ix_rate_rule_legacy_source_legacy_id",
                table: "rate_rule",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rate_rule_scope_kind_scope_id_target_kind_target_id_start_m",
                table: "rate_rule",
                columns: new[] { "scope_kind", "scope_id", "target_kind", "target_id", "start_month" });

            migrationBuilder.CreateIndex(
                name: "ix_rate_rule_start_month_id",
                table: "rate_rule",
                columns: new[] { "start_month", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_rate_rule_target_kind_target_id",
                table: "rate_rule",
                columns: new[] { "target_kind", "target_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "rate_rule");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RATE_CHANGE_SUBJECT",
                table: "rate_change");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RATE_CHANGE_SUBJECT",
                table: "rate_change",
                sql: "subject IN ('RateTable', 'MatterRateTerms', 'ClientRateDefault')");
        }
    }
}
