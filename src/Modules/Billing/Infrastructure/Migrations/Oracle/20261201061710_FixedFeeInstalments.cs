using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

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
            table: "BILLING_ARRANGEMENT_CHANGE");

        migrationBuilder.AddColumn<string>(
            name: "FIXED_BASE_DATE",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(10)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "FIXED_BASE_VALUE",
            table: "BILLING_ARRANGEMENT",
            type: "DECIMAL(18,2)",
            precision: 18,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "FIXED_BILL_AT_MATTER_END",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "FIXED_CORRECTION",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "None"); // existing arrangements: no correction

        migrationBuilder.AddColumn<string>(
            name: "FIXED_CORRECTION_INDEX",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "FIXED_CORRECTION_PERIODICITY_MONTHS",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(10)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FIXED_CURRENCY",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FIXED_DESCRIPTION",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FIXED_FIRST_DUE_DATE",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(10)",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "FIXED_OPEN_ENDED",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "FIXED_PERIODICITY_MONTHS",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(10)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FIXED_REFERENCE_END",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(10)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FIXED_REFERENCE_START",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(10)",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "INSTALMENTS_NEED_APPROVAL",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "FIXED_FEE_INSTALMENT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                INSTALMENT_NUMBER = table.Column<int>(type: "NUMBER(10)", nullable: false),
                REFERENCE_START = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                REFERENCE_END = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                DUE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                BASE_VALUE = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                CORRECTED_VALUE = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: true),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                DESCRIPTION = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                REVIEW_NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                APPROVED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                APPROVED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                APPROVED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                LEGACY_INVOICE_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FIXED_FEE_INSTALMENT", x => x.ID);
                table.CheckConstraint("CK_FIXED_FEE_INSTALMENT_STATUS", "STATUS IN ('Pending', 'OnPrebill', 'Billed', 'WrittenOff')");
                table.ForeignKey(
                    name: "FK_FIXED_FEE_INSTALMENT_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
            table: "BILLING_ARRANGEMENT_CHANGE",
            sql: "KIND IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged', 'InstalmentsGenerated', 'InstalmentAdded', 'InstalmentChanged', 'InstalmentApproved', 'InstalmentUnapproved', 'InstalmentDeleted')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_FIXED_CORRECTION",
            table: "BILLING_ARRANGEMENT",
            sql: "FIXED_CORRECTION IN ('None', 'Index', 'ConversionTable')");

        migrationBuilder.CreateIndex(
            name: "IX_FIXED_FEE_INSTALMENT_DUE",
            table: "FIXED_FEE_INSTALMENT",
            columns: new[] { "ARRANGEMENT_ID", "STATUS", "DUE_DATE" });

        migrationBuilder.CreateIndex(
            name: "IX_FIXED_FEE_INSTALMENT_LEGACY_SOURCE_LEGACY_ID",
            table: "FIXED_FEE_INSTALMENT",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FIXED_FEE_INSTALMENT_LIST",
            table: "FIXED_FEE_INSTALMENT",
            columns: new[] { "ARRANGEMENT_ID", "DUE_DATE", "INSTALMENT_NUMBER" });

        migrationBuilder.CreateIndex(
            name: "IX_FIXED_FEE_INSTALMENT_MATTER_ID",
            table: "FIXED_FEE_INSTALMENT",
            column: "MATTER_ID");

        migrationBuilder.CreateIndex(
            name: "UX_FIXED_FEE_INSTALMENT_NUMBER",
            table: "FIXED_FEE_INSTALMENT",
            columns: new[] { "ARRANGEMENT_ID", "INSTALMENT_NUMBER" },
            unique: true);

        // Legal's matter (ADR-0031): Legal is migrated before Billing.
        migrationBuilder.Sql("ALTER TABLE FIXED_FEE_INSTALMENT ADD CONSTRAINT FK_FIXED_FEE_INSTALMENT_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "FIXED_FEE_INSTALMENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
            table: "BILLING_ARRANGEMENT_CHANGE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_FIXED_CORRECTION",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_BASE_DATE",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_BASE_VALUE",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_BILL_AT_MATTER_END",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_CORRECTION",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_CORRECTION_INDEX",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_CORRECTION_PERIODICITY_MONTHS",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_CURRENCY",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_DESCRIPTION",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_FIRST_DUE_DATE",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_OPEN_ENDED",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_PERIODICITY_MONTHS",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_REFERENCE_END",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_REFERENCE_START",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "INSTALMENTS_NEED_APPROVAL",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CHANGE_KIND",
            table: "BILLING_ARRANGEMENT_CHANGE",
            sql: "KIND IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged')");
    }
}
