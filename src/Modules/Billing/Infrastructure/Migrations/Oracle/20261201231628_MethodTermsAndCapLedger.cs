using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class MethodTermsAndCapLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CAP_CURRENCY",
                table: "BILLING_ARRANGEMENT",
                type: "NVARCHAR2(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CAP_INVOICE_AMOUNT",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CAP_OPENING_CONSUMED",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CAP_OVERALL_AMOUNT",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CAP_RESERVED",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "CARRIED_BALANCE",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "EXCESS_ALLOWANCE_HOURS",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(9,2)",
                precision: 9,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EXCESS_ALLOWANCE_KIND",
                table: "BILLING_ARRANGEMENT",
                type: "NVARCHAR2(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EXCESS_ALLOWANCE_VALUE",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EXCESS_FREQUENCY_MONTHS",
                table: "BILLING_ARRANGEMENT",
                type: "NUMBER(10)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MINIMUM_ALLOWANCE_HOURS",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(9,2)",
                precision: 9,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MINIMUM_DISCOUNT_PERCENT",
                table: "BILLING_ARRANGEMENT",
                type: "DECIMAL(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MINIMUM_VARIANT",
                table: "BILLING_ARRANGEMENT",
                type: "NVARCHAR2(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BILLING_PERIOD",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    FROM_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    TO_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    BILLED_AMOUNT = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: true),
                    LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                    LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                    UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BILLING_PERIOD", x => x.ID);
                    table.CheckConstraint("CK_BILLING_PERIOD_KIND", "KIND IN ('Excess', 'Minimum')");
                    table.CheckConstraint("CK_BILLING_PERIOD_STATE", "STATE IN ('Open', 'OnPrebill', 'Billed')");
                    table.ForeignKey(
                        name: "FK_BILLING_PERIOD_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                        column: x => x.ARRANGEMENT_ID,
                        principalTable: "BILLING_ARRANGEMENT",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CAP_LEDGER",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    ARRANGEMENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    AMOUNT = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                    CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                    AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                    LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CAP_LEDGER", x => x.ID);
                    table.CheckConstraint("CK_CAP_LEDGER_KIND", "KIND IN ('Reserve', 'Release', 'Carry', 'Draw')");
                    table.ForeignKey(
                        name: "FK_CAP_LEDGER_BILLING_ARRANGEMENT_ARRANGEMENT_ID",
                        column: x => x.ARRANGEMENT_ID,
                        principalTable: "BILLING_ARRANGEMENT",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_EXCESS_ALLOWANCE_KIND",
                table: "BILLING_ARRANGEMENT",
                sql: "EXCESS_ALLOWANCE_KIND IN ('Value', 'Hours')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_DISCOUNT_PERCENT",
                table: "BILLING_ARRANGEMENT",
                sql: "MINIMUM_DISCOUNT_PERCENT BETWEEN 0.01 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_VARIANT",
                table: "BILLING_ARRANGEMENT",
                sql: "MINIMUM_VARIANT IN ('Plain', 'MinimumDiscount', 'HourAllowance')");

            migrationBuilder.CreateIndex(
                name: "IX_BILLING_PERIOD_LEGACY_SOURCE_LEGACY_ID",
                table: "BILLING_PERIOD",
                columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
                unique: true,
                filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BILLING_PERIOD_PREBILL_ID",
                table: "BILLING_PERIOD",
                column: "PREBILL_ID");

            migrationBuilder.CreateIndex(
                name: "UX_BILLING_PERIOD_FROM",
                table: "BILLING_PERIOD",
                columns: new[] { "ARRANGEMENT_ID", "KIND", "FROM_MONTH" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CAP_LEDGER_ARRANGEMENT",
                table: "CAP_LEDGER",
                columns: new[] { "ARRANGEMENT_ID", "AT", "ID" });

            migrationBuilder.CreateIndex(
                name: "IX_CAP_LEDGER_LEGACY_SOURCE_LEGACY_ID",
                table: "CAP_LEDGER",
                columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
                unique: true,
                filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CAP_LEDGER_PREBILL_ID",
                table: "CAP_LEDGER",
                column: "PREBILL_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BILLING_PERIOD");

            migrationBuilder.DropTable(
                name: "CAP_LEDGER");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_EXCESS_ALLOWANCE_KIND",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_DISCOUNT_PERCENT",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BILLING_ARRANGEMENT_MINIMUM_VARIANT",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "CAP_CURRENCY",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "CAP_INVOICE_AMOUNT",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "CAP_OPENING_CONSUMED",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "CAP_OVERALL_AMOUNT",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "CAP_RESERVED",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "CARRIED_BALANCE",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "EXCESS_ALLOWANCE_HOURS",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "EXCESS_ALLOWANCE_KIND",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "EXCESS_ALLOWANCE_VALUE",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "EXCESS_FREQUENCY_MONTHS",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "MINIMUM_ALLOWANCE_HOURS",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "MINIMUM_DISCOUNT_PERCENT",
                table: "BILLING_ARRANGEMENT");

            migrationBuilder.DropColumn(
                name: "MINIMUM_VARIANT",
                table: "BILLING_ARRANGEMENT");
        }
    }
}
