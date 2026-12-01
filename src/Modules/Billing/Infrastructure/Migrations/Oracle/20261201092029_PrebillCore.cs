using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillCore : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ATTEMPTS",
            table: "BILLING_ISSUE",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "DETAIL",
            table: "BILLING_ISSUE",
            type: "NVARCHAR2(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PREBILL",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                FEES_FROM = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                FEES_TO = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                ITEM_KINDS = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                BILLING_ATTORNEY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                BILLING_OFFICE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                SNAPSHOT = table.Column<string>(type: "CLOB", nullable: false),
                FEES_GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                FEES_NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                EXPENSES = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                TOTAL = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                LINE_COUNT = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MATTER_COUNT = table.Column<int>(type: "NUMBER(10)", nullable: false),
                ENGINE_VERSION = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                VALUES_CHANGED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                VALUES_CHANGED_BY = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: true),
                BATCH_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                BATCH_UNIT_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                GENERATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                GENERATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CANCELED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                CANCELED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CANCEL_REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL", x => x.ID);
                table.CheckConstraint("CK_PREBILL_SNAPSHOT", "SNAPSHOT IS JSON");
                table.CheckConstraint("CK_PREBILL_STATE", "STATE IN ('InReview', 'Canceled')");
                table.ForeignKey(
                    name: "FK_PREBILL_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_BATCH",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                BATCH_NUMBER = table.Column<long>(type: "NUMBER(19)", nullable: false),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                CRITERION = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                SELECTION = table.Column<string>(type: "CLOB", nullable: true),
                FEES_FROM = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                FEES_TO = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                ITEM_KINDS = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                PARENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                REQUESTED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                PROFILE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                REQUESTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                IDEMPOTENCY_KEY = table.Column<string>(type: "NVARCHAR2(320)", maxLength: 320, nullable: true),
                EXPANDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                FINISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CANCELED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_BATCH", x => x.ID);
                table.CheckConstraint("CK_PREBILL_BATCH_CRITERION", "CRITERION IN ('Arrangements', 'Clients', 'All')");
                table.CheckConstraint("CK_PREBILL_BATCH_SELECTION", "SELECTION IS JSON");
                table.CheckConstraint("CK_PREBILL_BATCH_STATE", "STATE IN ('Expanding', 'Running', 'Finished', 'Canceled')");
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_DISCOUNT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                SOURCE = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                SOURCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                LABEL = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                PERCENTAGE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                DISCOUNT_PERCENT = table.Column<decimal>(type: "DECIMAL(9,4)", precision: 9, scale: 4, nullable: true),
                DISCOUNT_BASE = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                AMOUNT = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                ITEMISED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_DISCOUNT", x => x.ID);
                table.ForeignKey(
                    name: "FK_PREBILL_DISCOUNT_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_EVENT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                OCCURRED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                PREBILL_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                DETAIL = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_EVENT", x => x.ID);
                table.CheckConstraint("CK_PREBILL_EVENT_KIND", "KIND IN ('Generated', 'ValuesChanged', 'Canceled')");
                table.ForeignKey(
                    name: "FK_PREBILL_EVENT_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_LINE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                SOURCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                BILLED_AS_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                INVOICE_CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: true),
                RATE = table.Column<decimal>(type: "DECIMAL(18,6)", precision: 18, scale: 6, nullable: true),
                RATE_CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: true),
                LINE_VALUE = table.Column<decimal>(type: "DECIMAL(18,6)", precision: 18, scale: 6, nullable: false),
                FACTOR = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: false),
                VALUATION_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                FINGERPRINT = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: true),
                REVIEW_STATE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                OVERRIDE_MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: true),
                OVERRIDE_BILLABLE = table.Column<bool>(type: "NUMBER(1)", nullable: true),
                OVERRIDE_BILLED_AS_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                OVERRIDE_NARRATIVE = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                INSTALMENT = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_LINE", x => x.ID);
                table.CheckConstraint("CK_PREBILL_LINE_KIND", "KIND IN ('Time', 'Instalment', 'TimeInFixedFee')");
                table.ForeignKey(
                    name: "FK_PREBILL_LINE_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_MATTER",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                FEES_GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                FEES_NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                EXPENSES = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                LINES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_MATTER", x => x.ID);
                table.ForeignKey(
                    name: "FK_PREBILL_MATTER_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_PAYOR_AMOUNT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PAYOR_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ITEM_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_PAYOR_AMOUNT", x => x.ID);
                table.ForeignKey(
                    name: "FK_PREBILL_PAYOR_AMOUNT_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_ARRANGEMENT_CLAIM",
            columns: table => new
            {
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                BATCH_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                UNIT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CLAIMED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_ARRANGEMENT_CLAIM", x => x.ARRANGEMENT_ID);
                table.ForeignKey(
                    name: "FK_PREBILL_ARRANGEMENT_CLAIM_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PREBILL_ARRANGEMENT_CLAIM_PREBILL_BATCH_BATCH_ID",
                    column: x => x.BATCH_ID,
                    principalTable: "PREBILL_BATCH",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_BATCH_UNIT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                BATCH_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OUTCOME = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                WEIGHT = table.Column<int>(type: "NUMBER(10)", nullable: false),
                JOB_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                ATTEMPTS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                OTHER_BATCH_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                ERROR_CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                ISSUES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                STARTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                FINISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_BATCH_UNIT", x => x.ID);
                table.CheckConstraint("CK_PREBILL_BATCH_UNIT_OUTCOME", "OUTCOME IN ('Queued', 'Running', 'Generated', 'NothingToBill', 'BillingIssues', 'Failed', 'SkippedInOtherBatch', 'Canceled')");
                table.ForeignKey(
                    name: "FK_PREBILL_BATCH_UNIT_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_PREBILL_BATCH_UNIT_PREBILL_BATCH_BATCH_ID",
                    column: x => x.BATCH_ID,
                    principalTable: "PREBILL_BATCH",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_ARRANGEMENT_ID_GENERATED_AT_ID",
            table: "PREBILL",
            columns: new[] { "ARRANGEMENT_ID", "GENERATED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_ID",
            table: "PREBILL",
            column: "BATCH_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_UNIT_ID",
            table: "PREBILL",
            column: "BATCH_UNIT_ID",
            unique: true,
            filter: "\"BATCH_UNIT_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BILLING_ATTORNEY_ID_GENERATED_AT_ID",
            table: "PREBILL",
            columns: new[] { "BILLING_ATTORNEY_ID", "GENERATED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_CLIENT_ID_GENERATED_AT_ID",
            table: "PREBILL",
            columns: new[] { "CLIENT_ID", "GENERATED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_GENERATED_AT_ID",
            table: "PREBILL",
            columns: new[] { "GENERATED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PREBILL_NUMBER",
            table: "PREBILL",
            column: "PREBILL_NUMBER",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_STATE_GENERATED_AT_ID",
            table: "PREBILL",
            columns: new[] { "STATE", "GENERATED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_ARRANGEMENT_CLAIM_BATCH_ID",
            table: "PREBILL_ARRANGEMENT_CLAIM",
            column: "BATCH_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_BATCH_NUMBER",
            table: "PREBILL_BATCH",
            column: "BATCH_NUMBER",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_IDEMPOTENCY_KEY",
            table: "PREBILL_BATCH",
            column: "IDEMPOTENCY_KEY",
            unique: true,
            filter: "\"IDEMPOTENCY_KEY\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_REQUESTED_BY_REQUESTED_AT",
            table: "PREBILL_BATCH",
            columns: new[] { "REQUESTED_BY", "REQUESTED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_STATE_REQUESTED_AT",
            table: "PREBILL_BATCH",
            columns: new[] { "STATE", "REQUESTED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_UNIT_ARRANGEMENT_ID",
            table: "PREBILL_BATCH_UNIT",
            column: "ARRANGEMENT_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_UNIT_BATCH_ID_ARRANGEMENT_ID",
            table: "PREBILL_BATCH_UNIT",
            columns: new[] { "BATCH_ID", "ARRANGEMENT_ID" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_BATCH_UNIT_BATCH_ID_OUTCOME_WEIGHT_ID",
            table: "PREBILL_BATCH_UNIT",
            columns: new[] { "BATCH_ID", "OUTCOME", "WEIGHT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_DISCOUNT_PREBILL_ID_MATTER_ID_POSITION",
            table: "PREBILL_DISCOUNT",
            columns: new[] { "PREBILL_ID", "MATTER_ID", "POSITION" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_EVENT_PREBILL_ID_AT",
            table: "PREBILL_EVENT",
            columns: new[] { "PREBILL_ID", "OCCURRED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_LINE_PREBILL_ID_MATTER_POSITION_DAY_ID",
            table: "PREBILL_LINE",
            columns: new[] { "PREBILL_ID", "MATTER_POSITION", "DAY", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_LINE_PREBILL_ID_SOURCE_ID",
            table: "PREBILL_LINE",
            columns: new[] { "PREBILL_ID", "SOURCE_ID" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_LINE_SOURCE_ID",
            table: "PREBILL_LINE",
            column: "SOURCE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_MATTER_MATTER_ID",
            table: "PREBILL_MATTER",
            column: "MATTER_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_MATTER_PREBILL_ID_POSITION",
            table: "PREBILL_MATTER",
            columns: new[] { "PREBILL_ID", "POSITION" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_PAYOR_AMOUNT_PREBILL_ID_PAYOR_POSITION_MATTER_ID",
            table: "PREBILL_PAYOR_AMOUNT",
            columns: new[] { "PREBILL_ID", "PAYOR_POSITION", "MATTER_ID" });

        // The client foreign key across modules and the Permissions of the built-in Profiles; see PrebillCoreSql.
        PrebillCoreSql.Up(migrationBuilder, oracle: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        PrebillCoreSql.Down(migrationBuilder, oracle: true);

        migrationBuilder.DropTable(
            name: "PREBILL_ARRANGEMENT_CLAIM");

        migrationBuilder.DropTable(
            name: "PREBILL_BATCH_UNIT");

        migrationBuilder.DropTable(
            name: "PREBILL_DISCOUNT");

        migrationBuilder.DropTable(
            name: "PREBILL_EVENT");

        migrationBuilder.DropTable(
            name: "PREBILL_LINE");

        migrationBuilder.DropTable(
            name: "PREBILL_MATTER");

        migrationBuilder.DropTable(
            name: "PREBILL_PAYOR_AMOUNT");

        migrationBuilder.DropTable(
            name: "PREBILL_BATCH");

        migrationBuilder.DropTable(
            name: "PREBILL");

        migrationBuilder.DropColumn(
            name: "ATTEMPTS",
            table: "BILLING_ISSUE");

        migrationBuilder.DropColumn(
            name: "DETAIL",
            table: "BILLING_ISSUE");
    }
}
