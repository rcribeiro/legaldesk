using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class DiscountsAndPresentation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "MATTER_DISCOUNT_PERCENT",
            table: "BILLING_COVERAGE",
            type: "DECIMAL(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PRESENTATION",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "EachMatter"); // existing arrangements: a section per Matter

        migrationBuilder.AddColumn<Guid>(
            name: "PRESENTED_AS_MATTER_ID",
            table: "BILLING_ARRANGEMENT",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PRESENTED_AS_TITLE",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "SHOW_LINE_MATTER",
            table: "BILLING_ARRANGEMENT",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "BILLING_ARRANGEMENT_DISCOUNT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SORT_ORDER = table.Column<int>(type: "NUMBER(10)", nullable: false),
                LABEL = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                LABEL_EN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                LABEL_ES = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                DISCOUNT_VALUE = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                APPLIES_TO_FEES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                APPLIES_TO_SERVICES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                APPLIES_TO_EXPENSES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                APPLIES_TO_SUCCESS_FEES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                MATTER_IDS = table.Column<string>(type: "CLOB", nullable: true),
                DISCOUNT_BASE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                FROM_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                TO_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                ITEMISE = table.Column<bool>(type: "NUMBER(1)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BILLING_ARRANGEMENT_DISCOUNT", x => x.ID);
                table.CheckConstraint("CK_BILLING_ARRANGEMENT_DISCOUNT_DISCOUNT_BASE", "DISCOUNT_BASE IN ('Gross', 'AfterAbove')");
                table.CheckConstraint("CK_BILLING_ARRANGEMENT_DISCOUNT_KIND", "KIND IN ('Percentage', 'FixedAmount')");
                table.CheckConstraint("CK_BILLING_ARRANGEMENT_DISCOUNT_MATTER_IDS", "MATTER_IDS IS JSON");
                table.ForeignKey(
                    name: "FK_BILLING_ARRANGEMENT_DISCOUNT_ARRANGEMENT",
                    column: x => x.ARRANGEMENT_ID,
                    principalTable: "BILLING_ARRANGEMENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_COVERAGE_MATTER_DISCOUNT_PERCENT",
            table: "BILLING_COVERAGE",
            sql: "MATTER_DISCOUNT_PERCENT BETWEEN -99.99 AND 100");

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PRESENTATION",
            table: "BILLING_ARRANGEMENT",
            sql: "PRESENTATION IN ('EachMatter', 'AsOneMatter')");

        migrationBuilder.CreateIndex(
            name: "IX_BILLING_ARRANGEMENT_DISCOUNT_ARRANGEMENT_ID_SORT_ORDER",
            table: "BILLING_ARRANGEMENT_DISCOUNT",
            columns: new[] { "ARRANGEMENT_ID", "SORT_ORDER" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BILLING_ARRANGEMENT_DISCOUNT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_COVERAGE_MATTER_DISCOUNT_PERCENT",
            table: "BILLING_COVERAGE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_PRESENTATION",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "MATTER_DISCOUNT_PERCENT",
            table: "BILLING_COVERAGE");

        migrationBuilder.DropColumn(
            name: "PRESENTATION",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "PRESENTED_AS_MATTER_ID",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "PRESENTED_AS_TITLE",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "SHOW_LINE_MATTER",
            table: "BILLING_ARRANGEMENT");
    }
}
