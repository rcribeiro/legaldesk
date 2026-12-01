using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <summary>
    /// Fixed-fee terms on the arrangement and Fixed-fee Instalments (billing-arrangements.md §4.1, plan step 6; prebill-emission.md
    /// §9 step 4). The instalment's Matter references Legal's matter across modules (ADR-0031).
    /// </summary>
    public partial class FixedFeeInstalments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change");

            migrationBuilder.AddColumn<DateOnly>(
                name: "fixed_base_date",
                table: "billing_arrangement",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "fixed_base_value",
                table: "billing_arrangement",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "fixed_bill_at_matter_end",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "fixed_correction",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None"); // existing arrangements: no correction

            migrationBuilder.AddColumn<string>(
                name: "fixed_correction_index",
                table: "billing_arrangement",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "fixed_correction_periodicity_months",
                table: "billing_arrangement",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fixed_currency",
                table: "billing_arrangement",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fixed_description",
                table: "billing_arrangement",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fixed_first_due_date",
                table: "billing_arrangement",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "fixed_open_ended",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "fixed_periodicity_months",
                table: "billing_arrangement",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fixed_reference_end",
                table: "billing_arrangement",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fixed_reference_start",
                table: "billing_arrangement",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "instalments_need_approval",
                table: "billing_arrangement",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "fixed_fee_instalment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    instalment_number = table.Column<int>(type: "integer", nullable: false),
                    reference_start = table.Column<DateOnly>(type: "date", nullable: false),
                    reference_end = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    base_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    corrected_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    review_note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approved = table.Column<bool>(type: "boolean", nullable: false),
                    approved_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    legacy_invoice_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fixed_fee_instalment", x => x.id);
                    table.CheckConstraint("CK_FIXED_FEE_INSTALMENT_STATUS", "status IN ('Pending', 'OnPrebill', 'Billed', 'WrittenOff')");
                    table.ForeignKey(
                        name: "fk_fixed_fee_instalment_billing_arrangement_arrangement_id",
                        column: x => x.arrangement_id,
                        principalTable: "billing_arrangement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change",
                sql: "kind IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged', 'InstalmentsGenerated', 'InstalmentAdded', 'InstalmentChanged', 'InstalmentApproved', 'InstalmentUnapproved', 'InstalmentDeleted')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_FIXED_CORRECTION",
                table: "billing_arrangement",
                sql: "fixed_correction IN ('None', 'Index', 'ConversionTable')");

            migrationBuilder.CreateIndex(
                name: "ix_fixed_fee_instalment_due",
                table: "fixed_fee_instalment",
                columns: new[] { "arrangement_id", "status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "ix_fixed_fee_instalment_legacy_source_legacy_id",
                table: "fixed_fee_instalment",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fixed_fee_instalment_list",
                table: "fixed_fee_instalment",
                columns: new[] { "arrangement_id", "due_date", "instalment_number" });

            migrationBuilder.CreateIndex(
                name: "ix_fixed_fee_instalment_matter_id",
                table: "fixed_fee_instalment",
                column: "matter_id");

            migrationBuilder.CreateIndex(
                name: "ux_fixed_fee_instalment_number",
                table: "fixed_fee_instalment",
                columns: new[] { "arrangement_id", "instalment_number" },
                unique: true);

            // Legal's matter (ADR-0031): Legal is migrated before Billing.
            migrationBuilder.Sql("ALTER TABLE fixed_fee_instalment ADD CONSTRAINT fk_fixed_fee_instalment_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fixed_fee_instalment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_FIXED_CORRECTION",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_base_date",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_base_value",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_bill_at_matter_end",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_correction",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_correction_index",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_correction_periodicity_months",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_currency",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_description",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_first_due_date",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_open_ended",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_periodicity_months",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_reference_end",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "fixed_reference_start",
                table: "billing_arrangement");

            migrationBuilder.DropColumn(
                name: "instalments_need_approval",
                table: "billing_arrangement");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
                table: "billing_arrangement_change",
                sql: "kind IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged')");
        }
    }
}
