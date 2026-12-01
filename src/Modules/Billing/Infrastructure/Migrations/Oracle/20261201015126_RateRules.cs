using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class RateRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_RATE_CHANGE_SUBJECT",
            table: "RATE_CHANGE");

        migrationBuilder.CreateTable(
            name: "RATE_RULE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SCOPE_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                SCOPE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                TARGET_KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                TARGET_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ADJUSTMENT = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                AMOUNT = table.Column<decimal>(type: "DECIMAL(18,4)", precision: 18, scale: 4, nullable: true),
                PERCENT = table.Column<decimal>(type: "DECIMAL(9,4)", precision: 9, scale: 4, nullable: true),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: true),
                COMBINE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                INVOICE_CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                START_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                END_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                NOTE = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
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
                table.PrimaryKey("PK_RATE_RULE", x => x.ID);
                table.CheckConstraint("CK_RATE_RULE_ADJUSTMENT", "ADJUSTMENT IN ('Fixed', 'AddAmount', 'AddPercent', 'UseCategoryRate')");
                table.CheckConstraint("CK_RATE_RULE_COMBINE", "COMBINE IN ('Stack', 'Replace')");
                table.CheckConstraint("CK_RATE_RULE_SCOPE_KIND", "SCOPE_KIND IN ('RateTable', 'Client', 'Matter')");
                table.CheckConstraint("CK_RATE_RULE_TARGET_KIND", "TARGET_KIND IN ('Category', 'Professional')");
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_RATE_CHANGE_SUBJECT",
            table: "RATE_CHANGE",
            sql: "SUBJECT IN ('RateTable', 'MatterRateTerms', 'ClientRateDefault', 'RateRule')");

        migrationBuilder.CreateIndex(
            name: "IX_RATE_RULE_LEGACY_SOURCE_LEGACY_ID",
            table: "RATE_RULE",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RATE_RULE_SCOPE_KIND_SCOPE_ID_TARGET_KIND_TARGET_ID_START_MONTH",
            table: "RATE_RULE",
            columns: new[] { "SCOPE_KIND", "SCOPE_ID", "TARGET_KIND", "TARGET_ID", "START_MONTH" });

        migrationBuilder.CreateIndex(
            name: "IX_RATE_RULE_START_MONTH_ID",
            table: "RATE_RULE",
            columns: new[] { "START_MONTH", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_RATE_RULE_TARGET_KIND_TARGET_ID",
            table: "RATE_RULE",
            columns: new[] { "TARGET_KIND", "TARGET_ID" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RATE_RULE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_RATE_CHANGE_SUBJECT",
            table: "RATE_CHANGE");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RATE_CHANGE_SUBJECT",
            table: "RATE_CHANGE",
            sql: "SUBJECT IN ('RateTable', 'MatterRateTerms', 'ClientRateDefault')");
    }
}
