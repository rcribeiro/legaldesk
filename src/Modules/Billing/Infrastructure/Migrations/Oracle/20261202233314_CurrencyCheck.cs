using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class CurrencyCheck : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CURRENCY_CHECK",
            table: "RATE_TABLE",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "None");

        migrationBuilder.AddColumn<string>(
            name: "CAP_CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "None");

        migrationBuilder.AddColumn<string>(
            name: "CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "None");

        migrationBuilder.AddCheckConstraint(
            name: "CK_RATE_TABLE_CURRENCY_CHECK",
            table: "RATE_TABLE",
            sql: "CURRENCY_CHECK IN ('None', 'Unconfirmed', 'Confirmed')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CAP_CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT",
            sql: "CAP_CURRENCY_CHECK IN ('None', 'Unconfirmed', 'Confirmed')");

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT",
            sql: "CURRENCY_CHECK IN ('None', 'Unconfirmed', 'Confirmed')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_RATE_TABLE_CURRENCY_CHECK",
            table: "RATE_TABLE");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CAP_CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "CURRENCY_CHECK",
            table: "RATE_TABLE");

        migrationBuilder.DropColumn(
            name: "CAP_CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "CURRENCY_CHECK",
            table: "BILLING_ARRANGEMENT");
    }
}
