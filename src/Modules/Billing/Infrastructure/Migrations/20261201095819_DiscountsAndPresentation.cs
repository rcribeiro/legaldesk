using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DiscountsAndPresentation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "matter_discount_percent",
                table: "billing_coverage",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "presentation",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "EachMatter"); // existing arrangements: a section per Matter

            migrationBuilder.AddColumn<Guid>(
                name: "presented_as_matter_id",
                table: "billing_arrangement",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "presented_as_title",
                table: "billing_arrangement",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "show_line_matter",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "billing_arrangement_discount",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    label_en = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    label_es = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    discount_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    applies_to_fees = table.Column<bool>(type: "boolean", nullable: false),
                    applies_to_services = table.Column<bool>(type: "boolean", nullable: false),
                    applies_to_expenses = table.Column<bool>(type: "boolean", nullable: false),
                    applies_to_success_fees = table.Column<bool>(type: "boolean", nullable: false),
                    matter_ids = table.Column<string>(type: "jsonb", nullable: true),
                    discount_base = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    from_month = table.Column<DateOnly>(type: "date", nullable: true),
                    to_month = table.Column<DateOnly>(type: "date", nullable: true),
                    itemise = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_billing_arrangement_discount", x => x.id);
                    table.CheckConstraint("CK_BILLING_ARRANGEMENT_DISCOUNT_DISCOUNT_BASE", "discount_base IN ('Gross', 'AfterAbove')");
                    table.CheckConstraint("CK_BILLING_ARRANGEMENT_DISCOUNT_KIND", "kind IN ('Percentage', 'FixedAmount')");
                    table.ForeignKey(
                        name: "fk_billing_arrangement_discount_arrangement",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_COVERAGE_MATTER_DISCOUNT_PERCENT",
                table: "billing_coverage",
                sql: "matter_discount_percent BETWEEN -99.99 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_PRESENTATION",
                table: "billing_arrangement",
                sql: "presentation IN ('EachMatter', 'AsOneMatter')");

            migrationBuilder.CreateIndex(
                name: "ix_billing_arrangement_discount_arrangement_id_sort_order",
                table: "billing_arrangement_discount",
                columns: new[] { "arrangement_id", "sort_order" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_arrangement_discount");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_COVERAGE_MATTER_DISCOUNT_PERCENT",
                table: "billing_coverage");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_PRESENTATION",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "matter_discount_percent",
                table: "billing_coverage");

            migrationBuilder.DropColumn(
                name: "presentation",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "presented_as_matter_id",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "presented_as_title",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "show_line_matter",
                table: "billing_arrangement");
        }
    }
}
