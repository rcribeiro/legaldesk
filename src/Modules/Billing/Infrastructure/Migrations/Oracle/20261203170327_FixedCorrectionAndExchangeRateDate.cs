using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class FixedCorrectionAndExchangeRateDate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "EXCHANGE_RATE_DATE",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "IssueDate");

        migrationBuilder.AddColumn<string>(
            name: "FIXED_CORRECTION_RATE_FROM",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "FIXED_CORRECTION_RATE_TO",
            table: "BILLING_ARRANGEMENT",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_EXCHANGE_RATE_DATE",
            table: "BILLING_ARRANGEMENT",
            sql: "EXCHANGE_RATE_DATE IN ('IssueDate', 'PrebillDate')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_BILLING_ARRANGEMENT_EXCHANGE_RATE_DATE",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "EXCHANGE_RATE_DATE",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_CORRECTION_RATE_FROM",
            table: "BILLING_ARRANGEMENT");

        migrationBuilder.DropColumn(
            name: "FIXED_CORRECTION_RATE_TO",
            table: "BILLING_ARRANGEMENT");
    }
}
