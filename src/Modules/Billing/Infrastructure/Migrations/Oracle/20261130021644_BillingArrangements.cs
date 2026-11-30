using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class BillingArrangements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BILLING_ARRANGEMENT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                NAME_KEY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                FEE_TYPE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                INVOICE_LANGUAGE = table.Column<string>(type: "NVARCHAR2(5)", maxLength: 5, nullable: false),
                COVER_LETTER_LANGUAGE = table.Column<string>(type: "NVARCHAR2(5)", maxLength: 5, nullable: true),
                NARRATIVE = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                NOTES = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                INACTIVE_REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                STATUS_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                PAYORS_CHANGED_BY_USER = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ARRANGEMENT", x => x.ID);
                table.CheckConstraint("CK_BILLING_ARRANGEMENT_STATUS", "STATUS IN ('Ready', 'Incomplete', 'Inactive')");
                table.ForeignKey(
                    name: "FK_BILLING_ARRANGEMENT_FEE_TYPE_FEE_TYPE_ID",
                    column: x => x.FEE_TYPE_ID,
                    principalTable: "FEE_TYPE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "BILLING_COUNTER",
            columns: table => new
            {
                COUNTER_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                COUNTER_VALUE = table.Column<long>(type: "NUMBER(19)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_COUNTER", x => x.COUNTER_KEY);
            });

        migrationBuilder.CreateTable(
            name: "BILLING_ISSUE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ITEM_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                ITEMS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                OPENED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                OPENED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CHECKED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CLOSED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CLOSED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ISSUE", x => x.ID);
                table.CheckConstraint("CK_BILLING_ISSUE_ITEM_KIND", "ITEM_KIND IN ('Fees', 'Services', 'Expenses', 'SuccessFees')");
                table.CheckConstraint("CK_BILLING_ISSUE_STATE", "STATE IN ('Open', 'Resolved', 'Dismissed')");
            });

        migrationBuilder.CreateTable(
            name: "BILLING_ARRANGEMENT_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                DETAIL = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ARRANGEMENT_CHANGE", x => x.ID);
                table.CheckConstraint("CK_BILLING_ARRANGEMENT_CHANGE_KIND", "KIND IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged')");
                table.ForeignKey(
                    name: "FK_BILLING_ARRANGEMENT_CHANGE_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BILLING_ARRANGEMENT_PAYOR",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ADDRESS_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                SHARE_PERCENT = table.Column<decimal>(type: "DECIMAL(5,2)", precision: 5, scale: 2, nullable: false),
                PO_NUMBER = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ARRANGEMENT_PAYOR", x => x.ID);
                table.CheckConstraint("CK_BILLING_ARRANGEMENT_PAYOR_SHARE_PERCENT", "SHARE_PERCENT BETWEEN 0.01 AND 100");
                table.ForeignKey(
                    name: "FK_BILLING_ARRANGEMENT_PAYOR_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BILLING_COVERAGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ITEM_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                FROM_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                TO_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_COVERAGE", x => x.ID);
                table.CheckConstraint("CK_BILLING_COVERAGE_ITEM_KIND", "ITEM_KIND IN ('Fees', 'Services', 'Expenses', 'SuccessFees')");
                table.ForeignKey(
                    name: "FK_BILLING_COVERAGE_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_CLIENT_ID",
            table: "BILLING_ARRANGEMENT",
            column: "CLIENT_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_CLIENT_ID_NAME_KEY",
            table: "BILLING_ARRANGEMENT",
            columns: new[] { "CLIENT_ID", "NAME_KEY" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_CODE",
            table: "BILLING_ARRANGEMENT",
            column: "CODE",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_FEE_TYPE_ID",
            table: "BILLING_ARRANGEMENT",
            column: "FEE_TYPE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_LEGACY_SOURCE_LEGACY_ID",
            table: "BILLING_ARRANGEMENT",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_NAME_SEARCH",
            table: "BILLING_ARRANGEMENT",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_STATUS",
            table: "BILLING_ARRANGEMENT",
            column: "STATUS");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_CHANGE_ARRANGEMENT_ID_CHANGED_AT",
            table: "BILLING_ARRANGEMENT_CHANGE",
            columns: new[] { "ARRANGEMENT_ID", "CHANGED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_ADDRESS_ID",
            table: "BILLING_ARRANGEMENT_PAYOR",
            column: "ADDRESS_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_ARRANGEMENT_ID_PERSON_ID",
            table: "BILLING_ARRANGEMENT_PAYOR",
            columns: new[] { "ARRANGEMENT_ID", "PERSON_ID" });

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_PAYOR_PERSON_ID",
            table: "BILLING_ARRANGEMENT_PAYOR",
            column: "PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_COVERAGE_ARRANGEMENT_ID",
            table: "BILLING_COVERAGE",
            column: "ARRANGEMENT_ID");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_COVERAGE_MATTER_ID_ITEM_KIND_FROM_MONTH",
            table: "BILLING_COVERAGE",
            columns: new[] { "MATTER_ID", "ITEM_KIND", "FROM_MONTH" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_CODE_MATTER_ID_ITEM_KIND_MONTH",
            table: "BILLING_ISSUE",
            columns: new[] { "CODE", "MATTER_ID", "ITEM_KIND", "MONTH" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ISSUE_STATE_MATTER_ID",
            table: "BILLING_ISSUE",
            columns: new[] { "STATE", "MATTER_ID" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT_CHANGE");

        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT_PAYOR");

        migrationBuilder.DropTable(
            name: "BILLING_COUNTER");

        migrationBuilder.DropTable(
            name: "BILLING_COVERAGE");

        migrationBuilder.DropTable(
            name: "BILLING_ISSUE");

        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT");
    }
}
